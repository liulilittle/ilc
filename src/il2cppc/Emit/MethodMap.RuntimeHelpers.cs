namespace Il2Cpp.Transpiler.Emit;

//------------------------------------------------------------------------------
// MethodMap.RuntimeHelpers -- System.Runtime.CompilerServices.RuntimeHelpers
// (net48 icall audit section 3 row 977 / section 6 b-class: 0 wired / 8 gaps -- 7 foldable
// or empty, PrepareDelegate low).
//
// WIRED (the b-class foldable semantics the audit does not count as gaps):
//   * GetHashCode(object)   -> icall_object_get_hash_code (il2cpp_value_
//     semantics.h:71 -- the identity hash dispatch: string ordinal / boxed
//     int32 value / address hash).
//   * Equals(object, object)-> the RefEqMarker (the fold emits a C++
//     pointer comparison -- reference equality, the netcore
//     RuntimeHelpers.Equals contract).
//   * GetObjectValue(object)-> the IdentityMarker (the fold pushes the
//     argument -- box-passthrough semantics; the transpiler's box already
//     produces the boxed value, so the wrapper is an identity).
//   * InitializeArray        -> folded by StackFold.FoldInitializeArray
//     (the ldtoken<RVA field> + newarr pattern) BEFORE the resolver runs;
//     the resolver arm below serves the un-folded runtime-handle shape.
//
// P0 batch A (wired -- probe-measured net48 semantics, see
// src/runtime/include/internal/il2cpp_runtime_helpers.h):
//   * PrepareDelegate / PrepareContractedDelegate  -> no-op JIT-prepare
//     hints (net48 accepts null and valid delegates without throwing).
//   * EnsureSufficientExecutionStack               -> the runtime's REAL
//     per-thread stack-limit check (throws
//     InsufficientExecutionStackException below the guard).
//   * ProbeForSufficientStack                      -> stack-touch hint no-op
//     (net48 deep recursion is a raw SOE, not a managed exception).
//   * ExecuteCodeWithGuaranteedCleanup             -> runtime try/cleanup
//     driver (cleanup runs on both paths, exception rethrown).
//   * InitializeArray                              -> StackFold handles the
//     compiler-generated RVA shape; the un-folded runtime-handle shape goes
//     to the runtime helper's net48 invalid-handle contract.
//
// LOUD (net48 audit section 3 -- type/module-init drivers):
//   * _RunClassConstructor / _RunModuleConstructor -- the transpiler drives
//     type-initialization through generated ensure_cctor guards.
//
// Anything else returns null -> the generated-name path (standard unwired
// behavior; this family is not reachable from ordinary net48 user code).
//------------------------------------------------------------------------------
public static partial class MethodRefResolver
{
    private static ResolvedMethod? TryMapRuntimeHelpers(string owner, string name, byte[] ps, int count, byte[]? genArgs,
        string? receiverType, bool receiverIsAddress, string? arg0Type, string? arg1Type)
    {
        switch (name)
        {
            // int GetHashCode(object): the identity hash (value-semantics
            // dispatch). Static, one managed-reference param, int32 result.
            case "GetHashCode":
                if (ps.Length == 1)
                    return I("il2cpp::runtime::icall_object_get_hash_code", 1, true, false, false, new[] { "" });
                throw new NotSupportedException(
                    $"LOUD whitelist (net48 has no such overload): RuntimeHelpers.GetHashCode with {ps.Length} arg(s) -- " +
                    "net48 has exactly GetHashCode(object) [Reference Source runtimehelpers.cs:155]");
            // bool Equals(object, object): reference equality (the fold's
            // RefEqMarker emits a C++ pointer comparison -- the same fold
            // Object.ReferenceEquals uses).
            case "Equals":
                return ps.Length == 2
                    ? new ResolvedMethod(ResolvedMethod.RefEqMarker, 2, false, true, false, new[] { false, false }, false)
                    : throw new NotSupportedException(
                        $"LOUD whitelist (net48 has no such overload): RuntimeHelpers.Equals with {ps.Length} arg(s) -- " +
                        "net48 has exactly Equals(object, object) [Reference Source runtimehelpers.cs:160]");
            // object GetObjectValue(object): the box-passthrough wrapper --
            // the transpiler's box already produces the boxed value, so the
            // call is an identity (the fold pushes the argument back).
            case "GetObjectValue":
                return ps.Length == 1
                    ? new ResolvedMethod(ResolvedMethod.IdentityMarker, 1, false, true, true, new[] { false }, false)
                    : throw new NotSupportedException(
                        $"LOUD whitelist (net48 has no such overload): RuntimeHelpers.GetObjectValue with {ps.Length} arg(s) -- " +
                        "net48 has exactly GetObjectValue(object) [Reference Source runtimehelpers.cs:50]");
            // --- P0 batch A: wired to the runtime helpers (net48 probe-measured;
            // see il2cpp_runtime_helpers.h / runtimehelpers.cpp) ---
            // void PrepareDelegate(Delegate): JIT-prepare hint, no-op in AOT.
            case "PrepareDelegate":
                return I("il2cpp::runtime::icall_runtime_helpers_prepare_delegate", 1, false, false, false, new[] { "" });
            // void PrepareContractedDelegate(Delegate): same JIT-prepare hint.
            case "PrepareContractedDelegate":
                return I("il2cpp::runtime::icall_runtime_helpers_prepare_contracted_delegate", 1, false, false, false, new[] { "" });
            // void EnsureSufficientExecutionStack(): the runtime performs a REAL
            // per-thread stack-limit check and throws
            // System.InsufficientExecutionStackException below the guard.
            case "EnsureSufficientExecutionStack":
                return I("il2cpp::runtime::icall_runtime_helpers_ensure_sufficient_execution_stack", 0, false, false, false);
            // void ProbeForSufficientStack(): net48 stack-touch hint (no managed
            // exception contract; deep recursion is a raw SOE).
            case "ProbeForSufficientStack":
                return I("il2cpp::runtime::icall_runtime_helpers_probe_for_sufficient_stack", 0, false, false, false);
            // void ExecuteCodeWithGuaranteedCleanup(TryCode, CleanupCode, object):
            // the runtime runs code(userData), always runs
            // backoutCode(userData, exceptionThrown) and rethrows.
            case "ExecuteCodeWithGuaranteedCleanup":
                return I("il2cpp::runtime::icall_runtime_helpers_execute_code_with_guaranteed_cleanup", 3, false, false, false,
                    new[] { "", "", "" });
            case "_RunClassConstructor":
            case "RunClassConstructor":
                // net48 spells the private driver `_RunClassConstructor`; the
                // measured net8 surface has BOTH a public IL-only
                // RunClassConstructor(RuntimeTypeHandle) wrapper and the
                // private QCall RunClassConstructor(QCallTypeHandle).
                throw new NotSupportedException(
                    "LOUD whitelist (corelib-p0 gap): RuntimeHelpers._RunClassConstructor / RunClassConstructor is a " +
                    "type-init driver -- an Il2CppClass descriptor carries no .cctor function pointer, so a runtime " +
                    "'run it now' entry cannot dispatch, while the transpiler's ensure_cctor_* guards already cover " +
                    "every static access. Implementing it needs a StackFold fold (out of this seat's scope) -- see " +
                    "docs/audit/b5-gaps.md [Reference Source runtimehelpers.cs:63]");
            case "_RunModuleConstructor":
            case "RunModuleConstructor":
                throw new NotSupportedException(
                    "LOUD whitelist (corelib-p0 gap): RuntimeHelpers._RunModuleConstructor / RunModuleConstructor is a " +
                    "module-level constructor driver -- module ctors are not in the M3 model (there is no module " +
                    "descriptor to dispatch on). See docs/audit/b5-gaps.md [Reference Source runtimehelpers.cs:81]");
            // ---- corelib-p0: the remaining CoreLib-internal helpers ----------
            // All measured against the SHIPPED 8.0.31/9.0.20 CoreLib.
            case "TryGetHashCode":
                // assembly static int TryGetHashCode(object): the non-throwing
                // identity hash (Object.GetHashCode's own fallback). Same
                // dispatch as GetHashCode above -- string ordinal / boxed
                // Int32 value / address hash.
                if (count == 1 && ps.Length == 1 && ps[0] == 0x1C)
                    return I("il2cpp::runtime::icall_object_get_hash_code", 1, true, false, false, new[] { "" });
                return null;
            case "TryEnsureSufficientExecutionStack":
                // PUBLIC bool TryEnsureSufficientExecutionStack(): the
                // non-throwing twin of EnsureSufficientExecutionStack. The
                // runtime reuses the exact same per-thread stack-limit check
                // and reports "not enough stack" as false instead of throwing
                // (stubs.cpp catches the DotNetException the check raises).
                if (count == 0)
                    return I("il2cpp::runtime::icall_runtime_helpers_try_ensure_sufficient_execution_stack",
                        0, true, false, false);
                return null;
            case "CompileMethod":
                // private static void CompileMethod(RuntimeMethodHandleInternal):
                // a JIT request. An AOT image is already compiled, so the
                // contract is satisfied -- the call is a no-op.
                if (count == 1)
                    return I("il2cpp::runtime::icall_runtime_helpers_compile_method", 1, false, false, false,
                        new[] { "" });
                return null;
            case "PrepareMethod":
                // Three measured shapes, all JIT-prepare hints (everything is
                // prepared in an AOT image): the net8 public
                // PrepareMethod(RuntimeMethodHandle), the net48 public
                // PrepareMethod(RuntimeMethodHandle, RuntimeTypeHandle[]) and
                // the internal PrepareMethod(RuntimeMethodHandleInternal,
                // IntPtr* instantiation, int count). Only the handle is
                // forwarded; the instantiation selector is dropped.
                if (count == 1)
                    return I("il2cpp::runtime::icall_runtime_helpers_prepare_method", 1, false, false, false,
                        new[] { "" });
                if (count == 2)
                    return I("il2cpp::runtime::icall_runtime_helpers_prepare_method", 2, false, false, false,
                        new[] { "", "drop" });
                if (count == 3)
                    return I("il2cpp::runtime::icall_runtime_helpers_prepare_method", 3, false, false, false,
                        new[] { "", "drop", "drop" });
                return null;
            // 轮 225 续：_PrepareMethod 是内部 JIT-预编译提示（net48
            // RuntimeHelpers._PrepareMethod(RuntimeMethodHandle)）。AOT 镜像
            // 已预编译所有方法，本行为无操作，与 PrepareMethod 同一运行时
            // 入口（句柄槽位丢弃），保持与现有 PrepareMethod 臂一致。
            case "_PrepareMethod":
                return I("il2cpp::runtime::icall_runtime_helpers_prepare_method", 1, false, false, false,
                    new[] { "" });
            case "AllocateTypeAssociatedMemory":
                // The PUBLIC net8 member takes a System.Type (a class
                // reference); the private QCall twin takes a QCallTypeHandle
                // (CoreLib-internal byref-ish struct). Only the public shape is
                // reachable from user IL -- an internal handle struct is not
                // constructible outside CoreLib -- so the public shape is
                // mapped and the handle struct is a registered gap
                // (docs/audit/b5-gaps.md).
                //
                // Associated memory is released when its AssemblyLoadContext
                // unloads; an AOT image never unloads, so a process-lifetime
                // allocation is exact.
                if (count == 2 && ps.Length == 2 && ps[0] == 0x12)
                    return I("il2cpp::runtime::icall_runtime_helpers_allocate_type_associated_memory", 2,
                        true, false, false, new[] { "", "i" }, "ptr");
                if (count == 2)
                    throw new NotSupportedException(
                        "LOUD whitelist (corelib-p0 gap): RuntimeHelpers.AllocateTypeAssociatedMemory(QCallTypeHandle, uint) " +
                        "is the CoreLib-internal QCall twin -- its byref handle struct has no C++ value model and cannot be " +
                        "built outside CoreLib; the public (Type, int) shape is mapped. See docs/audit/b5-gaps.md");
                return null;
            case "GetTailCallInfo":
                // private static TailCallTls* GetTailCallInfo(IntPtr retAddr,
                // IntPtr* returnAddress): reads the JIT's per-thread tailcall
                // argument buffer. An AOT compiler emits native tail calls and
                // never materializes a TailCallTls, so the member has no
                // meaning here -- registered as a gap instead of returning a
                // fabricated pointer. See docs/audit/b5-gaps.md.
                throw new NotSupportedException(
                    "LOUD whitelist (corelib-p0 gap): RuntimeHelpers.GetTailCallInfo reads the JIT tailcall TLS " +
                    "buffer (TailCallTls); an AOT image has no such buffer -- see docs/audit/b5-gaps.md");
            case "AreTypesEquivalent":
                // internal static bool AreTypesEquivalent(MethodTable* pMTa,
                // MethodTable* pMTb): compares two raw method tables. The only
                // callers are CoreLib's own cast helpers (CastHelpers.cs), which
                // are never transpiled -- user assemblies cannot name the
                // member. Registered as a gap rather than inventing a table
                // identity comparison. See docs/audit/b5-gaps.md.
                throw new NotSupportedException(
                    "LOUD whitelist (corelib-p0 gap): RuntimeHelpers.AreTypesEquivalent compares raw " +
                    "MethodTable pointers, which an AOT image does not hand out; the callers are CoreLib's " +
                    "own cast helpers -- see docs/audit/b5-gaps.md");
            case "InitializeArray":
                // StackFold.FoldInitializeArray intercepts the canonical
                // `newarr + dup + ldtoken<RVA field> + InitializeArray`
                // pattern BEFORE the resolver, so every compiler-generated
                // `new T[] { ... }` initializer never reaches this arm.
                // A handle obtained at runtime (e.g. FieldInfo.FieldHandle)
                // has no compile-time RVA blob to fold; the runtime helper
                // reproduces net48's invalid-handle contract (default handle
                // -> ArgumentNullException, any other un-folded handle ->
                // ArgumentException) instead of rejecting the program.
                return I("il2cpp::runtime::icall_runtime_helpers_initialize_array", 2, false, false, false,
                    new[] { "", "" });
            // 轮 213: the CER region hints + the string payload offset. Both
            // Prepare* members are native-preparer hints (a constrained region
            // guarantees its catch runs to completion); an AOT image emits
            // synchronous frames and has no preparer, so they are no-ops.
            case "PrepareConstrainedRegions":
                return I("il2cpp::runtime::icall_runtime_helpers_prepare_constrained_regions", 0, false, false, false);
            case "PrepareConstrainedRegionsNoOP":
                return I("il2cpp::runtime::icall_runtime_helpers_prepare_constrained_regions_noop", 0, false, false, false);
            case "get_OffsetToStringData":
                // The byte offset of the UTF-16 payload inside System.String
                // (net48 12 on x64 / 8 on x86). The runtime computes it from
                // THIS Il2CppString layout rather than a baked host number.
                return I("il2cpp::runtime::icall_runtime_helpers_get_offset_to_string_data", 0, true, false, false);
            default:
                return null;
        }
    }
}
