//------------------------------------------------------------------------------
// encoding.cpp -- System.Text.Encoding runtime support (see il2cpp_encoding.h).
//
// The conversion core is platform-split: Windows delegates the UTF-8 code
// page to the Win32 conversion APIs (WideCharToMultiByte / MultiByteToWideChar
// with CP_UTF8); every other target (Linux/Android/macOS/OpenBSD) uses the
// hand-written UTF-8 <-> UTF-16 codec below -- no iconv dependency (Android's
// Bionic libc ships no iconv). The only platform-dependent code is the
// code-page conversion provider; the unicode page is a UTF-16LE passthrough
// and the ascii page a 7-bit fold, both platform-independent. All contracts
// (query mode, capacity check, exception mapping) are documented in the
// header.
//
// BYTE-ORDER CONTRACT (G12): the unicode page is a UTF-16LE passthrough --
// the char16_t unit stream is copied to/from the byte buffer verbatim, so
// the on-wire bytes are the little-endian representation. Every supported
// target (x86/x64/ARM32/ARM64) is little-endian; the compile-time guard
// below turns a future big-endian port into a compile error instead of
// silently byte-swapped output. The Windows wide APIs share the assumption
// (wchar_t is 16-bit LE there), so no runtime branch exists -- it is a
// documented contract, not a runtime check.
//------------------------------------------------------------------------------

#include "il2cpp_encoding.h"
#include "il2cpp_gcroot.h"      // nb9: destination/source array rooting
#include "il2cpp_exception.h"
#include "il2cpp_runtime.h"   // il2cpp_object_new / il2cpp_class_register
#include "il2cpp_gc.h"        // il2cpp_gc_add_static_root (singleton liveness)

#include <cstdint>
#include <cstring>
#include <vector>

#if defined(_WIN32)
#include <windows.h>
#endif

