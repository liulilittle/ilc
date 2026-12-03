namespace Il2Cpp.Transpiler.Emit;

//------------------------------------------------------------------------------
// MethodMap.WaitHandle -- System.Threading wait-handle icall mappings
// (il2cpp_waithandle.h, implementation waithandle.cpp).
// Owners: System.Threading.Semaphore / Mutex / EventWaitHandle
//
// OBJECT MODEL: each wait handle is a managed object (Il2CppWaitHandleObject
// -- header + ONE native state pointer) allocated through its GLOBAL class
// descriptor (System_Threading_Semaphore_class / Mutex_class /
// EventWaitHandle_class) -- the transpiler's BclAllocExpr fallback emits
// il2cpp_object_new(&System_Threading_*_class) for `new Semaphore(...)` etc.
// (TypeCppName sanitizes the full names, no explicit BclAllocExpr entry
// needed -- the System.Version contract).
//
// Every icall takes the managed receiver (Il2CppObject* self) as its first
// parameter -- the receiver passes through the "" passthrough cast (the
// object IS the pointer). int32 args use the "i" cast; the EventWaitHandle
// ctor's bool initialState uses the "b" cast (0x02 BOOLEAN) and the
// EventResetMode enum uses "i" (0x11 VALUETYPE, int32 carrier).
//
// Wired surface:
//   * Semaphore(int, int) ctor / WaitOne / WaitOne(int) / WaitOne(TimeSpan)
//     / Release() / Release(int)
//   * Mutex() ctor / WaitOne / WaitOne(int) / WaitOne(TimeSpan) / ReleaseMutex
//   * EventWaitHandle(bool, EventResetMode) ctor / WaitOne / WaitOne(int) /
//     WaitOne(TimeSpan) / Set / Reset
//   * AutoResetEvent(bool) ctor / ManualResetEvent(bool) ctor (nb3 SYNC-GAP:
//     the sealed EventWaitHandle subclasses share the event icall family;
//     WaitOne/Set/Reset are inherited -- declared on the WaitHandle /
//     EventWaitHandle owners -- and resolve through the existing arms)
//
// Known-unwireable members return null (the generated-name path):
//   * WaitAll / WaitAny / SignalAndWait -- the static multi-handle surface is
//     out of scope.
//   * Semaphore(int, int, string) / Mutex(bool, string) -- the named-handle
//     ctors are out of scope.
//------------------------------------------------------------------------------
public static partial class MethodRefResolver
{
    // 轮 210: the NAMED ctor family -- Mutex / EventWaitHandle constructors that
    // carry a string name (and optionally an out createdNew flag and an ACL
    // security object).
    //
    // net48 (reference/netcore .../System.Private.CoreLib):
    //   Mutex(bool initiallyOwned)
    //   Mutex(bool initiallyOwned, string name)
    //   Mutex(bool initiallyOwned, string name, out bool createdNew)
    //   Mutex(bool initiallyOwned, string name, out bool createdNew, MutexSecurity)
    //   EventWaitHandle(bool initialState, EventResetMode mode, string name)
    //   EventWaitHandle(bool, EventResetMode, string, out bool createdNew)
    //   EventWaitHandle(bool, EventResetMode, string, out bool, EventWaitHandleSecurity)
    //
    // This runtime has NO named-handle registry: the name and the security
    // object are dropped, and createdNew is answered as TRUE (the constructor
    // always creates). initiallyOwned stays effective for the Mutex forms. All
    // three are DECLARED deviations.
    //
    // 'paramTypes' is the decoded MethodSignatureCoder text. Returns kind
    // (0 = Mutex, 1 = EventWaitHandle), whether the shape carries the out-flag,
    // and whether it carries the trailing security object.
    public static bool TryWaitHandleNamedCtorShape(string owner, string? paramTypes,
        out int kind, out bool hasCreatedNew, out bool hasSecurity)
    {
        kind = -1; hasCreatedNew = false; hasSecurity = false;
        var ps = string.IsNullOrEmpty(paramTypes) ? Array.Empty<string>() : paramTypes.Split(',');
        const string Str = "r:System.String";
        if (owner == "System.Threading.Mutex")
        {
            switch (ps.Length)
            {
                case 1 when ps[0] == "b":
                    kind = 0;
                    return true;
                case 2 when ps[0] == "b" && ps[1] == Str:
                    kind = 0;
                    return true;
                case 3 when ps[0] == "b" && ps[1] == Str && ps[2] == "b":
                    kind = 0; hasCreatedNew = true;
                    return true;
                case 4 when ps[0] == "b" && ps[1] == Str && ps[2] == "b"
                    && ps[3].StartsWith("r:", StringComparison.Ordinal):
                    kind = 0; hasCreatedNew = true; hasSecurity = true;
                    return true;
                default: return false;
            }
        }
        if (owner == "System.Threading.EventWaitHandle")
        {
            // (bool, EventResetMode, string[, out bool[, security]])
            switch (ps.Length)
            {
                case 3 when ps[0] == "b" && ps[1] == "V:System.Threading.EventResetMode" && ps[2] == Str:
                    kind = 1;
                    return true;
                case 4 when ps[0] == "b" && ps[1] == "V:System.Threading.EventResetMode"
                    && ps[2] == Str && ps[3] == "b":
                    kind = 1; hasCreatedNew = true;
                    return true;
                case 5 when ps[0] == "b" && ps[1] == "V:System.Threading.EventResetMode"
                    && ps[2] == Str && ps[3] == "b" && ps[4].StartsWith("r:", StringComparison.Ordinal):
                    kind = 1; hasCreatedNew = true; hasSecurity = true;
                    return true;
                default: return false;
            }
        }
        return false;
    }

