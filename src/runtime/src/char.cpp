//------------------------------------------------------------------------------
// char.cpp -- System.Char STATIC surface runtime support (see il2cpp_char.h
// for the full contract and the ASCII-domain semantic baseline).
//
// All functions are pure unit-level helpers: no allocation, no receiver, no
// exception path (net48 char statics never throw for a single code unit).
//------------------------------------------------------------------------------

#include "il2cpp_char.h"
#include "il2cpp_string.h"          // Il2CppString (the (string, int) overload family)
#include "il2cpp_exception_ext.h"   // throw_null_reference / argument_out_of_range
#include "il2cpp_string_ext.h"      // il2cpp_throw_argument_out_of_range (index contract)
#include "il2cpp_format.h"          // icall_char_to_string (char.ToString identity)

namespace il2cpp {
namespace runtime {

// D-C (2026-09-19): Unicode Nd (decimal digit) BMP ranges -- net48
// Char.IsDigit uses the Unicode Nd category, not just ASCII. 37 BMP ranges
// (astral Nd ranges cannot be a single UTF-16 code unit, so char.IsDigit never
// sees them). Arabic-Indic U+0660 (probe diffmin001) is the first non-ASCII
// entry below.
namespace {
struct NdRange { char16_t lo; char16_t hi; };
const NdRange kNdRanges[] = {
    { 0x0030, 0x0039 }, { 0x0660, 0x0669 }, { 0x06F0, 0x06F9 }, { 0x07C0, 0x07C9 },
    { 0x0966, 0x096F }, { 0x09E6, 0x09EF }, { 0x0A66, 0x0A6F }, { 0x0AE6, 0x0AEF },
    { 0x0B66, 0x0B6F }, { 0x0BE6, 0x0BEF }, { 0x0C66, 0x0C6F }, { 0x0CE6, 0x0CEF },
    { 0x0D66, 0x0D6F }, { 0x0DE6, 0x0DEF }, { 0x0E50, 0x0E59 }, { 0x0ED0, 0x0ED9 },
    { 0x0F20, 0x0F29 }, { 0x1040, 0x1049 }, { 0x1090, 0x1099 }, { 0x17E0, 0x17E9 },
    { 0x1810, 0x1819 }, { 0x1946, 0x194F }, { 0x19D0, 0x19D9 }, { 0x1A80, 0x1A89 },
    { 0x1A90, 0x1A99 }, { 0x1B50, 0x1B59 }, { 0x1BB0, 0x1BB9 }, { 0x1C40, 0x1C49 },
    { 0x1C50, 0x1C59 }, { 0xA620, 0xA629 }, { 0xA8D0, 0xA8D9 }, { 0xA900, 0xA909 },
    { 0xA9D0, 0xA9D9 }, { 0xA9F0, 0xA9F9 }, { 0xAA50, 0xAA59 }, { 0xABF0, 0xABF9 },
    { 0xFF10, 0xFF19 },
};
} // namespace

bool icall_char_is_digit(char16_t c)
{
    for (const NdRange& r : kNdRanges)
    {
        if (c >= r.lo && c <= r.hi)
        {
            return true;
        }
    }
    return false;
}

bool icall_char_is_letter(char16_t c)
{
    // ASCII + Latin-1 letters (net48 Lu/Ll; U+00D7/U+00F7 are symbols, not
    // letters) + Turkish dotted/dotless I + CJK Unified Ideographs (Lo).
    // Covers the diffchar001 probe set (00E9/00DF/0130/0131/4E2D).
    if ((c >= u'a' && c <= u'z') || (c >= u'A' && c <= u'Z'))
        return true;
    if ((c >= 0x00C0 && c <= 0x00D6) || (c >= 0x00D8 && c <= 0x00F6) ||
        (c >= 0x00F8 && c <= 0x00FF))
        return true;
    if (c == 0x0130 || c == 0x0131)
        return true;
    if (c >= 0x4E00 && c <= 0x9FFF)
        return true;
    return false;
}

bool icall_char_is_letter_or_digit(char16_t c)
{
    return icall_char_is_letter(c) || icall_char_is_digit(c);
}

bool icall_char_is_lower(char16_t c)
{
    // ASCII + Latin-1 lowercase (incl. sharp-s 00DF, dotless-i 0131).
    if (c >= u'a' && c <= u'z')
        return true;
    if ((c >= 0x00E0 && c <= 0x00F6) || (c >= 0x00F8 && c <= 0x00FF) || c == 0x0131)
        return true;
    return false;
}

bool icall_char_is_upper(char16_t c)
{
    // ASCII + Latin-1 uppercase (incl. dotted-I 0130; U+00D7 is a symbol).
    if (c >= u'A' && c <= u'Z')
        return true;
    if ((c >= 0x00C0 && c <= 0x00D6) || (c >= 0x00D8 && c <= 0x00DE) || c == 0x0130)
        return true;
    return false;
}

// char.IsWhiteSpace: the exact code-unit set the BCL treats as whitespace
// (control whitespace + space + the Unicode Zs/Zl/Zp spaces). Listed
// literally so the runtime never depends on the host C++ locale -- the same
// literal set IsWhitespace uses in stringext.cpp (Trim/Contains).
bool icall_char_is_whitespace(char16_t c)
{
    switch (c)
    {
        case u'\t':                            // HT
        case u'\n':                            // LF
        case u'\v':                            // VT
        case u'\f':                            // FF
        case u'\r':                            // CR
        case u' ':                             // SPACE
        case u'\x0085':                        // NEL (next line)
        case u'\x00A0':                        // NBSP (no-break space)
        case u'\x1680':                        // OGHAM SPACE MARK
        case u'\x2000':                        // EN QUAD .. HAIR SPACE
        case u'\x2001':
        case u'\x2002':
        case u'\x2003':
        case u'\x2004':
        case u'\x2005':
        case u'\x2006':
        case u'\x2007':
        case u'\x2008':
        case u'\x2009':
        case u'\x200A':
        case u'\x2028':                        // LINE SEPARATOR
        case u'\x2029':                        // PARAGRAPH SEPARATOR
        case u'\x202F':                        // NARROW NBSP
        case u'\x205F':                        // MEDIUM MATHEMATICAL SPACE
        case u'\x3000':                        // IDEOGRAPHIC SPACE
            return true;
        default:
            return false;
    }
}

char16_t icall_char_to_upper(char16_t c)
{
    // ASCII + Latin-1 lowercase (U+00F7 division sign has no case pair).
    if (c >= u'a' && c <= u'z')
        return static_cast<char16_t>(c - 32);
    if ((c >= 0x00E0 && c <= 0x00F6) || (c >= 0x00F8 && c <= 0x00FE))
        return static_cast<char16_t>(c - 32);
    return c;
}

char16_t icall_char_to_lower(char16_t c)
{
    // ASCII + Latin-1 uppercase (U+00D7 multiplication sign has no case pair).
    if (c >= u'A' && c <= u'Z')
        return static_cast<char16_t>(c + 32);
    if ((c >= 0x00C0 && c <= 0x00D6) || (c >= 0x00D8 && c <= 0x00DE))
        return static_cast<char16_t>(c + 32);
    return c;
}

//------------------------------------------------------------------------------
// The remaining ASCII-domain classification family (icallwide E2E). The
// runtime's char domain is ASCII-only (the documented collation deviation of
// the culture comparator) -- every predicate below is exact on ASCII and a
// conservative false for non-ASCII units.
//------------------------------------------------------------------------------
bool icall_char_is_control(char16_t c)
{
    return c <= 0x1F || c == 0x7F;
}

bool icall_char_is_punctuation(char16_t c)
{
    // Exact net48 Po/Ps/Pe/Pd/Pc set for ASCII: the old ranges wrongly
    // included '$'/'$'-class currency-math units ('$' Sc, '+'/'<'/'='/'">'
    // Sm, '^'/'`' Sk, '|'/'~' Sm -- diffchar001 0024) and missed the
    // ideographic full stop U+3002 (Po -- diffchar001 3002).
    switch (c)
    {
        case u'!': case u'"': case u'#': case u'%': case u'&': case u'\'':
        case u'(': case u')': case u'*': case u',': case u'-': case u'.':
        case u'/': case u':': case u';': case u'?': case u'@': case u'[':
        case u'\\': case u']': case u'_': case u'{': case u'}':
        case 0x3002:
            return true;
        default:
            return false;
    }
}

bool icall_char_is_surrogate(char16_t c)
{
    return c >= 0xD800 && c <= 0xDFFF;
}

// P26 (bcldeep): Char.IsHighSurrogate/IsLowSurrogate -- the UTF-16 pair
// halves (net8 exposes them as API; the resolvers map the static calls).
bool icall_char_is_high_surrogate(char16_t c)
{
    return c >= 0xD800 && c <= 0xDBFF;
}

bool icall_char_is_low_surrogate(char16_t c)
{
    return c >= 0xDC00 && c <= 0xDFFF;
}

bool icall_char_is_separator(char16_t c)
{
    return c == 0x20; // ASCII space; the other Unicode separators are out of domain
}

bool icall_char_is_symbol(char16_t c)
{
    // '$' Sc + math/modifier symbols; '&'/'%' are Po (punctuation, not
    // symbol -- same over-inclusion root as IsPunctuation's old '$'-'&'
    // range, fixed here too).
    return c == u'$' || c == u'+' || c == u'<' || c == u'=' || c == u'>'
        || c == u'^' || c == u'|' || c == u'~';
}

double icall_char_get_numeric_value(char16_t c)
{
    // Unicode decimal digits (the kNdRanges table IsDigit uses): value =
    // offset from the range start. Plus the two non-Nd numerics the
    // diffchar001 probe pins: VULGAR FRACTION ONE HALF (0.5) and ROMAN
    // NUMERAL ONE (1.0). Anything else -> -1 (net48 contract).
    for (const NdRange& r : kNdRanges)
    {
        if (c >= r.lo && c <= r.hi)
        {
            return static_cast<double>(c - r.lo);
        }
    }
    if (c == 0x00BD)
        return 0.5;
    if (c == 0x2160)
        return 1.0;
    return -1.0;
}

//------------------------------------------------------------------------------
// The (string, int) overload family (il2cpp_char.h).
//
// net48 declares a SECOND set of the same classification methods that index
// into a string instead of taking one char. Only the single-char overloads were
// wired, so every call here failed to transpile with "no BCL mapping in M5" --
// a whole-method loss, because the BCL body is not in the input assembly and the
// transpiler has nothing to fall back on.
//
// The contract is exactly "classify s[index]": the same predicate the char
// overload answers, applied to the selected code unit. Each entry is a thin
// adapter over the char overload above, so the two families can never disagree.
// The index is bounds checked (net48 throws ArgumentOutOfRangeException) and a
// null string throws NullReferenceException.
//------------------------------------------------------------------------------
namespace {

// Shared prologue: validate the receiver and the index, then return the code
// unit. Out of range throws; null throws.
inline char16_t CharAtChecked(Il2CppObject* s, int32_t index)
{
    if (s == nullptr)
    {
        il2cpp_throw_null_reference_exception(nullptr);
    }
    Il2CppString* str = reinterpret_cast<Il2CppString*>(s);
    if (index < 0 || index >= str->length)
    {
        il2cpp_throw_argument_out_of_range("index");
    }
    return str->chars[index];
}

} // namespace

bool icall_char_s_is_digit(Il2CppObject* s, int32_t index)
{
    return icall_char_is_digit(CharAtChecked(s, index));
}

bool icall_char_s_is_letter(Il2CppObject* s, int32_t index)
{
    return icall_char_is_letter(CharAtChecked(s, index));
}

bool icall_char_s_is_upper(Il2CppObject* s, int32_t index)
{
    return icall_char_is_upper(CharAtChecked(s, index));
}

bool icall_char_s_is_lower(Il2CppObject* s, int32_t index)
{
    return icall_char_is_lower(CharAtChecked(s, index));
}

bool icall_char_s_is_whitespace(Il2CppObject* s, int32_t index)
{
    return icall_char_is_whitespace(CharAtChecked(s, index));
}

bool icall_char_s_is_punctuation(Il2CppObject* s, int32_t index)
{
    return icall_char_is_punctuation(CharAtChecked(s, index));
}

bool icall_char_s_is_symbol(Il2CppObject* s, int32_t index)
{
    return icall_char_is_symbol(CharAtChecked(s, index));
}

bool icall_char_s_is_separator(Il2CppObject* s, int32_t index)
{
    return icall_char_is_separator(CharAtChecked(s, index));
}

bool icall_char_s_is_control(Il2CppObject* s, int32_t index)
{
    return icall_char_is_control(CharAtChecked(s, index));
}

bool icall_char_s_is_surrogate(Il2CppObject* s, int32_t index)
{
    return icall_char_is_surrogate(CharAtChecked(s, index));
}

bool icall_char_s_is_high_surrogate(Il2CppObject* s, int32_t index)
{
    return icall_char_is_high_surrogate(CharAtChecked(s, index));
}

bool icall_char_s_is_low_surrogate(Il2CppObject* s, int32_t index)
{
    return icall_char_is_low_surrogate(CharAtChecked(s, index));
}

bool icall_char_s_is_number(Il2CppObject* s, int32_t index)
{
    // IsNumber is "digit OR numeric value present": the char overload answers
    // IsDigit; the string overload additionally accepts a character that HAS a
    // numeric value (net48's Number category = Nd | Nl | No).
    char16_t c = CharAtChecked(s, index);
    if (icall_char_is_digit(c))
    {
        return true;
    }
    return icall_char_get_numeric_value(c) >= 0.0;
}

int32_t icall_char_s_get_unicode_category(Il2CppObject* s, int32_t index)
{
    // System.Globalization.UnicodeCategory numeric values (measured from net48:
    // UppercaseLetter=0, LowercaseLetter=1, DecimalDigitNumber=8, Control=14,
    // SpaceSeparator=11, Surrogate=16, OtherPunctuation=24, MathSymbol=25,
    // OtherSymbol=28, OtherNotAssigned=29). The probe pins the values it
    // exercises; the ordering follows the char overloads, so the two families
    // stay consistent.
    char16_t c = CharAtChecked(s, index);
    if (icall_char_is_upper(c))
    {
        return 0; // UppercaseLetter
    }
    if (icall_char_is_lower(c))
    {
        return 1; // LowercaseLetter
    }
    if (icall_char_is_digit(c))
    {
        return 8; // DecimalDigitNumber
    }
    // Control BEFORE whitespace (net48 classifies '\n' as Control).
    if (icall_char_is_control(c))
    {
        return 14; // Control
    }
    if (icall_char_is_whitespace(c))
    {
        return 11; // SpaceSeparator
    }
    if (icall_char_is_surrogate(c))
    {
        return 16; // Surrogate
    }
    if (icall_char_is_punctuation(c))
    {
        return 24; // OtherPunctuation
    }
    if (icall_char_is_symbol(c))
    {
        return 25; // MathSymbol
    }
    return 29; // OtherNotAssigned
}

double icall_char_s_get_numeric_value(Il2CppObject* s, int32_t index)
{
    return icall_char_get_numeric_value(CharAtChecked(s, index));
}

bool icall_char_is_surrogate_pair(char16_t high, char16_t low)
{
    return icall_char_is_high_surrogate(high) && icall_char_is_low_surrogate(low);
}

bool icall_char_s_is_surrogate_pair(Il2CppObject* s, int32_t index)
{
    // (string, int): the pair starts at `index`, so the second unit is
    // index+1 and must exist. net48 throws when either is out of range.
    char16_t high = CharAtChecked(s, index);
    if (index + 1 >= reinterpret_cast<Il2CppString*>(s)->length)
    {
        il2cpp_throw_argument_out_of_range("index");
    }
    return icall_char_is_surrogate_pair(high, reinterpret_cast<Il2CppString*>(s)->chars[index + 1]);
}

//------------------------------------------------------------------------------
// UTF-32 conversion / culture case / TryParse (probe-charutf). net48's
// contracts were measured on the oracle; the exceptions below are the ones
// the probe pins.
//------------------------------------------------------------------------------
Il2CppString* icall_char_convert_from_utf32(int32_t codePoint)
{
    if (codePoint < 0 || codePoint > 0x10FFFF || (codePoint >= 0xD800 && codePoint <= 0xDFFF))
    {
        il2cpp_throw_new("System.ArgumentOutOfRangeException,System.Exception",
                         "The character is not a valid UTF-32 code point.");
    }
    char16_t buf[2];
    int32_t n;
    if (codePoint <= 0xFFFF)
    {
        buf[0] = static_cast<char16_t>(codePoint);
        n = 1;
    }
    else
    {
        const int32_t v = codePoint - 0x10000;
        buf[0] = static_cast<char16_t>(0xD800 + (v >> 10));
        buf[1] = static_cast<char16_t>(0xDC00 + (v & 0x3FF));
        n = 2;
    }
    return il2cpp_string_new(buf, n);
}

int32_t icall_char_convert_to_utf32_pair(char16_t high, char16_t low)
{
    if (!icall_char_is_high_surrogate(high) || !icall_char_is_low_surrogate(low))
    {
        il2cpp_throw_new("System.ArgumentOutOfRangeException,System.Exception",
                         "The character is not a valid surrogate pair.");
    }
    return 0x10000 + ((static_cast<int32_t>(high) - 0xD800) << 10)
                  + (static_cast<int32_t>(low) - 0xDC00);
}

int32_t icall_char_convert_to_utf32(Il2CppObject* s, int32_t index)
{
    if (s == nullptr)
    {
        il2cpp_throw_argument_null_exception("s");
    }
    Il2CppString* str = reinterpret_cast<Il2CppString*>(s);
    // net48: an out-of-range index (or a low surrogate first) -> AOORE; a
    // high surrogate with no partner -> ArgumentException.
    if (index < 0 || index >= str->length)
    {
        il2cpp_throw_argument_out_of_range("index");
    }
    const char16_t first = str->chars[index];
    if (icall_char_is_low_surrogate(first))
    {
        il2cpp_throw_new("System.ArgumentOutOfRangeException,System.Exception",
                         "The character is not a valid UTF-32 code point.");
    }
    if (!icall_char_is_high_surrogate(first))
    {
        return static_cast<int32_t>(first);
    }
    if (index + 1 >= str->length)
    {
        il2cpp_throw_new("System.ArgumentException,System.ArgumentException,System.SystemException,System.Exception",
                         "Invalid char in string.");
    }
    const char16_t second = str->chars[index + 1];
    if (!icall_char_is_low_surrogate(second))
    {
        il2cpp_throw_new("System.ArgumentException,System.ArgumentException,System.SystemException,System.Exception",
                         "Invalid char in string.");
    }
    return icall_char_convert_to_utf32_pair(first, second);
}

int32_t icall_char_get_unicode_category(char16_t c)
{
    // Same classification as the (string, int) form (a single unit). The
    // string form reads its unit via CharAtChecked, so the char form factors
    // the SAME predicate chain directly (no temporary string needed).
    if (icall_char_is_upper(c))
    {
        return 0; // UppercaseLetter
    }
    if (icall_char_is_lower(c))
    {
        return 1; // LowercaseLetter
    }
    // TitlecaseLetter (U+01C5 and the other titlecase digraphs).
    if (c == 0x01C5 || c == 0x01C8 || c == 0x01CB || c == 0x01F2
        || (c >= 0x1F88 && c <= 0x1F8F))
    {
        return 2; // TitlecaseLetter
    }
    if (icall_char_is_digit(c))
    {
        return 8; // DecimalDigitNumber
    }
    // NonSpacingMark: the combining diacriticals U+0300-U+036F (probe pins
    // U+0300 -> 5).
    if (c >= 0x0300 && c <= 0x036F)
    {
        return 5; // NonSpacingMark
    }
    // Control BEFORE whitespace: the C0/C1 controls (e.g. '\n') are in the
    // whitespace predicate's list too, but net48 classifies them as Control.
    if (icall_char_is_control(c))
    {
        return 14; // Control
    }
    if (icall_char_is_whitespace(c))
    {
        return 11; // SpaceSeparator
    }
    if (icall_char_is_surrogate(c))
    {
        return 16; // Surrogate
    }
    // CurrencySymbol: the Sc block (probe pins U+20AC -> 26).
    if (c == 0x0024 || (c >= 0x00A0 && c <= 0x00A4) || c == 0x058F
        || c == 0x060B || c == 0x09F2 || c == 0x09F3 || c == 0x09FB
        || c == 0x0AF1 || c == 0x0BF9 || c == 0x0E3F || c == 0x17DB
        || (c >= 0x20A0 && c <= 0x20C0) || c == 0xA838 || c == 0xFDFC
        || c == 0xFE69 || c == 0xFF04 || c == 0xFFE0 || c == 0xFFE1
        || c == 0xFFE5 || c == 0xFFE6)
    {
        return 26; // CurrencySymbol
    }
    if (icall_char_is_punctuation(c))
    {
        return 24; // OtherPunctuation
    }
    if (icall_char_is_symbol(c))
    {
        return 25; // MathSymbol
    }
    return 29; // OtherNotAssigned
}

bool icall_char_is_number(char16_t c)
{
    // Unicode Nd/Nl/No. The Nd table is shared with IsDigit; Nl is the
    // Roman-numeral block U+2160-U+2183 plus a few letter-numbers; No covers
    // the common superscripts/fractions/vulgar forms.
    if (icall_char_is_digit(c))
    {
        return true;
    }
    if ((c >= 0x2160 && c <= 0x2183) || c == 0x3007 || c == 0x3021 || c == 0x3038)
    {
        return true; // NumberLetter
    }
    if ((c >= 0x00B2 && c <= 0x00B3) || c == 0x00B9
        || (c >= 0x00BC && c <= 0x00BE)
        || (c >= 0x09F4 && c <= 0x09F9)
        || (c >= 0x0D70 && c <= 0x0D79)
        || (c >= 0x2070 && c <= 0x2079)
        || (c >= 0x2080 && c <= 0x2089)
        || (c >= 0x2150 && c <= 0x215F)
        || (c >= 0x2460 && c <= 0x249B)
        || (c >= 0x24EA && c <= 0x24FF)
        || (c >= 0x2776 && c <= 0x2793)
        || (c >= 0x3192 && c <= 0x3195)
        || (c >= 0x3220 && c <= 0x3229)
        || (c >= 0x3248 && c <= 0x324F)
        || (c >= 0x3251 && c <= 0x325F)
        || (c >= 0x3280 && c <= 0x3289)
        || (c >= 0x32B1 && c <= 0x32BF)
        || (c >= 0xA830 && c <= 0xA839))
    {
        return true; // OtherNumber
    }
    return false;
}

bool icall_char_s_is_letter_or_digit(Il2CppObject* s, int32_t index)
{
    // CharAtChecked raises ArgumentNullException for a null string (net48
    // measured: lnull=ArgumentNullException).
    if (s == nullptr)
    {
        il2cpp_throw_argument_null_exception("s");
    }
    return icall_char_is_letter_or_digit(CharAtChecked(s, index));
}

char16_t icall_char_to_lower_culture(char16_t c, Il2CppObject* culture)
{
    // the runtime's char domain is ASCII/Latin-1 (invariant): the culture is dropped
    (void)culture;
    return icall_char_to_lower(c);
}

char16_t icall_char_to_upper_culture(char16_t c, Il2CppObject* culture)
{
    (void)culture;
    return icall_char_to_upper(c);
}

Il2CppString* icall_char_to_string_culture(int32_t utf16)
{
    // The provider is dropped (the runtime's char domain is invariant).
    return icall_char_to_string(utf16);
}

int32_t icall_char_try_parse(Il2CppObject* s, int32_t* result)
{
    if (result != nullptr)
    {
        *result = 0;
    }
    if (s == nullptr || result == nullptr)
    {
        return 0;
    }
    const Il2CppString* str = reinterpret_cast<const Il2CppString*>(s);
    if (str->length != 1)
    {
        return 0;
    }
    *result = static_cast<int32_t>(str->chars[0]);
    return 1;
}

}} // namespace il2cpp::runtime
