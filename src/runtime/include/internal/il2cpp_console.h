#pragma once
//------------------------------------------------------------------------------
// il2cpp_console.h -- System.Console icall extension module.
//
// Scope: the Console icalls BEYOND the M1 core set, which lives in runtime.cpp
// (icall_console_write_line_i / _s / _n and icall_console_write_i / _s -- not
// redeclared here). This module owns:
//
//   icall_console_write_line_b / _c / _d / _u64
//                                    -- WriteLine(bool | char | double | ulong)
//   icall_console_write_line_object  -- WriteLine(object): the BOXED ToString
//                                       path (hashtable2/hashtablecase
//                                       untracked-box unblock) -- a null value
//                                       prints only the line terminator (net48
//                                       TextWriter.WriteLine(object) null
//                                       semantics), anything else renders via
//                                       icall_object_to_string and the M1
//                                       string printer
//   icall_console_write_b / _c / _d  -- Write(bool | char | double), no newline
//   icall_console_write_u32          -- Write(uint32), no newline (the
//                                       write_line_u32 variant: full-range
//                                       unsigned decimal, 0xFFFFFFFF never -1)
//   icall_console_read_line               -- ReadLine(): one line from stdin as a
//                                            managed string; nullptr on EOF
//   icall_console_read_key                -- ReadKey(bool intercept): blocking
//                                            single-key read; returns the pressed
//                                            character as an int32 code
//
// Value-type marshalling convention (matches the generated-code ABI):
//   bool    -> int32_t (0 / 1)
//   char    -> int32_t (the 16-bit code-unit value; emitted in the active
//              console output encoding -- UTF-8 under a 65001 console, the
//              console code page otherwise (net48 Console.OutputEncoding
//              default); a lone surrogate has no mapping -> '?' outside
//              UTF-8, U+FFFD inside it -- same policy as the M1 string icalls)
//   double  -> double
//   ulong   -> uint64_t (the 8-byte slot value reinterpreted bit-preservingly
//              by the generated "q" cast -- full-range decimal, never routed
//              through the int64 formatter)
//
// The numeric formatting helpers are shared by the whole Write/WriteLine
// family and are exposed here for the unit tests:
//   console_format_int32  -- decimal rendering ("0", "-12345", "2147483647")
//   console_format_u64    -- full-range uint64 decimal rendering
//                            ("0", "18446744073709551615" -- the UInt64ToString
//                            digit loop, valuesemantics.cpp)
//   console_format_double -- .NET-style shortest round-trip rendering
//                            ("1.5", "0.1", "150", "1E+21", "NaN", "Infinity")
//                            -- the net48 reference is .NET's ToString().
//------------------------------------------------------------------------------

#include "il2cpp_object.h"

#include <cstdint>
#include <cstdio> // FILE (console_write_units target stream)
#include <string>

// System.IO.TextWriter::Null -- the BCL static-field storage slot (the
// stopwatch.h System_Diagnostics_Stopwatch_sf_Frequency precedent: the
// runtime owns static storage for mscorlib types, which have no TypeDef).
// In the ILC object model TextWriter.Null is the NULL (discarding) console
// stream object -- a REAL object (filled by EnsureConsoleStreams), never
// nullptr once the console streams exist: SetOut/SetError swap it in as the
// discarding stream (net48 semantics), while a null MANAGED argument
// (SetOut(null)) throws ArgumentNullException. Writing to the null stream is
// a no-op. The transpiler emits ldsfld System.IO.TextWriter::Null as a direct
// read of {TypeCppName}_sf_{FieldName}; generated.h includes this header, so
// the declaration is visible to every generated translation unit.
extern il2cpp::Il2CppObject* System_IO_TextWriter_sf_Null;

namespace il2cpp {
struct Il2CppArray; // il2cpp_array.h (char[] console overloads)
}

