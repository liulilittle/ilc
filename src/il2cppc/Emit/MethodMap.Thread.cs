namespace Il2Cpp.Transpiler.Emit;

//------------------------------------------------------------------------------
// MethodMap.Thread -- System.Threading.Thread icall mappings
// (il2cpp_thread.h for the statics + threadobj.h for the OBJECT model).
// Owners: System.Threading.Thread
//
// STATICS (thread.cpp): Sleep / Yield / BeginCriticalRegion /
// EndCriticalRegion -- the existing icall_thread_* entries.
//
// OBJECT MODEL (threadobj domain, threadobj.cpp): new Thread(ThreadStart),
// Start, Join, IsAlive, ManagedThreadId, Priority, CurrentThread. The
// Thread object is a managed object (System_Threading_Thread_class
// descriptor in the runtime; generated newobj allocates through the
// BclAllocExpr fallback il2cpp_object_new(&System_Threading_Thread_class));
// the ctor extracts the ThreadStart delegate's code pointer
// (icall_delegate_get_fn_ptr validation: null -> ArgumentNullException,
// multicast/instance-bound -> InvalidOperationException) and Start spawns
// a REAL OS thread that runs it (see threadobj.h for the model).
//
//   .ctor(ThreadStart)      -> icall_threadobj_ctor (instance, void)
//   Start()                 -> icall_threadobj_start
//   Join()                  -> icall_threadobj_join
//   get_IsAlive             -> icall_threadobj_get_is_alive (bool)
//   get_ManagedThreadId     -> icall_threadobj_get_managed_thread_id (int32)
//   get_Priority            -> icall_threadobj_get_priority (int32, pinned 0)
//   set_Priority(int32)     -> icall_threadobj_set_priority (accepted-ignored)
//   get_IsBackground        -> icall_threadobj_get_is_background (bool)
//   set_IsBackground(bool)  -> icall_threadobj_set_is_background (flag
//                              storage; accepted on any state -- net48
//                              throws on stopped threads, documented
//                              deviation in threadobj.h)
//   get_CurrentThread       -> icall_threadobj_get_current_thread (static,
//                              returns a fresh Thread object)
//
// Members without an icall (Abort, GetHashCode, ThreadPool bridging, ...)
// fall to the generated-name path -- not LOUD by convention here (pre-M6
// behaviour preserved).
//------------------------------------------------------------------------------
public static partial class MethodRefResolver
{
    private static ResolvedMethod? TryMapThread(string owner, string name, byte[] ps, int count, byte[]? genArgs,
        string? receiverType, bool receiverIsAddress, string? arg0Type, string? arg1Type)
    {
        switch (name)
        {
            case "Sleep":
                // Sleep(0) goes through the same icall (its runtime path
                // yields the time slice -- identical to sleep_zero).
                return I("il2cpp::runtime::icall_thread_sleep", 1, false, false, false);
            // net9/10 E2E icallcase: Thread.SpinWait (stubs.cpp busy loop).
            case "SpinWait":
                return I("il2cpp::runtime::icall_threadobj_spin_wait", 1, false, false, false, new[] { "i" });
            case "Yield":
                return I("il2cpp::runtime::icall_thread_yield", 0, false, false, false);
            case "BeginCriticalRegion":
                return I("il2cpp::runtime::icall_thread_begin_critical_region", 0, false, false, false);
            case "EndCriticalRegion":
                return I("il2cpp::runtime::icall_thread_end_critical_region", 0, false, false, false);
            // ---- thr-b23: the net48 audit section 4 Thread 5-gap closure -----
            // Thread.MemoryBarrier(): a full (seq_cst) memory fence
            // (icall_thread_memory_barrier -- std::atomic_thread_fence).
            case "MemoryBarrier":
                if (count == 0)
                    return I("il2cpp::runtime::icall_thread_memory_barrier", 0, false, false, false);
                return null;
            // nb4 GC-SPOT: Thread.VolatileRead/VolatileWrite + the
            // System.Threading.Volatile static class (Read/Write) -- the same
            // SEQ_CST fence atomics (il2cpp_interlocked.h). The byref param
            // arrives as its ELEMENT byte (the BYREF 0x10 marker is stripped by
            // ReadParamByte), and the address passes through the "" cast (the
            // Interlocked.Exchange ref precedent).
            //
            // net48 declares 13 overloads per family, grouped here by SLOT
            // WIDTH (the fence semantics are a property of the width):
            //   i1 <- 0x02 bool, 0x04 sbyte, 0x05 byte
            //   i2 <- 0x03 char, 0x06 int16, 0x07 uint16
            //   i4 <- 0x08 int32, 0x09 uint32, 0x0C single
            //   i8 <- 0x0A int64, 0x0B uint64, 0x0D double
            //   ip <- 0x18 IntPtr, 0x19 UIntPtr
            //   obj <- 0x1C object, 0x0E string, 0x12 class, and 0x1E MVAR
            //          (the generic Volatile.Read<T>/Write<T> instantiation --
            //          the concrete width is in genArgs, but the reference slot
            //          is the correct dispatch for every reference T)
            // ResultKind "f"/"d"/"n"/"u" name the C++ return type (float/
            // double/intptr_t/uintptr_t) -- see ResultKindCppType.
            case "VolatileRead":
                if (count != 1)
                    return null;
                return VolatileReadArm(ps[0]);
            case "VolatileWrite":
                if (count != 2 || ps[0] != ps[1])
                    return null;
                return VolatileWriteArm(ps[0]);
            // System.Threading.Volatile.Read/Write -- the static class of fence
            // reads and writes (net48 mscorlib); the same runtime entries as the
            // Thread family. Owner-gated so the bare "Read"/"Write" names never
            // collide with a Thread member. Volatile adds a generic T overload
            // on top of the 13 concrete ones.
            case "Read":
                if (owner == "System.Threading.Volatile" && count == 1)
                    return VolatileReadArm(ps[0]);
                return null;
            case "Write":
                if (owner == "System.Threading.Volatile" && count == 2 && ps[0] == ps[1])
                    return VolatileWriteArm(ps[0]);
                return null;
            // Thread.IsThreadPoolThread: whether the CURRENT thread is a pool
            // worker (thread-local registry, threadpool.cpp). self-ignored.
            case "get_IsThreadPoolThread":
                if (count == 0)
                    return I("il2cpp::runtime::icall_thread_get_is_thread_pool_thread", 0, true, false, true);
                return null;
            // Thread.DisableComObjectEagerCleanup(): net48 COM teardown hint --
            // no COM model, no-op (self-ignored).
            case "DisableComObjectEagerCleanup":
                if (count == 0)
                    return I("il2cpp::runtime::icall_thread_disable_com_object_eager_cleanup", 0, false, false, true);
                return null;
            // Thread.Begin/EndThreadAffinity(): CPU-affinity segment markers --
            // the runtime never migrates threads, both no-ops.
            case "BeginThreadAffinity":
                if (count == 0)
                    return I("il2cpp::runtime::icall_thread_begin_thread_affinity", 0, false, false, false);
                return null;
            case "EndThreadAffinity":
                if (count == 0)
                    return I("il2cpp::runtime::icall_thread_end_thread_affinity", 0, false, false, false);
                return null;
            // net5/6/7 audit gap closure: GetCurrentProcessorNumber() -- the
            // CPU id the current thread runs on (Win32
            // GetCurrentProcessorNumber / Linux sched_getcpu; thread.cpp).
            case "GetCurrentProcessorNumber":
                if (count == 0)
                    return I("il2cpp::runtime::icall_thread_get_current_processor_number", 0, true, false, false);
                return null;
            // netcore31/net5 audit gap closure: GetThreadDeserializationTracker
            // (remoting-era surface) -- the runtime entry throws PNSE with the
            // documented reason (stubs.cpp).
            case "GetThreadDeserializationTracker":
                if (count == 1)
                    return I("il2cpp::runtime::icall_thread_get_deserialization_tracker", 1, true, true, false, new[] { "" });
                return null;
            case ".ctor":
                // new Thread(ThreadStart): the delegate is validated and its
                // code pointer extracted; the thread is NEW until Start.
                if (count == 1 && ps[0] == 0x12)
                    return I("il2cpp::runtime::icall_threadobj_ctor", 1, false, false, true);
                // new Thread(ParameterizedThreadStart): same ABI (delegate as
                // Il2CppObject*); maxStackSize is ignored (M-stage model).
                if (count == 2 && ps[0] == 0x12 && ps[1] == 0x08)
                    return I("il2cpp::runtime::icall_threadobj_ctor", 2, false, false, true, new[] { "", "drop" });
                throw new NotSupportedException(
                    $"LOUD whitelist (net48 has no such overload): Thread ctor arity {count} -- net48 has only " +
                    "Thread(ThreadStart), Thread(ThreadStart, int), Thread(ParameterizedThreadStart) and " +
                    "Thread(ParameterizedThreadStart, int) [Reference Source threading_thread.cs:230,239,249,258]");
            case "Start":
                if (count == 0)
                    return I("il2cpp::runtime::icall_threadobj_start", 0, false, false, true);
                // Start(object): System.Object encodes as OBJECT (0x1C); the
                // parameter rides to the ParameterizedThreadStart callback.
                if (count == 1 && ps[0] == 0x1C)
                    return I("il2cpp::runtime::icall_threadobj_start_parameterized", 1, false, false, true,
                        new[] { "", "" });
                return null;
            case "UnsafeStart":
                // No ExecutionContext in the M-stage model: same as Start.
                if (count == 0)
                    return I("il2cpp::runtime::icall_threadobj_unsafe_start", 0, false, false, true);
                if (count == 1 && ps[0] == 0x1C)
                    return I("il2cpp::runtime::icall_threadobj_unsafe_start_parameterized", 1, false, false, true,
                        new[] { "", "" });
                return null;
            case "Join":
                if (count == 0)
                    return I("il2cpp::runtime::icall_threadobj_join", 0, false, false, true);
                // D-THR3-1 (2026-08-11): Thread.Join(int32 millisecondsTimeout)
                // -- net48 Join(int): waits until the thread terminates or the
                // timeout expires, returning bool (icall_threadobj_join_timeout,
                // threadobj.h/cpp: -1 = infinite, 0 = single probe, < -1 throws
                // ArgumentOutOfRangeException). The int32 arg rides the M-stage
                // int32 slot -- no cast needed. Join(TimeSpan) rides the SAME
                // runtime entry family: icall_threadobj_join_timespan (declared
                // in threadobj.h, defined in threadobj.cpp) converts ticks to
                // milliseconds and delegates to join_timeout, so Timeout.Infinite
                // (-10000 ticks) waits forever and an out-of-int32 range throws
                // ArgumentOutOfRangeException -- the net48 contract.
                if (count == 1 && ps[0] == 0x08)
                    return I("il2cpp::runtime::icall_threadobj_join_timeout", 1, true, false, true);
                // TimeSpan (VALUETYPE 0x11) rides the Il2CppTimeSpan carrier.
                if (count == 1 && ps[0] == 0x11)
                    return I("il2cpp::runtime::icall_threadobj_join_timespan", 1, true, false, true,
                        new[] { "", "ts" });
                return null;
            case "get_IsAlive":
                if (count == 0)
                    return I("il2cpp::runtime::icall_threadobj_get_is_alive", 0, true, false, true);
                return null;
            case "get_ManagedThreadId":
                if (count == 0)
                    return I("il2cpp::runtime::icall_threadobj_get_managed_thread_id", 0, true, false, true);
                return null;
            case "get_Priority":
                if (count == 0)
                    return I("il2cpp::runtime::icall_threadobj_get_priority", 0, true, false, true);
                return null;
            case "set_Priority":
                // ThreadPriority is a managed ENUM: the IL signature encodes
                // the parameter as ELEMENT_TYPE_VALUETYPE (0x11), not I4
                // (0x08). Both ride the int32 slot, so the same icall serves
                // either encoding (the 0x08 arm stays for synthesized/unboxed
                // shapes; diffthread001's Thread.CurrentThread.Priority = enum
                // arrives as 0x11 and previously fell to the phantom path).
                if (count == 1 && (ps[0] == 0x08 || ps[0] == 0x11))
                    return I("il2cpp::runtime::icall_threadobj_set_priority", 1, false, false, true);
                return null;
            case "get_IsBackground":
                if (count == 0)
                    return I("il2cpp::runtime::icall_threadobj_get_is_background", 0, true, false, true);
                return null;
            case "set_IsBackground":
                if (count == 1 && ps[0] == 0x02)
                    return I("il2cpp::runtime::icall_threadobj_set_is_background", 1, false, false, true);
                return null;
            case "get_CurrentThread":
                if (count == 0)
                    return I("il2cpp::runtime::icall_threadobj_get_current_thread", 0, true, true, false,
                        returnTypeName: "System.Threading.Thread");
                return null;
            case "get_ThreadState":
                // net48 ThreadState flags (Running=0/Unstarted=8/Stopped=16).
                if (count == 0)
                    return I("il2cpp::runtime::icall_threadobj_get_thread_state", 0, true, false, true);
                return null;
            case "get_Name":
                if (count == 0)
                    return I("il2cpp::runtime::icall_threadobj_get_name", 0, true, true, true, returnTypeName: "System.String");
                return null;
            case "set_Name":
                // The runtime signature is icall_threadobj_set_name(Il2CppObject*,
                // Il2CppString*); the IL string argument carries the IR's
                // Il2CppObject* shape, so the "s" cast (Il2CppString*) is
                // REQUIRED -- without it the emitted call passes Il2CppObject*
                // where Il2CppString* is expected (hard compile failure,
                // Cases_Prog.cpp diffthread001).
                if (count == 1 && ps[0] == 0x0E)
                    return I("il2cpp::runtime::icall_threadobj_set_name", 1, false, false, true, new[] { "", "s" });
                return null;
            // ApartmentState public wrappers route to the wired Native twins.
            case "GetApartmentState":
                if (count == 0)
                    return I("il2cpp::runtime::icall_threadobj_get_apartment_state_native", 0, true, false, true);
                return null;
            // Thread.ApartmentState (deprecated property) -- net48 declares
            // BOTH get_ApartmentState/set_ApartmentState AND the Get/Set/Try
            // methods; csc emits the METHOD names for `t.ApartmentState`
            // (the property is [Obsolete] and the accessor names are never
            // the IL shape), so these accessor names are the metadata-only
            // forms the probe reports. Same runtime entries as the methods.
            case "get_ApartmentState":
                if (count == 0)
                    return I("il2cpp::runtime::icall_threadobj_get_apartment_state_native", 0, true, false, true);
                return null;
            case "set_ApartmentState":
                if (count == 1 && (ps[0] == 0x08 || ps[0] == 0x11))
                    return I("il2cpp::runtime::icall_threadobj_set_apartment_state_public", 1, false, false, true, new[] { "", "i" });
                return null;
            case "TrySetApartmentState":
                if (count == 1 && (ps[0] == 0x08 || ps[0] == 0x11))
                    return I("il2cpp::runtime::icall_threadobj_set_apartment_state_native", 1, true, false, true, new[] { "", "i" });
                return null;
            // SetApartmentState (void) is TrySetApartmentState's throwing sibling:
            // net48 raises ThreadStateException on a started thread instead of
            // answering false. Both route to the same native entry, which throws in
            // that case, so the void form needs no separate runtime symbol.
            case "SetApartmentState":
                if (count == 1 && (ps[0] == 0x08 || ps[0] == 0x11))
                    return I("il2cpp::runtime::icall_threadobj_set_apartment_state_public", 1, false, false, true, new[] { "", "i" });
                return null;
            // P6: Thread internal helpers -- simplified model stubs.
            case "set_IsThreadPoolThread": return I("il2cpp::runtime::icall_threadobj_set_is_thread_pool_thread", 1, false, false, true, new[] { "", "i" });
            case "GetApartmentStateNative": return I("il2cpp::runtime::icall_threadobj_get_apartment_state_native", 0, true, false, true);
            case "SetApartmentStateNative": return I("il2cpp::runtime::icall_threadobj_set_apartment_state_native", 1, true, false, true, new[] { "", "i" });
            case "Interrupt": return I("il2cpp::runtime::icall_threadobj_interrupt", 0, false, false, true);
            // Thread.GetHashCode -- net48 (RuntimeThread) answers the
            // ManagedThreadId (measured: main 1/1, workers 3/3,4/4; the
            // managedId allocator starts at 3 in this runtime, matching
            // net48's first-worker id). diffthread004 pins the raw ids
            // byte-exact, so the mapping is the managedId read.
            case "GetHashCode":
                if (count == 0)
                    return I("il2cpp::runtime::icall_threadobj_get_managed_thread_id", 0, true, false, true);
                return null;
            // Thread.GetDomain()/GetDomainID() -- static. net48: GetDomain()
            // IS AppDomain.CurrentDomain (reference-equal) and GetDomainID()
            // is that domain's Id (1). The appdomain.cpp singleton + the
            // default-domain id constant answer both.
            case "GetDomain":
                if (count == 0)
                    return I("il2cpp::runtime::icall_appdomain_get_current_domain", 0, true, true, false,
                        returnTypeName: "System.AppDomain");
                return null;
            case "GetDomainID":
                if (count == 0)
                    return I("il2cpp::runtime::icall_appdomain_get_id", 0, true, false, false);
                return null;
            case "get_OptimalMaxSpinWaitsPerSpinIteration": return I("il2cpp::runtime::icall_threadobj_get_optimal_max_spin_waits", 0, true, false, true);
            // P6: Thread legacy stubs (.NET Framework 4.8 AppDomain/context/abort).
            case "SetAppDomainStack": return I("il2cpp::runtime::icall_threadobj_set_app_domain_stack", 1, false, false, true, new[] { "", "i" });
            case "RestoreAppDomainStack": return I("il2cpp::runtime::icall_threadobj_restore_app_domain_stack", 0, false, false, true);
            case "InternalGetCurrentThread": return I("il2cpp::runtime::icall_threadobj_internal_get_current_thread", 0, true, false, false, returnTypeName: "System.Threading.Thread");
            case "GetContextInternal": return I("il2cpp::runtime::icall_threadobj_get_context_internal", 0, true, false, true);
            case "InternalCrossContextCallback": return I("il2cpp::runtime::icall_threadobj_internal_cross_context_callback", 2, true, false, false, new[] { "i", "" });
            case "SetAbortReason": return I("il2cpp::runtime::icall_threadobj_set_abort_reason", 1, false, false, true);
            case "GetAbortReason": return I("il2cpp::runtime::icall_threadobj_get_abort_reason", 0, true, false, true);
            // ---- thread135: the core-publicapi unmapped Thread surface ----
            // net48 contract measured on .NET Framework 4.8 (c135 t1-t6); see
            // threadobj.h / cultureinfo.h for the per-member table.
            //
            // CULTURE / PRINCIPAL exist in BOTH shapes: Thread.CurrentThread.X
            // (instance, no HAS_THIS difference in the blob) and the static
            // shortcut Thread.X. The icall takes no receiver either way, so the
            // instance form DROPS the receiver (casts[0] == "drop").
            case "Abort":
                if (count == 0)
                    return I("il2cpp::runtime::icall_threadobj_abort", 0, false, false, true);
                if (count == 1 && ps[0] == 0x1C)
                    return I("il2cpp::runtime::icall_threadobj_abort_reason", 1, false, false, true,
                        new[] { "" });
                return null;
            case "Suspend":
                if (count == 0)
                    return I("il2cpp::runtime::icall_threadobj_suspend", 0, false, false, true);
                return null;
            case "Resume":
                if (count == 0)
                    return I("il2cpp::runtime::icall_threadobj_resume", 0, false, false, true);
                return null;
            case "ResetAbort":
                if (count == 0)
                    return I("il2cpp::runtime::icall_threadobj_reset_abort", 0, false, false, false);
                return null;
            case "GetCompressedStack":
                if (count == 0)
                    return I("il2cpp::runtime::icall_threadobj_get_compressed_stack", 0, true, true, true);
                return null;
            case "SetCompressedStack":
                if (count == 1)
                    return I("il2cpp::runtime::icall_threadobj_set_compressed_stack", 1, false, false, true);
                return null;
            case "get_ExecutionContext":
                if (count == 0)
                    return I("il2cpp::runtime::icall_threadobj_get_execution_context", 0, true, true, true,
                        returnTypeName: "System.Threading.ExecutionContext");
                return null;
            case "get_CurrentContext":
                if (count == 0)
                    return I("il2cpp::runtime::icall_thread_current_context", 0, true, false, false,
                        returnTypeName: "System.Runtime.Remoting.Contexts.Context");
                return null;
            case "get_CurrentPrincipal":
                if (count == 0)
                    return I("il2cpp::runtime::icall_thread_get_current_principal", 0, true, false, false,
                        returnTypeName: "System.Security.Principal.IPrincipal");
                return null;
            case "set_CurrentPrincipal":
                if (count == 1)
                    return I("il2cpp::runtime::icall_thread_set_current_principal", 1, false, false, false,
                        new[] { "" });
                return null;
            case "get_CurrentCulture":
                if (count == 0)
                    return I("il2cpp::runtime::icall_thread_get_current_culture", 0, true, true, true,
                        returnTypeName: "System.Globalization.CultureInfo");
                return null;
            case "get_CurrentUICulture":
                if (count == 0)
                    return I("il2cpp::runtime::icall_thread_get_current_ui_culture", 0, true, true, true,
                        returnTypeName: "System.Globalization.CultureInfo");
                return null;
            case "set_CurrentCulture":
                if (count == 1)
                    return I("il2cpp::runtime::icall_thread_set_current_culture", 1, false, false, true,
                        new[] { "" });
                return null;
            case "set_CurrentUICulture":
                if (count == 1)
                    return I("il2cpp::runtime::icall_thread_set_current_ui_culture", 1, false, false, true,
                        new[] { "" });
                return null;
            // ---- thread136: the local-data-slot surface ----
            // net48 contract measured on .NET Framework 4.8 (c135 t2); see
            // threadobj.h for the per-member table.
            case "AllocateDataSlot":
                if (count == 0)
                    return I("il2cpp::runtime::icall_thread_allocate_data_slot", 0, true, true, false,
                        returnTypeName: "System.LocalDataStoreSlot");
                return null;
            case "AllocateNamedDataSlot":
                if (count == 1)
                    return I("il2cpp::runtime::icall_thread_allocate_named_data_slot", 1, true, true, false,
                        new[] { "" }, returnTypeName: "System.LocalDataStoreSlot");
                return null;
            case "GetNamedDataSlot":
                if (count == 1)
                    return I("il2cpp::runtime::icall_thread_get_named_data_slot", 1, true, true, false,
                        new[] { "" }, returnTypeName: "System.LocalDataStoreSlot");
                return null;
            case "FreeNamedDataSlot":
                if (count == 1)
                    return I("il2cpp::runtime::icall_thread_free_named_data_slot", 1, false, false, false,
                        new[] { "" });
                return null;
            case "GetData":
                if (count == 1)
                    return I("il2cpp::runtime::icall_thread_get_data", 1, true, true, false,
                        new[] { "" });
                return null;
            case "SetData":
                if (count == 2)
                    return I("il2cpp::runtime::icall_thread_set_data", 2, false, false, false,
                        new[] { "", "" });
                return null;
            case "ClearAbortReason": return I("il2cpp::runtime::icall_threadobj_clear_abort_reason", 0, false, false, true);
            // P6: remaining Thread internal methods.
            case "WaitHelper": return I("il2cpp::runtime::icall_synchronization_context_wait_helper", 1, false, false, false, new[] { "i" });
            case "IsImmediateCompletionCandidate": return I("il2cpp::runtime::icall_compressed_stack_is_immediate_completion_candidate", 0, true, false, false);
            case "GetDomainCompressedStack": return I("il2cpp::runtime::icall_compressed_stack_get_domain_compressed_stack", 0, true, true, false);
            case "GetHomogeneousPLS": return I("il2cpp::runtime::icall_compressed_stack_get_homogeneous_pls", 0, true, true, false);
            case "GetDescCount": return I("il2cpp::runtime::icall_domain_compressed_stack_get_desc_count", 0, true, false, false);
            case "GetDomainPermissionSets": return I("il2cpp::runtime::icall_domain_compressed_stack_get_domain_permission_sets", 0, true, true, false);
            case "GetDescriptorInfo": return I("il2cpp::runtime::icall_domain_compressed_stack_get_descriptor_info", 0, true, true, false);
            case "IgnoreDomain": return I("il2cpp::runtime::icall_domain_compressed_stack_ignore_domain", 1, true, false, false, new[] { "i" });
            case "ReleaseHostSecurityContext": return I("il2cpp::runtime::icall_host_execution_context_manager_release_host_security_context", 0, false, false, false);
            case "CloneHostSecurityContext": return I("il2cpp::runtime::icall_host_execution_context_manager_clone_host_security_context", 0, true, true, false);
            case "FreeNativeOverlapped": return I("il2cpp::runtime::icall_overlapped_data_free_native_overlapped", 0, true, true, false);
            case "GetOverlappedFromNative": return I("il2cpp::runtime::icall_overlapped_data_get_overlapped_from_native", 0, true, true, false);
            case "CheckVMForIOPacket": return I("il2cpp::runtime::icall_overlapped_data_check_vm_for_io_packet", 0, true, false, false);
            case "NotifyWorkItemComplete": return I("il2cpp::runtime::icall_thread_pool_notify_work_item_complete", 0, false, false, false);
            case "ReportThreadStatus": return I("il2cpp::runtime::icall_thread_pool_report_thread_status", 1, false, false, false, new[] { "i" });
            case "ThreadPoolNotify": return I("il2cpp::runtime::icall_thread_pool_clear_notify", 0, false, false, false);
            // ---- corelib-p0: the CoreLib-internal Thread helpers ------------
            // Measured against the SHIPPED 8.0.31/9.0.20 CoreLib (see
            // docs/audit/corelib-p0-reachability.md).
            case "InternalFinalize":
                // private void InternalFinalize(): the Thread object's
                // finalizer hook. Thread objects in this model own no
                // native handle that needs a finalizer (threadobj.h: "no
                // finalizers in the M-stage model"), so the finalizer body is
                // the same empty receiver no-op as System.Object.Finalize.
                if (count == 0)
                    return I("il2cpp::runtime::il2cpp_object_ctor_nop", 0, false, false, true);
                return null;
            case "GetCurrentOSThreadId":
                // private static ulong GetCurrentOSThreadId(): the OS thread
                // id as a 64-bit value (the platform layer's plat_thread_
                // current_id, widened -- the same source ManagedThreadId
                // reads).
                if (count == 0)
                    return I("il2cpp::runtime::icall_thread_get_current_os_thread_id", 0, true, false, false, null, "l");
                return null;
            case "YieldInternal":
                // private static Interop.BOOL YieldInternal(): the QCall body
                // of the netcore public bool Thread.Yield(). The runtime
                // reports whether a switch actually happened (the managed
                // bool the net48-void entry drops).
                if (count == 0)
                    return I("il2cpp::runtime::icall_thread_yield_bool", 0, true, false, false);
                return null;
            case "StartInternal":
                // private static void StartInternal(ThreadHandle, int, int,
                // char*): the QCall body of the netcore public Start. The
                // first argument is the CoreLib-internal ThreadHandle wrapper
                // struct, which has no C++ value model in this transpiler (the
                // public Start(object) surface is mapped to
                // icall_threadobj_start / _parameterized instead). Registered
                // as a gap in docs/audit/b5-gaps.md -- see the entry for the
                // full reasoning.
                throw new NotSupportedException(
                    "LOUD whitelist (corelib-p0 gap): Thread.StartInternal takes the CoreLib-internal ThreadHandle " +
                    "wrapper struct (no C++ value model); the public Start surface is mapped instead -- see " +
                    "docs/audit/b5-gaps.md");
            default: throw new NotSupportedException(
                $"LOUD whitelist (no Thread surface): {owner}::{name} -- " +
                "the AOT synchronous-completion model has no Thread icall beyond " +
                "Sleep/SpinWait/Yield/BeginCriticalRegion/EndCriticalRegion/MemoryBarrier/" +
                "VolatileRead/VolatileWrite/GetIsThreadPoolThread/DisableComObjectEagerCleanup/" +
                "BeginThreadAffinity/EndThreadAffinity/GetCurrentProcessorNumber/.ctor/Start " +
                "[Reference Source threading_thread.cs]");
        }
    }

