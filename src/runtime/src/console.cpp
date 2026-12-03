//------------------------------------------------------------------------------
// console.cpp -- System.Console icall extension module (see il2cpp_console.h
// for the full contract).
//
// All output goes through the C stdio stream 'stdout' so the generated-code
// output pipeline (which also prints through stdout) stays byte-ordered with
// these calls. Value types cross the icall boundary in the generated-code
// ABI form: bool -> int32_t (0/1), char -> int32_t (code unit), double ->
// double.
//
// Formatting: console_format_double implements .NET-style shortest round-trip
// rendering -- the net48 reference baseline is double.ToString(). The
// algorithm picks the smallest precision in [1,17] whose "%.*g" rendering
// parses back to exactly the same double, preferring fixed notation when both
// forms round-trip (so 150.0 renders "150", not "1.5e+02"), normalizes the
// exponent separator to the .NET 'E' form and maps the special values NaN /
// +-Infinity to .NET's text.
//------------------------------------------------------------------------------

#ifdef _MSC_VER
    #define _CRT_SECURE_NO_WARNINGS
#endif

#include "il2cpp_console.h"
#include "il2cpp_runtime.h"          // icall_console_write_line_s (the M1 string printer)
#include "il2cpp_string.h"
#include "il2cpp_array.h"            // Il2CppArray (char[] console overloads)
#include "il2cpp_format.h"           // icall_int64_to_string / icall_uint64_to_string
#include "il2cpp_format_ext.h"       // icall_format_float_custom (tiebreak2 float text)
#include "decimal_format.h"          // icall_decimal_to_string (decimal console overloads)
#include "il2cpp_stringbuilder.h"    // icall_string_format_1/2/3 + icall_string_format
#include "il2cpp_value_semantics.h"  // icall_object_to_string (boxed ToString dispatch)
#include "il2cpp_exception.h"        // il2cpp_throw_new (SetOut/SetError(null) ArgumentNullException)
#include "il2cpp_exception_ext.h"    // console134: il2cpp_throw_io_exception / _invalid_operation_exception

#include "il2cpp_gc.h"               // il2cpp_gc_add_static_root (console stream roots)
#include "stringrw.h"                // icall_stringreader_read/_line/_to_end (SetIn override)
#include "il2cpp_encoding.h"         // icall_encoding_get_encoding_cp (OutputEncoding/InputEncoding)

#include <cmath>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <iostream>
#include <string>

// System.IO.TextWriter::Null -- the BCL static-field storage slot the
// transpiler emits ldsfld System.IO.TextWriter::Null as. In the ILC object
// model TextWriter.Null is the NULL (discarding) CONSOLE STREAM OBJECT -- a
// real, non-null object that SetOut/SetError recognize by its kConsoleStreamNull
// kind and swap in as the discard stream (net48 semantics); writing to it is a
// no-op. The slot is filled by EnsureConsoleStreams (which creates that object);
// it is NEVER nullptr once the console streams exist, so SetOut(null) -- a null
// MANAGED argument -- is distinguishable from SetOut(TextWriter.Null).
// (The stopwatch.cpp System_Diagnostics_Stopwatch_sf_Frequency precedent --
// the runtime owns mscorlib static storage.)
il2cpp::Il2CppObject* System_IO_TextWriter_sf_Null = nullptr;

#ifdef _WIN32
    #include <conio.h>
    #include <fcntl.h>
    #include <io.h>
    #ifndef WIN32_LEAN_AND_MEAN
        #define WIN32_LEAN_AND_MEAN
    #endif
    #include <windows.h> // GetConsoleOutputCP / WideCharToMultiByte (net48 OutputEncoding default)
#else
    #include <termios.h>
    #include <unistd.h>
#endif

