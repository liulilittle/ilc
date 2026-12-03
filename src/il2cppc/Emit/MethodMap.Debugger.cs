namespace Il2Cpp.Transpiler.Emit;

//------------------------------------------------------------------------------
// MethodMap.Debugger -- System.Diagnostics.Debugger icall mappings
// (src/runtime/include/internal/debuggerext.h -- il2cpp::runtime::
// il2cpp_debugger_*). Owners: System.Diagnostics.Debugger
//
// net48 surface (audit icall-inventory-net48.md section 5 item 7): ILC runs WITHOUT
// a debugger, so the attached/logging state is constant and Break is a no-op.
// The icalls below return the AOT-faithful values instead of leaving the
// members to the generated-name fallback (an undefined C++ symbol):
//
//   get_IsAttached   -> il2cpp_debugger_is_attached (always 0)
//   IsLogging()      -> il2cpp_debugger_is_logging  (always 0)
//   Break()          -> il2cpp_debugger_break        (no-op)
//   Log(level, category, message) -> il2cpp_debugger_log (writes to stderr)
//
// net48 Debugger.Break() routes through the internal BreakInternal icall; in
// user IL the PUBLIC Break() is the call target, so it maps to the no-op
// directly (a debugger to break into never exists). net48 Log() is a silent
// no-op without a debugger; this stub DIVERGES deliberately (audit-sanctioned):
// it writes the message to the platform-independent stderr so AOT diagnostics
// survive -- IsLogging() still reports false (no logging channel exists).
//
// STRING ABI: Log's category/message cross as Il2CppString* (the emitter's
// "s" cast); the runtime converts them to UTF-8 internally -- the console
// module convention (icall_console_write_line_s), NOT the debugext.h
// const char* convention (which has a documented generated-code ABI gap).
//
// Unmapped public members (Launch, BreakForUserUnhandledException, ...) fall
// to the generated-name path (loud link error).
//------------------------------------------------------------------------------
public static partial class MethodRefResolver
{
    private static ResolvedMethod? TryMapDebugger(string owner, string name, byte[] ps, int count, byte[]? genArgs,
        string? receiverType, bool receiverIsAddress, string? arg0Type, string? arg1Type)
    {
        switch (name)
        {
            case "get_IsAttached":
                if (count == 0)
                    return I("il2cpp::runtime::il2cpp_debugger_is_attached", 0, true, false, false);
                return null;
            case "IsLogging":
                if (count == 0)
                    return I("il2cpp::runtime::il2cpp_debugger_is_logging", 0, true, false, false);
                return null;
            case "Break":
                if (count == 0)
                    return I("il2cpp::runtime::il2cpp_debugger_break", 0, false, false, false);
                return null;
            case "Log":
                if (count == 3 && ps.Length == 3 && ps[0] == 0x08 && ps[1] == 0x0E && ps[2] == 0x0E)
                    return I("il2cpp::runtime::il2cpp_debugger_log", 3, false, false, false, new[] { "i", "s", "s" });
                throw new NotSupportedException($"Debugger.Log with {count} param(s) not wired: the stub takes (int level, string category, string message)");
            // 轮 213: Launch()/NotifyOfCrossThreadDependency() -- both are static
            // surface on the static Debugger class (the .ctor is the private
            // parameterless one, handled in MethodRefResolver.cs). Launch never
            // attaches a debugger UI in ILC -> the bool false; Notify is a CLR
            // debugger hint -> no-op. Both STATIC (IsInstance false), so the
            // fold does not pop a receiver from an empty stack.
            case "Launch":
                if (count == 0)
                    return I("il2cpp::runtime::il2cpp_debugger_launch", 0, true, false, false);
                return null;
            case "NotifyOfCrossThreadDependency":
                if (count == 0)
                    return I("il2cpp::runtime::il2cpp_debugger_notify_cross_thread_dependency", 0, false, false, false);
                return null;
            // 轮 225 续：BreakInternal / LaunchInternal / CustomNotification 是
            // net48 调试器驱动器的内部入口。本运行时 AOT 镜像不承载调试器 UI，
            // 既有 Break()/Log()/Launch() 已映射为 no-op/stub，内部驱动器无对应
            // 运行时 icall，整 owner LOUD 而不落到生成名路径。
            case "BreakInternal":
            case "LaunchInternal":
            case "CustomNotification":
                throw new NotSupportedException(
                    $"LOUD whitelist (no runtime descriptor/model): System.Diagnostics.Debugger::{name} -- " +
                    "调试器内部驱动器，本运行时不承载调试器，无对应运行时 icall " +
                    "[Reference Source: net48 mscorlib System.Diagnostics.Debugger]");
            default: return null;
        }
    }
}
