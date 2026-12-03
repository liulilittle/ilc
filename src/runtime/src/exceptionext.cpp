//------------------------------------------------------------------------------
// exceptionext.cpp -- convenience factories for common managed exceptions
// (see il2cpp_exception_ext.h for the API contract).
//
// MESSAGE CULTURE + FORMAT (excext, 2026-08-11): .NET Framework 4.8 renders
// exception text in the OS culture and appends the parameter-name line to the
// Message property. On the zh-CN e2e oracle host (net48 probe-verified) the
// default message text is the zh-CN resource ("U+503C U+4E0D U+80FD U+4E3A space null U+3002" ("value must not be null.") /
// "U+6307 U+5B9A U+7684 U+53C2 U+6570 U+5DF2 U+8D85 U+51FA U+6709 U+6548 U+503C U+7684 U+8303 U+56F4 U+3002" ("the specified argument was out of the range of valid values."), UTF-8 encoded below) and the
// parameter-name line is "U+53C2 U+6570 U+540D U+003A U+0020<param>" ("parameter name: <param>"); the .NET Framework two-line
// format (NOT .NET Core's one-line "(Parameter 'x')" suffix) is kept. The
// zh-CN text is encoded as UTF-8 byte escapes (source-encoding independent,
// the cultureinfo.cpp/console.cpp precedent); the zh-CN host is the net48
// oracle, so the output stays deterministic and byte-exact on every host
// (formatext.cpp fixes the same zh-CN host):
//   new ArgumentNullException("param").Message
//     -> "U+503C U+4E0D U+80FD U+4E3A space null U+3002" ("value must not be null.") "\r\n" "U+53C2 U+6570 U+540D U+003A U+0020param" ("parameter name: param")
//   new ArgumentOutOfRangeException("index", "out of range").Message
//     -> "out of range" "\r\n" "U+53C2 U+6570 U+540D U+003A U+0020index" ("parameter name: index")
//
// Every factory forwards to il2cpp_throw_new with a type-name chain whose
// first element is the exact managed full name; the remaining elements are
// the type's .NET base classes, so the catch matcher
// (il2cpp_exception_matches) implements inheritance semantics without any
// runtime metadata lookup -- matching exception.cpp's M3 mechanism.
//
// Chain layout note (contract of the existing matcher in exception.cpp):
// il2cpp_exception_matches walks EVERY comma-separated segment of the chain,
// including the first (the thrown type itself). A chain that lists the type
// once ("{Type},{Base1},{Base2},...") therefore matches a catch of the
// thrown type via its first segment. Every chain below still REPEATS the
// type ("{Type},{Type},{Base1},{Base2},..."): the repetition is harmless to
// the segment walk (an exact-type catch matches the first occurrence) and
// keeps the first element the canonical managed full name -- this is what
// e.type_name() starts with. The walk list is therefore the thrown type plus
// its base classes -- exactly .NET's catch-conformance rule.
//
// Message storage contract: DotNetException carries message pointers WITHOUT
// copying (see il2cpp_exception.h), so every message below is either a static
// literal or the thread-local scratch built by ComposeMessage:
//   * static literal  -- defaults and caller-provided messages (the caller
//     must pass a stable string, i.e. a compile-time constant);
//   * thread-local    -- the composed parameter-name text produced by the
//     paramName-based factories. The scratch outlives any exception
//     unwinding (never dangles), is private to the thread (no data race),
//     and needs no heap (no leak). Caveat: a later composed-message factory
//     call overwrites the scratch, so catch handlers must read the message
//     before the next throw -- the standard il2cpp-style exception
//     diagnostic pattern (the managed Exception OBJECT arrives with the
//     exception-object task and replaces this carrier entirely).
//------------------------------------------------------------------------------

#include "il2cpp_exception_ext.h"
#include <cstring>
#include "il2cpp_string.h"

