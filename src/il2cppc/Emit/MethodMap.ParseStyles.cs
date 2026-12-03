namespace Il2Cpp.Transpiler.Emit;

//------------------------------------------------------------------------------
// MethodMap.ParseStyles -- the IFormatProvider / NumberStyles-aware numeric
// parse overloads (src/runtime/include/internal/il2cpp_parse_styles.h).
//
// WHY THIS FILE EXISTS: the double.Parse/TryParse overloads that carry a
// NumberStyles and/or IFormatProvider argument used to fall through to the
// generated-name path (an undeclared C++ symbol). The runtime surface that
// serves them lives in parse_styles.cpp, and the group/decimal separators it
// accepts come from the PROVIDER's NumberFormatInfo -- which is what makes
// double.Parse("1,000") == 1000 under the invariant culture and
// double.Parse("1.000") == 1000 under de-DE.
//
// PROVIDER MODEL: this runtime has no IFormatProvider object model -- a
// provider IS its culture-NAME string (the CultureInfo handle-gap documented
// in cultureinfo.h). A nullptr provider means "no provider" == the CURRENT
// culture, exactly like net48. The provider therefore passes through UNCAST
// ("" code); the two injectable defaults are:
//   * (string, NumberStyles): the missing provider -> a `nullptr` slot
//     (argOrder -1), i.e. the current culture;
//   * (string, IFormatProvider): the missing styles -> the net48 provider-only
//     default for floating point, NumberStyles.Float | AllowThousands = 231
//     (measured: double.Parse("1,000", InvariantCulture) == 1000).
//
// Owners: System.Double. Kept OUT of MethodMap.ValueType.cs so the value-
// semantics ownership of that file is untouched.
//------------------------------------------------------------------------------
public static partial class MethodRefResolver
{
    private static ResolvedMethod? TryMapParseStyles(string owner, string name, byte[] ps, int count,
        byte[]? genArgs, string? receiverType, bool receiverIsAddress, string? arg0Type, string? arg1Type)
    {
        // nb114: the narrow primitives' GetTypeCode() -- a constant per type
        // (net48: SByte=5, Byte=6, Int16=7, UInt16=8, UInt32=10, UInt64=12;
        // the icall_type_code_of_kind table's indices are the SAME as
        // NarrowKind's, so the kind literal rides appendLiterals). This arm is
        // here (not ValueType.cs) so the six narrow owners resolve without
        // falling through to the ValueType default, which has no GetTypeCode.
        //
        // 轮 119: the arm widened to the four remaining primitive owners the
        // probe still reported unmapped -- Boolean (3), Char (4), Double (14),
        // Single (13) -- via the SAME icall_type_code_of_kind table (its kind
        // indices 10/11/9/8). The TypeCode VALUES are net48-measured:
        //   true.GetTypeCode()=3  'a'.GetTypeCode()=4
        //   1.5.GetTypeCode()=14  1.5f.GetTypeCode()=13
        if (name == "GetTypeCode" && ps.Length == 0 && TypeCodeKind(owner) is { } tcKind)
        {
            // The icall takes only the kind literal. The single slot carries
            // the receiver's VALUE-CELL dereference (a constrained call passes
            // the address): byte/sbyte/int16/uint16 -> "deref:i", uint32 ->
            // "deref:u4", uint64 -> "deref:l". It is not emitted (pc=0); the
            // cast exists so the value carrier is well-typed at the call site.
            //
            // The TYPECODE table's kind indices (parse.cpp
            // icall_type_code_of_kind) are 0 SByte, 1 Byte, 2 Int16, 3 UInt16,
            // 4 Int32, 5 UInt32, 6 Int64, 7 UInt64, 8 Single, 9 Double,
            // 10 Boolean, 11 Char, 12 String -- NOT NarrowKind's 0..5. Map
            // explicitly (a raw NarrowKind passes 5 for UInt64, which that
            // table reads as UInt32).
            // The receiver is NOT emitted (pc=0 -- the icall takes only the
            // kind literal), so the single slot is a "drop": it exists only so
            // the cast walk has a slot to align with. A "deref:*" cast here is
            // dead code (measured: changing it to deref:i for UInt32 left the
            // probe green) -- the receiver value never reaches the icall.
            return I("il2cpp::runtime::icall_type_code_of_kind", 0, true, false, false,
                new[] { "drop" }, "i", appendLiterals: new[] { tcKind });
        }
        // numparse (轮 100): the narrow integer primitives (Int32/Int64 and the
        // six narrow types) share this file's provider-aware grammar. The
        // DOUBLE/SINGLE domain keeps its own arms below; the integer arms are
        // dispatched by TryMapIntegerParse first.
        //
        // 轮 119: the owner set widens to Boolean and Char (their GetTypeCode
        // rows live in the arm above; they have no Parse/TryParse grammar
        // here -- Char.Parse is TryMapChar's, Boolean's is MethodMap.ValueType's).
        if (owner != "System.Double" && owner != "System.Single"
            && owner != "System.Int32" && owner != "System.Int64"
            && owner != "System.SByte" && owner != "System.Byte"
            && owner != "System.Int16" && owner != "System.UInt16"
            && owner != "System.UInt32" && owner != "System.UInt64"
            && owner != "System.Boolean" && owner != "System.Char")
        {
            return null;
        }
        if (name != "Parse" && name != "TryParse") return null;
        if (owner == "System.Boolean" || owner == "System.Char")
            return null; // no integer grammar for these owners here
        if (owner != "System.Double" && owner != "System.Single")
            return TryMapIntegerParse(owner, name, ps, count);
        // NumberStyles is the VALUETYPE (0x11) enum, IFormatProvider the CLASS
        // (0x12) interface, and the TryParse result is the BYREF (0x0D) float.
        // System.Single shares the grammar but narrows the result and throws
        // OverflowException past Single.MaxValue (probe-single).
        const string singleParse = "il2cpp::runtime::icall_string_parse_single_styles";
        const string doubleParse = "il2cpp::runtime::icall_string_parse_double_styles";
        const string singleTry = "il2cpp::runtime::icall_try_parse_single_styles";
        const string doubleTry = "il2cpp::runtime::icall_try_parse_double_styles";
        bool isSingle = owner == "System.Single";
        if (name == "Parse")
        {
            if (ps.Length == 2 && ps[0] == 0x0E && ps[1] == 0x11)
                return I(isSingle ? singleParse : doubleParse,
                    2, true, false, false,
                    new[] { "s", "i", "" }, isSingle ? "f" : "d", argOrder: new[] { 0, 1, -1 });
            if (ps.Length == 2 && ps[0] == 0x0E && ps[1] == 0x12)
                return I(isSingle ? singleParse : doubleParse,
                    2, true, false, false,
                    new[] { "s", "lit:231", "" }, isSingle ? "f" : "d", argOrder: new[] { 0, 1, 1 });
            if (ps.Length == 3 && ps[0] == 0x0E && ps[1] == 0x11 && ps[2] == 0x12)
                return I(isSingle ? singleParse : doubleParse,
                    3, true, false, false,
                    new[] { "s", "i", "" }, isSingle ? "f" : "d");
            return null;
        }
        if (ps.Length == 4 && ps[0] == 0x0E && ps[1] == 0x11 && ps[2] == 0x12 && ps[3] is 0x0D or 0x0C)
            return I(isSingle ? singleTry : doubleTry,
                4, true, false, false,
                new[] { "", "i", "", isSingle ? "addr:f" : "addr:d" });
        return null;
    }