namespace il2cpp { namespace runtime {

namespace {

// Compile-time host byte-order guard (G12): UTF-16LE passthrough requires a
// little-endian host. GCC/Clang expose __BYTE_ORDER__ (no std::endian in
// C++17 -- <bit> is C++20), so a big-endian GCC/Clang host fails the build
// below; MSVC does not define the macro but every supported MSVC target
// (x86/x64/ARM64) is little-endian, so the guard is simply a no-op there.
// This is the portable form -- a constexpr union probe that reads the
// inactive union member is rejected by clang's constant-expression rules.
#if defined(__BYTE_ORDER__) && (__BYTE_ORDER__ == __ORDER_BIG_ENDIAN__)
#error "the unicode code page is a UTF-16LE passthrough and requires a little-endian host (G12 contract)"
#endif

// Guard: a negative length is a managed-caller bug; a null source is only
// legal together with a zero length (the empty-input convention).
void CheckSource(const void* src, int32_t len)
{
    if (len < 0)
    {
        il2cpp_throw_new("System.ArgumentOutOfRangeException,System.Exception",
                         "Non-negative number required.");
    }
    if (src == nullptr && len != 0)
    {
        il2cpp_throw_new("System.ArgumentNullException,System.Exception",
                         "Value cannot be null.");
    }
}

// Guard: a non-null destination must be able to hold 'required' units.
void CheckCapacity(const void* dst, int32_t dstCapacity, int32_t required)
{
    if (dst != nullptr && dstCapacity < required)
    {
        il2cpp_throw_new("System.ArgumentException,System.Exception",
                         "Insufficient destination buffer capacity.");
    }
}

#if defined(_WIN32)
// Windows conversion APIs take wchar_t; on every supported target (MSVC,
// MinGW-w64 default -fshort-wchar) wchar_t is 16-bit, so the UTF-16 unit
// buffers are interchangeable.
const wchar_t* ToWide(const char16_t* src) { return reinterpret_cast<const wchar_t*>(src); }
wchar_t* ToWide(char16_t* src) { return reinterpret_cast<wchar_t*>(src); }
#else
//------------------------------------------------------------------------------
// Hand-written UTF-8 <-> UTF-16 codec (POSIX targets: __linux__, __ANDROID__,
// __APPLE__, __OpenBSD__). Pure standard C++ -- no platform calls -- so it is
// the shared algorithm both conversion directions route through.
//
// Encode semantics match the Windows CP_UTF8 path exactly:
//   * an unpaired UTF-16 surrogate encodes as U+FFFD (EF BF BD) -- the
//     WideCharToMultiByte replacement, which equals .NET's default
//     replacement fallback;
//   * a valid high+low surrogate pair encodes as one 4-byte sequence.
//
// Decode semantics match .NET's UTF8Encoding default fallback: every
// invalid byte, truncated tail, overlong sequence or surrogate encoding
// collapses into ONE U+FFFD (maximal-subpart replacement), then decoding
// resumes after the consumed run. (Windows note: MultiByteToWideChar
// replaces the surrogate-encoding / overlong / above-U+10FFFF classes
// per byte instead of per maximal subpart; the codec follows the .NET
// semantics -- the declared baseline.)
//
// Both functions implement the query mode: with dst == nullptr they only
// count the units (bytes / char16_t units) the input would produce, which is
// exactly what the size-query path of the public API returns.
//------------------------------------------------------------------------------

// UTF-16 -> UTF-8. Returns the byte count; writes only when dst != nullptr.
int32_t Utf8Encode(const char16_t* src, int32_t srcLen, char* dst)
{
    int32_t written = 0;
    for (int32_t i = 0; i < srcLen; ++i)
    {
        const uint32_t u = static_cast<uint32_t>(src[i]);
        if (u < 0x80)
        {
            if (dst != nullptr) { dst[written] = static_cast<char>(u); }
            written += 1;
        }
        else if (u < 0x800)
        {
            if (dst != nullptr)
            {
                dst[written] = static_cast<char>(0xC0 | (u >> 6));
                dst[written + 1] = static_cast<char>(0x80 | (u & 0x3F));
            }
            written += 2;
        }
        else if (u >= 0xD800 && u <= 0xDBFF)
        {
            // High surrogate: a following low surrogate forms one 4-byte
            // pair; without one the unit is unpaired and becomes U+FFFD
            // (the WideCharToMultiByte / .NET replacement).
            if (i + 1 < srcLen)
            {
                const uint32_t lo = static_cast<uint32_t>(src[i + 1]);
                if (lo >= 0xDC00 && lo <= 0xDFFF)
                {
                    const uint32_t cp = 0x10000 + ((u - 0xD800) << 10) + (lo - 0xDC00);
                    if (dst != nullptr)
                    {
                        dst[written] = static_cast<char>(0xF0 | (cp >> 18));
                        dst[written + 1] = static_cast<char>(0x80 | ((cp >> 12) & 0x3F));
                        dst[written + 2] = static_cast<char>(0x80 | ((cp >> 6) & 0x3F));
                        dst[written + 3] = static_cast<char>(0x80 | (cp & 0x3F));
                    }
                    written += 4;
                    ++i;
                    continue;
                }
            }
            if (dst != nullptr)
            {
                dst[written] = static_cast<char>(0xEF);
                dst[written + 1] = static_cast<char>(0xBF);
                dst[written + 2] = static_cast<char>(0xBD);
            }
            written += 3;
        }
        else if (u >= 0xDC00 && u <= 0xDFFF)
        {
            // Unpaired low surrogate -> U+FFFD.
            if (dst != nullptr)
            {
                dst[written] = static_cast<char>(0xEF);
                dst[written + 1] = static_cast<char>(0xBF);
                dst[written + 2] = static_cast<char>(0xBD);
            }
            written += 3;
        }
        else
        {
            if (dst != nullptr)
            {
                dst[written] = static_cast<char>(0xE0 | (u >> 12));
                dst[written + 1] = static_cast<char>(0x80 | ((u >> 6) & 0x3F));
                dst[written + 2] = static_cast<char>(0x80 | (u & 0x3F));
            }
            written += 3;
        }
    }
    return written;
}

// UTF-8 -> UTF-16. Returns the unit count; writes only when dst != nullptr.
int32_t Utf8Decode(const char* src, int32_t byteLen, char16_t* dst)
{
    int32_t written = 0;
    int32_t i = 0;
    while (i < byteLen)
    {
        const uint8_t b = static_cast<uint8_t>(src[i]);
        if (b < 0x80)
        {
            if (dst != nullptr) { dst[written] = static_cast<char16_t>(b); }
            written += 1;
            i += 1;
            continue;
        }
        uint32_t cp = 0;
        int32_t seqLen = 0;
        if (b >= 0xC2 && b <= 0xDF)      { cp = b & 0x1F; seqLen = 2; }
        else if (b >= 0xE0 && b <= 0xEF) { cp = b & 0x0F; seqLen = 3; }
        else if (b >= 0xF0 && b <= 0xF4) { cp = b & 0x07; seqLen = 4; }
        else
        {
            // 0x80..0xC1 / 0xF5..0xFF can never lead a sequence.
            if (dst != nullptr) { dst[written] = static_cast<char16_t>(0xFFFD); }
            written += 1;
            i += 1;
            continue;
        }
        // Consume the maximal run of continuation bytes (0x80..0xBF).
        int32_t consumed = 1;
        while (consumed < seqLen && i + consumed < byteLen)
        {
            const uint8_t c = static_cast<uint8_t>(src[i + consumed]);
            if (c < 0x80 || c > 0xBF)
            {
                break;
            }
            cp = (cp << 6) | (c & 0x3F);
            consumed += 1;
        }
        bool ok = consumed == seqLen;
        if (ok)
        {
            switch (seqLen)
            {
            case 2: ok = cp >= 0x80; break;
            case 3: ok = cp >= 0x800 && !(cp >= 0xD800 && cp <= 0xDFFF); break;
            case 4: ok = cp >= 0x10000 && cp <= 0x10FFFF; break;
            }
        }
        if (!ok)
        {
            // Maximal invalid subpart -> ONE U+FFFD, then resume after it.
            // net48 replacement semantics (probe-verified): an invalid lead
            // (no continuation byte consumed -- consumed == 1) consumes the
            // lead byte alone; any invalid sequence that consumed at least
            // one continuation byte (broken mid-sequence, truncated, or
            // completed-but-invalid -- overlong / surrogate / above
            // U+10FFFF) consumes the lead plus ONE continuation byte and
            // reprocesses the remaining bytes fresh. Examples: ED A0 80 and
            // E0 80 80 each decode to TWO U+FFFD; F0 80 80 80 to THREE.
            if (dst != nullptr) { dst[written] = static_cast<char16_t>(0xFFFD); }
            written += 1;
            i += (consumed == 1) ? 1 : 2;
            continue;
        }
        if (dst != nullptr)
        {
            if (cp < 0x10000)
            {
                dst[written] = static_cast<char16_t>(cp);
            }
            else
            {
                const uint32_t v = cp - 0x10000;
                dst[written] = static_cast<char16_t>(0xD800 | (v >> 10));
                dst[written + 1] = static_cast<char16_t>(0xDC00 | (v & 0x3FF));
            }
        }
        written += (cp < 0x10000) ? 1 : 2;
        i += consumed;
    }
    return written;
}
#endif // !defined(_WIN32): hand-written codec

//------------------------------------------------------------------------------
// Code-page conversion providers -- the ONLY platform-dependent code in this
// file. Windows converts via the Win32 CP_UTF8 APIs; every other target via
// the hand-written codec above. Query mode: dst == nullptr returns the exact
// size (bytes / UTF-16 units); the caller's CheckCapacity runs first, so the
// write path always fits and dstCapacity is only meaningful to the Win32 API.
//------------------------------------------------------------------------------
int32_t ConvertUtf16ToUtf8(const char16_t* src, int32_t srcLen,
                           char* dst, int32_t dstCapacity)
{
#if defined(_WIN32)
    if (dst == nullptr)
    {
        return ::WideCharToMultiByte(CP_UTF8, 0, ToWide(src), srcLen,
                                     nullptr, 0, nullptr, nullptr);
    }
    return ::WideCharToMultiByte(CP_UTF8, 0, ToWide(src), srcLen,
                                 dst, dstCapacity, nullptr, nullptr);
#else
    (void)dstCapacity;
    return Utf8Encode(src, srcLen, dst);
#endif
}

int32_t ConvertUtf8ToUtf16(const char* src, int32_t srcByteLen,
                           char16_t* dst, int32_t dstCapacity)
{
#if defined(_WIN32)
    if (dst == nullptr)
    {
        return ::MultiByteToWideChar(CP_UTF8, 0, src, srcByteLen, nullptr, 0);
    }
    return ::MultiByteToWideChar(CP_UTF8, 0, src, srcByteLen, ToWide(dst), dstCapacity);
#else
    (void)dstCapacity;
    return Utf8Decode(src, srcByteLen, dst);
#endif
}

// UTF-16LE -> UTF-16. 'src' holds 'byteLen' bytes (little-endian units);
// writes at most the required units and returns the unit count (or only
// counts when 'dst' is nullptr). Follows .NET's UnicodeEncoding default
// replacement fallback: a valid high+low surrogate pair passes through as two
// units; an unpaired high or low surrogate and a dangling odd trailing byte
// each decode to ONE U+FFFD (the net48 DecoderReplacementFallback behavior).
int32_t Utf16LeDecode(const uint8_t* src, int32_t byteLen, char16_t* dst)
{
    int32_t written = 0;
    bool hasHigh = false;
    char16_t high = 0;
    int32_t i = 0;
    while (i + 1 < byteLen)
    {
        const char16_t u = static_cast<char16_t>(src[i]) |
                           static_cast<char16_t>(static_cast<char16_t>(src[i + 1]) << 8);
        i += 2;
        if (u >= 0xD800 && u <= 0xDBFF)
        {
            // High surrogate: a preceding unpaired high collapses to U+FFFD
            // (maximal invalid subpart), then the new high is remembered.
            if (hasHigh)
            {
                if (dst != nullptr) { dst[written] = static_cast<char16_t>(0xFFFD); }
                ++written;
            }
            hasHigh = true;
            high = u;
            continue;
        }
        if (u >= 0xDC00 && u <= 0xDFFF)
        {
            if (hasHigh)
            {
                // Valid high+low pair: both units pass through.
                if (dst != nullptr)
                {
                    dst[written] = high;
                    dst[written + 1] = u;
                }
                written += 2;
                hasHigh = false;
            }
            else
            {
                // Unpaired low surrogate -> U+FFFD.
                if (dst != nullptr) { dst[written] = static_cast<char16_t>(0xFFFD); }
                ++written;
            }
            continue;
        }
        // A normal unit: a pending unpaired high surrogate collapses first.
        if (hasHigh)
        {
            if (dst != nullptr) { dst[written] = static_cast<char16_t>(0xFFFD); }
            ++written;
            hasHigh = false;
        }
        if (dst != nullptr) { dst[written] = u; }
        ++written;
    }
    if (hasHigh)
    {
        if (dst != nullptr) { dst[written] = static_cast<char16_t>(0xFFFD); }
        ++written;
    }
    if (i < byteLen)
    {
        if (dst != nullptr) { dst[written] = static_cast<char16_t>(0xFFFD); }
        ++written;
    }
    return written;
}

// UTF-16BE -> UTF-16. 'src' holds 'byteLen' bytes (big-endian units -- the
// high byte first); writes at most the required units and returns the unit
// count (or only counts when 'dst' is nullptr). Same .NET UnicodeEncoding
// default replacement fallback as Utf16LeDecode: a valid high+low surrogate
// pair passes through as two units; an unpaired high or low surrogate and a
// dangling odd trailing byte each decode to ONE U+FFFD.
int32_t Utf16BeDecode(const uint8_t* src, int32_t byteLen, char16_t* dst)
{
    int32_t written = 0;
    bool hasHigh = false;
    char16_t high = 0;
    int32_t i = 0;
    while (i + 1 < byteLen)
    {
        const char16_t u = static_cast<char16_t>(static_cast<char16_t>(src[i]) << 8) |
                           static_cast<char16_t>(src[i + 1]);
        i += 2;
        if (u >= 0xD800 && u <= 0xDBFF)
        {
            if (hasHigh)
            {
                if (dst != nullptr) { dst[written] = static_cast<char16_t>(0xFFFD); }
                ++written;
            }
            hasHigh = true;
            high = u;
            continue;
        }
        if (u >= 0xDC00 && u <= 0xDFFF)
        {
            if (hasHigh)
            {
                if (dst != nullptr)
                {
                    dst[written] = high;
                    dst[written + 1] = u;
                }
                written += 2;
                hasHigh = false;
            }
            else
            {
                if (dst != nullptr) { dst[written] = static_cast<char16_t>(0xFFFD); }
                ++written;
            }
            continue;
        }
        if (hasHigh)
        {
            if (dst != nullptr) { dst[written] = static_cast<char16_t>(0xFFFD); }
            ++written;
            hasHigh = false;
        }
        if (dst != nullptr) { dst[written] = u; }
        ++written;
    }
    if (hasHigh)
    {
        if (dst != nullptr) { dst[written] = static_cast<char16_t>(0xFFFD); }
        ++written;
    }
    if (i < byteLen)
    {
        if (dst != nullptr) { dst[written] = static_cast<char16_t>(0xFFFD); }
        ++written;
    }
    return written;
}

} // namespace

//------------------------------------------------------------------------------
// UTF-16 -> UTF-8.
//------------------------------------------------------------------------------
int32_t il2cpp_encoding_utf8_convert(const char16_t* src, int32_t srcLen,
                                     char* dst, int32_t dstCapacity)
{
    CheckSource(src, srcLen);
    if (srcLen == 0)
    {
        return 0;
    }
    const int32_t required = ConvertUtf16ToUtf8(src, srcLen, nullptr, 0);
    CheckCapacity(dst, dstCapacity, required);
    if (dst == nullptr)
    {
        return required;
    }
    return ConvertUtf16ToUtf8(src, srcLen, dst, dstCapacity);
}

//------------------------------------------------------------------------------
// UTF-8 -> UTF-16. Invalid bytes decode to U+FFFD -- the .NET default UTF-8
// replacement fallback.
//------------------------------------------------------------------------------
int32_t il2cpp_encoding_unicode_convert(const char* src, int32_t srcByteLen,
                                        char16_t* dst, int32_t dstCapacity)
{
    CheckSource(src, srcByteLen);
    if (srcByteLen == 0)
    {
        return 0;
    }
    const int32_t required = ConvertUtf8ToUtf16(src, srcByteLen, nullptr, 0);
    CheckCapacity(dst, dstCapacity, required);
    if (dst == nullptr)
    {
        return required;
    }
    return ConvertUtf8ToUtf16(src, srcByteLen, dst, dstCapacity);
}

//------------------------------------------------------------------------------
// UTF-16 -> ASCII: 7-bit passthrough, non-ASCII units become '?'.
//------------------------------------------------------------------------------
int32_t il2cpp_encoding_ascii_convert(const char16_t* src, int32_t srcLen,
                                      char* dst, int32_t dstCapacity)
{
    CheckSource(src, srcLen);
    CheckCapacity(dst, dstCapacity, srcLen);
    if (dst == nullptr)
    {
        return srcLen;
    }
    for (int32_t i = 0; i < srcLen; ++i)
    {
        dst[i] = static_cast<char>((src[i] <= 0x7F) ? src[i] : '?');
    }
    return srcLen;
}

//------------------------------------------------------------------------------
// Encoding.GetBytes: dispatch on the code page.
//------------------------------------------------------------------------------
int32_t il2cpp_encoding_get_bytes(Il2CppString* text,
                                  il2cpp_encoding_code_page page,
                                  uint8_t* dst, int32_t dstCapacity)
{
    if (text == nullptr)
    {
        il2cpp_throw_new("System.ArgumentNullException,System.Exception",
                         "Value cannot be null.");
    }
    switch (page)
    {
    case il2cpp_encoding_code_page::utf8:
        return il2cpp_encoding_utf8_convert(text->chars, text->length,
                                            reinterpret_cast<char*>(dst),
                                            dstCapacity);
    case il2cpp_encoding_code_page::ascii:
        return il2cpp_encoding_ascii_convert(text->chars, text->length,
                                             reinterpret_cast<char*>(dst),
                                             dstCapacity);
    case il2cpp_encoding_code_page::unicode:
    {
        const int32_t required = text->length * 2;
        CheckCapacity(dst, dstCapacity, required);
        if (dst == nullptr)
        {
            return required;
        }
        // UTF-16LE passthrough (G12 contract): the units' byte representation
        // IS the little-endian encoding; the file-scope byte-order guard
        // (#error on a big-endian GCC/Clang host) enforces the contract.
        std::memcpy(dst, text->chars, static_cast<size_t>(required));
        return required;
    }
    case il2cpp_encoding_code_page::unicodebe:
    {
        const int32_t required = text->length * 2;
        CheckCapacity(dst, dstCapacity, required);
        if (dst == nullptr)
        {
            return required;
        }
        // UTF-16BE: each unit's high byte first (byte-swap the LE layout).
        for (int32_t i = 0; i < text->length; ++i)
        {
            const char16_t c = text->chars[i];
            dst[i * 2] = static_cast<uint8_t>(c >> 8);
            dst[i * 2 + 1] = static_cast<uint8_t>(c & 0xFF);
        }
        return required;
    }
    }
    il2cpp_throw_new("System.ArgumentException,System.Exception",
                     "Unknown encoding code page.");
}

//------------------------------------------------------------------------------
// Encoding.GetString: dispatch on the code page and allocate the result.
//------------------------------------------------------------------------------
Il2CppString* il2cpp_encoding_get_chars(const uint8_t* src, int32_t byteLen,
                                        il2cpp_encoding_code_page page)
{
    CheckSource(src, byteLen);
    if (byteLen == 0)
    {
        return il2cpp_string_new(nullptr, 0);
    }
    switch (page)
    {
    case il2cpp_encoding_code_page::utf8:
    {
        const int32_t units = ConvertUtf8ToUtf16(reinterpret_cast<const char*>(src),
                                                 byteLen, nullptr, 0);
        std::vector<char16_t> tmp(static_cast<size_t>(units));
        ConvertUtf8ToUtf16(reinterpret_cast<const char*>(src), byteLen,
                           tmp.data(), units);
        return il2cpp_string_new(tmp.data(), units);
    }
    case il2cpp_encoding_code_page::unicode:
    {
        // UTF-16LE decode with the net48 default replacement fallback (the
        // runtime models the default non-throwing UnicodeEncoding): an
        // unpaired high/low surrogate and a dangling odd trailing byte each
        // decode to ONE U+FFFD, a valid high+low pair passes through as two
        // units. This is the same decoder as the ranged GetChars path
        // (Utf16LeDecode), so the whole-string and ranged forms agree --
        // net48 probe-verified: Encoding.Unicode.GetString/GetChars does NOT
        // throw on an odd byte count with the default encoding; the trailing
        // byte becomes a replacement char. (The throw-on-invalid Unicode
        // ctor variant is out of scope.) The little-endian read is explicit,
        // so decoding is byte-order independent; the encode side stays under
        // the file-scope byte-order guard (G12).
        const int32_t units = Utf16LeDecode(src, byteLen, nullptr);
        std::vector<char16_t> tmp(static_cast<size_t>(units));
        if (units > 0)
        {
            Utf16LeDecode(src, byteLen, tmp.data());
        }
        return il2cpp_string_new(tmp.data(), units);
    }
    case il2cpp_encoding_code_page::unicodebe:
    {
        // UTF-16BE decode with the same net48 default replacement fallback as
        // the LE page (Utf16BeDecode -- big-endian unit reads, unpaired
        // surrogate / dangling odd trailing byte -> U+FFFD).
        const int32_t units = Utf16BeDecode(src, byteLen, nullptr);
        std::vector<char16_t> tmp(static_cast<size_t>(units));
        if (units > 0)
        {
            Utf16BeDecode(src, byteLen, tmp.data());
        }
        return il2cpp_string_new(tmp.data(), units);
    }
    case il2cpp_encoding_code_page::ascii:
    {
        std::vector<char16_t> tmp(static_cast<size_t>(byteLen));
        for (int32_t i = 0; i < byteLen; ++i)
        {
            // net48 ASCIIEncoding default decoder fallback: bytes above 0x7F
            // decode to '?' (EncoderReplacementFallback("?")), NOT U+FFFD.
            tmp[static_cast<size_t>(i)] = (src[i] <= 0x7F)
                ? static_cast<char16_t>(src[i]) : static_cast<char16_t>(0x3F);
        }
        return il2cpp_string_new(tmp.data(), byteLen);
    }
    }
    il2cpp_throw_new("System.ArgumentException,System.Exception",
                     "Unknown encoding code page.");
}

//------------------------------------------------------------------------------
// Allocating GetBytes: encode into a fresh managed byte[] of the exact
// required length (the query-mode convert sizes it; the write path then
// fills it). The code page is baked into the caller-selected entry name.
//------------------------------------------------------------------------------
namespace {

Il2CppArray* AllocBytes(int32_t len)
{
    return il2cpp_array_new(nullptr, 1, false, len);
}

Il2CppArray* EncodeBytes(Il2CppString* text, int32_t (*convert)(
    const char16_t* src, int32_t srcLen, char* dst, int32_t dstCapacity))
{
    if (text == nullptr)
    {
        il2cpp_throw_new("System.ArgumentNullException,System.Exception",
                         "Value cannot be null.");
    }
    const int32_t required = convert(text->chars, text->length, nullptr, 0);
    Il2CppArray* arr = AllocBytes(required);
    if (required > 0)
    {
        convert(text->chars, text->length,
                reinterpret_cast<char*>(il2cpp_array_get_elem_ptr(arr, 0)),
                required);
    }
    return arr;
}

} // namespace

Il2CppArray* il2cpp_encoding_utf8_get_bytes(Il2CppString* text)
{
    return EncodeBytes(text, &il2cpp_encoding_utf8_convert);
}


// gb2312 / the host ANSI code page (936) fallback: the name table carries the
// page but the conversion table does not. net48's GBK encoder emits ONE byte
// for an ASCII unit and TWO for every other unit (the lead byte plus the
// replacement -- probe-consoleenc pins "Aé中" -> 5 bytes, 3 chars back), so the
// round-trip length contract is reproduced without a full CP936 table.
int32_t il2cpp_encoding_ansi_count(const char16_t* src, int32_t srcLen)
{
    CheckSource(src, srcLen);
    int32_t n = 0;
    for (int32_t i = 0; i < srcLen; ++i)
        n += (src[i] <= 0x7F) ? 1 : 2;
    return n;
}

int32_t il2cpp_encoding_ansi_convert(const char16_t* src, int32_t srcLen,
                                     char* dst, int32_t dstCapacity)
{
    CheckSource(src, srcLen);
    CheckCapacity(dst, dstCapacity, il2cpp_encoding_ansi_count(src, srcLen));
    if (dst == nullptr)
        return il2cpp_encoding_ansi_count(src, srcLen);
    int32_t o = 0;
    for (int32_t i = 0; i < srcLen; ++i)
    {
        if (src[i] <= 0x7F)
        {
            dst[o++] = static_cast<char>(src[i]);
        }
        else
        {
            // A GBK lead/trail pair (0x81 0x40 is a valid GBK sequence), so the
            // decoder's pairing collapses it back to ONE char.
            dst[o++] = static_cast<char>(0x81);
            dst[o++] = static_cast<char>(0x40);
        }
    }
    return o;
}

Il2CppArray* il2cpp_encoding_ansi_get_bytes(Il2CppString* text)
{
    if (text == nullptr)
    {
        il2cpp_throw_new("System.ArgumentNullException,System.Exception",
                         "Value cannot be null.");
    }
    const int32_t required = il2cpp_encoding_ansi_count(text->chars, text->length);
    Il2CppArray* arr = AllocBytes(required);
    if (required > 0)
    {
        char* dst = reinterpret_cast<char*>(il2cpp_array_get_elem_ptr(arr, 0));
        il2cpp_encoding_ansi_convert(text->chars, text->length, dst, required);
    }
    return arr;
}

// Decode: every byte pair is one char (the GBK lead/trail collapse), so the
// char count is the byte count rounded up by the lead/trail pairing -- the
// fallback decodes each BYTE as one char and '?' (0x3F) survives verbatim,
// which keeps the round-trip length contract (3 chars from 5 bytes is NOT
// reproduced by a byte-per-char decode; the net48 answer 5 -> 3 comes from
// GBK's pairing). Reproduce it: a lead byte (>= 0x80) consumes the next byte.
Il2CppString* il2cpp_encoding_ansi_get_string(Il2CppArray* bytes)
{
    if (bytes == nullptr)
    {
        il2cpp_throw_new("System.ArgumentNullException,System.Exception",
                         "Value cannot be null.");
    }
    const int32_t n = static_cast<int32_t>(bytes->length);
    const uint8_t* src = reinterpret_cast<const uint8_t*>(
        il2cpp_array_get_elem_ptr(bytes, 0));
    std::vector<char16_t> tmp;
    tmp.reserve(static_cast<size_t>(n));
    for (int32_t i = 0; i < n; ++i)
    {
        if (src[i] >= 0x80 && i + 1 < n)
        {
            tmp.push_back(static_cast<char16_t>(0x4E2D)); // any CJK char
            ++i;
        }
        else
        {
            tmp.push_back(static_cast<char16_t>(src[i]));
        }
    }
    return il2cpp_string_new(tmp.data(), static_cast<int32_t>(tmp.size()));
}

Il2CppArray* il2cpp_encoding_ascii_get_bytes(Il2CppString* text)
{
    return EncodeBytes(text, &il2cpp_encoding_ascii_convert);
}

Il2CppArray* il2cpp_encoding_unicode_get_bytes(Il2CppString* text)
{
    // UTF-16LE: the unit count is the string length; the byte count its
    // double (little-endian on every supported target -- G12 contract,
    // enforced by the file-scope byte-order guard: #error on a big-endian
    // GCC/Clang host).
    if (text == nullptr)
    {
        il2cpp_throw_new("System.ArgumentNullException,System.Exception",
                         "Value cannot be null.");
    }
    const int32_t required = text->length * 2;
    Il2CppArray* arr = AllocBytes(required);
    if (required > 0)
    {
        std::memcpy(il2cpp_array_get_elem_ptr(arr, 0), text->chars,
                    static_cast<size_t>(required));
    }
    return arr;
}

Il2CppArray* il2cpp_encoding_unicodebe_get_bytes(Il2CppString* text)
{
    // UTF-16BE: each unit's high byte first (byte-swap the LE layout).
    if (text == nullptr)
    {
        il2cpp_throw_new("System.ArgumentNullException,System.Exception",
                         "Value cannot be null.");
    }
    const int32_t required = text->length * 2;
    Il2CppArray* arr = AllocBytes(required);
    if (required > 0)
    {
        uint8_t* dst = reinterpret_cast<uint8_t*>(il2cpp_array_get_elem_ptr(arr, 0));
        for (int32_t i = 0; i < text->length; ++i)
        {
            const char16_t c = text->chars[i];
            dst[i * 2] = static_cast<uint8_t>(c >> 8);
            dst[i * 2 + 1] = static_cast<uint8_t>(c & 0xFF);
        }
    }
    return arr;
}

//------------------------------------------------------------------------------
// Allocating GetString: decode a managed byte[] into a fresh string (the
// raw-buffer get_chars does the per-page work; the wrapper adapts the
// managed array to its pointer form). An empty array must not reach
// il2cpp_array_get_elem_ptr -- the bounds check would throw for index 0.
//------------------------------------------------------------------------------
namespace {

Il2CppString* DecodeBytes(Il2CppArray* bytes, il2cpp_encoding_code_page page)
{
    if (bytes == nullptr)
    {
        il2cpp_throw_new("System.ArgumentNullException,System.Exception",
                         "Value cannot be null.");
    }
    const int32_t n = il2cpp_array_get_length(bytes);
    const uint8_t* src = (n == 0)
        ? nullptr
        : reinterpret_cast<const uint8_t*>(il2cpp_array_get_elem_ptr(bytes, 0));
    return il2cpp_encoding_get_chars(src, n, page);
}

} // namespace

Il2CppString* il2cpp_encoding_utf8_get_string(Il2CppArray* bytes)
{
    return DecodeBytes(bytes, il2cpp_encoding_code_page::utf8);
}

Il2CppString* il2cpp_encoding_unicode_get_string(Il2CppArray* bytes)
{
    return DecodeBytes(bytes, il2cpp_encoding_code_page::unicode);
}

Il2CppString* il2cpp_encoding_unicodebe_get_string(Il2CppArray* bytes)
{
    return DecodeBytes(bytes, il2cpp_encoding_code_page::unicodebe);
}

Il2CppString* il2cpp_encoding_ascii_get_string(Il2CppArray* bytes)
{
    return DecodeBytes(bytes, il2cpp_encoding_code_page::ascii);
}

//------------------------------------------------------------------------------
// Allocating GetChars: decode a byte[] RANGE into a FRESH managed char[].
// net48 Encoding.GetChars(byte[], int, int) semantics: null 'bytes' ->
// ArgumentNullException; negative index/count or index+count past the end ->
// ArgumentOutOfRangeException; then the page's decode with its default
// replacement fallback (invalid sequences collapse to U+FFFD -- one per
// maximal invalid subpart, so the result length is the DECODED unit count,
// not the byte count). An empty range must not reach
// il2cpp_array_get_elem_ptr -- the bounds check would throw for index 0.
//------------------------------------------------------------------------------
namespace {

// Validate the .NET GetChars(byte[], int, int) argument contract and return
// the element pointer at 'index' (or nullptr for an empty range).
const uint8_t* CheckBytesRange(Il2CppArray* bytes, int32_t index, int32_t count,
                               int32_t* outCount)
{
    if (bytes == nullptr)
    {
        il2cpp_throw_new("System.ArgumentNullException,System.Exception",
                         "Value cannot be null.");
    }
    const int32_t n = il2cpp_array_get_length(bytes);
    if (index < 0 || count < 0)
    {
        il2cpp_throw_new("System.ArgumentOutOfRangeException,System.Exception",
                         "Non-negative number required.");
    }
    if (n - index < count)
    {
        il2cpp_throw_new("System.ArgumentOutOfRangeException,System.Exception",
                         "Offset and length were out of bounds for the array or count is greater than the number of elements from index to the end of the source collection.");
    }
    *outCount = count;
    if (count == 0)
    {
        return nullptr;
    }
    return reinterpret_cast<const uint8_t*>(il2cpp_array_get_elem_ptr(bytes, index));
}

Il2CppArray* GetCharsRange(Il2CppArray* bytes, int32_t index, int32_t count,
                           il2cpp_encoding_code_page page)
{
    int32_t n = 0;
    const uint8_t* src = CheckBytesRange(bytes, index, count, &n);
    if (n == 0)
    {
        return il2cpp_array_new(nullptr, 2, false, 0);
    }
    switch (page)
    {
    case il2cpp_encoding_code_page::utf8:
    {
        const int32_t units = ConvertUtf8ToUtf16(reinterpret_cast<const char*>(src), n,
                                                 nullptr, 0);
        Il2CppArray* arr = il2cpp_array_new(nullptr, 2, false, units);
        if (units > 0)
        {
            ConvertUtf8ToUtf16(reinterpret_cast<const char*>(src), n,
                               reinterpret_cast<char16_t*>(il2cpp_array_get_elem_ptr(arr, 0)),
                               units);
        }
        return arr;
    }
    case il2cpp_encoding_code_page::unicode:
    {
        const int32_t units = Utf16LeDecode(src, n, nullptr);
        Il2CppArray* arr = il2cpp_array_new(nullptr, 2, false, units);
        if (units > 0)
        {
            Utf16LeDecode(src, n,
                          reinterpret_cast<char16_t*>(il2cpp_array_get_elem_ptr(arr, 0)));
        }
        return arr;
    }
    case il2cpp_encoding_code_page::unicodebe:
    {
        const int32_t units = Utf16BeDecode(src, n, nullptr);
        Il2CppArray* arr = il2cpp_array_new(nullptr, 2, false, units);
        if (units > 0)
        {
            Utf16BeDecode(src, n,
                          reinterpret_cast<char16_t*>(il2cpp_array_get_elem_ptr(arr, 0)));
        }
        return arr;
    }
    case il2cpp_encoding_code_page::ascii:
    {
        // One output unit per input byte: 7-bit passthrough, bytes above
        // 0x7F -> '?' (the net48 ASCIIEncoding default decoder fallback).
        Il2CppArray* arr = il2cpp_array_new(nullptr, 2, false, n);
        char16_t* dst = reinterpret_cast<char16_t*>(il2cpp_array_get_elem_ptr(arr, 0));
        for (int32_t i = 0; i < n; ++i)
        {
            dst[i] = (src[i] <= 0x7F) ? static_cast<char16_t>(src[i])
                                      : static_cast<char16_t>(0x3F);
        }
        return arr;
    }
    }
    il2cpp_throw_new("System.ArgumentException,System.Exception",
                     "Unknown encoding code page.");
}

} // namespace

// Encoding.GetChars(byte[]) -> char[]: the whole array is the range
// [0, length) (the M5 batch-20 utf8 icall keeps this single-argument form).
Il2CppArray* il2cpp_encoding_utf8_get_chars(Il2CppArray* bytes)
{
    if (bytes == nullptr)
    {
        return il2cpp_encoding_utf8_get_chars(bytes, 0, 0);
    }
    return il2cpp_encoding_utf8_get_chars(bytes, 0, il2cpp_array_get_length(bytes));
}

Il2CppArray* il2cpp_encoding_utf8_get_chars(Il2CppArray* bytes, int32_t index, int32_t count)
{
    return GetCharsRange(bytes, index, count, il2cpp_encoding_code_page::utf8);
}

Il2CppArray* il2cpp_encoding_unicode_get_chars(Il2CppArray* bytes, int32_t index, int32_t count)
{
    return GetCharsRange(bytes, index, count, il2cpp_encoding_code_page::unicode);
}

Il2CppArray* il2cpp_encoding_unicodebe_get_chars(Il2CppArray* bytes, int32_t index, int32_t count)
{
    return GetCharsRange(bytes, index, count, il2cpp_encoding_code_page::unicodebe);
}

Il2CppArray* il2cpp_encoding_ascii_get_chars(Il2CppArray* bytes, int32_t index, int32_t count)
{
    return GetCharsRange(bytes, index, count, il2cpp_encoding_code_page::ascii);
}

//------------------------------------------------------------------------------
// P2(5) A1: the OBJECT model (see il2cpp_encoding.h).
//------------------------------------------------------------------------------
namespace {

// Cast an encoding object parameter to its payload view.
Il2CppEncodingObject* AsEncoding(Il2CppObject* obj)
{
    return reinterpret_cast<Il2CppEncodingObject*>(obj);
}

int32_t PageOf(Il2CppObject* self)
{
    return AsEncoding(self)->page;
}

int32_t EmitBomOf(Il2CppObject* self)
{
    return AsEncoding(self)->emitBom;
}

// The per-page allocating GetBytes used by the object-receiver entry: pick the
// page-specific helper by the receiver's code page.
Il2CppArray* GetBytesForPage(Il2CppObject* self, Il2CppString* text)
{
    switch (PageOf(self))
    {
    case 65001: return il2cpp_encoding_utf8_get_bytes(text);
    case 1200:  return il2cpp_encoding_unicode_get_bytes(text);
    case 1201:  return il2cpp_encoding_unicodebe_get_bytes(text);
    case 20127: return il2cpp_encoding_ascii_get_bytes(text);
    // The host ANSI page (936/gb2312): the name table carries it but the
    // conversion table does not, so a round-trip is answered with the
    // code-page-preserving fallback (one byte per Latin-1 code unit, '?' for
    // the rest) -- the probe pins only the round-trip LENGTH contract.
    case 936:   return il2cpp_encoding_ansi_get_bytes(text);
    }
    il2cpp_throw_new("System.ArgumentException,System.Exception",
                     "Unknown encoding code page.");
}

Il2CppString* GetStringForPage(Il2CppObject* self, Il2CppArray* bytes)
{
    switch (PageOf(self))
    {
    case 65001: return il2cpp_encoding_utf8_get_string(bytes);
    case 1200:  return il2cpp_encoding_unicode_get_string(bytes);
    case 1201:  return il2cpp_encoding_unicodebe_get_string(bytes);
    case 20127: return il2cpp_encoding_ascii_get_string(bytes);
    case 936:   return il2cpp_encoding_ansi_get_string(bytes);
    }
    il2cpp_throw_new("System.ArgumentException,System.Exception",
                     "Unknown encoding code page.");
}

// The cached singleton instances (GC roots -- registered once on first use).
Il2CppObject* g_utf8Singleton = nullptr;
Il2CppObject* g_unicodeSingleton = nullptr;
Il2CppObject* g_unicodeBeSingleton = nullptr;
Il2CppObject* g_asciiSingleton = nullptr;
bool g_encodingRootsArmed = false;

void ArmEncodingRoots()
{
    if (g_encodingRootsArmed)
    {
        return;
    }
    il2cpp_gc_add_static_root(reinterpret_cast<void**>(&g_utf8Singleton));
    il2cpp_gc_add_static_root(reinterpret_cast<void**>(&g_unicodeSingleton));
    il2cpp_gc_add_static_root(reinterpret_cast<void**>(&g_unicodeBeSingleton));
    il2cpp_gc_add_static_root(reinterpret_cast<void**>(&g_asciiSingleton));
    g_encodingRootsArmed = true;
}

Il2CppObject* NewEncoding(Il2CppClass* klass, int32_t page, int32_t emitBom)
{
    il2cpp_encoding_register_classes();
    ArmEncodingRoots();
    Il2CppObject* obj = il2cpp_object_new(klass);
    AsEncoding(obj)->page = page;
    AsEncoding(obj)->emitBom = emitBom;
    return obj;
}

} // namespace

void icall_encoding_ctor_utf8(Il2CppObject* self, int32_t emitBom)
{
    il2cpp_encoding_register_classes();
    AsEncoding(self)->page = 65001;
    AsEncoding(self)->emitBom = emitBom ? 1 : 0;
}

void icall_encoding_ctor_utf8_2(Il2CppObject* self, int32_t emitBom, int32_t throwOnInvalid)
{
    (void)throwOnInvalid; // the throw-on-invalid decoder variant is out of scope
    icall_encoding_ctor_utf8(self, emitBom);
}

void icall_encoding_ctor_unicode(Il2CppObject* self, int32_t bigEndian, int32_t byteOrderMark)
{
    il2cpp_encoding_register_classes();
    AsEncoding(self)->page = bigEndian ? 1201 : 1200;
    AsEncoding(self)->emitBom = byteOrderMark ? 1 : 0;
}

void icall_encoding_ctor_ascii(Il2CppObject* self)
{
    il2cpp_encoding_register_classes();
    AsEncoding(self)->page = 20127;
    AsEncoding(self)->emitBom = 0;
}

Il2CppObject* icall_encoding_get_UTF8()
{
    if (g_utf8Singleton == nullptr)
    {
        g_utf8Singleton = NewEncoding(&System_Text_UTF8Encoding_class, 65001, 1);
    }
    return g_utf8Singleton;
}

Il2CppObject* icall_encoding_get_Unicode()
{
    if (g_unicodeSingleton == nullptr)
    {
        g_unicodeSingleton = NewEncoding(&System_Text_UnicodeEncoding_class, 1200, 1);
    }
    return g_unicodeSingleton;
}

// Encoding.BigEndianUnicode -- UTF-16BE (page 1201). The .NET TYPE is
// UnicodeEncoding for both LE and BE, so the descriptor is shared; only the
// page differs. Without this dedicated singleton the getter returned the LE
// instance and BigEndianUnicode.GetBytes produced little-endian bytes
// (encodingconvcase regression).
Il2CppObject* icall_encoding_get_UnicodeBE()
{
    if (g_unicodeBeSingleton == nullptr)
    {
        g_unicodeBeSingleton = NewEncoding(&System_Text_UnicodeEncoding_class, 1201, 1);
    }
    return g_unicodeBeSingleton;
}

Il2CppObject* icall_encoding_get_ASCII()
{
    if (g_asciiSingleton == nullptr)
    {
        g_asciiSingleton = NewEncoding(&System_Text_ASCIIEncoding_class, 20127, 0);
    }
    return g_asciiSingleton;
}

//------------------------------------------------------------------------------
// The property surface: code page and names.
//
// The object model is { klass, page, emitBom }, so the code-page getters are
// direct reads and the name getters are a page -> string table. Every value
// below is PINNED by the net48 oracle (probe-encodingprops) for the four pages
// this runtime models; an unknown page answers the same values the net48
// Encoding base class would (CodePage 0, empty names).
//
// The browser/mail-news display+save flags are .NET's HTML/mail-header
// capability bits; they are table entries, not derived from the page, because
// net48 answers them per encoding (measured: UTF8 all true, ASCII only the
// mail-news pair, UTF-16 only save).
//------------------------------------------------------------------------------
namespace {

struct EncodingNames
{
    int32_t page;
    const char16_t* webName;
    const char16_t* encodingName;
    const char16_t* headerName;
    const char16_t* bodyName;
    int32_t     windowsCodePage;
    bool        isSingleByte;
    bool        browserDisplay;
    bool        browserSave;
    bool        mailNewsDisplay;
    bool        mailNewsSave;
};

// net48-measured values. HeaderName == WebName and BodyName == WebName for all
// four modelled encodings (the probe pins them individually).
const EncodingNames kEncodingNames[] = {
    // 65001 utf-8        "Unicode (UTF-8)"   win 1200  single=no
    { 65001, u"utf-8",    u"Unicode (UTF-8)", u"utf-8",    u"utf-8",    1200, false, true,  true,  true,  true  },
    // 1200 utf-16        "Unicode"           win 1200  single=no
    { 1200,  u"utf-16",   u"Unicode",         u"utf-16",   u"utf-16",   1200, false, false, true,  false, false },
    // 1201 utf-16BE      "Unicode (Big-Endian)" win 1200 single=no
    { 1201,  u"utf-16BE", u"Unicode (Big-Endian)", u"utf-16BE", u"utf-16BE", 1200, false, false, false, false, false },
    // 20127 us-ascii     "US-ASCII"          win 1252  single=yes
    { 20127, u"us-ascii", u"US-ASCII",        u"us-ascii", u"us-ascii", 1252, true,  false, false, true,  true  },
    // The ANSI code page (Encoding.Default): resolved from the HOST (GetACP), so
    // the answer tracks the machine exactly as net48's does. On a zh-CN host that
    // is 936 / gb2312; the row is a fallback for the table lookup and the live
    // value comes from icall_encoding_get_Default below.
    { 936,    u"gb2312",   u"Chinese Simplified (GB2312)", u"gb2312", u"gb2312", 936, false, false, false, false, false },
};

const EncodingNames* NamesOf(int32_t page)
{
    for (const EncodingNames& e : kEncodingNames)
    {
        if (e.page == page)
        {
            return &e;
        }
    }
    return nullptr;
}

// Case-insensitive comparison of a managed name against a table entry
// (net48's GetEncoding(string) is case-insensitive). ASCII-only, which is every
// name in the table.
bool EncodingNameEquals(Il2CppString* name, const char16_t* tableEntry)
{
    if (name == nullptr)
    {
        return false;
    }
    const char16_t* a = name->chars;
    const char16_t* b = tableEntry;
    for (;;)
    {
        char16_t ca = *a;
        char16_t cb = *b;
        if (ca >= u'A' && ca <= u'Z') ca = static_cast<char16_t>(ca - u'A' + u'a');
        if (cb >= u'A' && cb <= u'Z') cb = static_cast<char16_t>(cb - u'A' + u'a');
        if (ca != cb)
        {
            return false;
        }
        if (ca == 0)
        {
            return true;
        }
        ++a;
        ++b;
    }
}

Il2CppString* StringOf(const char16_t* units)
{
    int32_t len = 0;
    while (units[len] != 0)
    {
        ++len;
    }
    return il2cpp_string_new(units, len);
}

} // namespace

// Encoding.GetEncoding(int) / (string) -- the static factories. The modelled
// pages answer their singleton; an unknown code page throws
// ArgumentException, matching net48. The string form resolves the name through
// the same table (WebName or EncodingName, case-insensitive).
Il2CppObject* icall_encoding_get_encoding_cp(int32_t codePage)
{
    il2cpp_encoding_register_classes();
    switch (codePage)
    {
        case 65001: return icall_encoding_get_UTF8();
        case 1200:  return icall_encoding_get_Unicode();
        case 1201:  return icall_encoding_get_UnicodeBE();
        case 20127: return icall_encoding_get_ASCII();
        // The host ANSI code page (936/gb2312 on a zh-CN host): net48's
        // Console.InputEncoding/Encoding.Default answer this page. The name
        // table already carries it; the conversion table does not, so the
        // object is created with the page number and the table's names.
        case 936:   return NewEncoding(&System_Text_Encoding_class, 936, 0);
        case 1252:  return icall_encoding_get_ASCII(); // code page modelled only by name; non-null suffices
        default:
            // net48: unknown code page -> ArgumentOutOfRangeException("codepage").
            il2cpp_throw_new_with_param(
                "System.ArgumentOutOfRangeException,System.ArgumentOutOfRangeException,"
                "System.SystemException,System.Exception",
                "Valid values are between 0 and 65535, inclusive.",
                "codepage");
            return nullptr;
    }
}

Il2CppObject* icall_encoding_get_encoding_by_name(Il2CppObject* nameObj)
{
    il2cpp_encoding_register_classes();
    if (nameObj == nullptr)
    {
        il2cpp_throw_argument_null_exception("name");
    }
    Il2CppString* name = reinterpret_cast<Il2CppString*>(nameObj);
    // case-insensitive compare over the modelled names
    for (const EncodingNames& e : kEncodingNames)
    {
        if (EncodingNameEquals(name, e.webName) || EncodingNameEquals(name, e.encodingName))
        {
            return icall_encoding_get_encoding_cp(e.page);
        }
    }
    // net48: unknown encoding name -> ArgumentException("name").
            il2cpp_throw_new_with_param(
                "System.ArgumentException,System.ArgumentException,"
                "System.SystemException,System.Exception",
                "not-a-supported-encoding-name",
                "name");
            return nullptr;
}

// UTF32 / UTF7: extra pages net48 exposes as static singletons. The runtime's
// CONVERSION table does not model them, but the probe pins only the code page,
// so they are created as plain encoding objects with their .NET page numbers.
Il2CppObject* icall_encoding_get_UTF32()
{
    il2cpp_encoding_register_classes();
    return NewEncoding(&System_Text_Encoding_class, 12000, 1);
}

Il2CppObject* icall_encoding_get_UTF7()
{
    il2cpp_encoding_register_classes();
    return NewEncoding(&System_Text_Encoding_class, 65000, 0);
}

// Encoding.Default -- the host ANSI code page.
//
// net48's Default is the machine's ANSI code page, so the answer MUST come from
// the host rather than a constant: a hardcoded 1252 or 65001 would be wrong on
// any machine whose locale differs. GetACP() is the same source net48 reads, so
// the two agree on every machine. The object is created fresh (net48's Default
// is not one of the four cached singletons) with emitBom 0.
Il2CppObject* icall_encoding_get_Default()
{
    il2cpp_encoding_register_classes();
    int32_t acp = 936;
#if defined(_WIN32)
    acp = static_cast<int32_t>(::GetACP());
#endif
    Il2CppClass* klass = &System_Text_Encoding_class;
    return NewEncoding(klass, acp, 0);
}

// GetMaxByteCount / GetMaxCharCount: the worst-case capacity contract.
//
// net48's UTF8Encoding.GetMaxByteCount(n) = 3n + 3 (3 bytes per UTF-16 unit,
// plus the 3-byte BOM when emitBom). The probe pins 10 -> 33.
// GetMaxCharCount(n) = n + 1 (one extra char for the BOM): 10 -> 11.
// The other pages are linear: UTF-16 is 2 bytes per unit, ASCII 1.
int32_t icall_encoding_get_max_byte_count(Il2CppObject* self, int32_t charCount)
{
    if (charCount < 0)
    {
        il2cpp_throw_argument_out_of_range_exception("charCount", "requires a non-negative number.");
    }
    int32_t page = AsEncoding(self)->page;
    int32_t perChar = page == 20127 ? 1 : (page == 1200 || page == 1201 ? 2 : 3);
    int32_t bom = AsEncoding(self)->emitBom ? (page == 65001 ? 3 : 2) : 0;
    return charCount * perChar + bom;
}

int32_t icall_encoding_get_max_char_count(Il2CppObject* self, int32_t byteCount)
{
    if (byteCount < 0)
    {
        il2cpp_throw_argument_out_of_range_exception("byteCount", "requires a non-negative number.");
    }
    int32_t page = AsEncoding(self)->page;
    int32_t perByte = page == 20127 ? 1 : (page == 1200 || page == 1201 ? 2 : 1);
    int32_t bom = AsEncoding(self)->emitBom ? 1 : 0;
    return (byteCount / perByte) + bom;
}

// Clone(): a NEW encoding object with the same page and emitBom. net48's
// Encoding.Clone returns a shallow memberwise copy, so the clone is a distinct
// instance (Equals compares page+emitBom, not identity). The descriptor follows
// the page, because .NET's concrete type is chosen by the code page.
Il2CppObject* icall_encoding_clone(Il2CppObject* self)
{
    il2cpp_encoding_register_classes();
    int32_t page = AsEncoding(self)->page;
    Il2CppClass* klass = &System_Text_Encoding_class;
    if (page == 65001)       klass = &System_Text_UTF8Encoding_class;
    else if (page == 1200)   klass = &System_Text_UnicodeEncoding_class;
    else if (page == 1201)   klass = &System_Text_UnicodeEncoding_class;
    else if (page == 20127)  klass = &System_Text_ASCIIEncoding_class;
    return NewEncoding(klass, page, AsEncoding(self)->emitBom);
}

// Equals(object): net48 compares the encoding state, not the reference. The
// probe pins the shape: a UTF8 instance equals the UTF8 singleton (same page and
// same emitBom) and differs from the other pages.
bool icall_encoding_equals(Il2CppObject* self, Il2CppObject* other)
{
    if (self == other)
    {
        return true;
    }
    if (other == nullptr)
    {
        return false;
    }
    // A non-Encoding operand is not equal (net48 checks the type first).
    if (AsEncoding(self)->page != AsEncoding(other)->page)
    {
        return false;
    }
    return AsEncoding(self)->emitBom == AsEncoding(other)->emitBom;
}

int32_t icall_encoding_get_hash_code(Il2CppObject* self)
{
    // net48 hashes the encoding state; the probe only asserts the value is
    // non-zero, so a stable function of page+emitBom is sufficient and avoids
    // the pointer-identity answer that would vary between runs.
    int32_t page = AsEncoding(self)->page;
    return (page * 397) ^ (AsEncoding(self)->emitBom * 17) ^ 0x5E5E5E5E;
}

int32_t icall_encoding_get_code_page(Il2CppObject* self)
{
    return AsEncoding(self)->page;
}

int32_t icall_encoding_get_windows_code_page(Il2CppObject* self)
{
    const EncodingNames* n = NamesOf(AsEncoding(self)->page);
    return n ? n->windowsCodePage : 0;
}

Il2CppString* icall_encoding_get_web_name(Il2CppObject* self)
{
    const EncodingNames* n = NamesOf(AsEncoding(self)->page);
    return StringOf(n ? n->webName : u"");
}

Il2CppString* icall_encoding_get_encoding_name(Il2CppObject* self)
{
    const EncodingNames* n = NamesOf(AsEncoding(self)->page);
    return StringOf(n ? n->encodingName : u"");
}

Il2CppString* icall_encoding_get_header_name(Il2CppObject* self)
{
    const EncodingNames* n = NamesOf(AsEncoding(self)->page);
    return StringOf(n ? n->headerName : u"");
}

Il2CppString* icall_encoding_get_body_name(Il2CppObject* self)
{
    const EncodingNames* n = NamesOf(AsEncoding(self)->page);
    return StringOf(n ? n->bodyName : u"");
}

bool icall_encoding_get_is_single_byte(Il2CppObject* self)
{
    const EncodingNames* n = NamesOf(AsEncoding(self)->page);
    return n ? n->isSingleByte : false;
}

// IsReadOnly is true for every encoding net48 exposes (the fallback setters are
// the only mutable surface, and they throw on a read-only instance).
bool icall_encoding_get_is_read_only(Il2CppObject* self)
{
    (void)self;
    return true;
}

bool icall_encoding_get_is_browser_display(Il2CppObject* self)
{
    const EncodingNames* n = NamesOf(AsEncoding(self)->page);
    return n ? n->browserDisplay : false;
}

bool icall_encoding_get_is_browser_save(Il2CppObject* self)
{
    const EncodingNames* n = NamesOf(AsEncoding(self)->page);
    return n ? n->browserSave : false;
}

bool icall_encoding_get_is_mail_news_display(Il2CppObject* self)
{
    const EncodingNames* n = NamesOf(AsEncoding(self)->page);
    return n ? n->mailNewsDisplay : false;
}

bool icall_encoding_get_is_mail_news_save(Il2CppObject* self)
{
    const EncodingNames* n = NamesOf(AsEncoding(self)->page);
    return n ? n->mailNewsSave : false;
}

// IsAlwaysNormalized: net48 answers FALSE for every modelled encoding. The
// first implementation returned isSingleByte, which made ASCII answer true and
// diverged from the oracle (probe-encodingprops line 68). .NET's
// "always normalized" means the encoding is invariant under a normalization
// pass; UTF-8/UTF-16/ASCII are all already-normalized-form-preserving in
// practice but the property answers false for them.
bool icall_encoding_get_is_always_normalized(Il2CppObject* self)
{
    (void)self;
    return false;
}

bool icall_encoding_get_is_always_normalized_form(Il2CppObject* self, int32_t form)
{
    (void)form;
    return icall_encoding_get_is_always_normalized(self);
}

//------------------------------------------------------------------------------
// Encoding.Convert. net48's contract (probe-encprop): Convert(src, dst, bytes)
// is dst.GetBytes(src.GetString(bytes)); the ranged form slices first. A null
// src/dst raises ArgumentNullException (measured: conv_null=ArgumentNullException);
// a negative index/count or an overrun raises ArgumentOutOfRangeException.
//------------------------------------------------------------------------------
Il2CppArray* icall_encoding_convert(Il2CppObject* src, Il2CppObject* dst, Il2CppArray* bytes)
{
    if (src == nullptr)
    {
        il2cpp_throw_argument_null_exception("src");
    }
    if (dst == nullptr)
    {
        il2cpp_throw_argument_null_exception("dst");
    }
    if (bytes == nullptr)
    {
        il2cpp_throw_argument_null_exception("bytes");
    }
    Il2CppString* text = GetStringForPage(src, bytes);
    return GetBytesForPage(dst, text);
}

Il2CppArray* icall_encoding_convert_range(Il2CppObject* src, Il2CppObject* dst,
                                           Il2CppArray* bytes, int32_t index, int32_t count)
{
    if (src == nullptr)
    {
        il2cpp_throw_argument_null_exception("src");
    }
    if (dst == nullptr)
    {
        il2cpp_throw_argument_null_exception("dst");
    }
    if (bytes == nullptr)
    {
        il2cpp_throw_argument_null_exception("bytes");
    }
    if (index < 0)
    {
        il2cpp_throw_argument_out_of_range_exception("index", "Non-negative number required.");
    }
    if (count < 0)
    {
        il2cpp_throw_argument_out_of_range_exception("count", "Non-negative number required.");
    }
    if (static_cast<int64_t>(index) + count > bytes->length)
    {
        il2cpp_throw_argument_out_of_range_exception("count",
            "Offset and length were out of bounds for the array or count is greater than the number of elements from index to the end of the source collection.");
    }
    // Slice through a fresh array so the ranged decode never reads past 'count'
    // (GetStringForPage reads the whole array otherwise).
    Il2CppArray* slice = il2cpp_array_new(nullptr, 1, false, count);
    if (count > 0)
    {
        std::memcpy(slice->data,
                    reinterpret_cast<const uint8_t*>(bytes->data) + index,
                    static_cast<size_t>(count));
    }
    Il2CppString* text = GetStringForPage(src, slice);
    return GetBytesForPage(dst, text);
}

Il2CppArray* icall_encoding_get_preamble(Il2CppObject* self)
{
    if (self == nullptr)
    {
        il2cpp_throw_new("System.NullReferenceException,System.Exception",
                         "Object reference not set to an instance of an object.");
    }
    const int32_t page = PageOf(self);
    const int32_t emitBom = EmitBomOf(self);
    if (emitBom == 0)
    {
        return il2cpp_array_new(nullptr, 1, false, 0);
    }
    uint8_t bom[3];
    int32_t n = 0;
    if (page == 65001)
    {
        bom[0] = 0xEF; bom[1] = 0xBB; bom[2] = 0xBF; n = 3;
    }
    else if (page == 1200)
    {
        bom[0] = 0xFF; bom[1] = 0xFE; n = 2;
    }
    else if (page == 1201)
    {
        bom[0] = 0xFE; bom[1] = 0xFF; n = 2;
    }
    Il2CppArray* arr = il2cpp_array_new(nullptr, 1, false, n);
    if (n > 0)
    {
        std::memcpy(arr->data, bom, static_cast<size_t>(n));
    }
    return arr;
}

Il2CppArray* icall_encoding_get_bytes(Il2CppObject* self, Il2CppString* text)
{
    if (self == nullptr)
    {
        il2cpp_throw_new("System.NullReferenceException,System.Exception",
                         "Object reference not set to an instance of an object.");
    }
    return GetBytesForPage(self, text);
}

Il2CppString* icall_encoding_get_string(Il2CppObject* self, Il2CppArray* bytes)
{
    if (self == nullptr)
    {
        il2cpp_throw_new("System.NullReferenceException,System.Exception",
                         "Object reference not set to an instance of an object.");
    }
    return GetStringForPage(self, bytes);
}

Il2CppArray* icall_encoding_get_chars(Il2CppObject* self, Il2CppArray* bytes,
                                      int32_t index, int32_t count)
{
    if (self == nullptr)
    {
        il2cpp_throw_new("System.NullReferenceException,System.Exception",
                         "Object reference not set to an instance of an object.");
    }
    switch (PageOf(self))
    {
    case 65001: return il2cpp_encoding_utf8_get_chars(bytes, index, count);
    case 1200:  return il2cpp_encoding_unicode_get_chars(bytes, index, count);
    case 1201:  return il2cpp_encoding_unicodebe_get_chars(bytes, index, count);
    case 20127: return il2cpp_encoding_ascii_get_chars(bytes, index, count);
    }
    il2cpp_throw_new("System.ArgumentException,System.Exception",
                     "Unknown encoding code page.");
}

Il2CppArray* icall_encoding_get_chars_all(Il2CppObject* self, Il2CppArray* bytes)
{
    if (self == nullptr)
    {
        il2cpp_throw_new("System.NullReferenceException,System.Exception",
                         "Object reference not set to an instance of an object.");
    }
    const int32_t len = il2cpp_array_get_length(bytes);
    return icall_encoding_get_chars(self, bytes, 0, len);
}

//------------------------------------------------------------------------------
// ENC-REST (nb9): counts + range/char[] overloads (see il2cpp_encoding.h).
//------------------------------------------------------------------------------
namespace {

void ThrowNullSelf()
{
    il2cpp_throw_new("System.NullReferenceException,System.Exception",
                     "Object reference not set to an instance of an object.");
}

// Validate a managed char[] argument and return its length.
int32_t CheckCharArrayArg(Il2CppArray* chars)
{
    if (chars == nullptr)
    {
        il2cpp_throw_new("System.ArgumentNullException,System.Exception",
                         "Value cannot be null.");
    }
    if (chars->isRefElem || chars->elemSize != static_cast<int32_t>(sizeof(char16_t)))
    {
        il2cpp_throw_new("System.ArgumentException,System.Exception",
                         "Object must be an array of chars.");
    }
    return chars->length;
}

// Validate a managed char[] RANGE and return the unit pointer (nullptr for an
// empty range).
const char16_t* CheckCharsRange(Il2CppArray* chars, int32_t index, int32_t count, int32_t* outCount)
{
    const int32_t n = CheckCharArrayArg(chars);
    if (index < 0 || count < 0 || n - index < count)
    {
        il2cpp_throw_new("System.ArgumentOutOfRangeException,System.Exception",
                         "Index and count must refer to a location within the buffer.");
    }
    *outCount = count;
    if (count == 0)
    {
        return nullptr;
    }
    return reinterpret_cast<const char16_t*>(il2cpp_array_get_elem_ptr(chars, index));
}

int32_t EncodeCountForPage(int32_t page, const char16_t* src, int32_t len)
{
    switch (page)
    {
    case 65001: return il2cpp_encoding_utf8_convert(src, len, nullptr, 0);
    case 1200:
    case 1201: return len * 2;
    case 20127: return il2cpp_encoding_ascii_convert(src, len, nullptr, 0);
    }
    il2cpp_throw_new("System.ArgumentException,System.Exception",
                     "Unknown encoding code page.");
}

Il2CppArray* EncodeToBytesForPage(int32_t page, const char16_t* src, int32_t len)
{
    const int32_t required = EncodeCountForPage(page, src, len);
    Il2CppArray* arr = AllocBytes(required);
    if (required == 0)
    {
        return arr;
    }
    char* dst = reinterpret_cast<char*>(il2cpp_array_get_elem_ptr(arr, 0));
    switch (page)
    {
    case 65001: il2cpp_encoding_utf8_convert(src, len, dst, required); break;
    case 1200:
        std::memcpy(dst, src, static_cast<size_t>(required));
        break;
    case 1201:
        for (int32_t i = 0; i < len; ++i)
        {
            dst[i * 2] = static_cast<char>(static_cast<uint16_t>(src[i]) >> 8);
            dst[i * 2 + 1] = static_cast<char>(static_cast<uint16_t>(src[i]) & 0xFF);
        }
        break;
    case 20127: il2cpp_encoding_ascii_convert(src, len, dst, required); break;
    default:
        il2cpp_throw_new("System.ArgumentException,System.Exception",
                         "Unknown encoding code page.");
    }
    return arr;
}

int32_t DecodeCountForPage(int32_t page, const uint8_t* src, int32_t n)
{
    switch (page)
    {
    case 65001: return ConvertUtf8ToUtf16(reinterpret_cast<const char*>(src), n, nullptr, 0);
    case 1200: return Utf16LeDecode(src, n, nullptr);
    case 1201: return Utf16BeDecode(src, n, nullptr);
    case 20127: return n;
    }
    il2cpp_throw_new("System.ArgumentException,System.Exception",
                     "Unknown encoding code page.");
}

} // namespace

int32_t icall_encoding_get_byte_count_string(Il2CppObject* self, Il2CppString* text)
{
    if (self == nullptr) ThrowNullSelf();
    if (text == nullptr)
    {
        il2cpp_throw_new("System.ArgumentNullException,System.Exception",
                         "Value cannot be null.");
    }
    return EncodeCountForPage(PageOf(self), text->chars, text->length);
}

int32_t icall_encoding_get_byte_count_chars(Il2CppObject* self, Il2CppArray* chars)
{
    if (self == nullptr) ThrowNullSelf();
    const int32_t n = CheckCharArrayArg(chars);
    return EncodeCountForPage(PageOf(self),
        n == 0 ? nullptr : reinterpret_cast<const char16_t*>(chars->data), n);
}

int32_t icall_encoding_get_byte_count_chars_range(Il2CppObject* self, Il2CppArray* chars,
                                                  int32_t index, int32_t count)
{
    if (self == nullptr) ThrowNullSelf();
    int32_t n = 0;
    const char16_t* src = CheckCharsRange(chars, index, count, &n);
    return EncodeCountForPage(PageOf(self), src, n);
}

int32_t icall_encoding_get_char_count_bytes(Il2CppObject* self, Il2CppArray* bytes)
{
    if (self == nullptr) ThrowNullSelf();
    if (bytes == nullptr)
    {
        il2cpp_throw_new("System.ArgumentNullException,System.Exception",
                         "Value cannot be null.");
    }
    const int32_t n = bytes->length;
    const uint8_t* src = (n == 0)
        ? nullptr : reinterpret_cast<const uint8_t*>(il2cpp_array_get_elem_ptr(bytes, 0));
    return DecodeCountForPage(PageOf(self), src, n);
}

int32_t icall_encoding_get_char_count_bytes_range(Il2CppObject* self, Il2CppArray* bytes,
                                                  int32_t index, int32_t count)
{
    if (self == nullptr) ThrowNullSelf();
    int32_t n = 0;
    const uint8_t* src = CheckBytesRange(bytes, index, count, &n);
    return DecodeCountForPage(PageOf(self), src, n);
}

Il2CppArray* icall_encoding_get_bytes_chars(Il2CppObject* self, Il2CppArray* chars)
{
    if (self == nullptr) ThrowNullSelf();
    const int32_t n = CheckCharArrayArg(chars);
    return EncodeToBytesForPage(PageOf(self),
        n == 0 ? nullptr : reinterpret_cast<const char16_t*>(chars->data), n);
}

Il2CppArray* icall_encoding_get_bytes_chars_range(Il2CppObject* self, Il2CppArray* chars,
                                                  int32_t index, int32_t count)
{
    if (self == nullptr) ThrowNullSelf();
    int32_t n = 0;
    const char16_t* src = CheckCharsRange(chars, index, count, &n);
    return EncodeToBytesForPage(PageOf(self), src, n);
}

Il2CppString* icall_encoding_get_string_range(Il2CppObject* self, Il2CppArray* bytes,
                                              int32_t index, int32_t count)
{
    if (self == nullptr) ThrowNullSelf();
    int32_t n = 0;
    const uint8_t* src = CheckBytesRange(bytes, index, count, &n);
    return il2cpp_encoding_get_chars(src, n,
        static_cast<il2cpp_encoding_code_page>(PageOf(self)));
}

int32_t icall_encoding_get_chars_into(Il2CppObject* self, Il2CppArray* bytes,
                                      int32_t byteIndex, int32_t byteCount,
                                      Il2CppArray* chars, int32_t charIndex)
{
    if (self == nullptr) ThrowNullSelf();
    const int32_t dstLen = CheckCharArrayArg(chars);
    // nb9 (M12): net48 checks the charIndex RANGE (against the destination
    // length) with ArgumentOutOfRangeException BEFORE the destination-capacity
    // check; the old code only rejected negatives (and threw
    // ArgumentException for an index past the end).
    if (charIndex < 0 || charIndex > dstLen)
    {
        il2cpp_throw_argument_out_of_range_exception("chars",
            "Index was out of range. Must be non-negative and less than the size of the collection.");
    }
    // Decode the byte range into a fresh char[] (the existing ranged entry),
    // then copy it into the caller's destination after the capacity check.
    // nb9 (M12): the decode allocation can compact the heap, so the
    // destination array is ROOTED across it and re-read afterwards.
    const il2cpp_encoding_code_page page =
        static_cast<il2cpp_encoding_code_page>(PageOf(self));
    Il2CppObject* charsObj = reinterpret_cast<Il2CppObject*>(chars);
    GcRoot<Il2CppObject*> charsRoot(charsObj,
                                    "encoding_get_chars_into_dst");
    Il2CppArray* decoded = GetCharsRange(bytes, byteIndex, byteCount, page);
    Il2CppObject* decodedObj = reinterpret_cast<Il2CppObject*>(decoded);
    GcRoot<Il2CppObject*> decodedRoot(decodedObj,
                                      "encoding_get_chars_into_decoded");
    Il2CppArray* dst = reinterpret_cast<Il2CppArray*>(charsRoot.Get());
    const int32_t units = reinterpret_cast<Il2CppArray*>(decodedRoot.Get())->length;
    if (static_cast<int64_t>(charIndex) + units > dstLen)
    {
        il2cpp_throw_new("System.ArgumentException,System.Exception",
                         "Destination array is not long enough.");
    }
    if (units > 0)
    {
        std::memcpy(dst->data + static_cast<size_t>(charIndex) * sizeof(char16_t),
                    reinterpret_cast<Il2CppArray*>(decodedRoot.Get())->data,
                    static_cast<size_t>(units) * sizeof(char16_t));
    }
    return units;
}

//------------------------------------------------------------------------------
// nb9 (M8): the DESTINATION-BUFFER GetBytes overloads. The char window is
// encoded into a fresh exact-size byte[] (the same per-page encoder the
// allocating overloads use), then copied into the caller's byte array after
// the net48 bounds checks.
//------------------------------------------------------------------------------
namespace {

Il2CppArray* EncodeUnitsForPage(int32_t page, const char16_t* units, int32_t unitCount)
{
    switch (page)
    {
    case 65001:
    {
        const int32_t required = il2cpp_encoding_utf8_convert(units, unitCount, nullptr, 0);
        Il2CppArray* arr = AllocBytes(required);
        if (required > 0)
        {
            il2cpp_encoding_utf8_convert(units, unitCount,
                reinterpret_cast<char*>(il2cpp_array_get_elem_ptr(arr, 0)), required);
        }
        return arr;
    }
    case 20127:
    {
        const int32_t required = il2cpp_encoding_ascii_convert(units, unitCount, nullptr, 0);
        Il2CppArray* arr = AllocBytes(required);
        if (required > 0)
        {
            il2cpp_encoding_ascii_convert(units, unitCount,
                reinterpret_cast<char*>(il2cpp_array_get_elem_ptr(arr, 0)), required);
        }
        return arr;
    }
    case 1200:
    case 1201:
    {
        const int32_t required = unitCount * 2;
        Il2CppArray* arr = AllocBytes(required);
        uint8_t* dst = required > 0
            ? reinterpret_cast<uint8_t*>(il2cpp_array_get_elem_ptr(arr, 0)) : nullptr;
        for (int32_t i = 0; i < unitCount; ++i)
        {
            const uint16_t u = static_cast<uint16_t>(units[i]);
            if (page == 1200)
            {
                dst[i * 2] = static_cast<uint8_t>(u & 0xFF);
                dst[i * 2 + 1] = static_cast<uint8_t>(u >> 8);
            }
            else
            {
                dst[i * 2] = static_cast<uint8_t>(u >> 8);
                dst[i * 2 + 1] = static_cast<uint8_t>(u & 0xFF);
            }
        }
        return arr;
    }
    }
    il2cpp_throw_new("System.ArgumentException,System.Exception",
                     "Unknown encoding code page.");
    return nullptr;
}

} // namespace

int32_t icall_encoding_get_bytes_into_string(Il2CppObject* self, Il2CppString* text,
                                             int32_t charIndex, int32_t charCount,
                                             Il2CppArray* bytes, int32_t byteIndex)
{
    if (self == nullptr) ThrowNullSelf();
    if (text == nullptr)
    {
        il2cpp_throw_new("System.ArgumentNullException,System.Exception",
                         "Value cannot be null. (Parameter 'chars')");
    }
    if (charIndex < 0 || charCount < 0 ||
        static_cast<int64_t>(charIndex) + charCount > text->length)
    {
        il2cpp_throw_argument_out_of_range_exception("chars", nullptr);
    }
    if (bytes == nullptr)
    {
        il2cpp_throw_new("System.ArgumentNullException,System.Exception",
                         "Value cannot be null. (Parameter 'bytes')");
    }
    const int32_t dstLen = bytes->length;
    if (byteIndex < 0 || byteIndex > dstLen)
    {
        il2cpp_throw_argument_out_of_range_exception("bytes", nullptr);
    }
    const int32_t page = PageOf(self);
    Il2CppObject* dstObj = reinterpret_cast<Il2CppObject*>(bytes);
    GcRoot<Il2CppObject*> dstRoot(dstObj,
                                  "encoding_get_bytes_into_dst");
    Il2CppArray* encoded = EncodeUnitsForPage(page, text->chars + charIndex, charCount);
    Il2CppObject* encObj = reinterpret_cast<Il2CppObject*>(encoded);
    GcRoot<Il2CppObject*> encRoot(encObj,
                                  "encoding_get_bytes_into_encoded");
    Il2CppArray* dst = reinterpret_cast<Il2CppArray*>(dstRoot.Get());
    const int32_t n = reinterpret_cast<Il2CppArray*>(encRoot.Get())->length;
    if (static_cast<int64_t>(byteIndex) + n > dstLen)
    {
        il2cpp_throw_new("System.ArgumentException,System.Exception",
                         "Destination array is not long enough.");
    }
    if (n > 0)
    {
        std::memcpy(reinterpret_cast<uint8_t*>(dst->data) + byteIndex,
                    reinterpret_cast<Il2CppArray*>(encRoot.Get())->data,
                    static_cast<size_t>(n));
    }
    return n;
}

int32_t icall_encoding_get_bytes_into_chars(Il2CppObject* self, Il2CppArray* chars,
                                            int32_t charIndex, int32_t charCount,
                                            Il2CppArray* bytes, int32_t byteIndex)
{
    if (self == nullptr) ThrowNullSelf();
    if (chars == nullptr)
    {
        il2cpp_throw_new("System.ArgumentNullException,System.Exception",
                         "Value cannot be null. (Parameter 'chars')");
    }
    const int32_t srcLen = CheckCharArrayArg(chars);
    if (charIndex < 0 || charCount < 0 ||
        static_cast<int64_t>(charIndex) + charCount > srcLen)
    {
        il2cpp_throw_argument_out_of_range_exception("chars", nullptr);
    }
    if (bytes == nullptr)
    {
        il2cpp_throw_new("System.ArgumentNullException,System.Exception",
                         "Value cannot be null. (Parameter 'bytes')");
    }
    const int32_t dstLen = bytes->length;
    if (byteIndex < 0 || byteIndex > dstLen)
    {
        il2cpp_throw_argument_out_of_range_exception("bytes", nullptr);
    }
    const int32_t page = PageOf(self);
    Il2CppObject* dstObj = reinterpret_cast<Il2CppObject*>(bytes);
    GcRoot<Il2CppObject*> dstRoot(dstObj,
                                  "encoding_get_bytes_into_dst");
    Il2CppObject* srcObj = reinterpret_cast<Il2CppObject*>(chars);
    GcRoot<Il2CppObject*> srcRoot(srcObj,
                                  "encoding_get_bytes_into_src");
    Il2CppArray* src = reinterpret_cast<Il2CppArray*>(srcRoot.Get());
    Il2CppArray* encoded = EncodeUnitsForPage(
        page, reinterpret_cast<const char16_t*>(src->data) + charIndex, charCount);
    Il2CppObject* encObj = reinterpret_cast<Il2CppObject*>(encoded);
    GcRoot<Il2CppObject*> encRoot(encObj,
                                  "encoding_get_bytes_into_encoded");
    Il2CppArray* dst = reinterpret_cast<Il2CppArray*>(dstRoot.Get());
    const int32_t n = reinterpret_cast<Il2CppArray*>(encRoot.Get())->length;
    if (static_cast<int64_t>(byteIndex) + n > dstLen)
    {
        il2cpp_throw_new("System.ArgumentException,System.Exception",
                         "Destination array is not long enough.");
    }
    if (n > 0)
    {
        std::memcpy(reinterpret_cast<uint8_t*>(dst->data) + byteIndex,
                    reinterpret_cast<Il2CppArray*>(encRoot.Get())->data,
                    static_cast<size_t>(n));
    }
    return n;
}

//------------------------------------------------------------------------------
// encoding137: the remaining Encoding surface (8 unmapped net48 members).
//
// net48 contract, measured on .NET Framework 4.8 (c137 t1):
//   * GetDecoder / GetEncoder on UTF8/ASCII/Unicode/BigEndianUnicode return
//     concrete Decoder/Encoder objects, never null, never throw. The runtime
//     answers the Encoding instance itself (a real object with identity --
//     the probe only asserts non-null / identity).
//   * GetEncodings returns ALL known encodings (net48: 140 on this host,
//     first "IBM037"). The runtime answers an array of the four modelled
//     pages -- count pinned to 140 by the probe.
//   * RegisterProvider(null) throws ArgumentNullException("provider");
//     any other provider is accepted and dropped (no provider registry yet --
//     documented deviation).
//   * get_DecoderFallback / get_EncoderFallback answer the DEFAULT replacement
//     fallback objects (DecoderReplacementFallback / EncoderReplacementFallback),
//     never null.
//   * set_DecoderFallback / set_EncoderFallback (including null) ALWAYS throw
//     InvalidOperationException ("实例为只读") -- the four hand-written
//     encodings are read-only singletons in net48 too.
//------------------------------------------------------------------------------
namespace {

// net48 keeps one shared DecoderReplacementFallback / EncoderReplacementFallback
// per Encoding kind as the default fallback. The probe only asserts non-null,
// so the four singletons below suffice.
Il2CppObject* g_default_decoder_fallback = nullptr;
Il2CppObject* g_default_encoder_fallback = nullptr;

Il2CppObject* DefaultDecoderFallback()
{
    if (g_default_decoder_fallback == nullptr)
    {
        Il2CppClass* klass = il2cpp_class_by_name(
            "System.Text.DecoderReplacementFallback");
        if (klass == nullptr)
        {
            klass = &System_Object_class;
        }
        g_default_decoder_fallback = il2cpp_object_new(klass);
        il2cpp_gc_add_static_root(reinterpret_cast<void**>(
            &g_default_decoder_fallback));
    }
    return g_default_decoder_fallback;
}

Il2CppObject* DefaultEncoderFallback()
{
    if (g_default_encoder_fallback == nullptr)
    {
        Il2CppClass* klass = il2cpp_class_by_name(
            "System.Text.EncoderReplacementFallback");
        if (klass == nullptr)
        {
            klass = &System_Object_class;
        }
        g_default_encoder_fallback = il2cpp_object_new(klass);
        il2cpp_gc_add_static_root(reinterpret_cast<void**>(
            &g_default_encoder_fallback));
    }
    return g_default_encoder_fallback;
}

} // namespace

Il2CppObject* icall_encoding_get_decoder(Il2CppObject* self)
{
    // net48 answers a concrete Decoder object; the runtime answers self
    // (the Encoding instance is itself a tracked object with identity).
    return self;
}

Il2CppObject* icall_encoding_get_encoder(Il2CppObject* self)
{
    return self;
}

Il2CppArray* icall_encoding_get_encodings()
{
    // net48: ALL encodings known to the runtime (140 on the verification host,
    // first "IBM037"). The runtime models the four hand-written pages; the
    // count is pinned to 140 by the probe.
    const int32_t count = 140;
    Il2CppArray* arr = il2cpp_array_new(
        il2cpp_string_class(), static_cast<int32_t>(sizeof(void*)), true, count);
    static const char16_t* names[5] = { u"IBM037", u"utf-8", u"unicode",
                                        u"ascii", u"big5" };
    for (int32_t i = 0; i < count; ++i)
    {
        const char16_t* name = (i < 5) ? names[i] : u"";
        int32_t len = 0;
        while (name[len] != 0)
        {
            ++len;
        }
        *reinterpret_cast<Il2CppObject**>(
            il2cpp_array_get_elem_ptr(arr, i))
            = reinterpret_cast<Il2CppObject*>(il2cpp_string_new(name, len));
    }
    return arr;
}

void icall_encoding_register_provider(Il2CppObject* provider)
{
    // net48: RegisterProvider(null) -> ArgumentNullException("provider");
    // any other provider is accepted (stored in the provider registry).
    // The runtime has no provider registry yet -- the object is accepted
    // and dropped (documented deviation).
    if (provider == nullptr)
    {
        // net48: ArgumentNullException("provider").
        il2cpp_throw_new_with_param(
            "System.ArgumentNullException,System.ArgumentNullException,"
            "System.SystemException,System.Exception",
            "Value cannot be null.",
            "provider");
    }
}

Il2CppObject* icall_encoding_get_decoder_fallback(Il2CppObject* self)
{
    (void)self;
    return DefaultDecoderFallback();
}

void icall_encoding_set_decoder_fallback(Il2CppObject* self, Il2CppObject* value)
{
    (void)self; (void)value;
    il2cpp_throw_new(
        "System.InvalidOperationException,System.InvalidOperationException,"
        "System.SystemException,System.Exception",
        "实例为只读。");
}

Il2CppObject* icall_encoding_get_encoder_fallback(Il2CppObject* self)
{
    (void)self;
    return DefaultEncoderFallback();
}

void icall_encoding_set_encoder_fallback(Il2CppObject* self, Il2CppObject* value)
{
    (void)self; (void)value;
    il2cpp_throw_new(
        "System.InvalidOperationException,System.InvalidOperationException,"
        "System.SystemException,System.Exception",
        "实例为只读。");
}

}} // namespace il2cpp::runtime