namespace il2cpp {

namespace {

// Thread-local scratch for composed messages (".NET Framework Message" +
// "\nParameter name: <name>"). See the file header for the lifetime contract.
thread_local char g_messageScratch[256];

// .NET Framework default message text -- the zh-CN host resource pinned for
// byte-exact net48 alignment (see the file header). Encoded as UTF-8 byte
// escapes so the source is encoding-independent:
//   * ArgumentNullException default:  the zh-CN "U+503C U+4E0D U+80FD U+4E3A space null U+3002" ("value must not be null.") text
//   * ArgumentOutOfRangeException default: the zh-CN "U+6307 U+5B9A U+7684 U+53C2 U+6570 U+5DF2 U+8D85 U+51FA U+6709 U+6548 U+503C U+7684
//     U+8303 U+56F4 U+3002" ("the specified argument was out of the range of valid values.") text
//   * parameter-name prefix:          the zh-CN "U+53C2 U+6570 U+540D U+003A U+0020" ("parameter name: ") prefix
const char* kArgumentNullMessage =
    "\xE5\x80\xBC\xE4\xB8\x8D\xE8\x83\xBD\xE4\xB8\xBA\x20\x6E\x75\x6C\x6C\xE3\x80\x82";
const char* kArgumentOutOfRangeMessage =
    "\xE6\x8C\x87\xE5\xAE\x9A\xE7\x9A\x84\xE5\x8F\x82\xE6\x95\xB0\xE5\xB7\xB2\xE8\xB6\x85"
    "\xE5\x87\xBA\xE6\x9C\x89\xE6\x95\x88\xE5\x80\xBC\xE7\x9A\x84\xE8\x8C\x83\xE5\x9B\xB4\xE3\x80\x82";
const char* kParamNamePrefix =
    "\xE5\x8F\x82\xE6\x95\xB0\xE5\x90\x8D\x3A\x20";

// Compose the parts (null entries render as "") into the thread-local
// scratch. The copy is manually bounded (clamped to the buffer, always
// NUL-terminated, always non-empty because the first part is copied first);
// the manual loop also avoids -Wformat-truncation on unbounded %s arguments.
char* ComposeMessage(const char* const* parts, int32_t count)
{
    char* p = g_messageScratch;
    const char* const end = g_messageScratch + sizeof(g_messageScratch) - 1;
    for (int32_t i = 0; i < count; ++i)
    {
        const char* s = parts[i] != nullptr ? parts[i] : "";
        while (*s != '\0' && p < end)
        {
            *p++ = *s++;
        }
    }
    *p = '\0';
    return g_messageScratch;
}

// ArgumentNullException / ArgumentOutOfRangeException Message:
// baseMessage + "\r\n" + "Parameter name: <paramName>" (the .NET Framework
// two-line format). The separator is CRLF: .NET Framework composes this line
// with Environment.NewLine (the net48 oracle byte-probe shows 0D 0A between
// the message and the parameter-name line); a bare "\n" is 2 bytes short of
// the oracle output. The
// line is appended only for a NON-empty paramName (net48 ArgumentException.
// Message checks string.IsNullOrEmpty); a null/empty paramName yields the
// base message alone.
const char* ComposeParamNameMessage(const char* baseMessage, const char* paramName)
{
    if (paramName == nullptr || paramName[0] == '\0')
    {
        return baseMessage;
    }
    const char* parts[4] = { baseMessage, "\r\n", kParamNamePrefix, paramName };
    return ComposeMessage(parts, 4);
}

} // namespace

//------------------------------------------------------------------------------
// il2cpp_throw_argument_exception -- System.ArgumentException.
//------------------------------------------------------------------------------
void il2cpp_throw_argument_exception(const char* message)
{
    il2cpp_throw_new("System.ArgumentException,System.ArgumentException,System.SystemException,System.Exception",
                     message != nullptr ? message : "Value does not fall within the expected range.");
}

//------------------------------------------------------------------------------
// il2cpp_throw_argument_null_exception -- System.ArgumentNullException.
// The standard .NET text plus the offending parameter name.
//------------------------------------------------------------------------------
void il2cpp_throw_argument_null_exception(const char* paramName)
{
    const char* msg = ComposeParamNameMessage(kArgumentNullMessage, paramName);
    il2cpp_throw_new("System.ArgumentNullException,System.ArgumentNullException,System.ArgumentException,System.SystemException,System.Exception",
                     msg);
}

//------------------------------------------------------------------------------
// il2cpp_throw_argument_out_of_range_exception -- System.ArgumentOutOfRangeException.
// An explicit message wins (mirroring the managed (paramName, message) ctor);
// otherwise the parameter name is composed into the standard text.
//------------------------------------------------------------------------------
void il2cpp_throw_argument_out_of_range_exception(const char* paramName, const char* message)
{
    // net48 Message-property semantics with the runtime's pinned divergence:
    // an EXPLICIT message passes through EXACTLY (the (paramName, message)
    // shape -- test_listi4 pins the raw net48 resource text; real net48 would
    // append the parameter-name line, a documented runtime divergence). A
    // nullptr message composes the default + parameter-name line (net48
    // 1-arg ctor semantics -- excext).
    // nb9 D13: net48's (paramName, message) ctor appends the
    // "\r\nParameter name: xxx" line to the explicit message too.
    const char* msg = (message != nullptr)
        ? ComposeParamNameMessage(message, paramName)
        : ComposeParamNameMessage(kArgumentOutOfRangeMessage, paramName);
    il2cpp_throw_new("System.ArgumentOutOfRangeException,System.ArgumentOutOfRangeException,System.ArgumentException,System.SystemException,System.Exception",
                     msg);
}

//------------------------------------------------------------------------------
// il2cpp_throw_invalid_operation_exception -- System.InvalidOperationException.
//------------------------------------------------------------------------------
void il2cpp_throw_invalid_operation_exception(const char* message)
{
    il2cpp_throw_new("System.InvalidOperationException,System.InvalidOperationException,System.SystemException,System.Exception",
                     message != nullptr ? message : "Operation is not valid due to the current state of the object.");
}

//------------------------------------------------------------------------------
// il2cpp_throw_index_out_of_range_exception -- System.IndexOutOfRangeException.
//------------------------------------------------------------------------------
void il2cpp_throw_index_out_of_range_exception(const char* message)
{
    il2cpp_throw_new("System.IndexOutOfRangeException,System.IndexOutOfRangeException,System.SystemException,System.Exception",
                     message != nullptr ? message : "\xE7\xB4\xA2\xE5\xBC\x95\xE8\xB6\x85\xE5\x87\xBA\xE4\xBA\x86\xE6\x95\xB0\xE7\xBB\x84\xE7\x95\x8C\xE9\x99\x90\xE3\x80\x82");
}

//------------------------------------------------------------------------------
// il2cpp_throw_null_reference_exception -- System.NullReferenceException.
//------------------------------------------------------------------------------
void il2cpp_throw_null_reference_exception(const char* message)
{
    il2cpp_throw_new("System.NullReferenceException,System.NullReferenceException,System.SystemException,System.Exception",
                     message != nullptr ? message : "Object reference not set to an instance of an object.");
}

//------------------------------------------------------------------------------
// il2cpp_throw_divide_by_zero_exception -- System.DivideByZeroException.
//------------------------------------------------------------------------------
void il2cpp_throw_divide_by_zero_exception(const char* message)
{
    il2cpp_throw_new("System.DivideByZeroException,System.DivideByZeroException,System.ArithmeticException,System.SystemException,System.Exception",
                     message != nullptr ? message : "Attempted to divide by zero.");
}

//------------------------------------------------------------------------------
// il2cpp_throw_overflow_exception -- System.OverflowException.
//------------------------------------------------------------------------------
void il2cpp_throw_overflow_exception(const char* message)
{
    il2cpp_throw_new("System.OverflowException,System.OverflowException,System.ArithmeticException,System.SystemException,System.Exception",
                     message != nullptr ? message : "Arithmetic operation resulted in an overflow.");
}

//------------------------------------------------------------------------------
// il2cpp_throw_not_supported_exception -- System.NotSupportedException.
//------------------------------------------------------------------------------
void il2cpp_throw_not_supported_exception(const char* message)
{
    il2cpp_throw_new("System.NotSupportedException,System.NotSupportedException,System.SystemException,System.Exception",
                     message != nullptr ? message : "Specified method is not supported.");
}

//------------------------------------------------------------------------------
// il2cpp_throw_time_zone_not_found_exception -- System.TimeZoneNotFoundException.
// TZEXC: net48 hierarchy is TimeZoneNotFoundException : SystemException :
// Exception; the registry's unknown-id boundary uses this factory so a typed
// catch (TimeZoneNotFoundException) matches (chain leads with the real full
// name, same contract as il2cpp_throw_key_not_found_exception below).
//------------------------------------------------------------------------------
void il2cpp_throw_time_zone_not_found_exception(const char* message)
{
    il2cpp_throw_new("System.TimeZoneNotFoundException,System.TimeZoneNotFoundException,System.SystemException,System.Exception",
                     message != nullptr ? message : "The time zone was not found on the local computer.");
}

//------------------------------------------------------------------------------
// il2cpp_throw_key_not_found_exception -- D-DICT4-2 (fixed): the chain leads
// with the REAL full name System.Collections.Generic.KeyNotFoundException.
// The transpiler emits catch clauses from metadata full names (CodeGenerator
// TypeTokenFullName), so a typed catch (KeyNotFoundException) matches ONLY a
// chain starting with the real full name -- the old
// "System.KeyNotFoundException" was not a valid type (same bug class as
// D-MON-3, monitor.cpp).
//------------------------------------------------------------------------------
void il2cpp_throw_key_not_found_exception(const char* message)
{
    il2cpp_throw_new("System.Collections.Generic.KeyNotFoundException,System.Collections.Generic.KeyNotFoundException,System.SystemException,System.Exception",
                     message != nullptr ? message : "The given key was not present in the dictionary.");
}

//------------------------------------------------------------------------------
// il2cpp_throw_format_exception -- System.FormatException.
//------------------------------------------------------------------------------
void il2cpp_throw_format_exception(const char* message)
{
    il2cpp_throw_new("System.FormatException,System.FormatException,System.SystemException,System.Exception",
                     message != nullptr ? message : "Input string was not in a correct format.");
}

//------------------------------------------------------------------------------
// il2cpp_throw_io_exception -- System.IO.IOException.
//------------------------------------------------------------------------------
void il2cpp_throw_io_exception(const char* message)
{
    il2cpp_throw_new("System.IO.IOException,System.IO.IOException,System.SystemException,System.Exception",
                     message != nullptr ? message : "I/O error.");
}
// console134: IOException carrying an EXPLICIT HResult (see the header). The
// managed Console device paths surface the failing Win32 call's code, so the
// catch carrier must report 0x80070006 (ERROR_INVALID_HANDLE) and not COR_E_IO.
void il2cpp_throw_io_exception_hresult(const char* message, int32_t hresult)
{
    throw DotNetException(
        "System.IO.IOException,System.IO.IOException,System.SystemException,System.Exception",
        message != nullptr ? message : "I/O error.", hresult);
}

//------------------------------------------------------------------------------
// il2cpp_throw_file_not_found_exception -- System.IO.FileNotFoundException.
//------------------------------------------------------------------------------
void il2cpp_throw_file_not_found_exception(const char* message)
{
    il2cpp_throw_new("System.IO.FileNotFoundException,System.IO.FileNotFoundException,System.IO.IOException,System.SystemException,System.Exception",
                     message != nullptr ? message : "The system cannot find the file specified.");
}

} // namespace il2cpp