    //--------------------------------------------------------------------------
    // Integer Parse/TryParse (numparse, 轮 100).
    //
    // net48 shapes (measured; .opencode/tmp/oracle_num):
    //   Parse(string)                          -> already wired in ValueType.cs
    //   Parse(string, NumberStyles)            -> icall_*_styles, provider=nullptr
    //   Parse(string, IFormatProvider)         -> default styles Integer
    //   Parse(string, NumberStyles, provider)  -> icall_*_styles
    //   TryParse(string, out T)                -> default styles, no-throw
    //   TryParse(string, provider, out T)      -> default styles, no-throw
    //   TryParse(string, styles, provider, out T) -> icall_*_styles
    //
    // 'pc' is the IL ARITY (StackFold.cs:4088 pops exactly that many), while
    // the runtime slots come from casts/argOrder -- the two are independent.
    //--------------------------------------------------------------------------

    // kind: 0 sbyte, 1 byte, 2 int16, 3 uint16, 4 uint32, 5 uint64, 6 int32, 7 int64
    private static int NarrowKind(string owner) => owner switch
    {
        "System.SByte" => 0,
        "System.Byte" => 1,
        "System.Int16" => 2,
        "System.UInt16" => 3,
        "System.UInt32" => 4,
        "System.UInt64" => 5,
        "System.Int32" => 6,
        "System.Int64" => 7,
        _ => -1,
    };

