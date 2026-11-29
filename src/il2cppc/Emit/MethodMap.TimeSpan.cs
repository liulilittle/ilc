namespace Il2Cpp.Transpiler.Emit;

//------------------------------------------------------------------------------
// MethodMap.TimeSpan -- System.TimeSpan mappings (il2cpp_time.h) -- same
// value-type model as DateTime (Il2CppTimeSpan = int64 ticks).
// Owners: System.TimeSpan
//------------------------------------------------------------------------------
public static partial class MethodRefResolver
{
    private static ResolvedMethod? TryMapTimeSpan(string owner, string name, byte[] ps, int count, byte[]? genArgs,
        string? receiverType, bool receiverIsAddress, string? arg0Type, string? arg1Type)
    {
        switch (name)
        {
            case "Parse":
                // tsrem (轮 98): net48's (string, IFormatProvider) overload is
                // the SAME invariant "c" grammar (the provider is ignored --
                // TimeSpan layouts are culture-invariant). The provider rides
                // the second slot as a "drop".
                if (ps.Length == 1)
                    return I("il2cpp::runtime::il2cpp_timespan_parse", 1, true, false, false, new[] { "s" }, "ts");
                if (ps.Length == 2 && ps[1] == 0x12)
                    return I("il2cpp::runtime::il2cpp_timespan_parse", 2, true, false, false,
                        new[] { "s", "drop" }, "ts");
                return null;
            case "TryParse":
                // tsrem (轮 98): the (string, IFormatProvider, out TimeSpan)
                // overload -- the provider is dropped; the out slot is the
                // BYREF (0x11) address.
                if (ps.Length == 2 && ps[0] == 0x0E && ps[1] == 0x11)
                    return I("il2cpp::runtime::il2cpp_timespan_try_parse", 2, true, false, false, new[] { "s", "" });
                if (ps.Length == 3 && ps[0] == 0x0E && ps[1] == 0x12 && ps[2] == 0x11)
                    return I("il2cpp::runtime::il2cpp_timespan_try_parse", 3, true, false, false,
                        new[] { "s", "drop", "" });
                return null;
            // tsrem (轮 98): ParseExact / TryParseExact -- net48 accepts only
            // the invariant "c" / "g" formats; any other format string throws
            // FormatException, which the runtime enforces. The provider is
            // dropped. The format-array arms take the string[] formats.
            case "ParseExact":
                if (ps.Length == 3 && ps[0] == 0x0E && ps[1] == 0x0E && ps[2] == 0x12)
                    return I("il2cpp::runtime::il2cpp_timespan_parse_exact", 3, true, false, false,
                        new[] { "", "", "drop" }, "ts");
                if (ps.Length == 4 && ps[0] == 0x0E && ps[1] == 0x0E && ps[2] == 0x12 && ps[3] == 0x11)
                    return I("il2cpp::runtime::il2cpp_timespan_parse_exact", 4, true, false, false,
                        new[] { "", "", "drop", "drop" }, "ts");
                if (ps.Length == 3 && ps[0] == 0x0E && ps[1] == 0x1D && ps[2] == 0x12)
                    return I("il2cpp::runtime::il2cpp_timespan_parse_exact_multi", 3, true, false, false,
                        new[] { "", "a", "drop" }, "ts");
                if (ps.Length == 4 && ps[0] == 0x0E && ps[1] == 0x1D && ps[2] == 0x12 && ps[3] == 0x11)
                    return I("il2cpp::runtime::il2cpp_timespan_parse_exact_multi", 4, true, false, false,
                        new[] { "", "a", "drop", "drop" }, "ts");
                return null;
            case "TryParseExact":
                if (ps.Length == 4 && ps[0] == 0x0E && ps[1] == 0x0E && ps[2] == 0x12 && ps[3] == 0x11)
                    return I("il2cpp::runtime::il2cpp_timespan_try_parse_exact", 4, true, false, false,
                        new[] { "", "", "drop", "" });
                if (ps.Length == 5 && ps[0] == 0x0E && ps[1] == 0x0E && ps[2] == 0x12 && ps[3] == 0x11 && ps[4] == 0x11)
                    return I("il2cpp::runtime::il2cpp_timespan_try_parse_exact", 5, true, false, false,
                        new[] { "", "", "drop", "drop", "" });
                if (ps.Length == 4 && ps[0] == 0x0E && ps[1] == 0x1D && ps[2] == 0x12 && ps[3] == 0x11)
                    return I("il2cpp::runtime::il2cpp_timespan_try_parse_exact_multi", 4, true, false, false,
                        new[] { "", "a", "drop", "" });
                if (ps.Length == 5 && ps[0] == 0x0E && ps[1] == 0x1D && ps[2] == 0x12 && ps[3] == 0x11 && ps[4] == 0x11)
                    return I("il2cpp::runtime::il2cpp_timespan_try_parse_exact_multi", 5, true, false, false,
                        new[] { "", "a", "drop", "drop", "" });
                return null;
            case ".ctor":
                if (ps.Length == 1 && ps[0] == 0x0A)
                    return I("il2cpp::runtime::icall_timespan_from_ticks", 1, false, false, true, new[] { "", "l" }, "ts", resultIsReceiver: true);
                if (ps.Length == 3)
                    return I("il2cpp::runtime::icall_timespan_from_hms", 3, false, false, true, null, "ts", resultIsReceiver: true);
                if (ps.Length == 4)
                    // TimeSpan(days, hours, minutes, seconds) -- batch 152.
                    return I("il2cpp::runtime::icall_timespan_from_dhms", 4, false, false, true, null, "ts", resultIsReceiver: true);
                if (ps.Length == 5)
                    // TimeSpan(days, hours, minutes, seconds, milliseconds).
                    return I("il2cpp::runtime::icall_timespan_from_dhmsm", 5, false, false, true, null, "ts", resultIsReceiver: true);
                // impl-tz2: net48's ctor set is exactly {1, 3, 4, 5} args
                // (timespan.cs:79/83/87/92), all wired above -- any other
                // shape cannot come from net48.
                throw new NotSupportedException($"TimeSpan ctor with {ps.Length} arg(s) not wired: LOUD whitelist (net48 arity: the net48 ctor set is exactly (long), (h,m,s), (d,h,m,s) and (d,h,m,s,ms), all wired above) [Reference Source mscorlib/system/timespan.cs:79,83,87,92]");
            case "get_Ticks": return I("il2cpp::runtime::icall_timespan_get_ticks", 0, true, false, true, new[] { "deref:ts" }, "l");
            case "get_Days": return I("il2cpp::runtime::icall_timespan_get_days", 0, true, false, true, new[] { "deref:ts" });
            case "get_Hours": return I("il2cpp::runtime::icall_timespan_get_hours", 0, true, false, true, new[] { "deref:ts" });
            case "get_Minutes": return I("il2cpp::runtime::icall_timespan_get_minutes", 0, true, false, true, new[] { "deref:ts" });
            case "get_Seconds": return I("il2cpp::runtime::icall_timespan_get_seconds", 0, true, false, true, new[] { "deref:ts" });
            case "get_Milliseconds": return I("il2cpp::runtime::icall_timespan_get_milliseconds", 0, true, false, true, new[] { "deref:ts" });
            // GetHashCode / Equals(TimeSpan): the ticks hash / ticks equality.
            case "GetHashCode": return I("il2cpp::runtime::icall_timespan_get_hash_code", 0, true, false, true, new[] { "deref:ts" });
            case "Equals": return I("il2cpp::runtime::icall_timespan_equals", 1, true, false, true, new[] { "deref:ts", "" });
            // The relational operators: pure ticks comparison.
            case "op_Equality": return I("il2cpp::runtime::icall_timespan_op_equality", 2, true, false, false, new[] { "", "" });
            case "op_Inequality": return I("il2cpp::runtime::icall_timespan_op_inequality", 2, true, false, false, new[] { "", "" });
            case "op_LessThan": return I("il2cpp::runtime::icall_timespan_op_less_than", 2, true, false, false, new[] { "", "" });
            case "op_GreaterThan": return I("il2cpp::runtime::icall_timespan_op_greater_than", 2, true, false, false, new[] { "", "" });
            case "op_LessThanOrEqual": return I("il2cpp::runtime::icall_timespan_op_less_or_equal", 2, true, false, false, new[] { "", "" });
            case "op_GreaterThanOrEqual": return I("il2cpp::runtime::icall_timespan_op_greater_or_equal", 2, true, false, false, new[] { "", "" });
            case "get_TotalSeconds": return I("il2cpp::runtime::icall_timespan_get_total_seconds", 0, true, false, true, new[] { "deref:ts" }, "d");
            case "get_TotalMinutes": return I("il2cpp::runtime::icall_timespan_get_total_minutes", 0, true, false, true, new[] { "deref:ts" }, "d");
            case "get_TotalHours": return I("il2cpp::runtime::icall_timespan_get_total_hours", 0, true, false, true, new[] { "deref:ts" }, "d");
            case "get_TotalDays": return I("il2cpp::runtime::icall_timespan_get_total_days", 0, true, false, true, new[] { "deref:ts" }, "d");
            case "get_TotalMilliseconds": return I("il2cpp::runtime::icall_timespan_get_total_milliseconds", 0, true, false, true, new[] { "deref:ts" }, "d");
            case "Add":
            case "op_Addition":
                return ps.Length == 1
                    ? I("il2cpp::runtime::icall_timespan_add", 1, true, false, true, new[] { "deref:ts", "" }, "ts")
                    : I("il2cpp::runtime::icall_timespan_add", 2, true, false, false, new[] { "", "" }, "ts");
            case "Subtract":
            case "op_Subtraction":
                return ps.Length == 1
                    ? I("il2cpp::runtime::icall_timespan_subtract", 1, true, false, true, new[] { "deref:ts", "" }, "ts")
                    : I("il2cpp::runtime::icall_timespan_subtract", 2, true, false, false, new[] { "", "" }, "ts");
            case "Negate":
            case "op_UnaryNegation":
                return ps.Length == 0
                    ? I("il2cpp::runtime::icall_timespan_negate", 0, true, false, true, new[] { "deref:ts" }, "ts")
                    : I("il2cpp::runtime::icall_timespan_negate", 1, true, false, false, new[] { "" }, "ts");
            // tsrem (轮 98): op_UnaryPlus -- net48 `operator +(TimeSpan ts) => ts`
            // (the identity, timespan.cs:789). The static 1-arg shape rides the
            // "ts" ResultKind (the emitter prepends the result slot).
            case "op_UnaryPlus":
                return ps.Length == 0
                    ? I("il2cpp::runtime::icall_timespan_unary_plus", 0, true, false, true, new[] { "deref:ts" }, "ts")
                    : I("il2cpp::runtime::icall_timespan_unary_plus", 1, true, false, false, new[] { "" }, "ts");
            case "CompareTo":
                return I("il2cpp::runtime::icall_timespan_compare_to", 1, true, false, true, new[] { "deref:ts", "" });
            // static int Compare(TimeSpan, TimeSpan): the same comparator
            // without the receiver slot.
            case "Compare":
                return I("il2cpp::runtime::icall_timespan_compare_to", 2, true, false, false, new[] { "", "" });
            // Duration(): the absolute value.
            case "Duration":
                return I("il2cpp::runtime::icall_timespan_duration", 0, true, false, true, new[] { "deref:ts" }, "ts");
            // net9/10 E2E icallcase: the static From* factories (time.cpp).
            case "FromMinutes":
                return I("il2cpp::runtime::icall_timespan_from_minutes", 1, true, false, false, new[] { "d" }, "ts");
            case "FromHours":
                return I("il2cpp::runtime::icall_timespan_from_hours", 1, true, false, false, new[] { "d" }, "ts");
            case "FromDays":
                return I("il2cpp::runtime::icall_timespan_from_days", 1, true, false, false, new[] { "d" }, "ts");
            case "FromSeconds":
                return I("il2cpp::runtime::icall_timespan_from_seconds", 1, true, false, false, new[] { "d" }, "ts");
            case "FromMilliseconds":
                return I("il2cpp::runtime::icall_timespan_from_milliseconds", 1, true, false, false, new[] { "d" }, "ts");
            case "FromTicks":
                // NOTE: the icall name differs from the 1-arg ctor's
                // from_ticks only in suffix -- distinct entry, same semantics.
                return I("il2cpp::runtime::icall_timespan_from_ticks_exact", 1, true, false, false, new[] { "l" }, "ts");
            case "ToString":
                // ToString() / ToString(format) / ToString(format, provider).
                // The runtime formatter takes the value BY VALUE (deref:ts) and
                // the format carrier; the IFormatProvider is DROPPED -- every
                // TimeSpan layout is culture-invariant (net48 ignores it too).
                if (ps.Length == 0)
                    return I("il2cpp::runtime::icall_timespan_to_string", 0, true, true, true, new[] { "deref:ts" });
                if (ps.Length == 1 && ps[0] == 0x0E)
                    return I("il2cpp::runtime::icall_timespan_to_string_format", 1, true, true, true,
                        new[] { "deref:ts", "" });
                if (ps.Length == 2 && ps[0] == 0x0E)
                    return I("il2cpp::runtime::icall_timespan_to_string_format", 2, true, true, true,
                        new[] { "deref:ts", "", "drop" });
                return null;
            default: return null;
        }
    }
}