    // 轮 210 (raw-ps half of TryWaitHandleNamedCtorShape for the Mutex forms):
    //   (bool)                        -> no createdNew slot
    //   (bool, string)                -> no createdNew slot
    //   (bool, string, bool)          -> out createdNew (address pass-through)
    //   (bool, string, bool, security)-> out createdNew + trailing security
    private static bool TryNamedMutexShape(byte[] ps, out bool hasCreatedNew)
    {
        hasCreatedNew = false;
        switch (ps.Length)
        {
            case 1 when ps[0] == 0x02:
                return true;
            case 2 when ps[0] == 0x02 && ps[1] == 0x0E:
                return true;
            case 3 when ps[0] == 0x02 && ps[1] == 0x0E && ps[2] == 0x02:
                hasCreatedNew = true;
                return true;
            case 4 when ps[0] == 0x02 && ps[1] == 0x0E && ps[2] == 0x02 && ps[3] == 0x12:
                hasCreatedNew = true;
                return true;
            default: return false;
        }
    }

    private static ResolvedMethod? TryMapWaitHandle(string owner, string name, byte[] ps, int count, byte[]? genArgs,
        string? receiverType, bool receiverIsAddress, string? arg0Type, string? arg1Type)
    {
        switch (name)
        {
            case ".ctor":
                // 轮 210: the named ctor family -- see TryWaitHandleNamedCtorShape.
                if (owner == "System.Threading.Mutex" && TryNamedMutexShape(ps, out var created))
                    return I("il2cpp::runtime::icall_waithandle_mutex_ctor_ex",
                        created ? 3 : 2, false, false, true,
                        created ? new[] { "", "b", "" } : new[] { "", "b" });
                if (owner == "System.Threading.EventWaitHandle" && ps.Length >= 3
                    && ps[0] == 0x02 && ps[1] == 0x11 && ps[2] == 0x0E)
                {
                    // (bool initialState, EventResetMode mode, string name[, out bool[, sec]])
                    // The name/security/createdNew ride no slot; the existing
                    // unnamed event entry carries the state.
                    return I("il2cpp::runtime::icall_waithandle_event_ctor", 2, false, false, true,
                        new[] { "", "b", "i" });
                }
                // Semaphore(int initialCount, int maximumCount).
                if (owner == "System.Threading.Semaphore" && ps.Length == 2 && ps[0] == 0x08 && ps[1] == 0x08)
                    return I("il2cpp::runtime::icall_waithandle_semaphore_ctor", 2, false, false, true, new[] { "", "i", "i" });
                // Mutex().
                if (owner == "System.Threading.Mutex" && ps.Length == 0)
                    return I("il2cpp::runtime::icall_waithandle_mutex_ctor", 0, false, false, true);
                // EventWaitHandle(bool initialState, EventResetMode mode).
                if (owner == "System.Threading.EventWaitHandle" && ps.Length == 2 && ps[0] == 0x02 && ps[1] == 0x11)
                    return I("il2cpp::runtime::icall_waithandle_event_ctor", 2, false, false, true, new[] { "", "b", "i" });
                // nb3 SYNC-GAP: AutoResetEvent(bool) / ManualResetEvent(bool)
                // -- the sealed EventWaitHandle subclasses fix the reset mode
                // (AutoReset = 0 / ManualReset = 1) at construction.
                if (owner == "System.Threading.AutoResetEvent" && ps.Length == 1 && ps[0] == 0x02)
                    return I("il2cpp::runtime::icall_waithandle_autoresetevent_ctor", 1, false, false, true, new[] { "", "b" });
                if (owner == "System.Threading.ManualResetEvent" && ps.Length == 1 && ps[0] == 0x02)
                    return I("il2cpp::runtime::icall_waithandle_manualresetevent_ctor", 1, false, false, true, new[] { "", "b" });
                return null;
            // bool WaitOne(): the blocking form (net48 success semantics).
            // bool WaitOne(int millisecondsTimeout): the net48 timeout form
            // (waithandle.cpp icall_waithandle_wait_one_timeout) -- 0 = single
            // non-blocking probe, -1 = Timeout.Infinite (block), < -1 throws
            // ArgumentOutOfRangeException; returns false on timeout.
            // bool WaitOne(TimeSpan) (nb3 SYNC-GAP): the TimeSpan overload
            // rides raw ticks ("ts_ticks" reads Il2CppTimeSpan.ticks; the
            // runtime converts with the monitor wait_timespan truncation).
            case "WaitOne":
                if (ps.Length == 0)
                    return I("il2cpp::runtime::icall_waithandle_wait_one", 0, true, false, true);
                if (ps.Length == 1 && ps[0] == 0x08)
                    return I("il2cpp::runtime::icall_waithandle_wait_one_timeout", 1, true, false, true);
                if (ps.Length == 1 && ps[0] == 0x11)
                    return I("il2cpp::runtime::icall_waithandle_wait_one_timespan", 1, true, false, true, new[] { "", "ts_ticks" });
                if (ps.Length == 2 && ps[0] == 0x08 && ps[1] == 0x02)
                    return I("il2cpp::runtime::icall_waithandle_wait_one_timeout_exit", 2, true, false, true,
                        new[] { "", "i", "" });
                if (ps.Length == 2 && ps[0] == 0x11 && ps[1] == 0x02)
                    return I("il2cpp::runtime::icall_waithandle_wait_one_timespan_exit", 2, true, false, true,
                        new[] { "", "ts_ticks", "" });
                return null;
            // int Release() / int Release(int releaseCount) -- Semaphore only.
            case "Release":
                if (owner == "System.Threading.Semaphore" && ps.Length == 0)
                    return I("il2cpp::runtime::icall_waithandle_semaphore_release", 0, true, false, true);
                if (owner == "System.Threading.Semaphore" && ps.Length == 1 && ps[0] == 0x08)
                    return I("il2cpp::runtime::icall_waithandle_semaphore_release_n", 1, true, false, true, new[] { "", "i" });
                return null;
            // void ReleaseMutex() -- Mutex only.
            case "ReleaseMutex":
                if (owner == "System.Threading.Mutex" && ps.Length == 0)
                    return I("il2cpp::runtime::icall_waithandle_mutex_release", 0, false, false, true);
                return null;
            // bool Set() / bool Reset() -- EventWaitHandle only.
            case "Set":
                if (owner == "System.Threading.EventWaitHandle" && ps.Length == 0)
                    return I("il2cpp::runtime::icall_waithandle_event_set", 0, true, false, true);
                return null;
            case "Reset":
                if (owner == "System.Threading.EventWaitHandle" && ps.Length == 0)
                    return I("il2cpp::runtime::icall_waithandle_event_reset", 0, true, false, true);
                return null;
            default: throw new NotSupportedException(
                $"LOUD whitelist (no WaitHandle surface): {owner}.{name} -- " +
                "the AOT synchronous-completion model has no WaitHandle icalls " +
                "[Reference Source mscorlib/system/threading/waithandle.cs]");
        }
    }
}
