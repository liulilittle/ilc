namespace Il2Cpp.Transpiler.Emit;

//------------------------------------------------------------------------------
// MethodMap.Decimal -- System.Decimal icall mappings (T1 contract:
// src/runtime/include/internal/decimal.h, implementation decimal.cpp).
// Owners: System.Decimal
//
// VALUE-TYPE MODEL: a decimal is a 16-byte value (Il2CppDecimal -- flags/
// hi32/lo64, byte-identical to .NET). Like Guid, every decimal icall takes
// RAW POINTERS to value slots (16 bytes cannot ride the 8-byte single-
// register value channel). Receivers (ldloca ADDRESSES), decimal arguments
// and the result slot therefore pass through UNCAST ("" -- the address
// expression IS the icall's pointer argument).
//
// RESULT-SLOT CONTRACT (T1 must honor): icalls that PRODUCE a decimal take
// the RESULT SLOT as their FIRST parameter, and the AssignStmt special case
// (CodeGenerator.cs "dec" branch of the guid-style value-slot handling)
// emits `fn(target, args...)`. In-place mutation (DecCalc's d1-in-place
// shape) is T1's internal business (copy inputs, write the result slot).
// The "dec" ResultKind marker carries the slot shape to the declaration
// site (Il2CppDecimal temp -- the TypeCppName entry + "dec" kind branch).
//
//   icall_decimal_add   (Il2CppDecimal* result, const Il2CppDecimal* a, const Il2CppDecimal* b)
//   icall_decimal_sub   (Il2CppDecimal* result, const Il2CppDecimal* a, const Il2CppDecimal* b)
//   icall_decimal_mul   (Il2CppDecimal* result, const Il2CppDecimal* a, const Il2CppDecimal* b)
//   icall_decimal_div   (Il2CppDecimal* result, const Il2CppDecimal* a, const Il2CppDecimal* b)  -- div0 -> DivideByZeroException
//   icall_decimal_rem   (Il2CppDecimal* result, const Il2CppDecimal* a, const Il2CppDecimal* b)
//   icall_decimal_negate(Il2CppDecimal* result, const Il2CppDecimal* a)                          -- flags ^ SignMask
//   icall_decimal_parse (Il2CppDecimal* result, Il2CppString* s)                                 -- OverflowException on overflow
//   icall_decimal_ctor_5(Il2CppDecimal* result, int32_t lo, int32_t mid, int32_t hi, bool sign, uint8_t scale)
//   icall_decimal_ctor_int32 (Il2CppDecimal* result, int32_t v)
//   icall_decimal_ctor_int64 (Il2CppDecimal* result, int64_t v)
//   icall_decimal_round (Il2CppDecimal* result, const Il2CppDecimal* d, int32_t decimals, int32_t mode)
//   icall_decimal_truncate (Il2CppDecimal* result, const Il2CppDecimal* d)
//   icall_decimal_floor / icall_decimal_ceiling (Il2CppDecimal* result, const Il2CppDecimal* d)
//   int32_t icall_decimal_compare(const Il2CppDecimal* a, const Il2CppDecimal* b)  -- VarDecCmp (-1/0/1)
//   bool    icall_decimal_equals(const Il2CppDecimal* a, const Il2CppDecimal* b)
//   int32_t icall_decimal_to_int32/int64/uint32/uint64(const Il2CppDecimal* d)     -- truncate + range check (OverflowException)
//   int32_t icall_decimal_get_hash_code(const Il2CppDecimal* d)
//   Il2CppString* icall_decimal_to_string(const Il2CppDecimal* d)                  -- G default (T2)
//
// DEPENDENCY GATE (decimal-domain.md 3.3): T1/T2 must land these symbols
// BEFORE any decimal-using test case is enabled -- the mapping is dormant
// (no current e2e case exercises decimal; fmtchain.cs:16 stays excluded).
//
// WIRED boxed-decimal members (the System_Decimal_class box exists):
//   * Equals(object) / CompareTo(object) -- net48 decimal.cs:930 / :1001; the
//     value slot against a boxed Decimal (null -> false / 1, a non-Decimal
//     object -> false / ArgumentException). icall_decimal_equals_object /
//     icall_decimal_compare_object (boxingext2.cpp).
// Known-unwireable members throw NotSupportedException (LOUD):
//   * ToString(IFormatProvider) -- no icall shape (TryMapFormat's guard).
//   * ToString() on a BOXED decimal receiver routes through
//     icall_object_to_string (valuesemantics.cpp klass dispatch, T2 arm).
//------------------------------------------------------------------------------
public static partial class MethodRefResolver
{
    private static ResolvedMethod? TryMapDecimal(string owner, string name, byte[] ps, int count, byte[]? genArgs,
        string? receiverType, bool receiverIsAddress, string? arg0Type, string? arg1Type, byte ret = 0x00)
    {
        switch (name)
        {
            // op_Explicit(decimal) -> primitive: the SOURCE is always decimal
            // (ps[0] == 0x11); the TARGET type is only visible in the
            // signature's RETURN byte, which the dispatcher now forwards.
            // The narrow integral targets TRUNCATE toward zero then
            // range-check (Decimal.ToByte/ToSByte/ToInt16/ToUInt16 and the
            // char cast -- Decimal.cs:703/724/744/819/926), unlike the
            // ROUNDING Convert path (icall_decimal_to_*_round).
            case "op_Explicit":
                if (ps.Length == 1 && ps[0] == 0x11)
                {
                    switch (ret)
                    {
                        case 0x0D: return I("il2cpp::runtime::icall_decimal_to_double", 1, true, false, false, new[] { "dec" }, "d");
                        case 0x0C: return I("il2cpp::runtime::icall_decimal_to_float", 1, true, false, false, new[] { "dec" }, "d");
                        case 0x03: return I("il2cpp::runtime::icall_decimal_to_uint16", 1, true, false, false, new[] { "dec" });
                        case 0x04: return I("il2cpp::runtime::icall_decimal_to_sbyte", 1, true, false, false, new[] { "dec" });
                        case 0x05: return I("il2cpp::runtime::icall_decimal_to_byte", 1, true, false, false, new[] { "dec" });
                        case 0x06: return I("il2cpp::runtime::icall_decimal_to_int16", 1, true, false, false, new[] { "dec" });
                        case 0x07: return I("il2cpp::runtime::icall_decimal_to_uint16", 1, true, false, false, new[] { "dec" });
                        case 0x08: return I("il2cpp::runtime::icall_decimal_to_int32", 1, true, false, false, new[] { "dec" });
                        case 0x0A: return I("il2cpp::runtime::icall_decimal_to_int64", 1, true, false, false, new[] { "dec" }, "l");
                        case 0x09: return I("il2cpp::runtime::icall_decimal_to_uint32", 1, true, false, false, new[] { "dec" });
                        case 0x0B: return I("il2cpp::runtime::icall_decimal_to_uint64", 1, true, false, false, new[] { "dec" }, "l");
                    }
                    return null;
                }
                // decimalrem (轮 96): the REVERSE direction -- op_Explicit
                // (double) -> decimal and (single) -> decimal. The SOURCE byte
                // is the float (0x0D / 0x0C) and the target decimal is only
                // visible in the RETURN byte (0x11). net48
                // `explicit operator decimal(double value) => new decimal(value)`
                // (Decimal.cs:917/919), so the ctor icalls serve it; the result
                // slot is prepended by the AssignStmt "dec" special case.
                if (ps.Length == 1 && (ps[0] == 0x0D || ps[0] == 0x0C) && ret == 0x11)
                {
                    return ps[0] == 0x0D
                        ? I("il2cpp::runtime::icall_decimal_ctor_double", 1, true, false, false, new[] { "" }, "dec")
                        : I("il2cpp::runtime::icall_decimal_ctor_float", 1, true, false, false, new[] { "" }, "dec");
                }
                return null;
            // static decimal op_Addition/op_Subtraction/op_Multiply/op_Division/
            // op_Remainder(decimal, decimal): both operands are ldloca ADDRESSES
            // of 16-byte slots -- uncast (Guid op_Equality precedent). The
            // result slot is prepended by the AssignStmt "dec" special case.
            case "op_Addition":
                if (ps.Length == 2 && ps[0] == 0x11 && ps[1] == 0x11)
                    return I("il2cpp::runtime::icall_decimal_add", 2, true, false, false, new[] { "dec", "dec" }, "dec");
                return null;
            case "op_Subtraction":
                if (ps.Length == 2 && ps[0] == 0x11 && ps[1] == 0x11)
                    return I("il2cpp::runtime::icall_decimal_sub", 2, true, false, false, new[] { "dec", "dec" }, "dec");
                return null;
            case "op_Multiply":
                if (ps.Length == 2 && ps[0] == 0x11 && ps[1] == 0x11)
                    return I("il2cpp::runtime::icall_decimal_mul", 2, true, false, false, new[] { "dec", "dec" }, "dec");
                return null;
            case "op_Division":
                if (ps.Length == 2 && ps[0] == 0x11 && ps[1] == 0x11)
                    return I("il2cpp::runtime::icall_decimal_div", 2, true, false, false, new[] { "dec", "dec" }, "dec");
                return null;
            // op_Modulus is the CLR NAME of the decimal % operator method
            // (net48 metadata: System.Decimal::op_Modulus(decimal, decimal));
            // op_Remainder is the ECMA generic-name alias the older map
            // carried -- both spellings route to the same rem icall.
            case "op_Remainder":
            case "op_Modulus":
                if (ps.Length == 2 && ps[0] == 0x11 && ps[1] == 0x11)
                    return I("il2cpp::runtime::icall_decimal_rem", 2, true, false, false, new[] { "dec", "dec" }, "dec");
                return null;
            // static decimal op_UnaryNegation(decimal): flags ^ SignMask.
            case "op_UnaryNegation":
                if (ps.Length == 1 && ps[0] == 0x11)
                    return I("il2cpp::runtime::icall_decimal_negate", 1, true, false, false, new[] { "dec" }, "dec");
                return null;
            // static decimal Negate(decimal) -- same icall.
            case "Negate":
                if (ps.Length == 1 && ps[0] == 0x11)
                    return I("il2cpp::runtime::icall_decimal_negate", 1, true, false, false, new[] { "dec" }, "dec");
                return null;
            // static decimal op_Implicit(int32/int64/uint32/uint64): the
            // integer widening folds to the ctor icalls (result slot prepended
            // by the AssignStmt "dec" special case -- `1m + 2` emits
            // `icall_decimal_ctor_int(t, 2)`). float/double are VarDecFromR4/R8
            // deferred (v1) -- LOUD.
            // probe-decnarrow: the NARROW integer sources (byte/sbyte/int16/
            // ushort/char -- Decimal.cs:895/898/900/903/905) widen through the
            // same ctor icalls: byte/ushort/char go through the uint32 ctor
            // (their C# source is `new decimal((uint)value)`), sbyte/int16
            // through the int32 ctor (their source is `new decimal(value)`).
            case "op_Implicit":
                if (ps.Length == 1 && ps[0] == 0x08)
                    return I("il2cpp::runtime::icall_decimal_ctor_int32", 1, true, false, false, null, "dec");
                if (ps.Length == 1 && ps[0] == 0x0A)
                    return I("il2cpp::runtime::icall_decimal_ctor_int64", 1, true, false, false, null, "dec");
                if (ps.Length == 1 && ps[0] == 0x09)
                    return I("il2cpp::runtime::icall_decimal_ctor_uint32", 1, true, false, false, null, "dec");
                if (ps.Length == 1 && ps[0] == 0x0B)
                    return I("il2cpp::runtime::icall_decimal_ctor_uint64", 1, true, false, false, null, "dec");
                if (ps.Length == 1 && ps[0] == 0x07)
                    return I("il2cpp::runtime::icall_decimal_ctor_uint32", 1, true, false, false, null, "dec");
                if (ps.Length == 1 && ps[0] == 0x05)
                    return I("il2cpp::runtime::icall_decimal_ctor_uint32", 1, true, false, false, null, "dec");
                if (ps.Length == 1 && ps[0] == 0x03)
                    return I("il2cpp::runtime::icall_decimal_ctor_uint32", 1, true, false, false, null, "dec");
                if (ps.Length == 1 && ps[0] == 0x06)
                    return I("il2cpp::runtime::icall_decimal_ctor_int32", 1, true, false, false, null, "dec");
                if (ps.Length == 1 && ps[0] == 0x04)
                    return I("il2cpp::runtime::icall_decimal_ctor_int32", 1, true, false, false, null, "dec");
                if (ps.Length == 1 && ps[0] == 0x0C)
                    return I("il2cpp::runtime::icall_decimal_ctor_float", 1, true, false, false, new[] { "" }, "dec");
                if (ps.Length == 1 && ps[0] == 0x0D)
                    return I("il2cpp::runtime::icall_decimal_ctor_double", 1, true, false, false, new[] { "" }, "dec");
                return null;
            // Ordering comparisons: the emitter formats calls as
            // {CppName}({args}) -- a SUFFIX cannot stack on the compare icall,
            // but a PREFIX can (op_Inequality's "!" precedent): `cmp > 0` is
            // `0 < icall_decimal_compare(a, b)` (decimal-domain.md 2.1's
            // "compare superposition" design, prefix form).
            case "op_GreaterThan":
                if (ps.Length == 2 && ps[0] == 0x11 && ps[1] == 0x11)
                    return I("0 < il2cpp::runtime::icall_decimal_compare", 2, true, false, false, new[] { "dec", "dec" });
                return null;
            case "op_LessThan":
                if (ps.Length == 2 && ps[0] == 0x11 && ps[1] == 0x11)
                    return I("0 > il2cpp::runtime::icall_decimal_compare", 2, true, false, false, new[] { "dec", "dec" });
                return null;
            case "op_LessThanOrEqual":
                if (ps.Length == 2 && ps[0] == 0x11 && ps[1] == 0x11)
                    return I("0 >= il2cpp::runtime::icall_decimal_compare", 2, true, false, false, new[] { "dec", "dec" });
                return null;
            case "op_GreaterThanOrEqual":
                if (ps.Length == 2 && ps[0] == 0x11 && ps[1] == 0x11)
                    return I("0 <= il2cpp::runtime::icall_decimal_compare", 2, true, false, false, new[] { "dec", "dec" });
                return null;
            // == / != : DecCalc.Equals on the byte pairs (Guid op_Equality
            // precedent -- the static 2-arg shape; != = "!" prefix).
            case "op_Equality":
                if (ps.Length == 2 && ps[0] == 0x11 && ps[1] == 0x11)
                    return I("il2cpp::runtime::icall_decimal_equals", 2, true, false, false, new[] { "dec", "dec" });
                return null;
            case "op_Inequality":
                if (ps.Length == 2 && ps[0] == 0x11 && ps[1] == 0x11)
                    return I("!il2cpp::runtime::icall_decimal_equals", 2, true, false, false, new[] { "dec", "dec" });
                return null;
            // static int32 Compare(decimal, decimal) / instance CompareTo(decimal).
            case "Compare":
                if (ps.Length == 2 && ps[0] == 0x11 && ps[1] == 0x11)
                    return I("il2cpp::runtime::icall_decimal_compare", 2, true, false, false, new[] { "dec", "dec" });
                return null;
            // The NAMED arithmetic API family (decimal.Add/Subtract/...):
            // same icalls as the operator spellings -- the fixture-facing
            // surface (icallwide E2E exercises the named forms).
            case "Add":
                if (ps.Length == 2 && ps[0] == 0x11 && ps[1] == 0x11)
                    return I("il2cpp::runtime::icall_decimal_add", 2, true, false, false, new[] { "dec", "dec" }, "dec");
                return null;
            case "Subtract":
                if (ps.Length == 2 && ps[0] == 0x11 && ps[1] == 0x11)
                    return I("il2cpp::runtime::icall_decimal_sub", 2, true, false, false, new[] { "dec", "dec" }, "dec");
                return null;
            case "Multiply":
                if (ps.Length == 2 && ps[0] == 0x11 && ps[1] == 0x11)
                    return I("il2cpp::runtime::icall_decimal_mul", 2, true, false, false, new[] { "dec", "dec" }, "dec");
                return null;
            case "Divide":
                if (ps.Length == 2 && ps[0] == 0x11 && ps[1] == 0x11)
                    return I("il2cpp::runtime::icall_decimal_div", 2, true, false, false, new[] { "dec", "dec" }, "dec");
                return null;
            case "Remainder":
                if (ps.Length == 2 && ps[0] == 0x11 && ps[1] == 0x11)
                    return I("il2cpp::runtime::icall_decimal_rem", 2, true, false, false, new[] { "dec", "dec" }, "dec");
                return null;
            case "CompareTo":
                if (ps.Length == 1 && ps[0] == 0x11)
                    return I("il2cpp::runtime::icall_decimal_compare", 1, true, false, true, new[] { "dec", "dec" });
                // net48 CompareTo(object) (decimal.cs:1001): null -> 1, a non-
                // Decimal object throws ArgumentException, a boxed Decimal -> the
                // 16-byte value compare (icall_decimal_compare_object). The
                // receiver is the decimal VALUE slot ("dec"); the object
                // argument passes through "".
                if (ps.Length == 1 && ps[0] == 0x1C)
                    return I("il2cpp::runtime::icall_decimal_compare_object", 1, true, false, true, new[] { "dec", "" });
                return null;
            // bool Equals(decimal) -- instance, receiver address uncast.
            case "Equals":
                if (ps.Length == 1 && ps[0] == 0x11)
                    return I("il2cpp::runtime::icall_decimal_equals", 1, true, false, true, new[] { "dec", "dec" });
                // decimalrem (轮 96): the STATIC decimal.Equals(decimal,
                // decimal) (net48 decimal.cs:1003) -- the same DecCalc.Equals
                // core (scale-insensitive: Equals(1.0m, 1.00m) is true). Two
                // decimal slots, no receiver.
                if (ps.Length == 2 && ps[0] == 0x11 && ps[1] == 0x11)
                    return I("il2cpp::runtime::icall_decimal_equals", 2, true, false, false, new[] { "dec", "dec" });
                // net48 Equals(object) (decimal.cs:930): null -> false, a non-
                // Decimal object -> false, a boxed Decimal -> 16-byte VALUE
                // equality (icall_decimal_equals_object). The receiver is the
                // decimal VALUE slot ("dec"); the object argument passes "".
                if (ps.Length == 1 && ps[0] == 0x1C)
                    return I("il2cpp::runtime::icall_decimal_equals_object", 1, true, false, true, new[] { "dec", "" });
                return null;
            case "GetHashCode":
                if (ps.Length == 0)
                    return I("il2cpp::runtime::icall_decimal_get_hash_code", 0, true, false, true, new[] { "" });
                return null;
            // string ToString(): receiver address uncast (the icall's const
            // Il2CppDecimal* input). ToString(format) routes through
            // TryMapFormat (icall_decimal_to_string_custom); the provider
            // overload has no icall shape (TryMapFormat's guard throws).
            case "ToString":
                if (ps.Length == 0)
                    return I("il2cpp::runtime::icall_decimal_to_string", 0, true, true, true, new[] { "dec" });
                return null;
            // static decimal Parse(string): the result slot is prepended by
            // the AssignStmt "dec" special case -- fn(result, s).
            //
            // dparse: the NumberStyles / IFormatProvider overloads route to
            // the STYLED icall (icall_decimal_parse_styles(result, s, styles,
            // provider)). Signature bytes are oracle-measured from the net48
            // member refs: NumberStyles is an ENUM (VALUETYPE 0x11, NOT the
            // raw int32 0x08) and IFormatProvider is a CLASS (0x12).
            //   Parse(string, IFormatProvider)               ps [0E 12]
            //   Parse(string, NumberStyles)                  ps [0E 11]
            //   Parse(string, NumberStyles, IFormatProvider) ps [0E 11 12]
            // The icall is 4 slots wide, so the missing arguments are supplied
            // by the per-resolution ArgOrder (-1 = nullptr) and the "lit:"
            // cast (a literal in place of the IL argument):
            //   provider-only -> styles = 111 (NumberStyles.Number)
            //   styles-only   -> provider = nullptr
            // ParamCount stays the IL arity (the fold pops exactly that many
            // shadow-stack entries).
            case "Parse":
                if (ps.Length == 1 && ps[0] == 0x0E)
                    return I("il2cpp::runtime::icall_decimal_parse", 1, true, false, false, new[] { "s" }, "dec");
                if (ps.Length == 2 && ps[0] == 0x0E && ps[1] == 0x12)
                    return I("il2cpp::runtime::icall_decimal_parse_styles", 2, true, false, false,
                        new[] { "s", "lit:111", "" }, "dec", argOrder: new[] { 0, 1, 1 });
                if (ps.Length == 2 && ps[0] == 0x0E && ps[1] == 0x11)
                    return I("il2cpp::runtime::icall_decimal_parse_styles", 2, true, false, false,
                        new[] { "s", "i", "" }, "dec", argOrder: new[] { 0, 1, -1 });
                if (ps.Length == 3 && ps[0] == 0x0E && ps[1] == 0x11 && ps[2] == 0x12)
                    return I("il2cpp::runtime::icall_decimal_parse_styles", 3, true, false, false,
                        new[] { "s", "i", "" }, "dec");
                return null;
            // static bool TryParse(string, out decimal): the out param is the
            // BYREF (0x10) ldloca address of the result slot -- passed through
            // UNCAST as the icall's output pointer (Guid.TryParse precedent;
            // ps[1] carries the 0x11 VALUETYPE element byte).
            //
            // dparse: the styled overloads mirror Parse (styles = IL argument,
            // provider = IL argument or the 111 literal). net48 has only the
            // 4-arg form; the 3-arg (string, IFormatProvider, out decimal)
            // shape is the netcore interface default, wired with
            // NumberStyles.Number for API completeness.
            case "TryParse":
                if (ps.Length == 2 && ps[0] == 0x0E && ps[1] == 0x11)
                    return I("il2cpp::runtime::icall_decimal_try_parse", 2, true, false, false, new[] { "s", "" });
                if (ps.Length == 3 && ps[0] == 0x0E && ps[1] == 0x12 && ps[2] == 0x11)
                    return I("il2cpp::runtime::icall_decimal_try_parse_styles", 3, true, false, false,
                        new[] { "s", "lit:111", "", "" }, argOrder: new[] { 0, 1, 1, 2 });
                if (ps.Length == 4 && ps[0] == 0x0E && ps[1] == 0x11 && ps[2] == 0x12 && ps[3] == 0x11)
                    return I("il2cpp::runtime::icall_decimal_try_parse_styles", 4, true, false, false,
                        new[] { "s", "i", "", "" });
                return null;
            // decimalrem (轮 96): decimal op_Increment / op_Decrement /
            // op_UnaryPlus. net48 `operator ++/--(decimal d)` is Add(d, 1) /
            // Subtract(d, 1) and `operator +(decimal d)` is the identity
            // (netcore Decimal.cs:959/963/966; oracle-verified: 1.5m ->
            // 2.5/0.5, 0m -> 1/-1, +(-1.5m) -> -1.5, decimal.MaxValue ++ ->
            // OverflowException). The result slot is prepended by the AssignStmt
            // "dec" special case. op_UnaryPlus reuses the identity copy icall.
            case "op_Increment":
                if (ps.Length == 1 && ps[0] == 0x11)
                    return I("il2cpp::runtime::icall_decimal_increment", 1, true, false, false, new[] { "dec" }, "dec");
                return null;
            case "op_Decrement":
                if (ps.Length == 1 && ps[0] == 0x11)
                    return I("il2cpp::runtime::icall_decimal_decrement", 1, true, false, false, new[] { "dec" }, "dec");
                return null;
            case "op_UnaryPlus":
                if (ps.Length == 1 && ps[0] == 0x11)
                    return I("il2cpp::runtime::icall_decimal_copy", 1, true, false, false, new[] { "dec" }, "dec");
                return null;
            // decimalrem (轮 96): the NAMED narrowing entry points ToByte/
            // ToSByte/ToInt16/ToUInt16 -- the same truncate-then-range-check
            // contract as the op_Explicit arms (probe-decnarrow pins both).
            // The result rides the int32 slot ("i" cast -- the narrow carrier).
            case "ToByte":
                if (ps.Length == 1 && ps[0] == 0x11)
                    return I("il2cpp::runtime::icall_decimal_to_byte_value", 1, true, false, false, new[] { "dec" }, "i");
                return null;
            case "ToSByte":
                if (ps.Length == 1 && ps[0] == 0x11)
                    return I("il2cpp::runtime::icall_decimal_to_sbyte_value", 1, true, false, false, new[] { "dec" }, "i");
                return null;
            case "ToInt16":
                if (ps.Length == 1 && ps[0] == 0x11)
                    return I("il2cpp::runtime::icall_decimal_to_int16_value", 1, true, false, false, new[] { "dec" }, "i");
                return null;
            case "ToUInt16":
                if (ps.Length == 1 && ps[0] == 0x11)
                    return I("il2cpp::runtime::icall_decimal_to_uint16_value", 1, true, false, false, new[] { "dec" }, "i");
                return null;
            // decimalrem (轮 96): GetTypeCode() -- TypeCode.Decimal == 15
            // (net48 mscorlib typecode.cs; the value is constant).
            case "GetTypeCode":
                if (ps.Length == 0)
                    return I("il2cpp::runtime::icall_decimal_get_type_code", 0, true, false, true, new[] { "" });
                return null;
            // decimalrem (轮 96): GetBits(decimal) -> int32[4] { lo, mid, hi,
            // flags } (net48 decimal.cs:528-531).
            case "GetBits":
                if (ps.Length == 1 && ps[0] == 0x11)
                    return I("il2cpp::runtime::icall_decimal_get_bits", 1, true, true, false, new[] { "dec" },
                        returnTypeName: "System.Int32[]");
                return null;
            // decimalrem (轮 96): FromOACurrency(long) / ToOACurrency(decimal)
            // (net48 decimal.cs:190/220). Currency is the decimal scaled by
            // 10000; FromOACurrency writes the result slot (the "dec" kind),
            // ToOACurrency returns int64.
            case "FromOACurrency":
                if (ps.Length == 1 && ps[0] == 0x0A)
                    return I("il2cpp::runtime::icall_decimal_from_oa_currency", 1, true, false, false, new[] { "l" }, "dec");
                return null;
            case "ToOACurrency":
                if (ps.Length == 1 && ps[0] == 0x11)
                    return I("il2cpp::runtime::icall_decimal_to_oa_currency", 1, true, false, false, new[] { "dec" }, "l");
                return null;
            // static decimal Round(decimal[, int32[, MidpointRounding]]):
            // mode/decimals are int32 slots; the decimal is an address. The
            // runtime icall signature is icall_decimal_round(result, d,
            // decimals, mode) -- the C# 1-arg and 2-arg overloads push FEWER
            // arguments than the icall declares, so the missing trailing
            // defaults are injected as literal `0`s (decimals = 0, and
            // MidpointRounding.ToEven = 0 for mode). The 3-arg form passes
            // both through.
            case "Round":
                if (ps.Length == 1 && ps[0] == 0x11)
                    return I("il2cpp::runtime::icall_decimal_round", 1, true, false, false, new[] { "dec" }, "dec",
                        appendLiterals: new[] { "0", "0" });
                if (ps.Length == 2 && ps[0] == 0x11 && ps[1] == 0x08)
                    return I("il2cpp::runtime::icall_decimal_round", 2, true, false, false, new[] { "dec", "i" }, "dec",
                        appendLiterals: new[] { "0" });
                if (ps.Length == 2 && ps[0] == 0x11 && ps[1] == 0x11)
                    // decimalrem (轮 96): Round(decimal, MidpointRounding) --
                    // the 2-arg shape has no digits slot (decimals defaults to
                    // 0), served by icall_decimal_round_mode.
                    return I("il2cpp::runtime::icall_decimal_round_mode", 2, true, false, false, new[] { "dec", "i" }, "dec");
                if (ps.Length == 3 && ps[0] == 0x11 && ps[1] == 0x08 && ps[2] == 0x11)
                    return I("il2cpp::runtime::icall_decimal_round", 3, true, false, false, new[] { "dec", "i", "i" }, "dec");
                return null;
            // static decimal Truncate/Floor/Ceiling(decimal).
            case "Truncate":
                if (ps.Length == 1 && ps[0] == 0x11)
                    return I("il2cpp::runtime::icall_decimal_truncate", 1, true, false, false, new[] { "dec" }, "dec");
                return null;
            case "Floor":
                if (ps.Length == 1 && ps[0] == 0x11)
                    return I("il2cpp::runtime::icall_decimal_floor", 1, true, false, false, new[] { "dec" }, "dec");
                return null;
            case "Ceiling":
                if (ps.Length == 1 && ps[0] == 0x11)
                    return I("il2cpp::runtime::icall_decimal_ceiling", 1, true, false, false, new[] { "dec" }, "dec");
                return null;
            // static int32/... ToInt32/ToInt64/ToUInt32/ToUInt64(decimal):
            // truncate + range check (OverflowException). Plain int32/int64
            // value results (ResultKind "l" for the 64-bit forms).
            case "ToInt32":
                if (ps.Length == 1 && ps[0] == 0x11)
                    return I("il2cpp::runtime::icall_decimal_to_int32", 1, true, false, false, new[] { "dec" });
                return null;
            case "ToUInt32":
                if (ps.Length == 1 && ps[0] == 0x11)
                    return I("il2cpp::runtime::icall_decimal_to_uint32", 1, true, false, false, new[] { "dec" });
                return null;
            case "ToInt64":
                if (ps.Length == 1 && ps[0] == 0x11)
                    return I("il2cpp::runtime::icall_decimal_to_int64", 1, true, false, false, new[] { "dec" }, "l");
                return null;
            case "ToUInt64":
                if (ps.Length == 1 && ps[0] == 0x11)
                    return I("il2cpp::runtime::icall_decimal_to_uint64", 1, true, false, false, new[] { "dec" }, "l");
                return null;
            // .ctor(int32)/.ctor(int64)/.ctor(int32,int32,int32,bool,uint8):
            // the newobj fold's vctor path passes the value slot as the FIRST
            // argument (write-through -- NO ResultIsReceiver; the icall writes
            // the slot, exactly the Guid parse output-buffer shape). The
            // 5-arg form is the IL shape of a decimal LITERAL (1.5m).
            case ".ctor":
                // The "dec" ResultKind marker is REQUIRED (blocker A): the
                // ldloca + call ctor shape folds to an AssignStmt whose value
                // is a CallExpr, and the emitter's "dec" special case turns
                // `t = ctor(...)` into the write-through `ctor((&t), ...)`
                // (the icall takes the RESULT SLOT first -- CodeGenerator.cs
                // AssignStmt "dec" branch). Without the marker the call falls
                // to the generic path and emits `t = icall_decimal_ctor_5(...)`
                // -- a void call in an assignment (C++ error).
                //
                // INSTANCE + VOID (blocker B): a decimal `.ctor` is an IL
                // INSTANCE call -- the receiver (an ldloca ADDRESS) rides the
                // stack below the arguments. With IsInstance=true +
                // ReturnsValue=false the fold pops the receiver as args[0]
                // and takes the void-CallStmt path: the LocAddrExpr receiver
                // renders `(&loc1)` -- exactly the icall's Il2CppDecimal* out
                // slot (no extra CodeGenerator addressing needed), the slot
                // gets DECLARED via the call-args-LocAddrExpr rule + typed by
                // ValueTypeCtorOwnerCpp, and the ctor pushes NOTHING (correct
                // IL stack semantics -- the value lands in the slot, the fold
                // no longer leaks a dangling LocAddrExpr receiver). The NEWOBJ
                // shape still routes through the vctor_ path (ResultIsReceiver
                // false -- the icall writes the slot), which consults neither
                // IsInstance nor ReturnsValue, so both shapes stay correct.
                if (ps.Length == 1 && ps[0] == 0x08)
                    return I("il2cpp::runtime::icall_decimal_ctor_int32", 1, false, false, true, null, "dec");
                if (ps.Length == 1 && ps[0] == 0x0A)
                    return I("il2cpp::runtime::icall_decimal_ctor_int64", 1, false, false, true, null, "dec");
                if (ps.Length == 1 && ps[0] == 0x09)
                    return I("il2cpp::runtime::icall_decimal_ctor_uint32", 1, false, false, true, null, "dec");
                if (ps.Length == 1 && ps[0] == 0x0B)
                    return I("il2cpp::runtime::icall_decimal_ctor_uint64", 1, false, false, true, null, "dec");
                if (ps.Length == 5)
                    return I("il2cpp::runtime::icall_decimal_ctor_5", 5, false, false, true, null, "dec");
                // 轮 127: Decimal(int[] bits) -- the four-word ctor. The argument
                // is an int32[] VALUE (a managed array object); the runtime reads
                // the four words. net48 validates null/length/flags and copies
                // the image, so the whole array rides one slot (no deref cast).
                if (ps.Length == 1 && ps[0] == 0x1D)
                    return I("il2cpp::runtime::icall_decimal_ctor_bits", 1, false, false, true,
                        new[] { "r:il2cpp::Il2CppArray*" }, "dec");
                if (ps.Length == 1 && ps[0] == 0x0C)
                    return I("il2cpp::runtime::icall_decimal_ctor_float", 1, false, false, true, new[] { "" }, "dec");
                if (ps.Length == 1 && ps[0] == 0x0D)
                    return I("il2cpp::runtime::icall_decimal_ctor_double", 1, false, false, true, new[] { "" }, "dec");
                return null;
            // ToDouble/ToSingle -- the VarR4/R8FromDec conversions (the
            // netcore21+ audit closure; decimal.cpp exact decomposition).
            case "ToDouble":
                if (ps.Length == 1 && ps[0] == 0x11)
                    return I("il2cpp::runtime::icall_decimal_to_double", 1, true, false, true, new[] { "dec" }, "d");
                return null;
            case "ToSingle":
                if (ps.Length == 1 && ps[0] == 0x11)
                    // float rides the double carrier (the M-stage
                    // float-in-double convention; no separate "f" kind).
                    return I("il2cpp::runtime::icall_decimal_to_float", 1, true, false, true, new[] { "dec" }, "d");
                return null;
            // P6: Decimal.FCallToInt32 (stub).
            case "FCallToInt32": return I("il2cpp::runtime::icall_decimal_fcall_to_int32", 1, true, false, false, new[] { "" });
            // FCall in-place arithmetic family (net48 internals called by the
            // BCL op_/named wrappers): mutate d1 in place (callers read back
            // arg0). Overflowed twins share the core (overflow throws).
            case "FCallAddSub":
                if (count == 3 && ps[0] == 0x11 && ps[1] == 0x11)
                    return I("il2cpp::runtime::icall_decimal_fcall_addsub", 3, false, false, false, new[] { "", "", "i" });
                return null;
            case "FCallAddSubOverflowed":
                if (count == 4 && ps[0] == 0x11 && ps[1] == 0x11)
                    return I("il2cpp::runtime::icall_decimal_fcall_addsub", 4, false, false, false, new[] { "", "", "i", "drop" });
                return null;
            case "FCallMultiply":
                if (count == 2 && ps[0] == 0x11 && ps[1] == 0x11)
                    return I("il2cpp::runtime::icall_decimal_fcall_multiply", 2, false, false, false, new[] { "", "" });
                return null;
            case "FCallMultiplyOverflowed":
                if (count == 3 && ps[0] == 0x11 && ps[1] == 0x11)
                    return I("il2cpp::runtime::icall_decimal_fcall_multiply", 3, false, false, false, new[] { "", "", "drop" });
                return null;
            case "FCallDivide":
                if (count == 2 && ps[0] == 0x11 && ps[1] == 0x11)
                    return I("il2cpp::runtime::icall_decimal_fcall_divide", 2, false, false, false, new[] { "", "" });
                return null;
            case "FCallDivideOverflowed":
                if (count == 3 && ps[0] == 0x11 && ps[1] == 0x11)
                    return I("il2cpp::runtime::icall_decimal_fcall_divide", 3, false, false, false, new[] { "", "", "drop" });
                return null;
            default: return null;
        }
    }
}
