#pragma once
//------------------------------------------------------------------------------
// il2cpp_parse.h -- .NET TryParse-family icalls (parse.cpp).
//
// The transpiler maps the BCL TryParse entry points (Int32.TryParse,
// Int64.TryParse, Double.TryParse, Boolean.TryParse, Byte.TryParse and the
// Convert.ToInt32(string, fromBase) style parse) to these runtime helpers:
//
//   icall_try_parse_<type>
//
// SEMANTIC BASELINE: .NET Framework 4.8 (net48) -- the project's reference
// baseline for behaviour. These icalls implement the *TryParse* contract:
//   * SUCCESS: the out parameter is written and the return value is 1.
//   * FAILURE (null text, empty, malformed, out of range): the return value
//     is 0 and the out parameter is LEFT UNTOUCHED -- .NET TryParse leaves
//     the out variable at its previous value on failure.
//   * THESE FUNCTIONS NEVER THROW. There is no try/catch around the Parse
//     icalls: the parsing is implemented from scratch, error-path first, so
//     the no-throw property is structural, not defensive.
//
// OUT PARAMETER CONVENTION (all functions):
//   * 'result' must be non-null; a null out pointer yields 0 without
//     writing anything (defensive: generated code always passes a real
//     slot, but the contract is total).
//   * 's' arrives as a generic Il2CppObject* (the transpiler's object
//     slot type). A null object is a failure -> 0. Non-null objects are
//     always System.String instances (C# overload resolution guarantees
//     it); the payload is read through the string layout directly.
//
// PARSING RULES (identical to the throwing Parse family in il2cpp_format.h,
// so TryParse and Parse agree on what is valid):
//   * int32/int64/byte (base 10): leading/trailing ASCII whitespace
//     (0x09-0x0D, 0x20), optional '+'/'-' sign, decimal digits; leading
//     zeros are allowed; out-of-range magnitude -> failure.
//   * double: leading/trailing ASCII whitespace, then either the exact
//     special words "NaN"/U+221E/-U+221E (U+221E -- the zh-CN NumberFormatInfo
//     infinity symbols), or a decimal literal with optional sign, fraction
//     and e/E exponent. The ASCII words "Infinity"/"-Infinity" are
//     REJECTED: net48 reads the special words from the culture's
//     NumberFormatInfo (zh-CN's PositiveInfinitySymbol is U+221E, so net48
//     TryParse/Parse throw FormatException on the ASCII "Infinity" text).
//     Magnitude beyond double.MaxValue -> failure (net48 TryParse returns
//     false; Parse throws OverflowException). Underflow -> 0.0 success.
//   * bool: leading/trailing ASCII whitespace, then the exact words
//     "true"/"false" in ANY case (OrdinalIgnoreCase); anything else fails.
//   * fromBase (2/8/10/16): digits valid in that base ('a'-'f'/'A'-'F' for
//     16), no "0b" prefixes (and "0x" only for radix 16, see below).
//     EMPIRICALLY (net48 reference run of
//     Convert.ToInt32(string, fromBase), which passes ParseNumbers.
//     StringToInt IsTight|NoSpace):
//       - NO whitespace is accepted for ANY radix (" 42 " fails).
//       - A leading '+' is accepted for EVERY radix (skipped, no sign
//         effect); a leading '-' is accepted ONLY for radix 10 ("-42" ok;
//         radix 2/8/16 reject '-' with ArgumentException, which the
//         TryParse contract turns into failure -> 0).
//       - radix 16 strips a "0x"/"0X" prefix ("0x10",16 -> 16); no other
//         radix accepts the prefix, and "0x" with no digits fails.
//       - radix 10 range-checks against int32 ("2147483648" fails).
//       - radix 2/8/16 accumulate in uint32 with WRAPAROUND up to a hard
//         32-bit cap: "80000000",16 -> INT32_MIN, "FFFFFFFF",16 -> -1
//         (both wrap within uint32), while "100000000",16 and 11 octal
//         digits -> OverflowException on net48 -> TryParse failure.
//     RADIX CONTRACT (measured against a real net48 CLR): the legal fromBase
//     set is EXACTLY {2, 8, 10, 16}. Every other base -- 1, 3, 17, 36, 37,
//     negative, ... -- throws ArgumentException, and the radix is checked
//     BEFORE the text (Convert.ToInt32(null, 3) throws, while
//     Convert.ToInt32(null, 2/8/10/16) returns 0). This is NOT a "2..36
//     range" and an invalid base NEVER returns 0.
//
//   Measured group-separator contract (see il2cpp_parse_styles.h): the
//   double text grammar takes its group and decimal separators from the
//   provider's NumberFormatInfo and allows thousands by default, so on this
//   host double.Parse("1,000") == 1000 -- the old "no group separators"
//   claim was false. The INTEGER parsers in this file intentionally do NOT
//   take group separators: net48 int.Parse rejects them in every culture
//   (measured: invariant, de-DE, fr-FR all FormatException).
//------------------------------------------------------------------------------

#include "il2cpp_string.h"

#include <cstdint>