    // 轮 119: the icall_type_code_of_kind table's kind index per owner
    // (parse.cpp) -- a DIFFERENT indexing from NarrowKind (Single=8,
    // Double=9, Boolean=10, Char=11, String=12 live above the 0..7 range).
    // null = this owner has no GetTypeCode arm here.
    private static string? TypeCodeKind(string owner) => owner switch
    {
        "System.SByte" => "0",
        "System.Byte" => "1",
        "System.Int16" => "2",
        "System.UInt16" => "3",
        "System.Int32" => "4",
        "System.UInt32" => "5",
        "System.Int64" => "6",
        "System.UInt64" => "7",
        "System.Single" => "8",
        "System.Double" => "9",
        "System.Boolean" => "10",
        "System.Char" => "11",
        _ => null,
    };

    // The BYREF out element byte each narrow type decodes to (0x04 SByte,
    // 0x05 Byte, 0x06 Int16, 0x07 UInt16, 0x09 UInt32, 0x0B UInt64,
    // 0x08 Int32, 0x0A Int64 -- MethodSignatureCoder's table, measured 轮 95).
    private static byte NarrowOutByte(string owner) => owner switch
    {
        "System.SByte" => 0x04,
        "System.Byte" => 0x05,
        "System.Int16" => 0x06,
        "System.UInt16" => 0x07,
        "System.UInt32" => 0x09,
        "System.UInt64" => 0x0B,
        "System.Int32" => 0x08,
        "System.Int64" => 0x0A,
        _ => 0,
    };