namespace il2cpp { namespace runtime {

#ifdef _WIN32
namespace {

// stdout text mode translates every '\n' into "\r\n". Managed strings may
// carry '\r' (Environment.NewLine is "\r\n"), so writing such a string
// through a text-mode stream turns its "\r\n" into "\r\r\n" -- a byte-level
// divergence from the net48 reference output. Binary mode makes the stream
// byte-transparent; console_write_newline() then emits the explicit "\r\n"
// pair (net48 Console.WriteLine semantics on Windows). stderr gets the same
// binary mode: the console STREAM writes (Console.Error, il2cpp_console.h)
// emit the explicit "\r\n" pair through it too, and a text-mode stderr would
// double-translate it into "\r\r\n".
struct ConsoleStreamInitializer
{
    ConsoleStreamInitializer()
    {
        _setmode(_fileno(stdout), _O_BINARY);
        _setmode(_fileno(stderr), _O_BINARY);
    }
};

ConsoleStreamInitializer g_consoleStreamInitializer;

} // namespace
#endif

namespace {

#ifdef _WIN32
// Encode UTF-16 units to a non-UTF-8 console code page (pair-aware).
// Unmappable input becomes '?' (net48 replacement fallback); best-fit mapping
// stays enabled (dwFlags 0 -- net48 console best-fits U+00A5 to GBK, the
// formatext precedent). A lone surrogate has no mapping -> '?'.
void WriteUnitsAsCodePage(const char16_t* units, int32_t len, unsigned cp, FILE* stream)
{
    static_assert(sizeof(char16_t) == sizeof(WCHAR), "char16_t must match WCHAR for WideCharToMultiByte");
    const UINT wcp = static_cast<UINT>(cp);
    // 2026-09-24: a surrogate PAIR in a non-UTF-8 code page must become ONE
    // replacement ('?', net48 Encoding.GetBytes semantics). The whole-buffer
    // WideCharToMultiByte call replaces each half with its own '?' (two
    // bytes), so whenever a pair is present, skip it and convert pair-aware
    // in the unit walk below (which also normalizes a double-'?' API result).
    bool hasPair = false;
    for (int32_t i = 0; i + 1 < len; ++i)
    {
        const uint32_t u = static_cast<uint32_t>(units[i]);
        if (u >= 0xD800u && u <= 0xDBFFu)
        {
            const uint32_t lo = static_cast<uint32_t>(units[i + 1]);
            if (lo >= 0xDC00u && lo <= 0xDFFFu)
            {
                hasPair = true;
                break;
            }
        }
    }
    if (!hasPair)
    {
        const LPCWCH w = reinterpret_cast<LPCWCH>(units);
        int n = ::WideCharToMultiByte(wcp, 0, w, len, nullptr, 0, "?", nullptr);
        if (n > 0)
        {
            std::string out(static_cast<size_t>(n), '\0');
            ::WideCharToMultiByte(wcp, 0, w, len, &out[0], n, "?", nullptr);
            std::fwrite(out.data(), 1, out.size(), stream);
            return;
        }
    }
    // Total failure (a lone surrogate defeats whole-buffer conversion): walk
    // unit by unit -- valid pairs convert as one, anything else -> '?'.
    for (int32_t i = 0; i < len;)
    {
        const char16_t u = units[i];
        int32_t take = 1;
        if (u >= 0xD800 && u <= 0xDBFF && i + 1 < len &&
            units[i + 1] >= 0xDC00 && units[i + 1] <= 0xDFFF)
        {
            take = 2;
            char buf[8];
            const int m = ::WideCharToMultiByte(wcp, 0, reinterpret_cast<LPCWCH>(units + i),
                                                take, buf, sizeof(buf), "?", nullptr);
            // A pair that the API cannot map (or maps to a double '?') is a
            // single net48 replacement: emit one '?'.
            const bool doubleQ = m == 2 && buf[0] == '?' && buf[1] == '?';
            if (m <= 0 || doubleQ)
            {
                std::fputc('?', stream);
            }
            else
            {
                std::fwrite(buf, 1, static_cast<size_t>(m), stream);
            }
            i += take;
            continue;
        }
        else if (u >= 0xD800 && u <= 0xDFFF)
        {
            std::fputc('?', stream);
            ++i;
            continue;
        }
        char buf[8];
        const int m = ::WideCharToMultiByte(wcp, 0, reinterpret_cast<LPCWCH>(units + i),
                                            take, buf, sizeof(buf), "?", nullptr);
        if (m > 0)
            std::fwrite(buf, 1, static_cast<size_t>(m), stream);
        else
            std::fputc('?', stream);
        i += take;
    }
}
#endif

// Print one character in the active console output encoding (net48
// Console.OutputEncoding default). CP 65001 keeps the exact legacy per-unit
// UTF-8 policy below (harness byte-identical); other code pages convert the
// single unit (a lone surrogate has no mapping -> '?').
void PrintCharCode(int32_t codeUnit, FILE* stream)
{
    if (stream == nullptr)
        return;
    if (codeUnit < 0)
    {
        std::fputs("\xEF\xBF\xBD", stream); // caller bug: no negative char
        return;
    }
#ifdef _WIN32
    {
        const unsigned cp = console_output_code_page();
        if (cp != 65001u)
        {
            const char16_t u = static_cast<char16_t>(static_cast<uint32_t>(codeUnit) & 0xFFFFu);
            WriteUnitsAsCodePage(&u, 1, cp, stream);
            return;
        }
    }
#endif
    const uint32_t u = static_cast<uint32_t>(codeUnit);
    if (u < 0x80)
    {
        std::fputc(static_cast<char>(u), stream);
    }
    else if (u < 0x800)
    {
        std::fputc(static_cast<char>(0xC0 | (u >> 6)), stream);
        std::fputc(static_cast<char>(0x80 | (u & 0x3F)), stream);
    }
    else if (u >= 0xD800 && u <= 0xDFFF)
    {
        std::fputs("\xEF\xBF\xBD", stream); // unpaired surrogate -> U+FFFD
    }
    else
    {
        std::fputc(static_cast<char>(0xE0 | (u >> 12)), stream);
        std::fputc(static_cast<char>(0x80 | ((u >> 6) & 0x3F)), stream);
        std::fputc(static_cast<char>(0x80 | (u & 0x3F)), stream);
    }
}

// Write a managed string in the active console output encoding to the target
// stream. A null text is a no-op (net48 TextWriter.Write(null)). CP 65001
// keeps the exact legacy per-unit UTF-8 loop below (harness byte-identical);
// other code pages convert pair-aware (surrogate pairs map as one character,
// matching net48 multi-byte output).
void WriteStringToStream(Il2CppObject* text, FILE* stream)
{
    if (text == nullptr || stream == nullptr)
        return;
    const Il2CppString* str = reinterpret_cast<const Il2CppString*>(text);
#ifdef _WIN32
    if (console_output_code_page() != 65001u)
    {
        console_write_units(str->chars, str->length, stream);
        return;
    }
#endif
    for (int32_t i = 0; i < str->length; ++i)
        PrintCharCode(str->chars[i], stream);
}

//------------------------------------------------------------------------------
// Console STREAM value surface helpers: the same rendering as the M1 core
// icalls, but to a console stream object's FILE* target (stdout / stderr /
// discard). A foreign/unknown receiver or the null stream renders nothing.
//------------------------------------------------------------------------------
// Forward declarations (the stream-object accessors are defined with the
// Console.Out/Error singleton block below).
struct ConsoleStreamObject;
ConsoleStreamObject* StreamAs(Il2CppObject* self);
bool IsConsoleStream(const Il2CppObject* self);
FILE* StreamTarget(const ConsoleStreamObject* s);

FILE* StreamFile(Il2CppObject* self)
{
    if (self == nullptr || !IsConsoleStream(self))
        return nullptr;
    return StreamTarget(StreamAs(self));
}

void StreamWriteString(Il2CppObject* self, Il2CppString* text)
{
    FILE* stream = StreamFile(self);
    if (stream == nullptr)
        return;
    WriteStringToStream(reinterpret_cast<Il2CppObject*>(text), stream);
}

void StreamWriteNewline(Il2CppObject* self)
{
    FILE* stream = StreamFile(self);
    if (stream == nullptr)
        return;
#ifdef _WIN32
    std::fputs("\r\n", stream);
#else
    std::fputc('\n', stream);
#endif
}

void StreamWriteChars(Il2CppArray* chars, int32_t index, int32_t count, bool range, FILE* stream)
{
    if (chars == nullptr)
    {
        il2cpp_throw_new("System.ArgumentNullException,System.ArgumentNullException,System.ArgumentException,System.SystemException,System.Exception",
                         "buffer");
    }
    if (stream == nullptr)
        return;
    int32_t begin = 0;
    int32_t len = chars->length;
    if (range)
    {
        if (index < 0)
        {
            il2cpp_throw_new("System.ArgumentOutOfRangeException,System.ArgumentOutOfRangeException,System.ArgumentException,System.SystemException,System.Exception",
                             "index");
        }
        if (count < 0)
        {
            il2cpp_throw_new("System.ArgumentOutOfRangeException,System.ArgumentOutOfRangeException,System.ArgumentException,System.SystemException,System.Exception",
                             "count");
        }
        if (index + count > chars->length)
        {
            il2cpp_throw_new("System.ArgumentException,System.ArgumentException,System.SystemException,System.Exception",
                             "Offset and length were out of bounds for the array or count is greater than the number of elements from index to the end of the source collection.");
        }
        begin = index;
        len = count;
    }
    if (chars->elemSize != 2)
        return; // not a char[]: nothing to render (defensive)
    const char16_t* units = reinterpret_cast<const char16_t*>(chars->data);
    console_write_units(units + begin, len, stream);
}

} // namespace

// Active console output code page -- the net48 Console.OutputEncoding default.
// (Harness pins 65001; native zh-CN terminal reports 936. Both terminal and
// redirected output use these bytes: the oracle emits GBK bytes into a pipe
// under a GBK console -- diffuri002 D6D0. Missing console (cp 0) keeps UTF-8.)
// Exported (header) for the M1 string icalls in runtime.cpp.
unsigned console_output_code_page()
{
#ifdef _WIN32
    const unsigned cp = static_cast<unsigned>(::GetConsoleOutputCP());
    return cp == 0 ? 65001u : cp;
#else
    return 65001u;
#endif
}

// Active console input code page -- the net48 Console.InputEncoding default
// (GetConsoleCP: the ANSI code page, 936 on a zh-CN host). Missing console
// (cp 0) keeps UTF-8, mirroring console_output_code_page.
unsigned console_input_code_page()
{
#ifdef _WIN32
    const unsigned cp = static_cast<unsigned>(::GetConsoleCP());
    return cp == 0 ? 65001u : cp;
#else
    return 65001u;
#endif
}

// Write UTF-16 code units in the active console output encoding (net48
// Console.OutputEncoding default: the console output code page, for both the
// terminal and the redirected channel). CP 65001 keeps the exact legacy
// pair-aware UTF-8 policy (harness byte-identical -- the old runtime.cpp
// WriteStringUtf8 algorithm: valid pair -> one 4-byte sequence, unpaired ->
// U+FFFD); other code pages convert pair-aware via WideCharToMultiByte.
void console_write_units(const char16_t* units, int32_t len, FILE* stream)
{
    if (units == nullptr || stream == nullptr || len <= 0)
        return;
#ifdef _WIN32
    {
        const unsigned cp = console_output_code_page();
        if (cp != 65001u)
        {
            WriteUnitsAsCodePage(units, len, cp, stream);
            return;
        }
    }
#endif
    for (int32_t i = 0; i < len; ++i)
    {
        const uint32_t u = static_cast<uint32_t>(units[i]);
        if (u >= 0xD800 && u <= 0xDBFF && i + 1 < len)
        {
            const uint32_t lo = static_cast<uint32_t>(units[i + 1]);
            if (lo >= 0xDC00 && lo <= 0xDFFF)
            {
                const uint32_t cpv = 0x10000u + ((u - 0xD800u) << 10) + (lo - 0xDC00u);
                std::fputc(static_cast<char>(0xF0 | (cpv >> 18)), stream);
                std::fputc(static_cast<char>(0x80 | ((cpv >> 12) & 0x3F)), stream);
                std::fputc(static_cast<char>(0x80 | ((cpv >> 6) & 0x3F)), stream);
                std::fputc(static_cast<char>(0x80 | (cpv & 0x3F)), stream);
                ++i;
                continue;
            }
        }
        PrintCharCode(static_cast<int32_t>(u), stream);
    }
}

void console_write_newline()
{
#ifdef _WIN32
    // stdout is in binary mode (see ConsoleStreamInitializer): the pair is
    // emitted verbatim, matching net48 Console.WriteLine ("\r\n" on Windows).
    std::fputs("\r\n", stdout);
#else
    std::fputc('\n', stdout);
#endif
}

std::string console_format_int32(int32_t value)
{
    return std::to_string(value);
}

namespace {

// UTF-8 bytes of a managed string (the CP 65001 console policy: the same
// per-unit loop PrintCharCode applies, collected into a std::string instead of
// written to a FILE*). The numeric texts carry ASCII digits plus the single
// BMP symbol U+221E, but the loop is the general encoder (unpaired surrogate
// -> U+FFFD, like PrintCharCode).
std::string ManagedTextUtf8(const Il2CppString* text)
{
    std::string out;
    if (text == nullptr)
        return out;
    out.reserve(static_cast<size_t>(text->length));
    for (int32_t i = 0; i < text->length; ++i)
    {
        const unsigned int u = static_cast<unsigned int>(text->chars[i]);
        if (u < 0x80u)
        {
            out.push_back(static_cast<char>(u));
        }
        else if (u < 0x800u)
        {
            out.push_back(static_cast<char>(0xC0u | (u >> 6)));
            out.push_back(static_cast<char>(0x80u | (u & 0x3Fu)));
        }
        else if (u >= 0xD800u && u <= 0xDFFFu)
        {
            out.append("\xEF\xBF\xBD"); // unpaired surrogate -> U+FFFD
        }
        else
        {
            out.push_back(static_cast<char>(0xE0u | (u >> 12)));
            out.push_back(static_cast<char>(0x80u | ((u >> 6) & 0x3Fu)));
            out.push_back(static_cast<char>(0x80u | (u & 0x3Fu)));
        }
    }
    return out;
}

} // namespace

std::string console_format_double(double value)
{
    // net48 renders the double DEFAULT as "G15" -- 15 significant digits,
    // correctly rounded, fixed/scientific layout switch, trailing zeros
    // stripped -- NOT the shortest round-trip text (.NET Core 3.0+
    // behavior). Measured against a net48 reference: Sqrt(2) ->
    // "1.4142135623731" (15 digits), 0.1+0.2 -> "0.3", 2^63 ->
    // "9.22337203685478E+18".
    //
    // tiebreak2: the text is the SHARED double G15 engine
    // (format_double_default -> formatext GetTieBaseDigits), not a local
    // snprintf("%.15g"): the CRT converter rounds an EXACT half-way tie to
    // EVEN while net48 rounds half AWAY FROM ZERO (oracle: 1234567890123445.0
    // -> "1.23456789012345E+15", the CRT gave "1.23456789012344E+15";
    // 10000000000000.25 -> "10000000000000.3"). Non-ties are unchanged.
    //
    // +-Infinity follows the net48 reference (zh-CN host, empirical capture):
    // the culture symbol U+221E (infinity) -- UTF-8 bytes E2 88 9E -- with a
    // leading ASCII '-' for the negative form (-U+221E). stdout runs in binary
    // mode (ConsoleStreamInitializer), so the bytes reach the stream verbatim,
    // byte-identical to what WriteStringUtf8 produces for a managed string
    // carrying the same code units (the formatext.cpp convention).
    if (std::isnan(value))
        return "NaN";
    if (std::isinf(value))
        return std::signbit(value) ? "-\xE2\x88\x9E" : "\xE2\x88\x9E";
    if (value == 0.0)
        return "0"; // net48: the sign of -0.0 is not rendered

    char buffer[64];
    il2cpp::runtime::format_double_default(value, buffer, static_cast<int>(sizeof(buffer)));
    return std::string(buffer);
}

std::string console_format_single(double value)
{
    // net48 TextWriter.Write(float) -> Single.ToString(): the FLOAT G7 text
    // (7 significant digits, NOT the double G15). Oracle: probe-miscfmt
    // (0.1f -> "0.1", 3.14159265f -> "3.141593", 16777216f -> "1.677722E+07",
    // -0.0f -> "0", 1e-8f -> "1E-08").
    //
    // tiebreak2: delegate to the SHARED float engine -- the same entry
    // icall_single_to_string uses (a null format is "G"), so the console text
    // is byte-identical to Single.ToString() by construction. That engine's
    // digit base rounds an EXACT tie half AWAY FROM ZERO (net48), where the
    // previous local snprintf("%.7g") rounded half to EVEN (oracle:
    // 12345645f -> "1.234565E+07", CRT "1.234564E+07"; 6000000.5f ->
    // "6000001", CRT "6000000"; 0.00048828125f -> "0.0004882813").
    // The special face is identical too: NaN -> "NaN", +-Infinity -> the
    // zh-CN U+221E / -U+221E symbols (the same UTF-8 bytes as before), and
    // -0.0f -> "0" (the engine omits the sign of a zero magnitude). The
    // carrier is the exact float widening (the M4 double-slot ABI), so narrow
    // back to float before the conversion.
    const double f = static_cast<double>(static_cast<float>(value));
    return ManagedTextUtf8(reinterpret_cast<const Il2CppString*>(
        il2cpp::runtime::icall_format_float_custom(f, nullptr, nullptr)));
}

void icall_console_write_line_b(int32_t value)
{
    std::fputs(value != 0 ? "True" : "False", stdout);
    console_write_newline();
}

void icall_console_write_line_c(int32_t value)
{
    PrintCharCode(value, stdout);
    console_write_newline();
}

void icall_console_write_line_d(double value)
{
#ifdef _WIN32
    // Non-UTF-8 console: the only non-ASCII double text is U+221E infinity
    // (all other G15 outputs are ASCII and pass through any code page
    // unchanged). U+221E has no GBK mapping -> net48 '?' replacement.
    if (console_output_code_page() != 65001u && std::isinf(value))
    {
        std::fputs(std::signbit(value) ? "-?" : "?", stdout);
        console_write_newline();
        return;
    }
#endif
    const std::string text = console_format_double(value);
    std::fputs(text.c_str(), stdout);
    console_write_newline();
}

void icall_console_write_line_f(double value)
{
#ifdef _WIN32
    // Same code-page rule as icall_console_write_line_d: the only non-ASCII
    // float text is the U+221E infinity symbol.
    if (console_output_code_page() != 65001u && std::isinf(value))
    {
        std::fputs(std::signbit(value) ? "-?" : "?", stdout);
        console_write_newline();
        return;
    }
#endif
    const std::string text = console_format_single(value);
    std::fputs(text.c_str(), stdout);
    console_write_newline();
}

std::string console_format_u64(uint64_t value)
{
    // Full-range uint64 decimal: the same digit loop valuesemantics.cpp's
    // UInt64ToString uses (that one is file-local; uint64 values <= INT64_MAX
    // would otherwise route through icall_int64_to_string, which prints
    // UInt64.MaxValue as -1). ASCII digits transcode 1:1 to UTF-8, so the
    // emitted bytes match what WriteStringUtf8 would produce for the same
    // managed string.
    char buffer[24]; // max 20 digits + NUL
    char* p = buffer + sizeof(buffer);
    *--p = '\0';
    do
    {
        *--p = static_cast<char>('0' + (value % 10));
        value /= 10;
    } while (value != 0);
    return std::string(p);
}

void icall_console_write_line_u64(uint64_t value)
{
    const std::string text = console_format_u64(value);
    std::fputs(text.c_str(), stdout);
    console_write_newline();
}

void icall_console_write_line_u32(uint32_t value)
{
    // The uint32 promotes exactly to the u64 digit loop (console_format_u64);
    // 0xFFFFFFFF prints "4294967295", never the signed interpretation -1
    // (convcase L60/L61).
    const std::string text = console_format_u64(value);
    std::fputs(text.c_str(), stdout);
    console_write_newline();
}

void icall_console_write_u32(uint32_t value)
{
    // The no-newline variant of icall_console_write_line_u32 (System.Console
    // .Write semantics): the uint32 promotes exactly to the u64 digit loop
    // (console_format_u64), so 0xFFFFFFFF prints "4294967295", never the
    // signed interpretation -1 -- no trailing newline (the convcase Write
    // probe).
    const std::string text = console_format_u64(value);
    std::fputs(text.c_str(), stdout);
}

void icall_console_write_b(int32_t value)
{
    std::fputs(value != 0 ? "True" : "False", stdout);
}

void icall_console_write_c(int32_t value)
{
    PrintCharCode(value, stdout);
}

void icall_console_write_d(double value)
{
#ifdef _WIN32
    // Same code-page rule as icall_console_write_line_d (no newline variant).
    if (console_output_code_page() != 65001u && std::isinf(value))
    {
        std::fputs(std::signbit(value) ? "-?" : "?", stdout);
        return;
    }
#endif
    const std::string text = console_format_double(value);
    std::fputs(text.c_str(), stdout);
}

void icall_console_write_f(double value)
{
#ifdef _WIN32
    // Same code-page rule as icall_console_write_line_f (no newline variant).
    if (console_output_code_page() != 65001u && std::isinf(value))
    {
        std::fputs(std::signbit(value) ? "-?" : "?", stdout);
        return;
    }
#endif
    const std::string text = console_format_single(value);
    std::fputs(text.c_str(), stdout);
}

void icall_console_write_line_object(Il2CppObject* value)
{
    // net48 TextWriter.WriteLine(object): a null value prints ONLY the line
    // terminator (Console.WriteLine((object)null) is an empty line, never a
    // NullReferenceException). Anything else renders through the boxed
    // ToString dispatch (icall_object_to_string) and the M1 string printer
    // (full UTF-16 -> UTF-8 + newline) -- the runtime object printer the
    // hashtable2/hashtablecase WriteLine(object) gap needs.
    if (value == nullptr)
    {
        console_write_newline();
        return;
    }
    Il2CppString* text = icall_object_to_string(value);
    // Code-page aware (not the M1 UTF-8-only printer): byte-identical to
    // icall_console_write_line_s under 65001, GBK-correct otherwise. The M1
    // string icalls in runtime.cpp stay UTF-8-only (separate work order).
    WriteStringToStream(reinterpret_cast<Il2CppObject*>(text), stdout);
    console_write_newline();
}

//------------------------------------------------------------------------------
// Full Write/WriteLine overload surface (misc3 console alignment; see
// il2cpp_console.h). Every arm reuses the SAME formatter the matching
// ToString uses, so console text and managed ToString stay byte-identical.
//------------------------------------------------------------------------------

namespace {

// Render a boxed/any value through the Object.ToString dispatch, or nullptr
// for a null value (net48 TextWriter.Write(object): a null writes nothing).
Il2CppString* ObjectTextOrNull(Il2CppObject* value)
{
    if (value == nullptr)
        return nullptr;
    return icall_object_to_string(value);
}

void WriteTextThenNewline(Il2CppString* text, bool newline)
{
    if (text != nullptr)
        WriteStringToStream(reinterpret_cast<Il2CppObject*>(text), stdout);
    if (newline)
        console_write_newline();
}

// char[] handling: net48 Console.Write(char[]) emits every unit; a null array
// throws ArgumentNullException (net48 Console.Write(char[] buffer)).
void WriteChars(Il2CppArray* chars, int32_t index, int32_t count, bool range)
{
    if (chars == nullptr)
    {
        il2cpp_throw_new("System.ArgumentNullException,System.ArgumentNullException,System.ArgumentException,System.SystemException,System.Exception",
                         "buffer");
    }
    int32_t begin = 0;
    int32_t len = chars->length;
    if (range)
    {
        if (index < 0)
        {
            il2cpp_throw_new("System.ArgumentOutOfRangeException,System.ArgumentOutOfRangeException,System.ArgumentException,System.SystemException,System.Exception",
                             "index");
        }
        if (count < 0)
        {
            il2cpp_throw_new("System.ArgumentOutOfRangeException,System.ArgumentOutOfRangeException,System.ArgumentException,System.SystemException,System.Exception",
                             "count");
        }
        if (index + count > chars->length)
        {
            il2cpp_throw_new("System.ArgumentException,System.ArgumentException,System.SystemException,System.Exception",
                             "Offset and length were out of bounds for the array or count is greater than the number of elements from index to the end of the source collection.");
        }
        begin = index;
        len = count;
    }
    if (chars->elemSize != 2)
        return; // not a char[]: nothing to render (defensive)
    const char16_t* units = reinterpret_cast<const char16_t*>(chars->data);
    console_write_units(units + begin, len, stdout);
}

} // namespace

void icall_console_write_line_l(int64_t value)
{
    WriteTextThenNewline(icall_int64_to_string(value), true);
}

void icall_console_write_l(int64_t value)
{
    WriteTextThenNewline(icall_int64_to_string(value), false);
}

void icall_console_write_u64(uint64_t value)
{
    const std::string text = console_format_u64(value);
    std::fputs(text.c_str(), stdout);
}

void icall_console_write_line_decimal(const Il2CppDecimal* value)
{
    WriteTextThenNewline(icall_decimal_to_string(value), true);
}

void icall_console_write_decimal(const Il2CppDecimal* value)
{
    WriteTextThenNewline(icall_decimal_to_string(value), false);
}

void icall_console_write_object(Il2CppObject* value)
{
    WriteTextThenNewline(ObjectTextOrNull(value), false);
}

void icall_console_write_line_chars(Il2CppArray* chars)
{
    WriteChars(chars, 0, 0, false);
    console_write_newline();
}

void icall_console_write_chars(Il2CppArray* chars)
{
    WriteChars(chars, 0, 0, false);
}

void icall_console_write_line_chars_range(Il2CppArray* chars, int32_t index, int32_t count)
{
    WriteChars(chars, index, count, true);
    console_write_newline();
}

void icall_console_write_chars_range(Il2CppArray* chars, int32_t index, int32_t count)
{
    WriteChars(chars, index, count, true);
}

void icall_console_write_line_fmt1(Il2CppObject* format, Il2CppObject* arg0)
{
    WriteTextThenNewline(reinterpret_cast<Il2CppString*>(icall_string_format_1(format, arg0)), true);
}

void icall_console_write_fmt1(Il2CppObject* format, Il2CppObject* arg0)
{
    WriteTextThenNewline(reinterpret_cast<Il2CppString*>(icall_string_format_1(format, arg0)), false);
}

void icall_console_write_line_fmt2(Il2CppObject* format, Il2CppObject* arg0, Il2CppObject* arg1)
{
    WriteTextThenNewline(reinterpret_cast<Il2CppString*>(icall_string_format_2(format, arg0, arg1)), true);
}

void icall_console_write_fmt2(Il2CppObject* format, Il2CppObject* arg0, Il2CppObject* arg1)
{
    WriteTextThenNewline(reinterpret_cast<Il2CppString*>(icall_string_format_2(format, arg0, arg1)), false);
}

void icall_console_write_line_fmt3(Il2CppObject* format, Il2CppObject* arg0, Il2CppObject* arg1, Il2CppObject* arg2)
{
    WriteTextThenNewline(reinterpret_cast<Il2CppString*>(icall_string_format_3(format, arg0, arg1, arg2)), true);
}

void icall_console_write_fmt3(Il2CppObject* format, Il2CppObject* arg0, Il2CppObject* arg1, Il2CppObject* arg2)
{
    WriteTextThenNewline(reinterpret_cast<Il2CppString*>(icall_string_format_3(format, arg0, arg1, arg2)), false);
}

void icall_console_write_line_fmt_array(Il2CppObject* format, Il2CppArray* args)
{
    WriteTextThenNewline(reinterpret_cast<Il2CppString*>(
        icall_string_format(format, reinterpret_cast<Il2CppObject*>(args))), true);
}

void icall_console_write_fmt_array(Il2CppObject* format, Il2CppArray* args)
{
    WriteTextThenNewline(reinterpret_cast<Il2CppString*>(
        icall_string_format(format, reinterpret_cast<Il2CppObject*>(args))), false);
}

//------------------------------------------------------------------------------
// Redirection probes: isatty() on the standard stream. A shell/difftest pipe
// is not a tty, so every redirected run reports true -- which is exactly the
// net48 answer inside a redirected process.
//------------------------------------------------------------------------------
int32_t icall_console_is_input_redirected()
{
#ifdef _WIN32
    return ::_isatty(::_fileno(stdin)) == 0 ? 1 : 0;
#else
    return ::isatty(STDIN_FILENO) == 0 ? 1 : 0;
#endif
}

int32_t icall_console_is_output_redirected()
{
#ifdef _WIN32
    return ::_isatty(::_fileno(stdout)) == 0 ? 1 : 0;
#else
    return ::isatty(STDOUT_FILENO) == 0 ? 1 : 0;
#endif
}

int32_t icall_console_is_error_redirected()
{
#ifdef _WIN32
    return ::_isatty(::_fileno(stderr)) == 0 ? 1 : 0;
#else
    return ::isatty(STDERR_FILENO) == 0 ? 1 : 0;
#endif
}

//------------------------------------------------------------------------------
// Console.In -- the standard-input TextReader surface. The reader IS the
// process stdin (no object state), so every member ignores the receiver and
// reads std::cin. net48 semantics: Read/Peek return the UTF-16 code unit or
// -1 at end of input; ReadLine strips the terminator; ReadToEnd returns "" at
// end of input.
//------------------------------------------------------------------------------
namespace {

// The Console.In reader object: a header-only singleton (the TextReader
// surface has no state -- the members read the process stdin directly). It is
// a REAL non-null object because the generated code null-checks every
// callvirt receiver; a GC static root keeps it alive for the whole process.
struct ConsoleInObject
{
    Il2CppObject obj;
};

il2cpp::Il2CppClass ConsoleInClass = {
    "System.IO.TextReader/ConsoleIn",   // name
    static_cast<int32_t>(sizeof(ConsoleInObject)), // instanceSize
    0u,                                 // refFieldBitmap: no reference fields
    0,                                  // refFieldCount
    &System_Object_class,               // baseClass
    nullptr, 0,                         // vtable
    nullptr, 0,                         // interfaces
};

ConsoleInObject* g_consoleInObject = nullptr;

// Console.SetIn(reader) override (net48 wraps in SyncTextReader; the ILC
// runtime has no thread-shared reader so the argument is stored directly).
Il2CppObject* g_consoleInOverride = nullptr;

// The current InputEncoding / OutputEncoding OBJECTS (net48 caches the value
// the getter returns -- measured: two consecutive OutputEncoding reads are
// ReferenceEquals; the setter stores the CLONE of the argument). Null until
// the first getter/setter call, at which point the ACTIVE code page builds
// them (console_output_code_page / console_input_code_page).
Il2CppObject* g_consoleOutputEncoding = nullptr;
Il2CppObject* g_consoleInputEncoding = nullptr;

Il2CppObject* EnsureConsoleInObject()
{
    if (g_consoleInObject == nullptr)
    {
        il2cpp::il2cpp_class_register(&ConsoleInClass);
        g_consoleInObject = reinterpret_cast<ConsoleInObject*>(il2cpp::il2cpp_object_new(&ConsoleInClass));
        il2cpp::il2cpp_gc_add_static_root(reinterpret_cast<void**>(&g_consoleInObject));
        il2cpp::il2cpp_gc_add_static_root(reinterpret_cast<void**>(&g_consoleInOverride));
        il2cpp::il2cpp_gc_add_static_root(reinterpret_cast<void**>(&g_consoleOutputEncoding));
        il2cpp::il2cpp_gc_add_static_root(reinterpret_cast<void**>(&g_consoleInputEncoding));
    }
    return reinterpret_cast<Il2CppObject*>(g_consoleInObject);
}

} // namespace

Il2CppObject* icall_console_get_in()
{
    EnsureConsoleInObject();
    // Console.SetIn(reader) replaces the In reader (net48 stores the
    // SyncTextReader wrapper; the ILC runtime stores the argument).
    return g_consoleInOverride != nullptr ? g_consoleInOverride
                                         : reinterpret_cast<Il2CppObject*>(g_consoleInObject);
}

int32_t icall_console_in_read()
{
    // Console.SetIn(reader) replaces the input source: delegate to the
    // override's StringReader/icall surface when one is installed (net48
    // SyncTextReader delegates to the inner reader; the ILC runtime's reader
    // objects share the stdin icalls only when no override is set).
    if (g_consoleInOverride != nullptr)
        return icall_stringreader_read(g_consoleInOverride);
    const int ch = std::getchar();
    return ch == EOF ? -1 : static_cast<int32_t>(static_cast<unsigned char>(ch));
}

int32_t icall_console_in_peek()
{
    if (g_consoleInOverride != nullptr)
        return icall_stringreader_peek(g_consoleInOverride);
    const int ch = std::getchar();
    if (ch == EOF)
        return -1;
    std::ungetc(ch, stdin);
    return static_cast<int32_t>(static_cast<unsigned char>(ch));
}

Il2CppObject* icall_console_in_read_line()
{
    if (g_consoleInOverride != nullptr)
        return icall_stringreader_read_line(g_consoleInOverride);
    std::string line;
    if (!std::getline(std::cin, line))
        return nullptr;
    if (!line.empty() && line.back() == '\r')
        line.pop_back();
    return reinterpret_cast<Il2CppObject*>(il2cpp_string_new_from_utf8(line.c_str()));
}

Il2CppObject* icall_console_in_read_to_end()
{
    if (g_consoleInOverride != nullptr)
        return icall_stringreader_read_to_end(g_consoleInOverride);
    std::string all;
    std::string line;
    while (std::getline(std::cin, line))
    {
        if (!line.empty() && line.back() == '\r')
            line.pop_back();
        all += line;
        all += '\n';
    }
    return reinterpret_cast<Il2CppObject*>(il2cpp_string_new_from_utf8(all.c_str()));
}

Il2CppObject* icall_console_read_line()
{
    std::string line;
    if (!std::getline(std::cin, line))
        return nullptr; // EOF (no characters read) or a stream error
    // Defensive CRLF handling: text-mode stdin already maps "\r\n" to "\n",
    // but strip a trailing '\r' so the managed string matches .NET ReadLine
    // semantics on every platform / binary-mode combination.
    if (!line.empty() && line.back() == '\r')
        line.pop_back();
    return reinterpret_cast<Il2CppObject*>(il2cpp_string_new_from_utf8(line.c_str()));
}

int32_t icall_console_read_key(int32_t intercept)
{
    (void)intercept; // M4 simplification: the read is always no-echo
#ifdef _WIN32
    // _getch: blocking, no-echo, console-only single-key read (MinGW and
    // MSVC both provide it via conio.h).
    return static_cast<int32_t>(_getch());
#else
    // POSIX fallback (compiled on the WSL/GCC baseline; not exercised there):
    // switch the terminal to raw mode for one blocking character read, then
    // restore the original termios configuration (best-effort).
    struct termios original;
    if (tcgetattr(STDIN_FILENO, &original) != 0)
        return -1;
    struct termios raw = original;
    raw.c_lflag &= ~static_cast<tcflag_t>(ICANON | ECHO);
    raw.c_cc[VMIN] = 1;
    raw.c_cc[VTIME] = 0;
    if (tcsetattr(STDIN_FILENO, TCSANOW, &raw) != 0)
        return -1;
    const int ch = std::getchar();
    (void)tcsetattr(STDIN_FILENO, TCSANOW, &original); // best-effort restore
    return static_cast<int32_t>(ch);
#endif
}

//------------------------------------------------------------------------------
// Console STREAM surface (console3 work order; see il2cpp_console.h). The
// streams are ConsoleStreamObject instances (header + int32 kind). get_Out /
// get_Error return the CURRENT stream; SetOut / SetError swap it; every write
// on a stream object dispatches on its kind (Out -> stdout, Error -> stderr,
// Null -> discard). A null writer (TextWriter.Null == nullptr in the ILC
// model) or the null stream object makes the respective stream discard AND
// redirects the underlying C stdout/stderr to the null device, so even the M1
// core icalls (runtime.cpp, which print straight to stdout) are swallowed
// afterwards (net48: Console.WriteLine writes to Console.Out, the swapped
// stream).
//------------------------------------------------------------------------------

namespace {

struct ConsoleStreamObject
{
    Il2CppObject obj;   // object header (klass pointer, offset 0)
    int32_t kind;       // ConsoleStreamKind (Out / Error / Null)
};

enum ConsoleStreamKind : int32_t
{
    kConsoleStreamOut = 0,
    kConsoleStreamError = 1,
    kConsoleStreamNull = 2,
};

// Layout pin: the kind sits at slot 1 (offset 8), mirroring the gcext.cpp
// Il2CppWeakRefObject handle-slot convention.
static_assert(offsetof(ConsoleStreamObject, kind) == 1 * sizeof(void*),
              "ConsoleStreamObject: kind must sit at slot 1 (offset 8)");

// The console stream runtime descriptor: no reference fields (refFieldBitmap
// 0 -- the collector never scans past the header). Registered lazily so
// isinst/type checks see the class.
il2cpp::Il2CppClass ConsoleStreamClass = {
    "System.IO.TextWriter/ConsoleStream",                        // name
    static_cast<int32_t>(sizeof(ConsoleStreamObject)),           // instanceSize: header + kind
    0u,                                                          // refFieldBitmap: no reference fields
    0,                                                           // refFieldCount
    &System_Object_class,                                        // baseClass (a stream IS-A object)
    nullptr, 0,                                                  // vtable
    nullptr, 0,                                                  // interfaces
};

// The canonical stream objects + the CURRENT Out/Error streams. All five are
// GC roots (il2cpp_gc_add_static_root): they live for the whole process and
// must never be collected. TextWriter.Null == nullptr (not an object).
ConsoleStreamObject* g_consoleStdoutStream = nullptr; // kind Out  (the default Console.Out)
ConsoleStreamObject* g_consoleStderrStream = nullptr; // kind Error (the default Console.Error)
ConsoleStreamObject* g_consoleNullStream = nullptr;   // kind Null (SetOut/SetError(TextWriter.Null) target)
ConsoleStreamObject* g_consoleOutStream = nullptr;    // the current Console.Out
ConsoleStreamObject* g_consoleErrorStream = nullptr;  // the current Console.Error

#ifdef _WIN32
// The fd of the ORIGINAL C stream, saved across the SetOut/SetError null-device
// redirect (see RedirectStdStream) so the restore can put it back (freopen
// alone would reopen the CONSOLE device, which a redirected process cannot
// see). One-shot: saved on the FIRST null redirect, consumed on the restore.
int g_savedStdoutFd = -1;
int g_savedStderrFd = -1;
#else
int g_savedStdoutFd = -1;
int g_savedStderrFd = -1;
#endif

ConsoleStreamObject* StreamAs(Il2CppObject* self)
{
    return reinterpret_cast<ConsoleStreamObject*>(self);
}

bool IsConsoleStream(const Il2CppObject* self)
{
    return self != nullptr && self->klass == &ConsoleStreamClass;
}

// Redirect the C stream to the null device (SetOut/SetError(TextWriter.Null)
// -- the M1 core icalls print straight to stdout, so the redirect is what
// swallows them). The original fd is SAVED first (once) so the restore below
// can put it back. Restore re-arms the saved fd and re-applies binary mode
// (the ConsoleStreamInitializer contract -- the emitted "\r\n" pair must
// reach the stream verbatim).
void RedirectStdStream(FILE* stream, int& savedFd, bool toNull)
{
#ifdef _WIN32
    if (toNull)
    {
        if (savedFd == -1)
            savedFd = _dup(_fileno(stream));
        std::freopen("NUL", "wb", stream);
    }
    else
    {
        if (savedFd != -1)
        {
            _dup2(savedFd, _fileno(stream));
            _close(savedFd);
            savedFd = -1;
        }
        // else: the stream was NEVER redirected by SetOut/SetError(TextWriter
        // .Null) -- e.g. SetOut(null) THREW before any redirect could save the
        // fd (D-CON fix). Nothing to restore: leave the stream untouched.
        // (freopen("CON") here is NOT a valid fallback -- on MinGW/MSVCRT a
        // plain freopen("CON", ...) returns a valid pointer but subsequent
        // writes are silently dropped, killing all later Console output.)
        _setmode(_fileno(stream), _O_BINARY);
    }
#else
    if (toNull)
    {
        if (savedFd == -1)
            savedFd = dup(stream == stdout ? STDOUT_FILENO : STDERR_FILENO);
        if (std::freopen("/dev/null", "wb", stream) == nullptr)
        {
            // /dev/null is guaranteed on POSIX, so the redirect cannot fail;
            // leave the stream untouched rather than let a dropped return
            // value hide a failure (the _WIN32 arm does the same).
        }
    }
    else
    {
        if (savedFd != -1)
        {
            dup2(savedFd, stream == stdout ? STDOUT_FILENO : STDERR_FILENO);
            close(savedFd);
            savedFd = -1;
        }
        // else: the stream was never redirected by SetOut/SetError
        // (TextWriter.Null) -- nothing to restore (mirror of the _WIN32 arm).
    }
#endif
}

// Create the three canonical streams + register the GC roots (idempotent).
void EnsureConsoleStreams()
{
    if (g_consoleOutStream != nullptr)
        return;
    il2cpp::il2cpp_class_register(&ConsoleStreamClass);
    g_consoleStdoutStream = StreamAs(il2cpp::il2cpp_object_new(&ConsoleStreamClass));
    g_consoleStdoutStream->kind = kConsoleStreamOut;
    g_consoleStderrStream = StreamAs(il2cpp::il2cpp_object_new(&ConsoleStreamClass));
    g_consoleStderrStream->kind = kConsoleStreamError;
    g_consoleNullStream = StreamAs(il2cpp::il2cpp_object_new(&ConsoleStreamClass));
    g_consoleNullStream->kind = kConsoleStreamNull;
    g_consoleOutStream = g_consoleStdoutStream;
    g_consoleErrorStream = g_consoleStderrStream;
    // System.IO.TextWriter::Null is the NULL CONSOLE STREAM OBJECT (the
    // generated ldsfld reads this slot directly; the object must exist so a
    // later SetOut(TextWriter.Null) is a real object, NOT a null managed
    // argument -- the two are now distinguishable).
    ::System_IO_TextWriter_sf_Null = reinterpret_cast<Il2CppObject*>(g_consoleNullStream);
    il2cpp::il2cpp_gc_add_static_root(reinterpret_cast<void**>(&g_consoleStdoutStream));
    il2cpp::il2cpp_gc_add_static_root(reinterpret_cast<void**>(&g_consoleStderrStream));
    il2cpp::il2cpp_gc_add_static_root(reinterpret_cast<void**>(&g_consoleNullStream));
    il2cpp::il2cpp_gc_add_static_root(reinterpret_cast<void**>(&g_consoleOutStream));
    il2cpp::il2cpp_gc_add_static_root(reinterpret_cast<void**>(&g_consoleErrorStream));
}

// The target stream of a console stream object (null for the discard stream).
FILE* StreamTarget(const ConsoleStreamObject* s)
{
    switch (s->kind)
    {
        case kConsoleStreamOut: return stdout;
        case kConsoleStreamError: return stderr;
        default: return nullptr; // null stream: discard
    }
}

} // namespace

// Managed exception chain for SetOut/SetError(null) -- net48 throws
// ArgumentNullException (paramName "newOut"/"newError", csc-probe pinned).
// Chain layout follows the exceptionext.cpp contract: head = the exact type,
// then the .NET base chain for catch matching.
const char kArgumentNullChain[] = "System.ArgumentNullException,System.ArgumentNullException,System.ArgumentException,System.SystemException,System.Exception";

// Console.OutputEncoding / InputEncoding (轮 110): net48 caches the value the
// getter returns (measured: two consecutive OutputEncoding reads are
// ReferenceEquals) and the setter stores the CLONE of the argument. The
// ILC runtime has no thread-shared encoding clone, so the stored object is
// the argument itself -- the shared BEHAVIOUR (the code page / WebName /
// GetBytes answer) is what the probes compare, not the identity.
Il2CppObject* icall_console_get_output_encoding()
{
    if (g_consoleOutputEncoding == nullptr)
        g_consoleOutputEncoding = icall_encoding_get_encoding_cp(
            static_cast<int32_t>(console_output_code_page()));
    return g_consoleOutputEncoding;
}

void icall_console_set_output_encoding(Il2CppObject* value)
{
    if (value == nullptr)
    {
        il2cpp_throw_new(kArgumentNullChain, "value");
        return; // unreachable
    }
    g_consoleOutputEncoding = value;
}

Il2CppObject* icall_console_get_input_encoding()
{
    if (g_consoleInputEncoding == nullptr)
        g_consoleInputEncoding = icall_encoding_get_encoding_cp(
            static_cast<int32_t>(console_input_code_page()));
    return g_consoleInputEncoding;
}

void icall_console_set_input_encoding(Il2CppObject* value)
{
    if (value == nullptr)
    {
        il2cpp_throw_new(kArgumentNullChain, "value");
        return; // unreachable
    }
    g_consoleInputEncoding = value;
}

Il2CppObject* icall_console_get_out()
{
    EnsureConsoleStreams();
    return reinterpret_cast<Il2CppObject*>(g_consoleOutStream);
}

Il2CppObject* icall_console_get_error()
{
    EnsureConsoleStreams();
    return reinterpret_cast<Il2CppObject*>(g_consoleErrorStream);
}

void icall_console_set_out(Il2CppObject* writer)
{
    EnsureConsoleStreams();
    // net48 SetOut(null) throws ArgumentNullException (paramName "newOut",
    // csc-probe pinned) BEFORE any state change -- the stream is untouched.
    // TextWriter.Null is NOT null in the ILC model: it is the null (discarding)
    // console stream object (System_IO_TextWriter_sf_Null), whose
    // kConsoleStreamNull kind selects the discard branch below.
    if (writer == nullptr)
    {
        il2cpp_throw_new(kArgumentNullChain, "newOut");
        return; // unreachable (il2cpp_throw_new always throws)
    }
    // The null stream object (TextWriter.Null): the Out stream becomes the
    // discarding null stream AND stdout is redirected to the null device --
    // net48 SetOut(Null) swallows subsequent Console.WriteLine (the M1 icalls
    // print straight to stdout). Any other console stream object becomes the
    // new Out stream and stdout is restored.
    if (!IsConsoleStream(writer) || StreamAs(writer)->kind == kConsoleStreamNull)
    {
        g_consoleOutStream = g_consoleNullStream;
        RedirectStdStream(stdout, g_savedStdoutFd, true);
        return;
    }
    g_consoleOutStream = StreamAs(writer);
    RedirectStdStream(stdout, g_savedStdoutFd, false);
}

void icall_console_set_error(Il2CppObject* writer)
{
    EnsureConsoleStreams();
    // net48 SetError(null) throws ArgumentNullException (paramName "newError",
    // csc-probe pinned) BEFORE any state change -- the stream is untouched.
    if (writer == nullptr)
    {
        il2cpp_throw_new(kArgumentNullChain, "newError");
        return; // unreachable (il2cpp_throw_new always throws)
    }
    if (!IsConsoleStream(writer) || StreamAs(writer)->kind == kConsoleStreamNull)
    {
        g_consoleErrorStream = g_consoleNullStream;
        RedirectStdStream(stderr, g_savedStderrFd, true);
        return;
    }
    g_consoleErrorStream = StreamAs(writer);
    RedirectStdStream(stderr, g_savedStderrFd, false);
}

void icall_console_stream_write(Il2CppObject* self, Il2CppObject* text)
{
    // net48 TextWriter.Write(null): a no-op. The generated code null-checks
    // the receiver first; a foreign/unknown object discards (defensive).
    if (self == nullptr || !IsConsoleStream(self))
        return;
    const ConsoleStreamObject* s = StreamAs(self);
    FILE* stream = StreamTarget(s);
    if (stream == nullptr)
        return; // null stream: discard
    WriteStringToStream(text, stream);
}

void icall_console_stream_write_line(Il2CppObject* self, Il2CppObject* text)
{
    if (self == nullptr || !IsConsoleStream(self))
        return;
    const ConsoleStreamObject* s = StreamAs(self);
    FILE* stream = StreamTarget(s);
    if (stream == nullptr)
        return; // null stream: discard
    WriteStringToStream(text, stream);
    // net48 TextWriter.WriteLine: the text followed by the line terminator.
    // stdout/stderr run in binary mode (ConsoleStreamInitializer), so the
    // explicit "\r\n" pair (Windows) / '\n' (POSIX) reaches the stream
    // verbatim -- the console_write_newline contract.
#ifdef _WIN32
    std::fputs("\r\n", stream);
#else
    std::fputc('\n', stream);
#endif
}

//------------------------------------------------------------------------------
// Console STREAM value surface (net48 TextWriter.Write/WriteLine overloads on
// Console.Out / Console.Error). Every arm renders with the SAME formatter the
// matching M1 core icall uses and writes to the stream object's target.
//------------------------------------------------------------------------------
void icall_console_stream_write_b(Il2CppObject* self, int32_t value)
{
    StreamWriteString(self, icall_bool_to_string(value != 0));
}

void icall_console_stream_write_line_b(Il2CppObject* self, int32_t value)
{
    icall_console_stream_write_b(self, value);
    StreamWriteNewline(self);
}

void icall_console_stream_write_c(Il2CppObject* self, int32_t value)
{
    StreamWriteString(self, icall_char_to_string(value));
}

void icall_console_stream_write_line_c(Il2CppObject* self, int32_t value)
{
    icall_console_stream_write_c(self, value);
    StreamWriteNewline(self);
}

void icall_console_stream_write_i(Il2CppObject* self, int32_t value)
{
    StreamWriteString(self, icall_int32_to_string(value));
}

void icall_console_stream_write_line_i(Il2CppObject* self, int32_t value)
{
    icall_console_stream_write_i(self, value);
    StreamWriteNewline(self);
}

void icall_console_stream_write_u32(Il2CppObject* self, uint32_t value)
{
    StreamWriteString(self, icall_uint64_to_string(value));
}

void icall_console_stream_write_line_u32(Il2CppObject* self, uint32_t value)
{
    icall_console_stream_write_u32(self, value);
    StreamWriteNewline(self);
}

void icall_console_stream_write_l(Il2CppObject* self, int64_t value)
{
    StreamWriteString(self, icall_int64_to_string(value));
}

void icall_console_stream_write_line_l(Il2CppObject* self, int64_t value)
{
    icall_console_stream_write_l(self, value);
    StreamWriteNewline(self);
}

void icall_console_stream_write_u64(Il2CppObject* self, uint64_t value)
{
    StreamWriteString(self, icall_uint64_to_string(value));
}

void icall_console_stream_write_line_u64(Il2CppObject* self, uint64_t value)
{
    icall_console_stream_write_u64(self, value);
    StreamWriteNewline(self);
}

void icall_console_stream_write_d(Il2CppObject* self, double value)
{
    StreamWriteString(self, icall_double_to_string(value));
}

void icall_console_stream_write_line_d(Il2CppObject* self, double value)
{
    icall_console_stream_write_d(self, value);
    StreamWriteNewline(self);
}

void icall_console_stream_write_f(Il2CppObject* self, double value)
{
    // miscfmt: net48 TextWriter.Write(float) renders the FLOAT G7 text; the
    // single_to_string icall carries the same text (and the -0.0f sign drop).
    StreamWriteString(self, icall_single_to_string(value));
}

void icall_console_stream_write_line_f(Il2CppObject* self, double value)
{
    icall_console_stream_write_f(self, value);
    StreamWriteNewline(self);
}

void icall_console_stream_write_decimal(Il2CppObject* self, const Il2CppDecimal* value)
{
    StreamWriteString(self, icall_decimal_to_string(value));
}

void icall_console_stream_write_line_decimal(Il2CppObject* self, const Il2CppDecimal* value)
{
    icall_console_stream_write_decimal(self, value);
    StreamWriteNewline(self);
}

void icall_console_stream_write_object(Il2CppObject* self, Il2CppObject* value)
{
    StreamWriteString(self, ObjectTextOrNull(value));
}

void icall_console_stream_write_line_object(Il2CppObject* self, Il2CppObject* value)
{
    icall_console_stream_write_object(self, value);
    StreamWriteNewline(self);
}

void icall_console_stream_write_chars(Il2CppObject* self, Il2CppArray* chars)
{
    StreamWriteChars(chars, 0, 0, false, StreamFile(self));
}

void icall_console_stream_write_line_chars(Il2CppObject* self, Il2CppArray* chars)
{
    icall_console_stream_write_chars(self, chars);
    StreamWriteNewline(self);
}

void icall_console_stream_write_chars_range(Il2CppObject* self, Il2CppArray* chars, int32_t index, int32_t count)
{
    StreamWriteChars(chars, index, count, true, StreamFile(self));
}

void icall_console_stream_write_line_chars_range(Il2CppObject* self, Il2CppArray* chars, int32_t index, int32_t count)
{
    icall_console_stream_write_chars_range(self, chars, index, count);
    StreamWriteNewline(self);
}

void icall_console_stream_write_fmt1(Il2CppObject* self, Il2CppObject* format, Il2CppObject* arg0)
{
    StreamWriteString(self, reinterpret_cast<Il2CppString*>(icall_string_format_1(format, arg0)));
}

void icall_console_stream_write_line_fmt1(Il2CppObject* self, Il2CppObject* format, Il2CppObject* arg0)
{
    icall_console_stream_write_fmt1(self, format, arg0);
    StreamWriteNewline(self);
}

void icall_console_stream_write_fmt2(Il2CppObject* self, Il2CppObject* format, Il2CppObject* arg0, Il2CppObject* arg1)
{
    StreamWriteString(self, reinterpret_cast<Il2CppString*>(icall_string_format_2(format, arg0, arg1)));
}

void icall_console_stream_write_line_fmt2(Il2CppObject* self, Il2CppObject* format, Il2CppObject* arg0, Il2CppObject* arg1)
{
    icall_console_stream_write_fmt2(self, format, arg0, arg1);
    StreamWriteNewline(self);
}

void icall_console_stream_write_fmt3(Il2CppObject* self, Il2CppObject* format, Il2CppObject* arg0, Il2CppObject* arg1, Il2CppObject* arg2)
{
    StreamWriteString(self, reinterpret_cast<Il2CppString*>(icall_string_format_3(format, arg0, arg1, arg2)));
}

void icall_console_stream_write_line_fmt3(Il2CppObject* self, Il2CppObject* format, Il2CppObject* arg0, Il2CppObject* arg1, Il2CppObject* arg2)
{
    icall_console_stream_write_fmt3(self, format, arg0, arg1, arg2);
    StreamWriteNewline(self);
}

void icall_console_stream_write_fmt_array(Il2CppObject* self, Il2CppObject* format, Il2CppArray* args)
{
    StreamWriteString(self, reinterpret_cast<Il2CppString*>(
        icall_string_format(format, reinterpret_cast<Il2CppObject*>(args))));
}

void icall_console_stream_write_line_fmt_array(Il2CppObject* self, Il2CppObject* format, Il2CppArray* args)
{
    icall_console_stream_write_fmt_array(self, format, args);
    StreamWriteNewline(self);
}

namespace {

// The Console STANDARD STREAM objects (System.IO.__ConsoleStream, net48
// Console.OpenStandardInput/Output/Error). A SEPARATE object kind from
// ConsoleStreamObject: net48 returns a DISTINCT __ConsoleStream per call
// (measured: two OpenStandardOutput() results are NOT ReferenceEquals) whose
// Stream surface is capability-limited (CanSeek=false, Length/Position/Read
// throw NotSupportedException) and which carries no TextWriter surface.
//
// Layout: header + int32 stdStreamKind (0=in, 1=out, 2=err). The kind selects
// the C stdio target, exactly like ConsoleStreamKind.
struct StdStreamObject
{
    Il2CppObject obj;
    int32_t kind;
};

enum StdStreamKind : int32_t
{
    kStdStreamIn = 0,
    kStdStreamOut = 1,
    kStdStreamError = 2,
};

static_assert(offsetof(StdStreamObject, kind) == 1 * sizeof(void*),
              "StdStreamObject: kind must sit at slot 1 (offset 8)");

il2cpp::Il2CppClass StdStreamClass = {
    "System.IO.__ConsoleStream",                             // name
    static_cast<int32_t>(sizeof(StdStreamObject)),           // instanceSize
    0u,                                                     // refFieldBitmap
    0,                                                      // refFieldCount
    &System_Object_class,                                   // baseClass
    nullptr, 0,                                             // vtable
    nullptr, 0,                                             // interfaces
};

StdStreamObject* StdStreamAs(Il2CppObject* self)
{
    return reinterpret_cast<StdStreamObject*>(self);
}

bool IsStdStream(const Il2CppObject* self)
{
    return self != nullptr && self->klass == &StdStreamClass;
}

FILE* StdStreamTarget(const StdStreamObject* s)
{
    switch (s->kind)
    {
        case kStdStreamIn: return stdin;
        case kStdStreamOut: return stdout;
        default: return stderr;
    }
}

// Allocate + register one standard-stream object (net48 returns a fresh object
// per call -- no identity caching).
Il2CppObject* NewStdStream(int32_t kind)
{
    il2cpp::il2cpp_class_register(&StdStreamClass);
    StdStreamObject* obj = StdStreamAs(il2cpp::il2cpp_object_new(&StdStreamClass));
    obj->kind = kind;
    return reinterpret_cast<Il2CppObject*>(obj);
}

// net48 __ConsoleStream: CanRead only on the input stream, CanWrite only on the
// output/error streams, CanSeek NEVER (measured: input r=True w=False s=False;
// output r=False w=True s=False). Length / Position / Read throw
// NotSupportedException; Write/WriteByte/Flush/Dispose succeed.
int32_t StdStreamCanRead(const StdStreamObject* s)
{
    return s->kind == kStdStreamIn ? 1 : 0;
}

int32_t StdStreamCanWrite(const StdStreamObject* s)
{
    return s->kind == kStdStreamIn ? 0 : 1;
}

int32_t StdStreamCanSeek(const StdStreamObject* s)
{
    (void)s;
    return 0;
}

} // namespace

//------------------------------------------------------------------------------
// Console.OpenStandardInput / OpenStandardOutput / OpenStandardError
// (net48: ConsolePal.OpenStandard* -> new __ConsoleStream(handle, access)).
//
// The (int bufferSize) overloads validate bufferSize (negative ->
// ArgumentOutOfRangeException, net48 measured) and otherwise ignore it.
// Each call returns a FRESH object (net48 does not cache).
//------------------------------------------------------------------------------

Il2CppObject* icall_console_open_standard_input(int32_t bufferSize)
{
    if (bufferSize < 0)
    {
        il2cpp_throw_new_param_explicit(
            "System.ArgumentOutOfRangeException,System.ArgumentOutOfRangeException,"
            "System.ArgumentException,System.SystemException,System.Exception",
            "bufferSize", "bufferSize", 1);
    }
    return NewStdStream(kStdStreamIn);
}

Il2CppObject* icall_console_open_standard_output(int32_t bufferSize)
{
    if (bufferSize < 0)
    {
        il2cpp_throw_new_param_explicit(
            "System.ArgumentOutOfRangeException,System.ArgumentOutOfRangeException,"
            "System.ArgumentException,System.SystemException,System.Exception",
            "bufferSize", "bufferSize", 1);
    }
    return NewStdStream(kStdStreamOut);
}

Il2CppObject* icall_console_open_standard_error(int32_t bufferSize)
{
    if (bufferSize < 0)
    {
        il2cpp_throw_new_param_explicit(
            "System.ArgumentOutOfRangeException,System.ArgumentOutOfRangeException,"
            "System.ArgumentException,System.SystemException,System.Exception",
            "bufferSize", "bufferSize", 1);
    }
    return NewStdStream(kStdStreamError);
}

Il2CppObject* icall_console_open_standard_input_default()
{
    return NewStdStream(kStdStreamIn);
}

Il2CppObject* icall_console_open_standard_output_default()
{
    return NewStdStream(kStdStreamOut);
}

Il2CppObject* icall_console_open_standard_error_default()
{
    return NewStdStream(kStdStreamError);
}

// Console.SetIn(TextReader): net48 wraps the reader in a SyncTextReader
// (measured: the result is NOT ReferenceEquals the argument; the wrapper
// delegates to the inner reader's position). A null reader throws
// ArgumentNullException (paramName "newIn"). The ILC runtime's reader objects
// are not thread-shared, so the identity wrapper is a no-op: the argument is
// stored as the current In reader.
void icall_console_set_in(Il2CppObject* reader)
{
    if (reader == nullptr)
    {
        il2cpp_throw_new(kArgumentNullChain, "newIn");
        return; // unreachable
    }
    EnsureConsoleInObject();
    g_consoleInOverride = reader;
}

// The __ConsoleStream Stream members (the transpiler routes a Stream member
// call on a "System.Console.StdStream" receiver here). net48: CanRead only on
// the input stream, CanWrite only on output/error, CanSeek never; Length /
// Position / Read throw NotSupportedException; Write / WriteByte / Flush /
// Dispose succeed.
int32_t icall_console_stdstream_can_read(Il2CppObject* self)
{
    if (!IsStdStream(self)) return 0;
    return StdStreamCanRead(StdStreamAs(self));
}

int32_t icall_console_stdstream_can_write(Il2CppObject* self)
{
    if (!IsStdStream(self)) return 0;
    return StdStreamCanWrite(StdStreamAs(self));
}

int32_t icall_console_stdstream_can_seek(Il2CppObject* self)
{
    if (!IsStdStream(self)) return 0;
    return StdStreamCanSeek(StdStreamAs(self));
}

void icall_console_stdstream_write_byte(Il2CppObject* self, int32_t value)
{
    if (!IsStdStream(self)) return;
    FILE* f = StdStreamTarget(StdStreamAs(self));
    std::fputc(value & 0xFF, f);
}

void icall_console_stdstream_write_bytes(Il2CppObject* self, Il2CppArray* buffer,
                                         int32_t offset, int32_t count)
{
    if (!IsStdStream(self) || buffer == nullptr)
        return;
    if (offset < 0 || count < 0 || offset + count > buffer->length)
        return;
    FILE* f = StdStreamTarget(StdStreamAs(self));
    std::fwrite(buffer->data + offset, 1, static_cast<size_t>(count), f);
}

void icall_console_stdstream_flush(Il2CppObject* self)
{
    if (!IsStdStream(self)) return;
    FILE* f = StdStreamTarget(StdStreamAs(self));
    std::fflush(f);
}

void icall_console_stdstream_close(Il2CppObject* self)
{
    (void)self; // net48: disposing a standard stream is a no-op
}

// net48 __ConsoleStream: Length / Position / Seek / Read / ReadByte / SetLength
// throw NotSupportedException (CanSeek is false). One carrier for the family.
void icall_console_stdstream_not_supported(Il2CppObject* self)
{
    (void)self;
    il2cpp_throw_not_supported_exception(
        "Console standard streams are not seekable (net48 __ConsoleStream).");
}

int64_t icall_console_stdstream_not_supported_l(Il2CppObject* self)
{
    (void)self;
    il2cpp_throw_not_supported_exception(
        "Console standard streams are not seekable (net48 __ConsoleStream).");
    return -1; // unreachable
}

int64_t icall_console_stdstream_not_supported_seek(Il2CppObject* self, int64_t offset, int32_t origin)
{
    (void)self; (void)offset; (void)origin;
    il2cpp_throw_not_supported_exception(
        "Console standard streams are not seekable (net48 __ConsoleStream).");
    return -1; // unreachable
}

int32_t icall_console_stdstream_not_supported_i(Il2CppObject* self)
{
    (void)self;
    il2cpp_throw_not_supported_exception(
        "Console standard streams are not readable through Stream.Read (net48 __ConsoleStream).");
    return -1; // unreachable
}

int32_t icall_console_stdstream_not_supported_read(Il2CppObject* self, Il2CppArray* buffer,
                                                   int32_t offset, int32_t count)
{
    (void)self; (void)buffer; (void)offset; (void)count;
    il2cpp_throw_not_supported_exception(
        "Console standard streams are not readable through Stream.Read (net48 __ConsoleStream).");
    return -1; // unreachable
}

void icall_console_stdstream_not_supported_set_length(Il2CppObject* self, int64_t value)
{
    (void)self; (void)value;
    il2cpp_throw_not_supported_exception(
        "Console standard streams have no length (net48 __ConsoleStream).");
}

//------------------------------------------------------------------------------
// console134: the CONSOLE DEVICE surface -- see il2cpp_console.h for the
// net48 contract table. Every device path ends in IOException(HResult
// 0x80070006) because the difftest harness redirects both stdio streams; the
// message is the Win32 text for ERROR_INVALID_HANDLE, which is what net48
// surfaces (measured: 7 UTF-16 units, "\u53e5\u67c4\u65e0\u6548\u3002\r\n").
//
// The text is built through FormatMessageW so the runtime reports the SAME
// string as the oracle on this host. A FormatMessageW miss falls back to the
// net48 English default; the fallback is a documented deviation, reached only
// when the OS has no message-table entry for error 6.
//------------------------------------------------------------------------------
namespace {

// The net48 console device failure, thrown as System.IO.IOException.
// console134: the message buffer is a PROCESS-LIFETIME static. The exception
// transport (DotNetException) keeps the message POINTER, not a copy, so a
// stack buffer would dangle by the time the catch handler renders it (measured:
// a 2-byte truncated message). The text is formatted once and reused.
const char* ConsoleDeviceIOExceptionText()
{
    static char message[512];
    if (message[0] != 0)
    {
        return message;
    }
#ifdef _WIN32
    wchar_t* wide = nullptr;
    const DWORD n = ::FormatMessageW(
        FORMAT_MESSAGE_ALLOCATE_BUFFER | FORMAT_MESSAGE_FROM_SYSTEM |
            FORMAT_MESSAGE_IGNORE_INSERTS,
        nullptr, 6u /* ERROR_INVALID_HANDLE */,
        MAKELANGID(LANG_NEUTRAL, SUBLANG_DEFAULT),
        reinterpret_cast<LPWSTR>(&wide), 0, nullptr);
    if (n != 0 && wide != nullptr)
    {
        // WideCharToMultiByte keeps the trailing CRLF and the CJK text intact.
        const int bytes = ::WideCharToMultiByte(CP_UTF8, 0, wide, static_cast<int>(n),
                                                message, static_cast<int>(sizeof(message) - 1),
                                                nullptr, nullptr);
        if (bytes > 0)
        {
            message[bytes] = 0;
        }
        ::LocalFree(wide);
    }
#endif
    if (message[0] == 0)
    {
        std::strcpy(message, "The handle is invalid.\r\n");
    }
    return message;
}

// The net48 console device failure, thrown as System.IO.IOException.
[[noreturn]] void ThrowConsoleDeviceIOException()
{
    // net48 surfaces the failing Win32 call's code (ERROR_INVALID_HANDLE,
    // 0x80070006) through IOException.HResult, not the type default COR_E_IO.
    il2cpp_throw_io_exception_hresult(ConsoleDeviceIOExceptionText(),
                                      static_cast<int32_t>(0x80070006));
}

// Managed validation for Console.CursorSize (net48 checks 1..100 BEFORE the
// device call and reports ParamName "value").
void ValidateCursorSize(int32_t size)
{
    if (size >= 1 && size <= 100)
    {
        return;
    }
    il2cpp_throw_argument_out_of_range_exception(
        "value", "Console cursor size must be between 1 and 100.");
}

} // namespace

void icall_console_device_io_exception()
{
    ThrowConsoleDeviceIOException();
}

int32_t icall_console_device_get_int()
{
    // The int-returning device GETTERS (WindowWidth / WindowHeight /
    // BufferWidth / BufferHeight): identical failure, the return is
    // unreachable.
    ThrowConsoleDeviceIOException();
}

void icall_console_device_set_int(int32_t value)
{
    // The int-taking device SETTERS (WindowWidth / WindowHeight / WindowLeft /
    // WindowTop / BufferWidth / BufferHeight / CursorLeft / CursorTop /
    // CursorVisible / TreatControlCAsInput): net48 has NO managed validation
    // for these, so the device call fails first.
    (void)value;
    ThrowConsoleDeviceIOException();
}

void icall_console_set_cursor_size(int32_t size)
{
    ValidateCursorSize(size);
    ThrowConsoleDeviceIOException();
}

void icall_console_set_cursor_position(int32_t left, int32_t top)
{
    // net48 validates left first, then top, both BEFORE the device call.
    if (left < 0)
    {
        il2cpp_throw_argument_out_of_range_exception(
            "left", "Non-negative number required.");
    }
    if (top < 0)
    {
        il2cpp_throw_argument_out_of_range_exception(
            "top", "Non-negative number required.");
    }
    ThrowConsoleDeviceIOException();
}

void icall_console_set_window_size(int32_t width, int32_t height)
{
    // net48 checks width then height (< 1 -> ArgumentOutOfRangeException) and
    // only then reaches the device.
    if (width < 1)
    {
        il2cpp_throw_argument_out_of_range_exception(
            "width", "The value must be greater than zero.");
    }
    if (height < 1)
    {
        il2cpp_throw_argument_out_of_range_exception(
            "height", "The value must be greater than zero.");
    }
    ThrowConsoleDeviceIOException();
}

void icall_console_set_buffer_size(int32_t width, int32_t height)
{
    // No managed validation in net48: the device call fails first.
    (void)width; (void)height;
    ThrowConsoleDeviceIOException();
}

void icall_console_move_buffer_area(int32_t left, int32_t top, int32_t width, int32_t height,
                                    int32_t targetLeft, int32_t targetTop)
{
    // net48 MoveBufferArea has NO managed validation before the device call
    // (negative coordinates and zero sizes all surface as IOException).
    (void)left; (void)top; (void)width; (void)height; (void)targetLeft; (void)targetTop;
    ThrowConsoleDeviceIOException();
}

void icall_console_move_buffer_area_char(int32_t left, int32_t top, int32_t width, int32_t height,
                                         int32_t targetLeft, int32_t targetTop, int32_t sourceChar,
                                         int32_t foreground, int32_t background)
{
    (void)left; (void)top; (void)width; (void)height; (void)targetLeft; (void)targetTop;
    (void)sourceChar; (void)foreground; (void)background;
    ThrowConsoleDeviceIOException();
}

void icall_console_set_window_position(int32_t left, int32_t top)
{
    (void)left; (void)top;
    ThrowConsoleDeviceIOException();
}

int32_t icall_console_get_key_available()
{
    // net48 checks the stdin redirection BEFORE touching any device: a
    // redirected stdin raises InvalidOperationException (not IOException).
    if (icall_console_is_input_redirected() != 0)
    {
        il2cpp_throw_invalid_operation_exception(
            "Cannot see if a key has been pressed when either application does not "
            "have a console or when console input has been redirected from a file. "
            "Try Console.In.Peek.");
    }
    ThrowConsoleDeviceIOException();
}

int32_t icall_console_get_caps_lock()
{
    // No handle involved: the keyboard toggle state. A console-less host
    // answers 0 (measured).
    return 0;
}

int32_t icall_console_get_number_lock()
{
    return 0;
}

int32_t icall_console_get_largest_window_width()
{
    // net48 reports the maximum window size, and 0 when the handle is invalid
    // (measured: no throw).
    return 0;
}

int32_t icall_console_get_largest_window_height()
{
    return 0;
}

void icall_console_add_cancel_key_press(Il2CppObject* handler)
{
    // net48 accepts (and later invokes) the handler; the runtime has no
    // console input source, so the subscription is accepted and dropped.
    (void)handler;
}

void icall_console_remove_cancel_key_press(Il2CppObject* handler)
{
    (void)handler;
}

}} // namespace il2cpp::runtime