namespace il2cpp { namespace runtime {

// Int32.TryParse: 1 + value on success; 0 on failure (no throw).
int32_t icall_try_parse_int32(Il2CppObject* s, int32_t* result);

// Int64.TryParse: 1 + value on success; 0 on failure (no throw).
int32_t icall_try_parse_int64(Il2CppObject* s, int64_t* result);

// Double.TryParse: 1 + value on success (incl. "NaN" and the zh-CN U+221E
// infinity symbols; ASCII "Infinity"/"-Infinity" are rejected per net48
// culture semantics); 0 on failure (no throw).
int32_t icall_try_parse_double(Il2CppObject* s, double* result);

// Boolean.TryParse: 1 + 1/0 ("true"/"false", case-insensitive) on success;
// 0 on failure (no throw).
int32_t icall_try_parse_bool(Il2CppObject* s, int32_t* result);

// Byte.TryParse: 1 + value in [0, 255] on success; 0 on failure (no throw).
int32_t icall_try_parse_byte(Il2CppObject* s, int32_t* result);

// Convert.ToInt32(string, fromBase) style parse for base 2/8/10/16: 1 +
// value on success; 0 on failure. An invalid fromBase THROWS
// ArgumentException (see the header; the radix is checked before the text).
int32_t icall_try_parse_int32_base(Il2CppObject* s, int32_t fromBase, int32_t* result);

//-----------------------------------------------------------------------------
// Narrow-integer NumberStyles-aware parse (numparse, 轮 100).
//
// net48 contract (measured; .opencode/tmp/oracle_num):
//   Parse(string, NumberStyles, IFormatProvider):
//       null -> ArgumentNullException; malformed -> FormatException;
//       out of range -> OverflowException; undefined bits -> ArgumentException.
//   Parse(string, IFormatProvider): the default styles are NumberStyles.Integer.
//   HexNumber accepts NO sign and reads the raw magnitude into the narrow
//       two's-complement cell (byte "FF" == 255, short "FFFF" == -1).
//   TryParse shapes never throw for bad TEXT (failure -> 0, out zeroed).
//-----------------------------------------------------------------------------

// int32.Parse(string, NumberStyles, IFormatProvider).
int32_t icall_string_parse_int32_styles(Il2CppObject* s, int32_t styles);

// int32.Parse(string, IFormatProvider) -- the net48 default styles.
int32_t icall_string_parse_int32_provider(Il2CppObject* s);

// int64.Parse(string, NumberStyles, IFormatProvider).
int64_t icall_string_parse_int64_styles(Il2CppObject* s, int32_t styles);

// int64.Parse(string, IFormatProvider) -- the net48 default styles.
int64_t icall_string_parse_int64_provider(Il2CppObject* s);

// uint64.Parse(string, NumberStyles, IFormatProvider) / (string,
// IFormatProvider): the unsigned range check is [0, UINT64_MAX]; a NEGATIVE
// text throws OverflowException (net48 measured).
uint64_t icall_string_parse_uint64_styles(Il2CppObject* s, int32_t styles);
uint64_t icall_string_parse_uint64_provider(Il2CppObject* s);

// int32.TryParse(string, NumberStyles, IFormatProvider, out int32): no-throw.
int32_t icall_try_parse_int32_styles(Il2CppObject* s, int32_t styles, int32_t* result);

// int64.TryParse(string, NumberStyles, IFormatProvider, out int64): no-throw.
int32_t icall_try_parse_int64_styles(Il2CppObject* s, int32_t styles, int64_t* result);

// The six narrow primitives (sbyte, byte, int16, uint16, uint32, uint64) share
// one table-driven parse: kind selects the range, isTry selects the contract.
// The value crosses the ABI as int64_t.
int64_t icall_narrow_parse_styles(Il2CppObject* s, int32_t styles, int32_t kind, int32_t isTry);

// The narrow TryParse(string, out T) / (string, IFormatProvider, out T) shapes
// use the default NumberStyles.Integer grammar.
int32_t icall_narrow_try_parse_default(Il2CppObject* s, int64_t* result, int32_t kind);

// Same, with the NATIVE 32-bit out slot (every narrow kind except UInt64).
int32_t icall_narrow_try_parse_default_i4(Il2CppObject* s, int32_t* result, int32_t kind);
int32_t icall_narrow_try_parse_styles_i4(Il2CppObject* s, int32_t styles, int32_t* result, int32_t kind);

// The narrow TryParse(string, NumberStyles, IFormatProvider, out T) shapes.
int32_t icall_narrow_try_parse_styles(Il2CppObject* s, int32_t styles, int64_t* result, int32_t kind);

// GetTypeCode constants (net48 mscorlib/system/typecode.cs). kind:
// 0 SByte, 1 Byte, 2 Int16, 3 UInt16, 4 Int32, 5 UInt32, 6 Int64, 7 UInt64,
// 8 Single, 9 Double, 10 Boolean, 11 Char, 12 String, else Object.
int32_t icall_type_code_of_kind(int32_t kind);

// Double/Single ordering operators (numparse, 轮 100). The float variants
// read the 32-bit pattern out of the double carrier (float-in-double model).
bool il2cpp_double_op_equality(double a, double b);
bool il2cpp_double_op_inequality(double a, double b);
bool il2cpp_double_op_less_than(double a, double b);
bool il2cpp_double_op_greater_than(double a, double b);
bool il2cpp_double_op_less_than_or_equal(double a, double b);
bool il2cpp_double_op_greater_than_or_equal(double a, double b);
bool il2cpp_single_op_equality(double a, double b);
bool il2cpp_single_op_inequality(double a, double b);
bool il2cpp_single_op_less_than(double a, double b);
bool il2cpp_single_op_greater_than(double a, double b);
bool il2cpp_single_op_less_than_or_equal(double a, double b);
bool il2cpp_single_op_greater_than_or_equal(double a, double b);

}} // namespace il2cpp::runtime