//------------------------------------------------------------------------------
// nb9 D13: ParamName getter -- net48 exceptions carry the parameter name
// that the throw site supplied. The runtime appends it to the message as
// the localized "parameter name: <name>" line, so the getter reads that
// suffix back out of the pending exception text.
//------------------------------------------------------------------------------
namespace il2cpp {

il2cpp::Il2CppString* icall_exception_param_name(const char* messageText)
{
    if (messageText == nullptr) return nullptr;
    // UTF-8 "parameter name: " (zh-CN) and the invariant English form.
    const char* const zh = "\xE5\x8F\x82\xE6\x95\xB0\xE5\x90\x8D\x3A\x20";
    const char* p = std::strstr(messageText, zh);
    const char* marker = "Parameter name:";
    if (p == nullptr)
    {
        p = std::strstr(messageText, marker);
        if (p == nullptr) return nullptr;
        p += std::strlen(marker);
    }
    else
    {
        p += std::strlen(zh);
    }
    while (*p == (char)0x20) ++p;
    const char* end = p;
    while (*end != 0 && *end != (char)0x0D && *end != (char)0x0A) ++end;
    if (end == p) return nullptr;
    char buf[128];
    size_t n = static_cast<size_t>(end - p);
    if (n >= sizeof(buf)) n = sizeof(buf) - 1;
    std::memcpy(buf, p, n);
    buf[n] = 0;
    return il2cpp::il2cpp_string_new_from_utf8(buf);
}

} // namespace il2cpp