    // VolatileRead dispatch by SLOT WIDTH.
    private static ResolvedMethod? VolatileReadArm(byte elem)
    {
        return elem switch
        {
            0x02 or 0x04 or 0x05 => I("il2cpp::runtime::il2cpp_volatile_read_i1", 1, true, false, false, new[] { "" }),
            0x03 or 0x06 or 0x07 => I("il2cpp::runtime::il2cpp_volatile_read_i2", 1, true, false, false, new[] { "" }),
            0x08 or 0x09 => I("il2cpp::runtime::il2cpp_volatile_read_i4", 1, true, false, false, new[] { "" }),
            0x0C => I("il2cpp::runtime::il2cpp_volatile_read_float", 1, true, false, false, new[] { "" }, "f"),
            0x0A or 0x0B => I("il2cpp::runtime::il2cpp_volatile_read_i8", 1, true, false, false, new[] { "" }, "l"),
            0x0D => I("il2cpp::runtime::il2cpp_volatile_read_double", 1, true, false, false, new[] { "" }, "d"),
            0x18 => I("il2cpp::runtime::il2cpp_volatile_read_ip", 1, true, false, false, new[] { "" }, "n"),
            0x19 => I("il2cpp::runtime::il2cpp_volatile_read_up", 1, true, false, false, new[] { "" }, "u"),
            // Every reference encoding: the slot is a raw Il2CppObject* at the
            // ABI level, so the same entry answers them all.
            0x0E or 0x12 or 0x15 or 0x1C or 0x11 or 0x1D or 0x1E or 0x13 =>
                I("il2cpp::runtime::il2cpp_volatile_read_obj", 1, true, true, false, new[] { "" }),
            _ => null,
        };
    }