    private static ResolvedMethod? TryMapIntegerParse(string owner, string name, byte[] ps, int count)
    {
        const string sObj = "";         // Il2CppObject* passthrough
        const string sProviderDrop = "drop";
        int kind = NarrowKind(owner);
        byte outByte = NarrowOutByte(owner);
        bool is64 = owner == "System.Int64" || owner == "System.UInt64";
        bool isUnsigned64 = owner == "System.UInt64";

        if (name == "Parse")
        {
            // nb114: Parse(string) -- the provider-less default-styles form.
            // net48 grammar (probe tc114): byte.Parse("200")=200,
            // sbyte.Parse("-100")=-100, short.Parse("-30000"), ushort.Parse
            // ("60000"), uint.Parse("4000000000"), ulong.Parse
            // ("18000000000000000000"); null -> ArgumentNullException,
            // malformed -> FormatException, out of range -> OverflowException.
            // The runtime has no provider model, so the default styles
            // (NumberStyles.Integer = 7) ride the styles slot as a literal --
            // the same value the (string, IFormatProvider) arm injects.
            if (ps.Length == 1 && ps[0] == 0x0E)
                // arrayc1 (轮235): Int32::Parse(string) as a METHOD-GROUP
                // delegate target (Array.ConvertAll<string,int>(src, int.Parse))
                // must take the 1-parameter icall -- the delegate ABI invokes
                // methodPtr with exactly one argument (ConvertAllStrI4Fn in
                // arrayext2.cpp:97). icall_narrow_parse_styles declares 4
                // parameters (text, styles, kind, isTry), so a delegate bound
                // to it read uninitialized registers for styles/kind/isTry
                // (DIAG: styles=0x136df5b0) and threw the undefined-NumberStyles
                // ArgumentException. icall_string_parse_int32_provider is the
                // net48-equivalent 1-parameter Integer-styles parser
                // (parse.cpp:497; null -> ArgumentNullException -- the SAME
                // contract TryMapIntegerParse's narrow engine gives the
                // direct-call form), and it matches the delegate function
                // pointer signature for both direct call (single argument) and
                // delegate invocation.
                return owner == "System.Int32"
                    ? I("il2cpp::runtime::icall_string_parse_int32_provider", 1, true, false, false, new[] { sObj }, "i")
                    : isUnsigned64
                    ? I("il2cpp::runtime::icall_string_parse_uint64_provider", 1, true, false, false,
                        new[] { sObj }, "l")
                    : is64
                    ? I("il2cpp::runtime::icall_string_parse_int64_provider", 1, true, false, false,
                        new[] { sObj }, "l")
                    : I("il2cpp::runtime::icall_narrow_parse_styles", 1, true, false, false,
                        new[] { sObj, "lit:7" }, "i",
                        appendLiterals: new[] { kind.ToString(), "0" },
                        // slotCount follows argOrder (NOT args.Count == 1):
                        // the single IL argument must expand to the runtime's
                        // (text, styles) pair. Slot 1 has no IL source, so it
                        // reads the "lit:7" cast literal; appendLiterals then
                        // appends kind + isTry -> 4 runtime arguments.
                        argOrder: new[] { 0, 0 });            // (string, NumberStyles): 2 IL args; the provider slot is injected
            // as nullptr (the current culture -- the runtime has no provider
            // object model for integers; net48 reads the CURRENT culture).
            if (ps.Length == 2 && ps[0] == 0x0E && ps[1] == 0x11)
                return isUnsigned64
                    ? I("il2cpp::runtime::icall_string_parse_uint64_styles", 2, true, false, false,
                        new[] { sObj, "i", sProviderDrop }, "l",
                        argOrder: new[] { 0, 1, -1 })
                    : is64
                    ? I("il2cpp::runtime::icall_string_parse_int64_styles", 2, true, false, false,
                        new[] { sObj, "i", sProviderDrop }, "l",
                        argOrder: new[] { 0, 1, -1 })
                    : I("il2cpp::runtime::icall_narrow_parse_styles", 2, true, false, false,
                        new[] { sObj, "i" }, "i", appendLiterals: new[] { kind.ToString(), "0" });
            // (string, IFormatProvider): the missing styles -> the net48
            // provider-only default Integer (3).
            if (ps.Length == 2 && ps[0] == 0x0E && ps[1] == 0x12)
                return isUnsigned64
                    ? I("il2cpp::runtime::icall_string_parse_uint64_provider", 2, true, false, false,
                        new[] { sObj, sProviderDrop }, "l")
                    : is64
                    ? I("il2cpp::runtime::icall_string_parse_int64_provider", 2, true, false, false,
                        new[] { sObj, sProviderDrop }, "l")
                    : I("il2cpp::runtime::icall_narrow_parse_styles", 2, true, false, false,
                        new[] { sObj, "lit:7" }, "i", appendLiterals: new[] { kind.ToString(), "0" });
            // (string, NumberStyles, IFormatProvider): 3 IL args.
            if (ps.Length == 3 && ps[0] == 0x0E && ps[1] == 0x11 && ps[2] == 0x12)
                return isUnsigned64
                    ? I("il2cpp::runtime::icall_string_parse_uint64_styles", 3, true, false, false,
                        new[] { sObj, "i", sProviderDrop }, "l")
                    : is64
                    ? I("il2cpp::runtime::icall_string_parse_int64_styles", 3, true, false, false,
                        new[] { sObj, "i", sProviderDrop }, "l")
                    : I("il2cpp::runtime::icall_narrow_parse_styles", 3, true, false, false,
                        new[] { sObj, "i", sProviderDrop }, "i",
                        appendLiterals: new[] { kind.ToString(), "0" });
            return null;
        }

        // TryParse(string, out T): 2 IL args; the runtime takes (text, out,
        // kind) -- the kind literal rides appendLiterals.
        if (ps.Length == 2 && ps[0] == 0x0E && ps[1] == outByte)
            return I(is64
                    ? "il2cpp::runtime::icall_narrow_try_parse_default"
                    : "il2cpp::runtime::icall_narrow_try_parse_default_i4", 2, true, false, false,
                new[] { sObj, is64 ? "addr:l" : "addr:i" }, "i",
                appendLiterals: new[] { kind.ToString() });
        // TryParse(string, IFormatProvider, out T): 3 IL args; the provider is
        // dropped (no provider model) and the styles default to Integer.
        if (ps.Length == 3 && ps[0] == 0x0E && ps[1] == 0x12 && ps[2] == outByte)
            return I(is64
                    ? "il2cpp::runtime::icall_narrow_try_parse_default"
                    : "il2cpp::runtime::icall_narrow_try_parse_default_i4", 3, true, false, false,
                new[] { sObj, sProviderDrop, is64 ? "addr:l" : "addr:i" }, "i",
                appendLiterals: new[] { kind.ToString() });
        // TryParse(string, NumberStyles, IFormatProvider, out T): 4 IL args.
        if (ps.Length == 4 && ps[0] == 0x0E && ps[1] == 0x11 && ps[2] == 0x12 && ps[3] == outByte)
            return I(is64
                    ? "il2cpp::runtime::icall_narrow_try_parse_styles"
                    : "il2cpp::runtime::icall_narrow_try_parse_styles_i4", 4, true, false, false,
                new[] { sObj, "i", sProviderDrop, is64 ? "addr:l" : "addr:i" }, "i",
                appendLiterals: new[] { kind.ToString() });
        return null;
    }
}