namespace il2cpp { namespace runtime {

struct Il2CppDecimal; // decimal.h (decimal console overloads)

// .NET bool.ToString() semantics: true -> "True", false -> "False".
void icall_console_write_line_b(int32_t value);

// .NET char.ToString() semantics: the single character; code units >= 0x80
// print as '?'. A trailing newline is written.
void icall_console_write_line_c(int32_t value);

// .NET double.ToString() semantics (shortest round-trip, see
// console_format_double). A trailing newline is written.
void icall_console_write_line_d(double value);

// .NET float.ToString() semantics (miscfmt): the FLOAT G7 text -- seven
// significant digits, NOT the double G15 text (0.1f -> "0.1",
// 3.14159265f -> "3.141593", 16777216f -> "1.677722E+07", -0.0f -> "0",
// 1e-8f -> "1E-08"; see console_format_single). A trailing newline is written.
void icall_console_write_line_f(double value);

// Full-range uint64 decimal rendering (console_format_u64: the UInt64ToString
// digit loop) -- UInt64.MaxValue prints "18446744073709551615", never the
// int64 interpretation -1. A trailing newline is written.
void icall_console_write_line_u64(uint64_t value);

// Full-range uint32 decimal rendering (same console_format_u64 digit loop;
// the uint32 promotes exactly) -- 0xFFFFFFFF prints "4294967295", never the
// signed interpretation -1 (convcase L60/L61). A trailing newline is written.
void icall_console_write_line_u32(uint32_t value);

// .NET WriteLine(object) semantics -- the BOXED ToString path (hashtable2 /
// hashtablecase untracked-box unblock; MethodMap.Console.cs LOUD arm):
//   null                     -> an empty line (net48 TextWriter.WriteLine
//                                (object) prints just the line terminator);
//   anything else            -> icall_object_to_string (boxed primitives print
//                                their VALUE text, strings print themselves,
//                                other objects print the type's full name) via
//                                the M1 string printer (full UTF-8) + newline.
// This is the runtime object printer the transpiler needs for WriteLine(object)
// with a box type that StackFold cannot track statically (Hashtable get_Item
// results etc.).
void icall_console_write_line_object(Il2CppObject* value);

// No-newline variants of the above (System.Console.Write(bool | char | double
// | float)).
void icall_console_write_b(int32_t value);
void icall_console_write_c(int32_t value);
void icall_console_write_d(double value);
void icall_console_write_f(double value);

//------------------------------------------------------------------------------
// Full Write/WriteLine overload surface (misc3 console alignment).
//
// Every remaining net48 Console.Write/WriteLine overload routes here. The
// value is rendered by the SAME formatter the matching ToString uses (so the
// console text and `x.ToString()` agree byte-for-byte):
//   int64      -> icall_int64_to_string
//   uint64     -> icall_uint64_to_string (full range)
//   decimal    -> icall_decimal_to_string (G default)
//   object     -> icall_object_to_string (boxed primitives print their value,
//                 strings print themselves, null prints NOTHING for Write and
//                 just the terminator for WriteLine -- net48 TextWriter
//                 semantics)
//   char[]     -> the UTF-16 units in the active console output encoding
//   (string, object...) / (string, object[]) -> String.Format expansion
//                 (icall_string_format_*) followed by the string write, so the
//                 composite-format kernel stays the single authority.
//------------------------------------------------------------------------------
void icall_console_write_line_l(int64_t value);
void icall_console_write_l(int64_t value);
void icall_console_write_line_u64(uint64_t value);
void icall_console_write_u64(uint64_t value);
void icall_console_write_line_decimal(const Il2CppDecimal* value);
void icall_console_write_decimal(const Il2CppDecimal* value);
void icall_console_write_object(Il2CppObject* value);
void icall_console_write_line_chars(Il2CppArray* chars);
void icall_console_write_chars(Il2CppArray* chars);
void icall_console_write_line_chars_range(Il2CppArray* chars, int32_t index, int32_t count);
void icall_console_write_chars_range(Il2CppArray* chars, int32_t index, int32_t count);

// Composite forms: Console.WriteLine(format, arg0[, arg1[, arg2]]) and the
// params-array form. Null format -> ArgumentNullException (String.Format);
// a null params array -> ArgumentNullException (net48).
void icall_console_write_line_fmt1(Il2CppObject* format, Il2CppObject* arg0);
void icall_console_write_fmt1(Il2CppObject* format, Il2CppObject* arg0);
void icall_console_write_line_fmt2(Il2CppObject* format, Il2CppObject* arg0, Il2CppObject* arg1);
void icall_console_write_fmt2(Il2CppObject* format, Il2CppObject* arg0, Il2CppObject* arg1);
void icall_console_write_line_fmt3(Il2CppObject* format, Il2CppObject* arg0, Il2CppObject* arg1, Il2CppObject* arg2);
void icall_console_write_fmt3(Il2CppObject* format, Il2CppObject* arg0, Il2CppObject* arg1, Il2CppObject* arg2);
void icall_console_write_line_fmt_array(Il2CppObject* format, Il2CppArray* args);
void icall_console_write_fmt_array(Il2CppObject* format, Il2CppArray* args);

//------------------------------------------------------------------------------
// Redirection probes (Console.IsInputRedirected / IsOutputRedirected /
// IsErrorRedirected). net48 reads the Win32 console handle state; here the
// answer is the CRT/OS isatty() probe on the corresponding standard stream
// (a pipe or file -- the difftest harness and any shell redirection -- is
// "redirected"; a real console is not).
//------------------------------------------------------------------------------
int32_t icall_console_is_input_redirected();
int32_t icall_console_is_output_redirected();
int32_t icall_console_is_error_redirected();

//------------------------------------------------------------------------------
// Console.In -- the standard input TextReader (get_In returns the reader
// OBJECT; the members below read the process stdin and ignore the receiver).
//   Read()        -- one UTF-16 code unit, or -1 at end of input
//   Peek()        -- the next code unit without consuming it, or -1
//   ReadLine()    -- one line without its terminator, or nullptr at EOF
//   ReadToEnd()   -- everything remaining, or "" at EOF
//------------------------------------------------------------------------------
Il2CppObject* icall_console_get_in();
int32_t icall_console_in_read();
int32_t icall_console_in_peek();
Il2CppObject* icall_console_in_read_line();
Il2CppObject* icall_console_in_read_to_end();

// No-newline variant of icall_console_write_line_u32 (System.Console.Write
// (uint32)): full-range unsigned decimal via console_format_u64 --
// 0xFFFFFFFF prints "4294967295", never the signed interpretation -1 (the
// convcase Write probe).
void icall_console_write_u32(uint32_t value);

// System.Console.ReadLine(): reads one line from stdin (terminated by '\n';
// a trailing '\r' is stripped so CRLF input yields the same managed string on
// every platform). Returns a managed string, or nullptr on EOF (no characters
// read before end-of-input).
Il2CppObject* icall_console_read_line();

// System.Console.ReadKey(bool intercept): blocking single-key read; returns
// the pressed character as an int32 code (M4 simplification: the intercept
// flag is accepted for signature compatibility but the read is always
// no-echo). -1 (EOF) when no key is available. This is a console-only call
// and does not read redirected input.
int32_t icall_console_read_key(int32_t intercept);

// Shared numeric formatting helpers (see header comment).
std::string console_format_int32(int32_t value);
std::string console_format_u64(uint64_t value);
std::string console_format_double(double value);
// miscfmt: the FLOAT default text (net48 float G7; see
// icall_console_write_line_f).
std::string console_format_single(double value);

// Console line terminator (net48 semantics). On Windows stdout is switched to
// binary mode at startup, so this writes the explicit "\r\n" byte pair; on
// POSIX it writes '\n'. Text mode would translate the '\n' into "\r\n" again,
// corrupting strings that already contain "\r\n" (e.g. Environment.NewLine)
// into "\r\r\n".
void console_write_newline();

// Active console output code page (net48 Console.OutputEncoding default):
// the Win32 console output CP (GetConsoleOutputCP); 65001 == UTF-8 mode,
// 0 (no console) maps to 65001. Other platforms always report 65001.
unsigned console_output_code_page();
// Active console INPUT code page (GetConsoleCP): the net48
// Console.InputEncoding default (936 on a zh-CN host; UTF-8 when the console
// is absent). Mirrors console_output_code_page.
unsigned console_input_code_page();

// Write UTF-16 code units in the active console output encoding to 'stream'
// (net48 Console.OutputEncoding default -- the console output code page, for
// both the terminal and the redirected channel). CP 65001 keeps the exact
// legacy pair-aware UTF-8 policy (valid pair -> one 4-byte sequence,
// unpaired -> U+FFFD); other code pages convert pair-aware, unmappable input
// becoming '?' (net48 replacement fallback).
void console_write_units(const char16_t* units, int32_t len, FILE* stream);

//------------------------------------------------------------------------------
// Console STREAM surface (console3 work order, 2026-08-09): Console.Out /
// Console.Error are CONSOLE STREAM OBJECTS (header + an int32 kind: Out /
// Error / Null). get_Out / get_Error return the CURRENT stream (swapped by
// SetOut / SetError); every write on a stream object dispatches on its kind.
//
// Semantics (net48 csc-probe pinned):
//   * SetOut(TextWriter.Null) / SetError(TextWriter.Null) make the respective
//     stream a DISCARDING stream -- and redirect the underlying C stdout /
//     stderr to the null device, so even the M1 core icalls (runtime.cpp,
//     which print straight to stdout) are swallowed afterwards (net48:
//     Console.WriteLine writes to Console.Out, the swapped stream).
//   * SetOut(null) / SetError(null) throw ArgumentNullException (paramName
//     "newOut" / "newError", net48 csc-probe) and leave the stream untouched.
//   * The stream objects are GC roots (il2cpp_gc_add_static_root) -- they
//     live for the whole process and must never be collected.
//   * TextWriter.Null is the NULL CONSOLE STREAM OBJECT (the
//     System_IO_TextWriter_sf_Null slot, filled by EnsureConsoleStreams) --
//     distinguishable from a null managed argument.
//------------------------------------------------------------------------------

// Console.Out: the current Out stream object (default: the stdout stream).
Il2CppObject* icall_console_get_out();

// Console.Error: the current Error stream object (default: the stderr stream).
Il2CppObject* icall_console_get_error();

// Console.SetOut(writer) / Console.SetError(writer): swap the respective
// stream. A NULL writer throws ArgumentNullException (paramName "newOut" /
// "newError", net48 csc-probe) and leaves the stream untouched. TextWriter.Null
// (the null stream object, kind kConsoleStreamNull) makes the stream discard
// subsequent output (net48). Any other console stream object is stored as the
// new stream (its kind selects the target).
void icall_console_set_out(Il2CppObject* writer);
void icall_console_set_error(Il2CppObject* writer);

//------------------------------------------------------------------------------
// Console standard-stream surface (轮 108): OpenStandardInput / Output / Error
// and SetIn.
//
// net48 bodies (ConsolePal.OpenStandard*): `new __ConsoleStream(handle,
// access)` -- a DISTINCT object per call (measured: two OpenStandardOutput()
// results are NOT ReferenceEquals), capability-limited:
//   input   CanRead=True  CanWrite=False CanSeek=False
//   output  CanRead=False CanWrite=True  CanSeek=False
//   error   CanRead=False CanWrite=True  CanSeek=False
// Length / Position / Read throw NotSupportedException; Write / WriteByte /
// Flush / Dispose succeed. The (int bufferSize) overloads validate a negative
// bufferSize (ArgumentOutOfRangeException, paramName "bufferSize") and ignore
// the value otherwise.
//
// SetIn(TextReader): net48 wraps the reader in a SyncTextReader (the result is
// NOT ReferenceEquals the argument; the wrapper delegates to the inner
// reader's position). The ILC runtime has no thread-shared reader, so the
// argument is stored as the current In reader. A null reader throws
// ArgumentNullException (paramName "newIn").
//------------------------------------------------------------------------------
Il2CppObject* icall_console_open_standard_input(int32_t bufferSize);
Il2CppObject* icall_console_open_standard_output(int32_t bufferSize);
Il2CppObject* icall_console_open_standard_error(int32_t bufferSize);
Il2CppObject* icall_console_open_standard_input_default();
Il2CppObject* icall_console_open_standard_output_default();
Il2CppObject* icall_console_open_standard_error_default();
void icall_console_set_in(Il2CppObject* reader);

// Console.OutputEncoding / InputEncoding (轮 110). net48 caches the value the
// getter returns and the setter stores the CLONE of the argument; the ILC
// runtime stores the argument itself (no thread-shared clone) -- the shared
// BEHAVIOUR is the code page / WebName / GetBytes answer. A null argument
// throws ArgumentNullException (paramName "value", net48 measured).
Il2CppObject* icall_console_get_output_encoding();
void icall_console_set_output_encoding(Il2CppObject* value);
Il2CppObject* icall_console_get_input_encoding();
void icall_console_set_input_encoding(Il2CppObject* value);

// The __ConsoleStream Stream members (a "System.Console.StdStream" receiver).
int32_t icall_console_stdstream_can_read(Il2CppObject* self);
int32_t icall_console_stdstream_can_write(Il2CppObject* self);
int32_t icall_console_stdstream_can_seek(Il2CppObject* self);
void icall_console_stdstream_write_byte(Il2CppObject* self, int32_t value);
void icall_console_stdstream_write_bytes(Il2CppObject* self, Il2CppArray* buffer,
                                         int32_t offset, int32_t count);
void icall_console_stdstream_flush(Il2CppObject* self);
void icall_console_stdstream_close(Il2CppObject* self);
void icall_console_stdstream_not_supported(Il2CppObject* self);
int64_t icall_console_stdstream_not_supported_l(Il2CppObject* self);
int64_t icall_console_stdstream_not_supported_seek(Il2CppObject* self, int64_t offset, int32_t origin);
int32_t icall_console_stdstream_not_supported_i(Il2CppObject* self);
int32_t icall_console_stdstream_not_supported_read(Il2CppObject* self, Il2CppArray* buffer,
                                                   int32_t offset, int32_t count);
void icall_console_stdstream_not_supported_set_length(Il2CppObject* self, int64_t value);

// TextWriter.Write(text) on a console stream object: emits the text (active
// console output encoding, no newline) to the stream's target (stdout /
// stderr / discard). A null text is a no-op (net48 TextWriter.Write(null)).
void icall_console_stream_write(Il2CppObject* self, Il2CppObject* text);

// TextWriter.WriteLine(text) on a console stream object: emits the text
// (active console output encoding) followed by the line terminator. A null
// text (or the DEFAULT -- the transpiler's 0-arg WriteLine() emits just the
// receiver) writes only the terminator (net48 TextWriter.WriteLine(null)).
void icall_console_stream_write_line(Il2CppObject* self, Il2CppObject* text = nullptr);

//------------------------------------------------------------------------------
// Console STREAM value surface (net48 TextWriter.Write/WriteLine overloads on
// Console.Out / Console.Error). Each arm renders with the SAME formatter the
// matching M1 core icall uses (so the stream text and Console.Write agree
// byte-for-byte) and writes to the stream object's target (stdout / stderr /
// discard). The composite forms route through the String.Format kernel
// (icall_string_format_*) and then write the expanded text.
//
//   bool    -> icall_bool_to_string
//   char    -> icall_char_to_string
//   int32   -> icall_int32_to_string
//   uint32  -> icall_uint64_to_string (full range)
//   int64   -> icall_int64_to_string
//   uint64  -> icall_uint64_to_string
//   double  -> icall_double_to_string (single lives in a double slot -- the
//             M1 core's float deviation)
//   decimal -> icall_decimal_to_string
//   object  -> icall_object_to_string (boxed primitives print their value,
//             strings print themselves, null prints NOTHING for Write and
//             just the terminator for WriteLine -- net48 TextWriter semantics)
//   char[]  -> the UTF-16 units in the active console output encoding
//------------------------------------------------------------------------------
void icall_console_stream_write_b(Il2CppObject* self, int32_t value);
void icall_console_stream_write_line_b(Il2CppObject* self, int32_t value);
void icall_console_stream_write_c(Il2CppObject* self, int32_t value);
void icall_console_stream_write_line_c(Il2CppObject* self, int32_t value);
void icall_console_stream_write_i(Il2CppObject* self, int32_t value);
void icall_console_stream_write_line_i(Il2CppObject* self, int32_t value);
void icall_console_stream_write_u32(Il2CppObject* self, uint32_t value);
void icall_console_stream_write_line_u32(Il2CppObject* self, uint32_t value);
void icall_console_stream_write_l(Il2CppObject* self, int64_t value);
void icall_console_stream_write_line_l(Il2CppObject* self, int64_t value);
void icall_console_stream_write_u64(Il2CppObject* self, uint64_t value);
void icall_console_stream_write_line_u64(Il2CppObject* self, uint64_t value);
void icall_console_stream_write_d(Il2CppObject* self, double value);
void icall_console_stream_write_line_d(Il2CppObject* self, double value);
void icall_console_stream_write_f(Il2CppObject* self, double value);
void icall_console_stream_write_line_f(Il2CppObject* self, double value);
void icall_console_stream_write_decimal(Il2CppObject* self, const Il2CppDecimal* value);
void icall_console_stream_write_line_decimal(Il2CppObject* self, const Il2CppDecimal* value);
void icall_console_stream_write_object(Il2CppObject* self, Il2CppObject* value);
void icall_console_stream_write_line_object(Il2CppObject* self, Il2CppObject* value);
void icall_console_stream_write_chars(Il2CppObject* self, Il2CppArray* chars);
void icall_console_stream_write_line_chars(Il2CppObject* self, Il2CppArray* chars);
void icall_console_stream_write_chars_range(Il2CppObject* self, Il2CppArray* chars, int32_t index, int32_t count);
void icall_console_stream_write_line_chars_range(Il2CppObject* self, Il2CppArray* chars, int32_t index, int32_t count);
void icall_console_stream_write_fmt1(Il2CppObject* self, Il2CppObject* format, Il2CppObject* arg0);
void icall_console_stream_write_line_fmt1(Il2CppObject* self, Il2CppObject* format, Il2CppObject* arg0);
void icall_console_stream_write_fmt2(Il2CppObject* self, Il2CppObject* format, Il2CppObject* arg0, Il2CppObject* arg1);
void icall_console_stream_write_line_fmt2(Il2CppObject* self, Il2CppObject* format, Il2CppObject* arg0, Il2CppObject* arg1);
void icall_console_stream_write_fmt3(Il2CppObject* self, Il2CppObject* format, Il2CppObject* arg0, Il2CppObject* arg1, Il2CppObject* arg2);
void icall_console_stream_write_line_fmt3(Il2CppObject* self, Il2CppObject* format, Il2CppObject* arg0, Il2CppObject* arg1, Il2CppObject* arg2);
void icall_console_stream_write_fmt_array(Il2CppObject* self, Il2CppObject* format, Il2CppArray* args);
void icall_console_stream_write_line_fmt_array(Il2CppObject* self, Il2CppObject* format, Il2CppArray* args);

//------------------------------------------------------------------------------
// console134: the CONSOLE DEVICE surface (24 unmapped net48 members).
//
// net48 contract, measured on .NET Framework 4.8 with BOTH stdio redirected
// (the difftest harness): the CRT device calls fail first, so every device
// member below throws System.IO.IOException with HResult 0x80070006
// (ERROR_INVALID_HANDLE) and the Win32 text "The handle is invalid.\r\n".
// Validation that runs BEFORE the device call still wins:
//   * Console.CursorSize = v outside 1..100  -> ArgumentOutOfRangeException
//     ("value"); v in range -> IOException.
//   * Console.SetCursorPosition(l,t) with a negative coordinate ->
//     ArgumentOutOfRangeException ("left" / "top").
//   * Console.SetWindowSize(w,h) with w<1 or h<1 -> ArgumentOutOfRangeException
//     ("width" / "height") -- checked BEFORE the device call; a valid size
//     still ends in IOException.
//   * Console.SetBufferSize / every property setter -> straight IOException
//     (they hit the device without managed validation).
//   * Console.KeyAvailable -> InvalidOperationException (COR_E_INVALIDOPERATION)
//     when stdin is redirected; that check runs before any device call.
// The two LOCK-KEY getters (CapsLock / NumberLock) do NOT touch a handle and
// answer the keyboard toggle state: 0 when there is no console (measured).
// The two LARGEST-window getters answer the maximum console window size, and
// report 0 when the handle is invalid (measured).
// add_/remove_CancelKeyPress accept and drop the handler (no console input
// source in the runtime; measured to throw nothing).
//
// These entries throw the managed exception directly (il2cpp_throw_io_exception
// / _invalid_operation_exception / _argument_out_of_range_exception) so the
// caller sees the same type + HResult as net48; the HResult of the thrown
// IOException is patched by icall_exception_set_hresult on the catch carrier.
//------------------------------------------------------------------------------
void icall_console_device_io_exception();
int32_t icall_console_device_get_int();
void icall_console_device_set_int(int32_t value);
void icall_console_set_cursor_size(int32_t size);
void icall_console_set_cursor_position(int32_t left, int32_t top);
void icall_console_set_window_size(int32_t width, int32_t height);
void icall_console_set_buffer_size(int32_t width, int32_t height);
void icall_console_move_buffer_area(int32_t left, int32_t top, int32_t width, int32_t height,
                                    int32_t targetLeft, int32_t targetTop);
void icall_console_move_buffer_area_char(int32_t left, int32_t top, int32_t width, int32_t height,
                                         int32_t targetLeft, int32_t targetTop, int32_t sourceChar,
                                         int32_t foreground, int32_t background);
void icall_console_set_window_position(int32_t left, int32_t top);
int32_t icall_console_get_key_available();
int32_t icall_console_get_caps_lock();
int32_t icall_console_get_number_lock();
int32_t icall_console_get_largest_window_width();
int32_t icall_console_get_largest_window_height();
void icall_console_add_cancel_key_press(Il2CppObject* handler);
void icall_console_remove_cancel_key_press(Il2CppObject* handler);

}} // namespace il2cpp::runtime