    // VolatileWrite dispatch by SLOT WIDTH -- the value cast mirrors the read
    // result kind so both sides name the same C++ type.
    private static ResolvedMethod? VolatileWriteArm(byte elem)
    {
        return elem switch
        {
            0x02 or 0x04 or 0x05 => I("il2cpp::runtime::il2cpp_volatile_write_i1", 2, false, false, false, new[] { "", "i" }),
            0x03 or 0x06 or 0x07 => I("il2cpp::runtime::il2cpp_volatile_write_i2", 2, false, false, false, new[] { "", "i" }),
            0x08 or 0x09 => I("il2cpp::runtime::il2cpp_volatile_write_i4", 2, false, false, false, new[] { "", "i" }),
            0x0C => I("il2cpp::runtime::il2cpp_volatile_write_float", 2, false, false, false, new[] { "", "d" }, "f"),
            0x0A or 0x0B => I("il2cpp::runtime::il2cpp_volatile_write_i8", 2, false, false, false, new[] { "", "l" }),
            0x0D => I("il2cpp::runtime::il2cpp_volatile_write_double", 2, false, false, false, new[] { "", "d" }, "d"),
            0x18 => I("il2cpp::runtime::il2cpp_volatile_write_ip", 2, false, false, false, new[] { "", "n" }),
            0x19 => I("il2cpp::runtime::il2cpp_volatile_write_up", 2, false, false, false, new[] { "", "u" }),
            0x0E or 0x12 or 0x15 or 0x1C or 0x11 or 0x1D or 0x1E or 0x13 =>
                I("il2cpp::runtime::il2cpp_volatile_write_obj", 2, false, true, false, new[] { "", "r" }),
            _ => null,
        };
    }
}
