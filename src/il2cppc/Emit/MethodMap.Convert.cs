namespace Il2Cpp.Transpiler.Emit;

//------------------------------------------------------------------------------
// MethodMap.Convert -- System.Convert + System.BitConverter icall mappings
// (il2cpp_convert.h). The BitConverter entries were folded into this domain
// at the partial split (both are conversion domains).
// Owners: System.Convert / System.BitConverter
//
// CONVERT-SWEEP (edit_convert, 2026-08-22): the value overloads of
// ToInt32/ToInt64/ToDouble/ToBoolean/ToChar now cover every source whose
// net48 semantics an EXISTING runtime icall reproduces exactly. The wiring
// rules, each proven against the net48 baseline pinned in il2cpp_convert.h /
// il2cpp_conv.h:
//   * int-family sources (sbyte..uint) ride int32 slots; long/ulong ride
//     int64 slots; float rides a double slot holding the exact float value.
//   * Signed int-family sources (sbyte/short/int/long) reuse the CHECKED
//     int64 helpers via the "l" sign-extending cast: every in-range value
//     survives unchanged and out-of-range values throw OverflowException.
//     The wide unsigned sources are never sign-extended: uint is re-read as
//     uint32_t ("u4"), ulong as uint64_t ("q"), so the checked helper tests
//     their true magnitude (uint.MaxValue -> OverflowException, never -1).
//   * ulong sources use the "q" reinterpret cast into uint64_t params (the
//     batch 154b contract: negative bit patterns fail the checked test).
//   * Zero-extension sources (byte/ushort/char/bool/uint -> 64-bit) use the
//     icall_conv_u8_i4 zero-extending helper ((long)uint.MaxValue ==
//     4294967295, never -1).
//   * Float/double sources of the ROUNDING conversions (ToInt64(double),
//     ToSingle/ToDouble from decimal) stay LOUD-rejected: the conv family
//     TRUNCATES doubles before its range check while net48 Convert ROUNDS
//     half-to-even first -- reusing them would silently change results
//     (Convert.ToInt64(3.5) == 4, conv.ovf.i8(3.5) == 3).
//   * Sources net48 refuses with InvalidCastException (bool/char ->
//     floating-point targets, char/float/double/decimal -> bool, bool ->
//     char) throw LOUD with an ICE note: no existing icall raises
//     InvalidCastException, so they cannot be wired today.
// The full per-overload sweep table + needs-new-icall list lives in
// tmp/reports/edit_convert.md.
//------------------------------------------------------------------------------
public static partial class MethodRefResolver
{
    private static ResolvedMethod? TryMapConvert(string owner, string name, byte[] ps, int count, byte[]? genArgs,
        string? receiverType, bool receiverIsAddress, string? arg0Type, string? arg1Type)
    {
        switch (owner)
        {
            case "System.Convert":
                switch (name)
                {
                    // numparse (轮 100): Convert.GetTypeCode(object) --
                    // net48 returns the RUNTIME type's TypeCode, Object (1) for
                    // null, and throws NullReferenceException only for a
                    // null REFERENCE (the runtime icall answers that). The
                    // boxed-value dispatch is icall_object_get_type_code.
                    case "GetTypeCode":
                        if (ps.Length == 1)
                            return I("il2cpp::runtime::icall_object_get_type_code", 1, true, false, false,
                                new[] { "" }, "i");
                        return null;
                    case "ToInt32":
                        if (ps.Length == 1)
                            return ps[0] switch
                            {
                                0x0E => I("il2cpp::runtime::icall_convert_to_int32_string", 1, true, false, false, new[] { "s" }),
                                // p0conv2 (D2): Convert.ToInt32(decimal) ROUNDS
                                // half-to-even then range-checks (net48 probe:
                                // ToInt32(3.5m)==4, ToInt32(12.9m)==13,
                                // ToInt32(-0.9m)==-1, ToInt32(2147483647.6m)
                                // -> OverflowException). The truncating
                                // icall_decimal_to_int32 is the EXPLICIT-CAST
                                // semantics and must NOT be used here.
                                0x11 => I("il2cpp::runtime::icall_decimal_to_int32_round", 1, true, false, false, new[] { "dec" }),
                                // Sweep: the sources whose int32 slot already
                                // carries the exact value (sbyte/byte/short/
                                // ushort/int/long). "l" sign-extends the slot;
                                // in-range inputs pass unchanged (identity/
                                // widening); out-of-range -> OverflowException.
                                // uint (0x09) must NOT ride this arm: its slot
                                // holds the int32 BIT PATTERN, so "l" would turn
                                // 2^31..2^32-1 negative and let it pass (net48
                                // throws OverflowException -- probe: 3000000000u).
                                0x04 or 0x05 or 0x06 or 0x07 or 0x08 or 0x0A
                                    => I("il2cpp::runtime::icall_convert_to_int32_i8", 1, true, false, false, new[] { "l" }),
                                // uint source: re-read the slot as uint32_t FIRST
                                // ("u4"), so the checked int64 helper tests the
                                // true unsigned magnitude (uint.MaxValue ->
                                // OverflowException, not -1).
                                0x09 => I("il2cpp::runtime::icall_convert_to_int32_i8", 1, true, false, false, new[] { "u4" }),
                                // ulong source: "q" feeds the raw 64-bit pattern
                                // to the CHECKED uint64 helper -- 2^64-1 must not
                                // be reinterpreted as -1 (net48 throws for any
                                // value > int32.MaxValue).
                                0x0B => I("il2cpp::runtime::icall_convert_to_int32_u8", 1, true, false, false, new[] { "q" }),
                                0x0D => I("il2cpp::runtime::icall_convert_to_int32_d", 1, true, false, false, new[] { "d" }),
                                // Sweep: float rides a double slot carrying the exact
                                // float value; the rounding icall's half-to-even on
                                // that value IS net48 Convert.ToInt32(float).
                                0x0C => I("il2cpp::runtime::icall_convert_to_int32_d", 1, true, false, false, new[] { "d" }),
                                0x03 => I("il2cpp::runtime::icall_convert_to_int32_char", 1, true, false, false),
                                // net9/10 E2E icallcase: Convert.ToInt32(bool).
                                0x02 => I("il2cpp::runtime::icall_convert_to_int32_bool", 1, true, false, false, new[] { "b" }),
                                // BATCH 8: Convert.ToInt32(object) -- the runtime
                                // dispatches on the boxed value's IConvertible
                                // implementation (null -> 0).
                                0x1C => I("il2cpp::runtime::icall_convert_to_int32_obj", 1, true, false, false, new[] { "" }),
                                _ => throw new NotSupportedException($"LOUD whitelist (net48 has no such overload): Convert.ToInt32 param type 0x{ps[0]:X2} -- net48 has the primitive value overloads [Reference convert.cs:1024-1118]"),
                            };
                        // Convert.ToInt32(value, IFormatProvider): net48 ignores
                        // the provider for the object dispatch and the string
                        // parse (the runtime parse is the invariant grammar), so
                        // the 2-arg form drops the provider and routes to the
                        // 1-arg arm (batch 9: the arity gap is statically
                        // analyzable -- net48 convert.cs:1028/1118).
                        if (ps.Length == 2 && ps[1] == 0x12)
                            return ps[0] switch
                            {
                                0x1C => I("il2cpp::runtime::icall_convert_to_int32_obj", 2, true, false, false, new[] { "", "drop" }),
                                0x0E => I("il2cpp::runtime::icall_convert_to_int32_string", 2, true, false, false, new[] { "s", "drop" }),
                                _ => throw new NotSupportedException(
                                    $"LOUD whitelist (net48 has no such overload): Convert.ToInt32 param type 0x{ps[0]:X2} with IFormatProvider -- " +
                                    "net48 has only the (object, string) provider forms [Reference Source convert.cs:1028,1118]"),
                            };
                        // M7: Convert.ToInt32(string, fromBase) -- the runtime
                        // throwing fromBase icall (il2cpp_convert.h,
                        // convt2 audit) reproduces net48 ParseNumbers.StringToInt
                        // semantics: base not in {2,8,10,16} -> ArgumentException,
                        // null -> 0, empty -> ArgumentOutOfRange, '0x' prefix
                        // (base 16), checked range -> OverflowException. The
                        // value string casts to Il2CppString* ("s"), the base
                        // to int32 ("i").
                        if (ps.Length == 2 && ps[0] == 0x0E && ps[1] == 0x08)
                            return I("il2cpp::runtime::icall_convert_to_int32_string_base", 2, true, false, false, new[] { "s", "i" });
                        throw new NotSupportedException(
                            $"LOUD whitelist (net48 has no such overload): Convert.ToInt32 with {ps.Length} param(s) -- " +
                            "net48 has (object), the value overloads, (String), (String,int fromBase) and " +
                            "(String,object)/(String,IFormatProvider) [Reference Source convert.cs:1024-1118]");
                    case "ToInt64":
                        if (ps.Length == 1)
                            return ps[0] switch
                            {
                                0x0E => I("il2cpp::runtime::icall_convert_to_int64_string", 1, true, false, false, new[] { "s" }, "l"),
                                // p0conv2 (D2): Convert.ToInt64(decimal) ROUNDS
                                // half-to-even then range-checks (net48 probe:
                                // ToInt64(3.5m)==4, ToInt64(-3.5m)==-4,
                                // ToInt64(9223372036854775807.6m)
                                // -> OverflowException). NOT the truncating
                                // explicit-cast icall_decimal_to_int64.
                                0x11 => I("il2cpp::runtime::icall_decimal_to_int64_round", 1, true, false, false, new[] { "dec" }, "l"),
                                // Sweep: sign-extension sources (int/sbyte/short):
                                // icall_conv_i8_i4 widens exactly, never throws.
                                0x04 or 0x06 or 0x08
                                    => I("il2cpp::runtime::icall_conv_i8_i4", 1, true, false, false, new[] { "i" }, "l"),
                                // Sweep: zero-extension sources (byte/ushort/char/
                                // bool/uint): icall_conv_u8_i4 zero-extends the
                                // slot pattern ((long)uint.MaxValue == 4294967295).
                                0x02 or 0x03 or 0x05 or 0x07 or 0x09
                                    => I("il2cpp::runtime::icall_conv_u8_i4", 1, true, false, false, new[] { "i" }, "l"),
                                // Sweep: long identity through the i8<->u8
                                // reinterpret helper ("q" cast keeps the 64-bit
                                // pattern; the helper casts it back) -- bit-exact.
                                0x0A => I("il2cpp::runtime::icall_conv_i8_u8", 1, true, false, false, new[] { "q" }, "l"),
                                // Sweep: ulong -> long is CHECKED on net48
                                // (values >= 2^63 throw); the ovf form tests
                                // exactly that on the raw slot pattern.
                                0x0B => I("il2cpp::runtime::icall_conv_ovf_i8_u8", 1, true, false, false, new[] { "q" }, "l"),
                                // T1 parity: net48 rounds double/float half-to-even
                                // then checks the int64 range (the landed
                                // icall_convert_to_int64_d; the conv-family
                                // helpers truncate, which silently differs).
                                // Float rides the double slot ("d" widening,
                                // the ToInt32 0x0C precedent).
                                0x0C or 0x0D => I("il2cpp::runtime::icall_convert_to_int64_d", 1, true, false, false, new[] { "d" }, "l"),
                                // BATCH 8: Convert.ToInt64(object) -- the boxed
                                // dispatch (null -> 0; ulong checked).
                                0x1C => I("il2cpp::runtime::icall_convert_to_int64_obj", 1, true, false, false, new[] { "" }, "l"),
                                _ => throw new NotSupportedException($"LOUD whitelist (net48 has no such overload): Convert.ToInt64 param type 0x{ps[0]:X2} -- net48 has the primitive value overloads [Reference convert.cs:1252-1326]"),
                            };
                        // Convert.ToInt64(value, IFormatProvider) / (string, int
                        // fromBase): the provider is ignored (batch 9), the radix
                        // form is the new icall_convert_to_int64_string_base
                        // (net48 convert.cs:1256/1326/2070).
                        if (ps.Length == 2 && ps[1] == 0x12)
                            return ps[0] switch
                            {
                                0x1C => I("il2cpp::runtime::icall_convert_to_int64_obj", 2, true, false, false, new[] { "", "drop" }, "l"),
                                0x0E => I("il2cpp::runtime::icall_convert_to_int64_string", 2, true, false, false, new[] { "s", "drop" }, "l"),
                                _ => throw new NotSupportedException(
                                    $"LOUD whitelist (net48 has no such overload): Convert.ToInt64 param type 0x{ps[0]:X2} with IFormatProvider -- " +
                                    "net48 has only the (object, string) provider forms [Reference Source convert.cs:1256,1326]"),
                            };
                        if (ps.Length == 2 && ps[0] == 0x0E && ps[1] == 0x08)
                            return I("il2cpp::runtime::icall_convert_to_int64_string_base", 2, true, false, false, new[] { "s", "i" }, "l");
                        throw new NotSupportedException(
                            $"LOUD whitelist (net48 has no such overload): Convert.ToInt64 with {ps.Length} param(s) -- " +
                            "net48 has (object), the value overloads, (String), (String,int fromBase) and " +
                            "(String,object)/(String,IFormatProvider) [Reference Source convert.cs:1252-1326]");
                    case "ToDouble":
                        // Convert.ToDouble(value, IFormatProvider): net48 ignores
                        // the provider (batch 9). A 2-arg shape with a non-provider
                        // second argument is not a net48 overload.
                        if (ps.Length == 2 && ps[1] == 0x12)
                            return ps[0] switch
                            {
                                0x1C => I("il2cpp::runtime::icall_convert_to_double_obj", 2, true, false, false, new[] { "", "drop" }, "d"),
                                0x0E => I("il2cpp::runtime::icall_convert_to_double_string", 2, true, false, false, new[] { "s", "drop" }, "d"),
                                _ => throw new NotSupportedException(
                                    $"LOUD whitelist (net48 has no such overload): Convert.ToDouble param type 0x{ps[0]:X2} with IFormatProvider -- " +
                                    "net48 has only the (object, string) provider forms [Reference Source convert.cs:1543,1606]"),
                            };
                        if (ps.Length != 1)
                            throw new NotSupportedException(
                                $"LOUD whitelist (net48 has no such overload): Convert.ToDouble with {ps.Length} param(s) -- " +
                                "net48 has the 1-arg value overloads and the (object,string)+IFormatProvider forms " +
                                "[Reference Source convert.cs:1539-1606]");
                        return ps[0] switch
                        {
                            0x0E => I("il2cpp::runtime::icall_convert_to_double_string", 1, true, false, false, new[] { "s" }, "d"),
                            0x08 => I("il2cpp::runtime::icall_convert_to_double_i4", 1, true, false, false, null, "d"),
                            // p0conv2 (D2): Convert.ToDouble(decimal) is the exact
                            // VarR8FromDec conversion -- net48 probe confirms it is
                            // bit-identical to the explicit (double)decimal cast
                            // (0.1m, 1m/3m, decimal.MaxValue all agree), so the
                            // existing decimal->double icall serves it.
                            0x11 => I("il2cpp::runtime::icall_decimal_to_double", 1, true, false, false, new[] { "dec" }, "d"),
                            // Sweep: exact widenings from the small signed/unsigned
                            // integers (never throw, always exact).
                            0x04 or 0x05 or 0x06 or 0x07
                                => I("il2cpp::runtime::icall_conv_d_i4", 1, true, false, false, new[] { "i" }, "d"),
                            // Sweep: long -> double is exact below 2^53 and RNE
                            // above -- the documented icall_conv_d_i8 contract.
                            0x0A => I("il2cpp::runtime::icall_conv_d_i8", 1, true, false, false, new[] { "l" }, "d"),
                            // Sweep: ulong -> double RNE ("(double)ulong.MaxValue
                            // == 2^64", the net48 oracle pinned in il2cpp_conv.h);
                            // "q" feeds the uint64 param the raw slot pattern.
                            0x0B => I("il2cpp::runtime::icall_conv_d_u8", 1, true, false, false, new[] { "q" }, "d"),
                            // uint -> double: exact (uint32 fits the 53-bit
                            // mantissa); "u4" reinterprets the int32 carrier so
                            // uint >= 2^31 stays positive (batch 7).
                            0x09 => I("il2cpp::runtime::icall_conv_d_u4", 1, true, false, false, new[] { "u4" }, "d"),
                            // float -> double: the float source rides an
                            // already-widened double slot; icall_conv_d_d is the
                            // bit-exact identity (batch 7).
                            0x0C => I("il2cpp::runtime::icall_conv_d_d", 1, true, false, false, new[] { "d" }, "d"),
                            // BATCH 8: net48 Convert.ToDouble(bool) is
                            // `value ? 1.0 : 0.0` (oracle-pinned); the bool
                            // slot carries int32 0/1, so icall_conv_d_i4 is
                            // exact. char remains InvalidCastException.
                            0x02 => I("il2cpp::runtime::icall_conv_d_i4", 1, true, false, false, new[] { "i" }, "d"),
                            // BATCH 8: net48 throws InvalidCastException for the
                            // char source; the dedicated icall is the exact
                            // contract (probe-pinned).
                            0x03 => I("il2cpp::runtime::icall_convert_to_double_char", 1, true, false, false, new[] { "i" }, "d"),
                            // BATCH 8: Convert.ToDouble(object) -- the boxed
                            // dispatch (null -> 0.0; bool/char throw ICE, which
                            // the runtime icall reproduces).
                            0x1C => I("il2cpp::runtime::icall_convert_to_double_obj", 1, true, false, false, new[] { "" }, "d"),
                            // object / any remaining source: the edit_convert.md
                            // needs-new list.
                            _ => throw new NotSupportedException($"LOUD whitelist (net48 has no such overload): Convert.ToDouble param type 0x{ps[0]:X2} -- net48 has the primitive value overloads [Reference convert.cs:1539-1606]"),
                        };
                    case "ToString":
                        // M7 (convt2 audit): Convert.ToString(int, toBase) --
                        // the throwing icall_convert_to_string_i4_base
                        // (il2cpp_convert.h) reproduces net48
                        // ParseNumbers.IntToString: base not in {2,8,10,16} ->
                        // ArgumentException; base 10 signed, bases 2/8/16
                        // uint32 two's-complement with lowercase hex. Both
                        // params cast to int32 ("i"); the result is a string.
                        // Convert.ToString(value, int toBase): the radix forms.
                        // The int32 form was the only wired one; byte/short/long
                        // are wired by batch 9 (net48 convert.cs:2093/2103/2113/
                        // 2123 -- the arity/param-family gap is statically
                        // analyzable).
                        if (ps.Length == 2 && ps[1] == 0x08)
                            return ps[0] switch
                            {
                                0x05 => I("il2cpp::runtime::icall_convert_to_string_u1_base", 2, true, true, false, new[] { "i", "i" }),
                                0x06 => I("il2cpp::runtime::icall_convert_to_string_i2_base", 2, true, true, false, new[] { "i", "i" }),
                                0x08 => I("il2cpp::runtime::icall_convert_to_string_i4_base", 2, true, true, false, new[] { "i", "i" }),
                                0x0A => I("il2cpp::runtime::icall_convert_to_string_i8_base", 2, true, true, false, new[] { "l", "i" }),
                                _ => throw new NotSupportedException(
                                    $"LOUD whitelist (net48 has no such overload): Convert.ToString param type 0x{ps[0]:X2} with int toBase -- " +
                                    "net48 has only (byte, short, int, long) with int toBase [Reference Source convert.cs:2093,2103,2113,2123]"),
                            };
                        // P0-narrow (2026-10-22): the narrow integer sources
                        // (sbyte/byte/short/ushort) had NO arm -- the fold
                        // threw "Convert.ToString param type 0x04 not wired in
                        // M5" and the WHOLE method was dropped (a runtime
                        // NotSupportedException stub) for a perfectly legal
                        // statement. net48 (probed): Convert.ToString(narrow)
                        // and Convert.ToString(narrow, provider) both return
                        // the plain decimal text (the provider is ignored;
                        // sbyte -1 -> "-1", byte 255 -> "255", ushort 65535 ->
                        // "65535"), which is exactly icall_int32_to_string on
                        // the sign/zero-extended value -- the same target the
                        // int32 source uses.
                        if (ps.Length == 1 && ps[0] is 0x04 or 0x05 or 0x06 or 0x07)
                            return I("il2cpp::runtime::icall_convert_to_string_i4", 1, true, true, false);
                        // Convert.ToString(object): net48 returns "" for null
                        // and the value's ToString() text otherwise. The
                        // boxed dispatch is icall_object_to_string, which
                        // THROWS on null, so the null-safe wrapper
                        // icall_convert_to_string_obj is the exact contract.
                        // The STRING source rides the same wrapper: net48
                        // Convert.ToString((string)null) is "" and a non-null
                        // string returns itself (icall_object_to_string's
                        // identity arm).
                        if (ps.Length == 1 && ps[0] is 0x1C or 0x0E)
                            return I("il2cpp::runtime::icall_convert_to_string_obj", 1, true, true, false);
                        // Convert.ToString(x, IFormatProvider): net48 IGNORES
                        // the provider for every primitive source (probed for
                        // int/long/double/sbyte: all identical to the 1-arg
                        // form), so the 2-arg form drops it and routes to the
                        // same default formatter. NOTE: before this arm the
                        // 2-arg shapes fell through to the 1-arg switch below,
                        // which set ParamCount 1 while the IL pushes 2 -- a
                        // stack desync that emitted the PROVIDER as the value
                        // (silent wrong value for int/long/double too).
                        if (ps.Length == 2 && ps[1] == 0x12)
                            return ps[0] switch
                            {
                                0x02 => I("il2cpp::runtime::icall_convert_to_string_bool", 2, true, true, false,
                                    new[] { "b", "drop" }),
                                0x03 => I("il2cpp::runtime::icall_char_to_string", 2, true, true, false,
                                    new[] { "c", "drop" }),
                                0x04 or 0x05 or 0x06 or 0x07 or 0x08
                                    => I("il2cpp::runtime::icall_convert_to_string_i4", 2, true, true, false,
                                        new[] { "", "drop" }),
                                0x0A => I("il2cpp::runtime::icall_convert_to_string_i8", 2, true, true, false,
                                    new[] { "l", "drop" }),
                                0x0D => I("il2cpp::runtime::icall_convert_to_string_d", 2, true, true, false,
                                    new[] { "d", "drop" }),
                                // BATCH 8: the remaining primitive sources (the
                                // provider is ignored for uint/ulong and for the
                                // string source, which returns itself; the float
                                // arm below forwards it -- floatfmt).
                                0x09 => I("il2cpp::runtime::icall_uint32_to_string", 2, true, true, false,
                                    new[] { "u4", "drop" }),
                                0x0B => I("il2cpp::runtime::icall_uint64_to_string", 2, true, true, false,
                                    new[] { "q", "drop" }),
                                // floatfmt: Convert.ToString(float) is Single.ToString(), i.e.
                                // the FLOAT-width formatter -- NOT the double G15 engine. net48
                                // oracle: Convert.ToString(0.1f) -> "0.1" (not
                                // "0.100000001490116"), Convert.ToString(float.MaxValue) ->
                                // "3.402823E+38". The provider IS honored for the non-finite
                                // spellings (InvariantCulture +Inf -> "Infinity"; the zh-CN
                                // default -> U+221E), so the 2-arg form forwards it through the
                                // trailing slot with a null format literal: the IL args are
                                // (value, provider), the icall is (value, format, provider).
                                0x0C => I("il2cpp::runtime::icall_format_float_custom", 2, true, true, false,
                                    new[] { "d", "drop", "drop" }, providerCulture: true,
                                    argOrder: new[] { 0, -1, 1 }),
                                0x0E => I("il2cpp::runtime::icall_convert_to_string_obj", 2, true, true, false,
                                    new[] { "", "drop" }),
                                // BATCH 8: decimal -- net48 renders it with the
                                // provider's NumberFormatInfo; the runtime's
                                // decimal formatter is the invariant grammar
                                // (zh-CN's '.'/','), so the provider is dropped.
                                0x11 => I("il2cpp::runtime::icall_decimal_to_string", 2, true, true, false,
                                    new[] { "dec", "drop" }),
                                0x1C => I("il2cpp::runtime::icall_convert_to_string_obj", 2, true, true, false,
                                    new[] { "", "drop" }),
                                _ => throw new NotSupportedException(
                                    $"LOUD whitelist (net48 has no such overload): Convert.ToString param type 0x{ps[0]:X2} with IFormatProvider -- " +
                                    "net48 has the primitive + (object, string, decimal) provider forms [Reference convert.cs:1801-1964]"),
                            };
                        return ps[0] switch
                        {
                            0x08 => I("il2cpp::runtime::icall_convert_to_string_i4", 1, true, true, false),
                            0x0A => I("il2cpp::runtime::icall_convert_to_string_i8", 1, true, true, false, new[] { "l" }),
                            0x0D => I("il2cpp::runtime::icall_convert_to_string_d", 1, true, true, false, new[] { "d" }),
                            0x02 => I("il2cpp::runtime::icall_convert_to_string_bool", 1, true, true, false, new[] { "b" }),
                            // M5 wiring: Convert.ToString(char) -> the char formatter.
                            0x03 => I("il2cpp::runtime::icall_char_to_string", 1, true, true, false, new[] { "c" }),
                            // BATCH 8: the remaining primitive sources. uint/ulong
                            // must render the FULL unsigned range (the int32/int64
                            // formatters would read uint >= 2^31 as negative); the
                            // float source rides the double slot.
                            0x09 => I("il2cpp::runtime::icall_uint32_to_string", 1, true, true, false, new[] { "u4" }),
                            0x0B => I("il2cpp::runtime::icall_uint64_to_string", 1, true, true, false, new[] { "q" }),
                            // floatfmt: the Single overload defaults to the FLOAT "G7" text
                            // (Convert.ToString(0.1f) -> "0.1"), exactly Single.ToString()
                            // (icall_single_to_string). The float value rides the widened
                            // double slot ("d"), and the icall narrows it back to float.
                            0x0C => I("il2cpp::runtime::icall_single_to_string", 1, true, true, false, new[] { "d" }),
                            0x11 => I("il2cpp::runtime::icall_decimal_to_string", 1, true, true, false, new[] { "dec" }),
                            _ => throw new NotSupportedException($"LOUD whitelist (net48 has no such overload): Convert.ToString param type 0x{ps[0]:X2} -- net48 has the primitive value overloads [Reference convert.cs:1797-1964]"),
                        };
                    case "ToBoolean":
                        // Convert.ToBoolean(value, IFormatProvider): net48 ignores
                        // the provider (batch 9; net48 convert.cs:389/447).
                        if (ps.Length != 1)
                        {
                            if (ps.Length == 2 && ps[1] == 0x12)
                                return ps[0] switch
                                {
                                    0x1C => I("il2cpp::runtime::icall_convert_to_bool_obj", 2, true, false, false, new[] { "", "drop" }),
                                    0x0E => I("il2cpp::runtime::icall_convert_to_boolean_string", 2, true, false, false, new[] { "s", "drop" }),
                                    _ => throw new NotSupportedException(
                                        $"LOUD whitelist (net48 has no such overload): Convert.ToBoolean param type 0x{ps[0]:X2} with IFormatProvider -- " +
                                        "net48 has only the (object, string) provider forms [Reference convert.cs:389,447]"),
                                };
                            throw new NotSupportedException(
                                $"LOUD whitelist (net48 has no such overload): Convert.ToBoolean with {ps.Length} param(s) -- " +
                                "net48 has the 1-arg value overloads and (object,string)+IFormatProvider " +
                                "[Reference convert.cs:385-447]");
                        }
                        return ps[0] switch
                        {
                            // Sweep: EVERY int32-carried integer source (sbyte/
                            // byte/short/ushort/int/uint): non-zero -> true
                            // including negatives -- exactly the bool_i4 icall.
                            0x04 or 0x05 or 0x06 or 0x07 or 0x08 or 0x09
                                => I("il2cpp::runtime::icall_convert_to_bool_i4", 1, true, false, false),
                            // Sweep: bool identity. Bool slots carry int32 0/1
                            // (the documented ABI invariant), on which the
                            // to-bool helper is the identity.
                            0x02 => I("il2cpp::runtime::icall_conv_bool_i4", 1, true, false, false),
                            // BATCH 8: net48 Convert.ToBoolean(long/ulong) is
                            // (value != 0) over the FULL 64-bit value (the
                            // oracle-pinned icall_convert_to_bool_i8; a low-32
                            // truncation would misread 0x100000000 as false).
                            0x0A => I("il2cpp::runtime::icall_convert_to_bool_i8", 1, true, false, false, new[] { "l" }),
                            0x0B => I("il2cpp::runtime::icall_convert_to_bool_i8", 1, true, false, false, new[] { "q" }),
                            // BATCH 8: net48 throws InvalidCastException for the
                            // char source; the dedicated icall is the exact
                            // contract (probe-pinned).
                            0x03 => I("il2cpp::runtime::icall_convert_to_bool_char", 1, true, false, false, new[] { "i" }),
                            // BATCH 8: net48 Convert.ToBoolean(float/double) is
                            // (value != 0) (oracle-pinned).
                            0x0C or 0x0D => I("il2cpp::runtime::icall_convert_to_bool_d", 1, true, false, false, new[] { "d" }),
                            // The throwing parser exists now: null -> false,
                            // "true"/"false" (case-insensitive, trimmed),
                            // anything else FormatException.
                            0x0E => I("il2cpp::runtime::icall_convert_to_boolean_string", 1, true, false, false, new[] { "s" }),
                            // BATCH 8: net48 Convert.ToBoolean(decimal) is
                            // (value != 0) (oracle-pinned).
                            0x11 => I("il2cpp::runtime::icall_convert_to_bool_dec", 1, true, false, false, new[] { "dec" }),
                            // BATCH 8: Convert.ToBoolean(object) -- the boxed
                            // dispatch (null -> false; the full 64-bit sources
                            // are tested for non-zero, no low-32 truncation).
                            0x1C => I("il2cpp::runtime::icall_convert_to_bool_obj", 1, true, false, false, new[] { "" }),
                            _ => throw new NotSupportedException($"LOUD whitelist (net48 has no such overload): Convert.ToBoolean param type 0x{ps[0]:X2} -- net48 has the primitive value overloads [Reference convert.cs:385-468]"),
                        };
                    case "ToChar":
                        // Convert.ToChar(value, IFormatProvider): net48 ignores the
                        // provider (batch 9; net48 convert.cs:483/551).
                        if (ps.Length != 1)
                        {
                            if (ps.Length == 2 && ps[1] == 0x12)
                                return ps[0] switch
                                {
                                    0x1C => I("il2cpp::runtime::icall_convert_to_char_obj", 2, true, false, false, new[] { "", "drop" }),
                                    0x0E => I("il2cpp::runtime::icall_convert_to_char_string", 2, true, false, false, new[] { "s", "drop" }),
                                    _ => throw new NotSupportedException(
                                        $"LOUD whitelist (net48 has no such overload): Convert.ToChar param type 0x{ps[0]:X2} with IFormatProvider -- " +
                                        "net48 has only the (object, string) provider forms [Reference convert.cs:483,551]"),
                                };
                            throw new NotSupportedException(
                                $"LOUD whitelist (net48 has no such overload): Convert.ToChar with {ps.Length} param(s) -- " +
                                "net48 has the 1-arg value overloads and (object,string)+IFormatProvider " +
                                "[Reference convert.cs:479-551]");
                        }
                        // Sweep: all int32-carried integer sources through the
                        // CHECKED UTF-16-range icall: byte/ushort/uint-in-range
                        // pass (zero-extension identity), sbyte/short negatives
                        // and uint patterns >= 0x8000 (which read negative)
                        // throw OverflowException -- the exact net48 contract.
                        return ps[0] switch
                        {
                            0x04 or 0x05 or 0x06 or 0x07 or 0x08 or 0x09
                                => I("il2cpp::runtime::icall_convert_to_char_i4", 1, true, false, false),
                            // BATCH 9: Convert.ToChar(decimal) / ToChar(DateTime):
                            // net48 throws InvalidCastException for EVERY value
                            // (neither decimal nor DateTime has an
                            // IConvertible.ToChar; convert.cs:578/583).
                            0x11 when arg0Type == "System.Decimal" || arg0Type == "System.DateTime"
                                => I("il2cpp::runtime::icall_convert_to_char_dec", 1, true, false, false, new[] { "dec" }),
                            // BATCH 8: net48 Convert.ToChar(long/ulong) is the
                            // CHECKED UTF-16 range test over the FULL 64-bit
                            // value (oracle-pinned; a low-32 truncation would
                            // accept 0x100000041 as 'A').
                            0x0A => I("il2cpp::runtime::icall_convert_to_char_i8", 1, true, false, false, new[] { "l" }),
                            0x0B => I("il2cpp::runtime::icall_convert_to_char_u8", 1, true, false, false, new[] { "q" }),
                            // BATCH 8: net48 throws InvalidCastException for the
                            // bool / float / double sources; the dedicated icalls
                            // are the exact contracts (probe-pinned).
                            0x02 => I("il2cpp::runtime::icall_convert_to_char_bool", 1, true, false, false, new[] { "i" }),
                            0x0C or 0x0D => I("il2cpp::runtime::icall_convert_to_char_d", 1, true, false, false, new[] { "d" }),
                            // Convert.ToChar(string): null -> ArgumentNullException (the
                            // Convert null-means-zero rule does NOT extend to the char
                            // target -- net48 probe-pinned), a text that is not exactly
                            // one UTF-16 unit -> FormatException, otherwise the unit.
                            0x0E => I("il2cpp::runtime::icall_convert_to_char_string", 1, true, false, false, new[] { "s" }),
                            // BATCH 8: Convert.ToChar(object) -- the boxed
                            // dispatch (null -> '\0'; the int-family is CHECKED
                            // against the UTF-16 unit range).
                            0x1C => I("il2cpp::runtime::icall_convert_to_char_obj", 1, true, false, false, new[] { "" }),
                            _ => throw new NotSupportedException($"LOUD whitelist (net48 has no such overload): Convert.ToChar param type 0x{ps[0]:X2} -- net48 has the primitive value overloads [Reference convert.cs:479-583]"),
                        };
                    // convdt: Convert.ToDateTime. net48 accepts ONLY a string
                    // (DateTime.Parse, null -> MinValue), a DateTime (identity)
                    // and an object that dispatches on its runtime type; every
                    // other source throws InvalidCastException (probe-convdt).
                    case "ToDateTime":
                        if (ps.Length == 1)
                        {
                            switch (ps[0])
                            {
                                // string -> DateTime.Parse (null -> MinValue)
                                case 0x0E:
                                    return I("il2cpp::runtime::icall_convert_to_datetime_string", 1, true, false, false,
                                        new[] { "" }, "dt");
                                // DateTime -> identity (the value-type carrier).
                                // 0x11 is shared with Decimal, so the tracked
                                // type name decides. The tracked name may carry
                                // the "V:" value-type prefix or not (the
                                // ToChar arm above matches the bare form), so
                                // both are accepted; an UNTRACKED 0x11 stays on
                                // the InvalidCastException arm below.
                                case 0x11 when arg0Type is "V:System.DateTime" or "System.DateTime":
                                    return I("il2cpp::runtime::icall_convert_to_datetime_datetime", 1, true, false, false,
                                        new[] { "dt" }, "dt");
                                // object -> the runtime-type dispatch (null -> MinValue,
                                // string -> Parse, everything else -> InvalidCastException)
                                case 0x1C:
                                    return I("il2cpp::runtime::icall_convert_to_datetime_object", 1, true, false, false,
                                        new[] { "" }, "dt");
                                // bool/byte/char/decimal/double/int16/int32/int64/sbyte/
                                // single/uint16/uint32/uint64 -> InvalidCastException
                                case 0x02 or 0x03 or 0x04 or 0x05 or 0x06 or 0x07 or 0x08
                                     or 0x09 or 0x0A or 0x0B or 0x0C or 0x0D or 0x0F or 0x10
                                     or 0x11:
                                    return I("il2cpp::runtime::icall_convert_to_datetime_cast", 0, true, false, false,
                                        Array.Empty<string>(), "dt");
                                default: return null;
                            }
                        }
                        // (string, IFormatProvider): the provider is dropped at
                        // emission (the runtime is invariant-culture only), so
                        // the icall keeps ONE parameter.
                        if (ps.Length == 2 && ps[0] == 0x0E && ps[1] == 0x12)
                            return I("il2cpp::runtime::icall_convert_to_datetime_string", 2, true, false, false,
                                new[] { "", "drop" }, "dt");
                        // (object, IFormatProvider): the object dispatch with the
                        // provider dropped (the icall keeps ONE parameter, so
                        // ParamCount is 1 and the provider rides "drop").
                        if (ps.Length == 2 && ps[0] == 0x1C && ps[1] == 0x12)
                            return I("il2cpp::runtime::icall_convert_to_datetime_object", 1, true, false, false,
                                new[] { "", "drop" }, "dt");
                        return null;
                    // convdt: Convert.IsDBNull -- true only for the shared DBNull
                    // sentinel (null / any other object -> false).
                    case "IsDBNull":
                        if (ps.Length == 1)
                            return I("il2cpp::runtime::icall_convert_is_dbnull", 1, true, false, false, new[] { "" });
                        return null;
                    // 轮 133: Convert.ChangeType -- the four overloads.
                    //   (object, Type) / (object, TypeCode) and their
                    //   IFormatProvider twins. The runtime models a Type value
                    //   as its full-name STRING and pins the invariant numeric
                    //   formats, so the provider is DROPPED and both Type
                    //   shapes ride the same "name string" slot.
                    case "ChangeType":
                        // (object value, Type conversionType)
                        if (ps.Length == 2 && ps[0] == 0x1C && ps[1] == 0x12)
                            return I("il2cpp::runtime::icall_convert_change_type", 2, true, true, false,
                                new[] { "", "" }, returnTypeName: "System.Object");
                        // (object value, Type conversionType, IFormatProvider provider)
                        if (ps.Length == 3 && ps[0] == 0x1C && ps[1] == 0x12 && ps[2] == 0x12)
                            return I("il2cpp::runtime::icall_convert_change_type", 3, true, true, false,
                                new[] { "", "", "drop" }, returnTypeName: "System.Object");
                        // (object value, TypeCode typeCode)
                        if (ps.Length == 2 && ps[0] == 0x1C && ps[1] == 0x11)
                            return I("il2cpp::runtime::icall_convert_change_type_code", 2, true, true, false,
                                new[] { "", "i" }, returnTypeName: "System.Object");
                        // (object value, TypeCode typeCode, IFormatProvider provider)
                        if (ps.Length == 3 && ps[0] == 0x1C && ps[1] == 0x11 && ps[2] == 0x12)
                            return I("il2cpp::runtime::icall_convert_change_type_code", 3, true, true, false,
                                new[] { "", "i", "drop" }, returnTypeName: "System.Object");
                        return null;
                    default: return null;
                }
            case "System.BitConverter":
                if (name == "DoubleToInt64Bits" && ps.Length == 1)
                    return I("il2cpp_double_bits", 1, true, false, false, new[] { "d" }, "l");
                if (name == "Int64BitsToDouble" && ps.Length == 1)
                    return I("il2cpp_double_from_bits", 1, true, false, false, new[] { "l" }, "d");
                return null;
            default: return null;
        }
    }
}