//------------------------------------------------------------------------------
// corelib-p0: the CoreLib-internal exception FCalls (see il2cpp_exception_ext.h).
//------------------------------------------------------------------------------
namespace il2cpp { namespace runtime {

// Exception.IsImmutableAgileException(Exception) -> bool.
//
// CoreCLR answers true only for the exceptions it preallocates as immutable
// agile singletons (OutOfMemoryException, StackOverflowException,
// AccessViolationException, ThreadAbortException) -- those objects may be
// shared across threads without copy-on-write. This runtime allocates no
// preallocated singletons (every throw builds a fresh DotNetException), so NO
// exception object can be immutable-agile and the honest answer is always
// false. The argument is not dereferenced: a null argument answers false too
// (CoreCLR's check is a pointer-identity test against the singletons).
bool icall_exception_is_immutable_agile_exception(Il2CppObject* exception)
{
    (void)exception;
    return false;
}

// Exception.PrepareForForeignExceptionRaise() -> void.
//
// CoreCLR stages the current thread's exception state before raising an
// exception that came from native/foreign code. This runtime's transport
// (DotNetException + the throw-site type-name chain) is entirely managed-side
// and has no foreign-staging state to prepare, so the call is a no-op -- the
// same shape as ProbeForSufficientStack: the call itself is the contract.
void icall_exception_prepare_for_foreign_exception_raise()
{
}

} // namespace runtime
} // namespace il2cpp