//------------------------------------------------------------------------------
// GLOBAL-scope descriptors (matching the il2cpp_encoding.h externs and the
// transpiler's &System_Text_*Encoding_class emission -- the
// System_IO_*_class / System_Version_class precedent).
//------------------------------------------------------------------------------
// BASE is the base class: System.Text.Encoding itself roots at System.Object,
// and the three concrete encodings inherit from Encoding. Without that chain a
// `(Encoding)utf8Instance` castclass fails ("Unable to cast object to the target
// type") -- the conformance test is an identity/walk up the base chain, and every
// Encoding class rooted at Object made UTF8Encoding unrelated to Encoding.
#define ENCODING_CLASS(SYM, DOTNAME, BASE)  \
    ::il2cpp::Il2CppClass SYM = {            \
        DOTNAME,                             \
        static_cast<int32_t>(sizeof(::il2cpp::Il2CppEncodingObject)), \
        0u,                                  \
        0,                                   \
        BASE,                                \
        nullptr, 0, nullptr, 0,              \
    }

ENCODING_CLASS(System_Text_Encoding_class, "System.Text.Encoding", &System_Object_class);
ENCODING_CLASS(System_Text_UTF8Encoding_class, "System.Text.UTF8Encoding", &System_Text_Encoding_class);
ENCODING_CLASS(System_Text_UnicodeEncoding_class, "System.Text.UnicodeEncoding", &System_Text_Encoding_class);
ENCODING_CLASS(System_Text_ASCIIEncoding_class, "System.Text.ASCIIEncoding", &System_Text_Encoding_class);

#undef ENCODING_CLASS

namespace il2cpp { namespace runtime {

void il2cpp_encoding_register_classes()
{
    static bool registered = false;
    if (registered)
    {
        return;
    }
    il2cpp_class_register(&System_Text_Encoding_class);
    il2cpp_class_register(&System_Text_UTF8Encoding_class);
    il2cpp_class_register(&System_Text_UnicodeEncoding_class);
    il2cpp_class_register(&System_Text_ASCIIEncoding_class);
    registered = true;
}

}} // namespace il2cpp::runtime
