namespace Il2Cpp.Transpiler.Emit;

//------------------------------------------------------------------------------
// MethodMap.Char -- System.Char STATIC surface (D-CHA-2, charstr GAPS.md):
// the classification / case-conversion methods (char.IsDigit / IsLetter /
// IsLetterOrDigit / IsLower / IsUpper / IsWhiteSpace / ToUpper /
// ToUpperInvariant / ToLower / ToLowerInvariant). icalls live in il2cpp_char.h
// (char.cpp) -- ASCII-domain semantics pinned against the net48 probes.
//
// Dispatch note: the BclResolveCore "System.Char" case (MethodRefResolver.cs)
// runs TryMapChar BEFORE TryMapValueType -- the static surface here, the
// instance surface (ToString()/Equals(object)) stays in MethodMap.ValueType.cs.
//
// Signature shape: every member takes exactly ONE char parameter (element
// byte 0x03 SignatureTypeCode.Char -- MethodSignatureCoder.cs:99). Is* return
// bool (0x02) -> the int32 ABI slot (null ResultKind); To* return char (0x03)
// -> char16_t icall result, which widens exactly into the int32 slot the
// emitter allocates (the bitconverter ToChar precedent -- null ResultKind).
// The char argument crosses with the "c" cast (static_cast<char16_t>), the
// icall_stringbuilder_append_c precedent.
//------------------------------------------------------------------------------
public static partial class MethodRefResolver
{
    private static ResolvedMethod? TryMapChar(string owner, string name, byte[] ps, int count, byte[]? genArgs,
        string? receiverType, bool receiverIsAddress, string? arg0Type, string? arg1Type)
    {
        if (owner != "System.Char")
            return null;
        // char.Parse(string): the argument is a STRING (0x0E), not a char.
        if (name == "Parse")
            return ps.Length == 1 && ps[0] == 0x0E
                ? I("il2cpp::runtime::icall_char_parse", 1, true, false, false, new[] { "s" })
                : null;
        // The (string, int) overload family: net48 declares a SECOND set of the
        // same predicates that index into a string instead of taking one char.
        // ps[0] is the string (0x0E) and ps[1] the index (0x08). These are
        // handled before the single-char guard below, which requires ps.Length==1.
        if (ps.Length == 2 && ps[0] == 0x0E && ps[1] == 0x08)
        {
            var kind = name switch
            {
                "IsDigit" => "is_digit",
                "IsLetter" => "is_letter",
                "IsUpper" => "is_upper",
                "IsLower" => "is_lower",
                "IsWhiteSpace" => "is_whitespace",
                "IsPunctuation" => "is_punctuation",
                "IsSymbol" => "is_symbol",
                "IsSeparator" => "is_separator",
                "IsControl" => "is_control",
                "IsSurrogate" => "is_surrogate",
                "IsHighSurrogate" => "is_high_surrogate",
                "IsLowSurrogate" => "is_low_surrogate",
                "IsNumber" => "is_number",
                _ => null,
            };
            if (name == "IsSurrogatePair")
                return I("il2cpp::runtime::icall_char_s_is_surrogate_pair", 2, true, false, false, new[] { "", "i" });
            if (kind != null)
                return I("il2cpp::runtime::icall_char_s_" + kind, 2, true, false, false, new[] { "", "i" });
            // GetUnicodeCategory(s, i) -> the enum numeric value in the int32 slot.
            if (name == "GetUnicodeCategory")
                return I("il2cpp::runtime::icall_char_s_get_unicode_category", 2, true, false, false, new[] { "", "i" });
            // GetNumericValue(s, i) -> double (ResultKind "d").
            if (name == "GetNumericValue")
                return I("il2cpp::runtime::icall_char_s_get_numeric_value", 2, true, false, false, new[] { "", "i" }, "d");
            // IsLetterOrDigit(s, i): the (string, int) form (probe-charutf).
            if (name == "IsLetterOrDigit")
                return I("il2cpp::runtime::icall_char_s_is_letter_or_digit", 2, true, false, false, new[] { "", "i" });
            // ConvertToUtf32(string, i): the pair starting at the index.
            if (name == "ConvertToUtf32")
                return I("il2cpp::runtime::icall_char_convert_to_utf32", 2, true, false, false, new[] { "", "i" });
            return null;
        }
        // char.ToString(char): the STATIC one-arg overload (the instance
        // ToString() with ps.Length==0 stays in TryMapValueType). net48 returns a
        // fresh 1-unit string; the runtime helper icall_char_to_string already
        // does exactly that.
        if (ps.Length == 1 && ps[0] == 0x03 && name == "ToString")
            return I("il2cpp::runtime::icall_char_to_string", 1, true, true, false,
                new[] { "c" }, returnTypeName: "System.String");
        // char.IsSurrogatePair(char, char): the two-unit form. Both params are
        // 0x03; the result is true iff the first is high and the second low.
        if (ps.Length == 2 && ps[0] == 0x03 && ps[1] == 0x03 && name == "IsSurrogatePair")
            return I("il2cpp::runtime::icall_char_is_surrogate_pair", 2, true, false, false, new[] { "c", "c" });
        // probe-charutf: the multi-argument shapes that the single-unit guard
        // below would otherwise reject.
        if (name == "ConvertFromUtf32" && ps.Length == 1 && ps[0] == 0x08)
            return I("il2cpp::runtime::icall_char_convert_from_utf32", 1, true, true, false,
                new[] { "i" }, returnTypeName: "System.String");
        if (name == "ConvertToUtf32" && ps.Length == 2 && ps[0] == 0x03 && ps[1] == 0x03)
            return I("il2cpp::runtime::icall_char_convert_to_utf32_pair", 2, true, false, false,
                new[] { "c", "c" });
        if (name == "TryParse" && ps.Length == 2 && ps[0] == 0x0E && ps[1] == 0x03)
            return I("il2cpp::runtime::icall_char_try_parse", 2, true, false, false,
                new[] { "", "addr:i" });
        // char.ToString(IFormatProvider): identity (the provider is dropped).
        // pc=2 with casts {"deref:u2","drop"}: slot 0 is the char receiver --
        // its ldloca ADDRESS is the value-type `this` slot, and "deref:u2"
        // reads the native 2-byte cell; slot 1 (the provider) is discarded, so
        // the icall receives exactly one argument.
        if (name == "ToString" && ps.Length == 1 && ps[0] == 0x12)
            return I("il2cpp::runtime::icall_char_to_string_culture", 2, true, true, false,
                new[] { "deref:u2", "drop" }, returnTypeName: "System.String");
        // ToLower/ToUpper(char, CultureInfo): the culture is dropped (the
        // runtime's char domain is invariant). The two-argument form maps to
        // the culture icall with the provider supplied by ArgOrder; the
        // one-argument overloads keep their own icalls (charops regression).
        // The receiver is the CHAR argument (slot 0), not the culture.
        if (count == 2 && ps[0] == 0x03 && ps[1] == 0x12
            && (name == "ToLower" || name == "ToUpper"
                || name == "ToLowerInvariant" || name == "ToUpperInvariant"))
            return I("il2cpp::runtime::icall_char_to_" + (name.StartsWith("ToLower", StringComparison.Ordinal) ? "lower" : "upper") + "_culture",
                2, true, false, false, new[] { "c", "" }, argOrder: new[] { 0, -1 });
        if (name == "ToLower" || name == "ToLowerInvariant")
            return I("il2cpp::runtime::icall_char_to_lower", 1, true, false, false, new[] { "c" });
        if (name == "ToUpper" || name == "ToUpperInvariant")
            return I("il2cpp::runtime::icall_char_to_upper", 1, true, false, false, new[] { "c" });
        if (ps.Length != 1)
            return null;
        if (ps[0] != 0x03)
            return null;
        switch (name)
        {
            case "IsDigit": return I("il2cpp::runtime::icall_char_is_digit", 1, true, false, false, new[] { "c" });
            case "IsLetter": return I("il2cpp::runtime::icall_char_is_letter", 1, true, false, false, new[] { "c" });
            case "IsLetterOrDigit": return I("il2cpp::runtime::icall_char_is_letter_or_digit", 1, true, false, false, new[] { "c" });
            case "IsLower": return I("il2cpp::runtime::icall_char_is_lower", 1, true, false, false, new[] { "c" });
            case "IsUpper": return I("il2cpp::runtime::icall_char_is_upper", 1, true, false, false, new[] { "c" });
            case "IsWhiteSpace": return I("il2cpp::runtime::icall_char_is_whitespace", 1, true, false, false, new[] { "c" });
            // The ASCII-domain classification family (char.cpp).
            case "IsControl": return I("il2cpp::runtime::icall_char_is_control", 1, true, false, false, new[] { "c" });
            case "IsPunctuation": return I("il2cpp::runtime::icall_char_is_punctuation", 1, true, false, false, new[] { "c" });
            case "IsSurrogate": return I("il2cpp::runtime::icall_char_is_surrogate", 1, true, false, false, new[] { "c" });
            case "IsHighSurrogate": return I("il2cpp::runtime::icall_char_is_high_surrogate", 1, true, false, false, new[] { "c" });
            case "IsLowSurrogate": return I("il2cpp::runtime::icall_char_is_low_surrogate", 1, true, false, false, new[] { "c" });
            case "IsSeparator": return I("il2cpp::runtime::icall_char_is_separator", 1, true, false, false, new[] { "c" });
            case "IsSymbol": return I("il2cpp::runtime::icall_char_is_symbol", 1, true, false, false, new[] { "c" });
            case "GetNumericValue": return I("il2cpp::runtime::icall_char_get_numeric_value", 1, true, false, false, new[] { "c" }, "d");
            // The char-overload classification (same chain as the string form).
            case "GetUnicodeCategory":
                if (count == 1 && ps[0] == 0x03)
                    return I("il2cpp::runtime::icall_char_get_unicode_category", 1, true, false, false,
                        new[] { "c" });
                return null;
            case "IsNumber":
                if (count == 1 && ps[0] == 0x03)
                    return I("il2cpp::runtime::icall_char_is_number", 1, true, false, false, new[] { "c" });
                return null;
            default: return null;
        }
    }
}
