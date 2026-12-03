namespace Il2Cpp.Transpiler.Emit;

//------------------------------------------------------------------------------
// MethodMap.Console -- System.Console icall mappings (il2cpp_console.h).
// Owners: System.Console
//
// SURFACE (misc3 full-overload alignment): every net48 Console.Write /
// WriteLine overload routes to a REAL runtime formatter, never an LOUD
// reject:
//   WriteLine()                      -> icall_console_write_line_n
//   WriteLine(bool|char|int|uint|long|ulong|double|float|string|object)
//                                    -> icall_console_write_line_{b,c,i,u32,l,
//                                       u64,d,s,object}
//   WriteLine(decimal)               -> icall_console_write_line_decimal
//   WriteLine(char[])                -> icall_console_write_line_chars
//   WriteLine(char[], int, int)      -> icall_console_write_line_chars_range
//   WriteLine(string, object...)     -> icall_console_write_line_fmt{1,2,3}
//   WriteLine(string, object[])      -> icall_console_write_line_fmt_array
//   Write(...)                       -- the same family without a newline
//   ReadLine / ReadKey / Read / In   -- the input surface
//   Out / Error (+SetOut/SetError)   -- the console stream objects
//   IsInputRedirected / IsOutputRedirected / IsErrorRedirected
//   Clear / Beep / Title / ForegroundColor / BackgroundColor / ResetColor /
//   CursorLeft / CursorTop / SetCursorPosition / WindowWidth / WindowHeight /
//   BufferWidth / BufferHeight       -- the console-device surface
//
// D5 (surface 4) retained: a SHARED method-level generic method's MVAR return
// lands in the caller slot as the BOXED object (Il2CppObject*). A subsequent
// `Console.WriteLine(<that slot>)` whose IL signature is the VALUE type
// (WriteLine(int) after `int y = Pick<int>(ref x)`) must UNBOX by the tracked
// box type -- only fires when arg0Type names a tracked boxed value.
//------------------------------------------------------------------------------
public static partial class MethodRefResolver
{
    private static ResolvedMethod? TryMapConsole(string owner, string name, byte[] ps, int count, byte[]? genArgs,
        string? receiverType, bool receiverIsAddress, string? arg0Type, string? arg1Type,
        string? paramTypes = null)
    {
        if (name == "WriteLine")
            return MapConsoleWrite(ps, count, arg0Type, paramTypes, newline: true);
        if (name == "Write")
            return MapConsoleWrite(ps, count, arg0Type, paramTypes, newline: false);
        if (name == "ReadLine")
            return I("il2cpp::runtime::icall_console_read_line", 0, true, true, false);
        if (name == "Read")
            return I("il2cpp::runtime::icall_console_in_read", 0, true, false, false);
        if (name == "Peek")
            return I("il2cpp::runtime::icall_console_in_peek", 0, true, false, false);
        if (name == "ReadKey")
            return I("il2cpp::runtime::icall_console_read_key", 1, true, false, false, new[] { "i" });
        // console3 (2026-08-09): Console.Error / Console.Out -- the CONSOLE
        // STREAM objects (console.cpp ConsoleStreamObject: header + int32
        // kind). The getters return the CURRENT stream (swapped by SetOut /
        // SetError); the returned reference is tracked under the distinct
        // pseudo-type, which the TextWriter member dispatch (MethodRefResolver.cs
        // TextWriter block) routes to icall_console_stream_write[_line] -- the
        // receiver's concrete tracked type disambiguates a Console stream from
        // StringIO/StreamIO wrappers.
        if (name == "get_Error")
            return I("il2cpp::runtime::icall_console_get_error", 0, true, true, false,
                returnTypeName: "System.Console.ErrorStream");
        if (name == "get_Out")
            return I("il2cpp::runtime::icall_console_get_out", 0, true, true, false,
                returnTypeName: "System.Console.OutStream");
        // Console.In: the standard-input TextReader object (console.cpp
        // ConsoleInObject). The tracked pseudo-type routes Read/Peek/ReadLine/
        // ReadToEnd to the stdin icalls (MethodMap.Console.cs TryMapConsoleStream).
        if (name == "get_In")
            return I("il2cpp::runtime::icall_console_get_in", 0, true, true, false,
                returnTypeName: "System.Console.InReader");
        if (name == "SetOut")
            return I("il2cpp::runtime::icall_console_set_out", 1, false, false, false, new[] { "" });
        if (name == "SetError")
            return I("il2cpp::runtime::icall_console_set_error", 1, false, false, false, new[] { "" });
        // Console standard-stream surface (轮 108): the six OpenStandard*
        // overloads (net48 bodies are `new __ConsoleStream(handle, access)` --
        // a DISTINCT object per call, capability-limited, non-seekable) plus
        // SetIn(TextReader). The tracked pseudo-type lets a Stream member call
        // on the result route to the std-stream icalls rather than the
        // FileStream/MemoryStream object icalls.
        if (name == "OpenStandardInput")
            return count == 0
                ? I("il2cpp::runtime::icall_console_open_standard_input_default", 0, true, true, false,
                    returnTypeName: "System.Console.StdStream")
                : I("il2cpp::runtime::icall_console_open_standard_input", 1, true, true, false,
                    new[] { "i" }, returnTypeName: "System.Console.StdStream");
        if (name == "OpenStandardOutput")
            return count == 0
                ? I("il2cpp::runtime::icall_console_open_standard_output_default", 0, true, true, false,
                    returnTypeName: "System.Console.StdStream")
                : I("il2cpp::runtime::icall_console_open_standard_output", 1, true, true, false,
                    new[] { "i" }, returnTypeName: "System.Console.StdStream");
        if (name == "OpenStandardError")
            return count == 0
                ? I("il2cpp::runtime::icall_console_open_standard_error_default", 0, true, true, false,
                    returnTypeName: "System.Console.StdStream")
                : I("il2cpp::runtime::icall_console_open_standard_error", 1, true, true, false,
                    new[] { "i" }, returnTypeName: "System.Console.StdStream");
        if (name == "SetIn")
            return I("il2cpp::runtime::icall_console_set_in", 1, false, false, false, new[] { "" });
        if (name == "get_IsInputRedirected")
            return I("il2cpp::runtime::icall_console_is_input_redirected", 0, true, false, false);
        if (name == "get_IsOutputRedirected")
            return I("il2cpp::runtime::icall_console_is_output_redirected", 0, true, false, false);
        if (name == "get_IsErrorRedirected")
            return I("il2cpp::runtime::icall_console_is_error_redirected", 0, true, false, false);
        // Console.OutputEncoding / InputEncoding (轮 104): the net48 defaults are
        // the ACTIVE console code pages (GetConsoleOutputCP / GetConsoleCP), so
        // they are host-aware -- the same source console.cpp already uses for
        // the write path. The runtime factory icall_encoding_get_encoding_cp
        // builds the Encoding OBJECT for a code page, keeping the
        // WebName/CodePage/GetBytes round-trip answerable (probe-consoleenc).
        if (name == "get_OutputEncoding")
            return I("il2cpp::runtime::icall_console_get_output_encoding", 0, true, true, false,
                returnTypeName: "System.Text.Encoding");
        if (name == "get_InputEncoding")
            return I("il2cpp::runtime::icall_console_get_input_encoding", 0, true, true, false,
                returnTypeName: "System.Text.Encoding");
        // Console.OutputEncoding / InputEncoding 的 setter（轮 110）：存下编码
        // 对象；null -> ArgumentNullException。getter 与 setter 共用同一缓存
        // 对象（net48 的 getter 返回被缓存的值）。
        if (name == "set_OutputEncoding")
            return I("il2cpp::runtime::icall_console_set_output_encoding", 1, false, false, false, new[] { "" });
        if (name == "set_InputEncoding")
            return I("il2cpp::runtime::icall_console_set_input_encoding", 1, false, false, false, new[] { "" });
        // ---- console device surface: LOUD, NOT wired ----
        // W11 P0-A: these 21 members used to emit `il2cpp::runtime::icall_console_*`
        // names that exist NOWHERE in src/runtime (console.cpp carries only the
        // write / write_line / stream_write family; there is no console_device.cpp).
        // The result was a hard C++ compile failure for any user program touching
        // them (MSVC C2039/C3861, MinGW "is not a member of 'il2cpp::runtime'"),
        // i.e. the transpile "succeeded" and the build died on a phantom symbol.
        // They are now the LOUD contract: the fold throws, the method is skipped
        // with the message below, and the emitted stub throws at runtime -- never
        // an undefined symbol in generated C++.
        if (name == "Clear")
            return ConsoleDeviceNotImplemented("Clear");
        if (name == "Beep")
            return count switch
            {
                0 => ConsoleDeviceNotImplemented("Beep"),
                2 => ConsoleDeviceNotImplemented("Beep(int frequency, int duration)"),
                _ => null,
            };
        if (name == "get_Title")
            return ConsoleDeviceNotImplemented("get_Title");
        if (name == "set_Title")
            return ConsoleDeviceNotImplemented("set_Title");
        if (name == "get_ForegroundColor")
            return ConsoleDeviceNotImplemented("get_ForegroundColor");
        if (name == "set_ForegroundColor")
            return ConsoleDeviceNotImplemented("set_ForegroundColor");
        if (name == "get_BackgroundColor")
            return ConsoleDeviceNotImplemented("get_BackgroundColor");
        if (name == "set_BackgroundColor")
            return ConsoleDeviceNotImplemented("set_BackgroundColor");
        if (name == "ResetColor")
            return ConsoleDeviceNotImplemented("ResetColor");
        if (name == "get_CursorLeft")
            return ConsoleDeviceNotImplemented("get_CursorLeft");
        if (name == "set_CursorLeft")
            return ConsoleDeviceNotImplemented("set_CursorLeft");
        if (name == "get_CursorTop")
            return ConsoleDeviceNotImplemented("get_CursorTop");
        if (name == "set_CursorTop")
            return ConsoleDeviceNotImplemented("set_CursorTop");
        if (name == "SetCursorPosition")
            return ConsoleDeviceNotImplemented("SetCursorPosition");
        if (name == "get_WindowWidth")
            return ConsoleDeviceNotImplemented("get_WindowWidth");
        if (name == "get_WindowHeight")
            return ConsoleDeviceNotImplemented("get_WindowHeight");
        if (name == "get_BufferWidth")
            return ConsoleDeviceNotImplemented("get_BufferWidth");
        if (name == "get_BufferHeight")
            return ConsoleDeviceNotImplemented("get_BufferHeight");
        if (name == "get_CursorVisible")
            return ConsoleDeviceNotImplemented("get_CursorVisible");
        if (name == "set_CursorVisible")
            return ConsoleDeviceNotImplemented("set_CursorVisible");
        // console134: the previously unmapped 24-member device surface. net48
        // contract measured with BOTH stdio redirected -- see il2cpp_console.h.
        if (name == "SetBufferSize")
            return I("il2cpp::runtime::icall_console_set_buffer_size", 2, false, false, false, new[] { "i", "i" });
        if (name == "SetWindowSize")
            return I("il2cpp::runtime::icall_console_set_window_size", 2, false, false, false, new[] { "i", "i" });
        if (name == "SetWindowPosition")
            return I("il2cpp::runtime::icall_console_set_window_position", 2, false, false, false, new[] { "i", "i" });
        if (name == "MoveBufferArea")
            return count switch
            {
                6 => I("il2cpp::runtime::icall_console_move_buffer_area", 6, false, false, false,
                    new[] { "i", "i", "i", "i", "i", "i" }),
                9 => I("il2cpp::runtime::icall_console_move_buffer_area_char", 9, false, false, false,
                    new[] { "i", "i", "i", "i", "i", "i", "c", "i", "i" }),
                _ => null,
            };
        if (name == "get_CapsLock")
            return I("il2cpp::runtime::icall_console_get_caps_lock", 0, true, false, false);
        if (name == "get_NumberLock")
            return I("il2cpp::runtime::icall_console_get_number_lock", 0, true, false, false);
        if (name == "get_KeyAvailable")
            return I("il2cpp::runtime::icall_console_get_key_available", 0, true, false, false);
        if (name == "get_LargestWindowWidth")
            return I("il2cpp::runtime::icall_console_get_largest_window_width", 0, true, false, false);
        if (name == "get_LargestWindowHeight")
            return I("il2cpp::runtime::icall_console_get_largest_window_height", 0, true, false, false);
        if (name == "set_CursorSize")
            return I("il2cpp::runtime::icall_console_set_cursor_size", 1, false, false, false, new[] { "i" });
        if (name == "get_TreatControlCAsInput" || name == "get_CursorSize" ||
            name == "get_WindowLeft" || name == "get_WindowTop")
            return I("il2cpp::runtime::icall_console_device_get_int", 0, true, true, false);
        if (name == "set_TreatControlCAsInput" || name == "set_WindowWidth" ||
            name == "set_WindowHeight" || name == "set_WindowLeft" || name == "set_WindowTop" ||
            name == "set_BufferWidth" || name == "set_BufferHeight")
            return I("il2cpp::runtime::icall_console_device_set_int", 1, false, false, false, new[] { "i" });
        if (name == "add_CancelKeyPress")
            return I("il2cpp::runtime::icall_console_add_cancel_key_press", 1, false, false, false);
        if (name == "remove_CancelKeyPress")
            return I("il2cpp::runtime::icall_console_remove_cancel_key_press", 1, false, false, false);
        return null;
    }

    // W11 P0-A: the console DEVICE surface (Clear / Beep / Title / colors /
    // cursor / window+buffer metrics) has no runtime implementation. Emitting an
    // icall name for it produced a C++ compile error, so the honest contract is
    // the LOUD reject: the fold throws here, CodeGenerator skips the method and
    // emits a throwing stub (see CodeGenerator.cs "method fold failed -> skipped").
    private static ResolvedMethod ConsoleDeviceNotImplemented(string name) =>
        throw new NotSupportedException(
            $"LOUD whitelist (console device surface not implemented): Console.{name} -- " +
            "the console device surface (Clear/Beep/Title/colors/cursor/window+buffer metrics) has no " +
            "runtime icall: src/runtime/src/console.cpp implements only the write / write_line / " +
            "stream_write family, so emitting the icall name would fail the C++ build with an " +
            "undefined symbol [src/runtime/include/internal/il2cpp_console.h]");

    // The shared Write/WriteLine overload dispatcher: `newline` selects the
    // icall family. `paramTypes` is the decoded signature text used only to
    // name a VALUETYPE argument (0x11 shares decimal/DateTime/enum/struct).
    private static ResolvedMethod? MapConsoleWrite(byte[] ps, int count, string? arg0Type, string? paramTypes,
        bool newline)
    {
        // Value-type argument naming for the 0x11 (VALUETYPE) shapes.
        string? vtName = null;
        if (paramTypes is { Length: > 0 })
        {
            var parts = CodeGenerator.SplitTopLevel(paramTypes).ToArray();
            if (parts.Length > 0 && parts[0].StartsWith("V:", StringComparison.Ordinal))
                vtName = parts[0][2..];
        }
        if (count == 0)
        {
            // net48 has NO Console.Write() overload (only WriteLine()); the
            // IL can never produce this shape. Reaching it is a transpiler
            // bug, not a user-program gap -- keep it an internal error.
            return newline
                ? I("il2cpp::runtime::icall_console_write_line_n", 0, false, false, false, null, null, false, false, true)
                : throw new NotSupportedException(
                    "LOUD whitelist (net48 has no such overload): Console.Write() with 0 params -- net48 Console has no parameterless Write (only WriteLine() at console.cs:1989); the Write forms are (bool)/(char)/(char[])/(char[],int,int)/(decimal)/(double)/(float)/(int)/(uint)/(long)/(ulong)/(object)/(string) and the composite (string,object...) forms [Reference Source mscorlib/system/console.cs:2212-2298]");
        }
        if (count == 1)
        {
            // D5 (surface 4): a shared generic's MVAR slot arrives BOXED; the
            // IL signature is the VALUE type, so unbox by the tracked box type.
            if (ps[0] is 0x08 or 0x09 or 0x0A or 0x0B or 0x0C or 0x0D or 0x02 or 0x03
                && arg0Type is "System.Int32" or "System.UInt32" or "System.Int64" or "System.UInt64"
                    or "System.Double" or "System.Single" or "System.Boolean" or "System.Char")
            {
                var boxedCast = arg0Type switch
                {
                    "System.Int32" => "unbox:i",
                    "System.UInt32" => "unbox:ui",
                    "System.Int64" => "unbox:l",
                    "System.UInt64" => "unbox:ul",
                    "System.Double" or "System.Single" => "unbox:d",
                    "System.Boolean" => "unbox:b",
                    _ => "unbox:c",
                };
                var casts = new[] { boxedCast };
                return ps[0] switch
                {
                    0x08 => I(newline ? "il2cpp::runtime::icall_console_write_line_i" : "il2cpp::runtime::icall_console_write_i", 1, false, false, false, casts, null, false, false, true),
                    0x09 => I(newline ? "il2cpp::runtime::icall_console_write_line_u32" : "il2cpp::runtime::icall_console_write_u32", 1, false, false, false, casts, null, false, false, true),
                    0x0A => I(newline ? "il2cpp::runtime::icall_console_write_line_l" : "il2cpp::runtime::icall_console_write_l", 1, false, false, false, casts, null, false, false, true),
                    0x0B => I(newline ? "il2cpp::runtime::icall_console_write_line_u64" : "il2cpp::runtime::icall_console_write_u64", 1, false, false, false, casts, null, false, false, true),
                    0x0D => I(newline ? "il2cpp::runtime::icall_console_write_line_d" : "il2cpp::runtime::icall_console_write_d", 1, false, false, false, casts, null, false, false, true),
                    // miscfmt: a float rides the float G7 formatter, not G15.
                    0x0C => I(newline ? "il2cpp::runtime::icall_console_write_line_f" : "il2cpp::runtime::icall_console_write_f", 1, false, false, false, casts, null, false, false, true),
                    0x02 => I(newline ? "il2cpp::runtime::icall_console_write_line_b" : "il2cpp::runtime::icall_console_write_b", 1, false, false, false, casts, null, false, false, true),
                    _ => I(newline ? "il2cpp::runtime::icall_console_write_line_c" : "il2cpp::runtime::icall_console_write_c", 1, false, false, false, casts, null, false, false, true),
                };
            }
            switch (ps[0])
            {
                case 0x08:
                    return I(newline ? "il2cpp::runtime::icall_console_write_line_i" : "il2cpp::runtime::icall_console_write_i", 1, false, false, false, null, null, false, false, true);
                // uint: the full-range unsigned decimal (0xFFFFFFFF prints
                // "4294967295", never -1) -- the u32 arm.
                case 0x09:
                    return I(newline ? "il2cpp::runtime::icall_console_write_line_u32" : "il2cpp::runtime::icall_console_write_u32", 1, false, false, false, null, null, false, false, true);
                case 0x0E:
                    return I(newline ? "il2cpp::runtime::icall_console_write_line_s" : "il2cpp::runtime::icall_console_write_s", 1, false, false, false, null, null, false, false, true);
                case 0x02:
                    return I(newline ? "il2cpp::runtime::icall_console_write_line_b" : "il2cpp::runtime::icall_console_write_b", 1, false, false, false, null, null, false, false, true);
                case 0x03:
                    return I(newline ? "il2cpp::runtime::icall_console_write_line_c" : "il2cpp::runtime::icall_console_write_c", 1, false, false, false, null, null, false, false, true);
                case 0x0D:
                    return I(newline ? "il2cpp::runtime::icall_console_write_line_d" : "il2cpp::runtime::icall_console_write_d", 1, false, false, false, null, null, false, false, true);
                // miscfmt: net48 TextWriter.Write(float) -> Single.ToString():
                // the FLOAT G7 text (0.1f -> "0.1", 3.14159265f -> "3.141593",
                // 16777216f -> "1.677722E+07", -0.0f -> "0"), never the double
                // G15 text the double arm above renders.
                case 0x0C:
                    return I(newline ? "il2cpp::runtime::icall_console_write_line_f" : "il2cpp::runtime::icall_console_write_f", 1, false, false, false, new[] { "d" }, null, false, false, true);
                // long / ulong: real runtime icalls (full int64/uint64 range).
                case 0x0A:
                    return I(newline ? "il2cpp::runtime::icall_console_write_line_l" : "il2cpp::runtime::icall_console_write_l", 1, false, false, false, new[] { "l" }, null, false, false, true);
                case 0x0B:
                    return I(newline ? "il2cpp::runtime::icall_console_write_line_u64" : "il2cpp::runtime::icall_console_write_u64", 1, false, false, false, new[] { "q" }, null, false, false, true);
                // VALUETYPE: only the ones the console surface can render
                // through an existing formatter are wired; the decoded
                // signature text names them.
                case 0x11 when vtName == "System.Decimal":
                    return I(newline ? "il2cpp::runtime::icall_console_write_line_decimal" : "il2cpp::runtime::icall_console_write_decimal", 1, false, false, false, new[] { "dec" }, null, false, false, true);
                // char[] overloads (single-dim array byte; the runtime
                // validates the element stride).
                case 0x1D:
                    return count == 1
                        ? I(newline ? "il2cpp::runtime::icall_console_write_line_chars" : "il2cpp::runtime::icall_console_write_chars", 1, false, false, false, new[] { "a" }, null, false, false, true)
                        : null;
                // object / class: the runtime object printer renders every
                // boxed primitive, string, StringBuilder and user override;
                // a null value writes nothing (Write) / just the terminator
                // (WriteLine) -- net48 TextWriter semantics.
                case 0x1C or 0x12:
                    if (arg0Type == "System.Text.StringBuilder")
                        return I(newline ? "il2cpp::runtime::icall_console_write_line_s" : "il2cpp::runtime::icall_console_write_s", 1, false, false, false, new[] { "tostring:sb" }, null, false, false, true);
                    if (arg0Type == "System.String")
                        return I(newline ? "il2cpp::runtime::icall_console_write_line_s" : "il2cpp::runtime::icall_console_write_s", 1, false, false, false, null, null, false, false, true);
                    // A TRACKED primitive box unboxes through its matching
                    // helper: byte-identical to the object printer but without
                    // the virtual ToString dispatch. Single is NOT here: net48
                    // boxes a float as System.Single, and there is no
                    // unbox-single helper (icall_unbox_double klass-checks for
                    // a Double box and would throw InvalidCastException) -- it
                    // falls through to the object printer, whose
                    // HasKlassName("System.Single") arm renders it.
                    if (arg0Type is "System.Int32" or "System.UInt32" or "System.Int64"
                        or "System.UInt64" or "System.Double"
                        or "System.Boolean" or "System.Char")
                    {
                        var primCast = arg0Type switch
                        {
                            "System.Int32" => "unbox:i",
                            "System.UInt32" => "unbox:ui",
                            "System.Int64" => "unbox:l",
                            "System.UInt64" => "unbox:ul",
                            "System.Double" => "unbox:d",
                            "System.Boolean" => "unbox:b",
                            _ => "unbox:c",
                        };
                        var primCasts = new[] { primCast };
                        return arg0Type switch
                        {
                            "System.Int32" => I(newline ? "il2cpp::runtime::icall_console_write_line_i" : "il2cpp::runtime::icall_console_write_i", 1, false, false, false, primCasts, null, false, false, true),
                            "System.UInt32" => I(newline ? "il2cpp::runtime::icall_console_write_line_u32" : "il2cpp::runtime::icall_console_write_u32", 1, false, false, false, primCasts, null, false, false, true),
                            "System.Int64" => I(newline ? "il2cpp::runtime::icall_console_write_line_l" : "il2cpp::runtime::icall_console_write_l", 1, false, false, false, primCasts, null, false, false, true),
                            "System.UInt64" => I(newline ? "il2cpp::runtime::icall_console_write_line_u64" : "il2cpp::runtime::icall_console_write_u64", 1, false, false, false, primCasts, null, false, false, true),
                            "System.Double" => I(newline ? "il2cpp::runtime::icall_console_write_line_d" : "il2cpp::runtime::icall_console_write_d", 1, false, false, false, primCasts, null, false, false, true),
                            "System.Boolean" => I(newline ? "il2cpp::runtime::icall_console_write_line_b" : "il2cpp::runtime::icall_console_write_b", 1, false, false, false, primCasts, null, false, false, true),
                            _ => I(newline ? "il2cpp::runtime::icall_console_write_line_c" : "il2cpp::runtime::icall_console_write_c", 1, false, false, false, primCasts, null, false, false, true),
                        };
                    }
// Narrow integer boxes (Byte/SByte/Int16/UInt16) and Single
                    // have no unbox cast in the CodeGenerator cast table, but
                    // the runtime object printer (valuesemantics.cpp
                    // icall_object_to_string) already renders them with the
                    // correct masked/sign-extended value, so they route there
                    // -- NOT to the enum arm below (a Byte box is not a long
                    // carrier: unbox_long would throw InvalidCastException).
                    if (arg0Type is "System.Byte" or "System.SByte" or "System.Int16" or "System.UInt16" or "System.Single")
                        return I(newline ? "il2cpp::runtime::icall_console_write_line_object" : "il2cpp::runtime::icall_console_write_object", 1, false, false, false, null, null, false, false, true);
                    // A TRACKED class that is NOT one of the primitive classes
                    // above and NOT a generic-class instance (Tuple`N,
                    // List`1, ... -- the tracked box type names
                    // "System.Tuple`2<...>" carries the backtick) is an ENUM
                    // (user enums box through their own descriptor, BCL enums
                    // box through the int64 carrier and therefore reach the
                    // object printer with the Int64 box class -- losing the
                    // enum identity). Both route through the "enum:l" cast: it
                    // emits il2cpp_enum_to_string(nullptr, unbox_long(box)),
                    // whose null-descriptor branch resolves the BUILT-IN BCL
                    // enum name table (DayOfWeek -> "Monday") and whose
                    // registered-descriptor branch resolves user enums. Without
                    // this arm a boxed DayOfWeek prints "1" (timecase
                    // regression: oracle "Monday"). A generic-class instance
                    // (backtick in the tracked name) is NOT an enum: it must
                    // fall through to the object printer (Tuple.ToString).
                    if (arg0Type is not null && !arg0Type.Contains('`'))
                        return I(newline ? "il2cpp::runtime::icall_console_write_line_s" : "il2cpp::runtime::icall_console_write_s", 1, false, false, false, new[] { "enum:l" }, null, false, false, true);
                    // A VALUE-semantics reference class (Tuple`N /
                    // ValueTuple`N tracked names carry the backtick but the
                    // emitter models them as C++ struct VALUES, not
                    // Il2CppObject*): render through the generated _ToString
                    // (ValueTupleSupport.ToStringFn) instead of the pointer
                    // taking object printer. Other generic instances
                    // (List`1 etc.) are true pointers and use the object
                    // printer unchanged.
                    if (arg0Type is not null
                        && (arg0Type.StartsWith("System.Tuple", StringComparison.Ordinal)
                            || arg0Type.StartsWith("System.ValueTuple", StringComparison.Ordinal)))
                        return I(newline ? "il2cpp::runtime::icall_console_write_line_s" : "il2cpp::runtime::icall_console_write_s", 1, false, false, false, new[] { "tostring:" + TypeEmitter.Sanitize(arg0Type) }, null, false, false, true);
                    return I(newline ? "il2cpp::runtime::icall_console_write_line_object" : "il2cpp::runtime::icall_console_write_object", 1, false, false, false, null, null, false, false, true);
            }
            throw new NotSupportedException(
                $"LOUD whitelist (net48 has no such overload): Console.{(newline ? "WriteLine" : "Write")} param type 0x{ps[0]:X2}" +
                (vtName != null ? $" ({vtName})" : "") +
                " -- the net48 single-value " + (newline ? "WriteLine" : "Write") +
                " forms are bool/char/char[]/decimal/double/float/int/uint/long/ulong/object/string " +
                "[Reference Source mscorlib/system/console.cs:" +
                (newline ? "1996-2082" : "2212-2298") + "]");
        }
        // Composite forms: WriteLine(string format, object...) and the params
        // array -- routed through the String.Format kernel so the composite
        // expansion has a single authority.
        if (ps[0] == 0x0E)
        {
            if (count == 2 && ps[1] == 0x1D)
                return I(newline ? "il2cpp::runtime::icall_console_write_line_fmt_array" : "il2cpp::runtime::icall_console_write_fmt_array", 2, false, false, false, new[] { "", "a" });
            if (count == 2 && ps[1] is 0x1C or 0x12)
                return I(newline ? "il2cpp::runtime::icall_console_write_line_fmt1" : "il2cpp::runtime::icall_console_write_fmt1", 2, false, false, false, new[] { "", "" });
            if (count == 3 && ps[1] is 0x1C or 0x12 && ps[2] is 0x1C or 0x12)
                return I(newline ? "il2cpp::runtime::icall_console_write_line_fmt2" : "il2cpp::runtime::icall_console_write_fmt2", 3, false, false, false, new[] { "", "", "" });
            if (count == 4 && ps[1] is 0x1C or 0x12 && ps[2] is 0x1C or 0x12 && ps[3] is 0x1C or 0x12)
                return I(newline ? "il2cpp::runtime::icall_console_write_line_fmt3" : "il2cpp::runtime::icall_console_write_fmt3", 4, false, false, false, new[] { "", "", "", "" });
        }
        // char[] slice form: Write(char[] buffer, int index, int count).
        if (count == 3 && ps[0] == 0x1D && ps[1] == 0x08 && ps[2] == 0x08)
            return I(newline ? "il2cpp::runtime::icall_console_write_line_chars_range" : "il2cpp::runtime::icall_console_write_chars_range", 3, false, false, false, new[] { "a", "i", "i" });
        throw new NotSupportedException(
            $"LOUD whitelist (net48 has no such overload): Console.{(newline ? "WriteLine" : "Write")} with {count} " +
            $"param(s) (0x{ps[0]:X2}, ...) -- the net48 composite " + (newline ? "WriteLine" : "Write") +
            " forms are (string,object), (string,object,object), (string,object,object,object) and " +
            "(string,object[]) [Reference Source mscorlib/system/console.cs:" +
            (newline ? "2090-2141" : "2151-2202") + "]");
    }

    // 轮 108: the Stream member calls on a Console standard-stream object (the
    // "System.Console.StdStream" pseudo-type). net48 __ConsoleStream: CanRead
    // only on the input stream, CanWrite only on output/error, CanSeek never;
    // Length / Position / Read throw NotSupportedException; Write / WriteByte /
    // Flush / Dispose succeed. This arm is the ONLY Stream surface the std
    // stream owns -- it runs before the generic StreamIO icalls (which assume a
    // FileStream/MemoryStream handle object).
    private static ResolvedMethod? TryMapConsoleStdStream(string owner, string name, byte[] ps, int count, byte[]? genArgs,
        string? receiverType, bool receiverIsAddress, string? arg0Type, string? arg1Type)
    {
        switch (name)
        {
            case "get_CanRead": return I("il2cpp::runtime::icall_console_stdstream_can_read", 0, true, false, true);
            case "get_CanWrite": return I("il2cpp::runtime::icall_console_stdstream_can_write", 0, true, false, true);
            case "get_CanSeek": return I("il2cpp::runtime::icall_console_stdstream_can_seek", 0, true, false, true);
            case "WriteByte": return I("il2cpp::runtime::icall_console_stdstream_write_byte", 1, false, false, true, new[] { "", "i" });
            case "Flush": return I("il2cpp::runtime::icall_console_stdstream_flush", 0, false, false, true);
            case "Close":
            case "Dispose": return I("il2cpp::runtime::icall_console_stdstream_close", 0, false, false, true);
            // net48 __ConsoleStream throws NotSupportedException on these;
            // Length / Position / Seek / Read / SetLength are outside this
            // runtime's stream model, so the honest contract is the LOUD
            // reject (a wrong value is worse than a documented rejection).
            case "get_Length":
                // net48 throws NotSupportedException. This runtime's stream
                // model has no length for a console stream, so the honest
                // answer is the same exception type (a wrong value or a silent
                // -1 would be a divergence). The .NET member returns int64, so
                // the mapping must declare a value (a void mapping makes the
                // discarded result an unsupported IR shape).
                return I("il2cpp::runtime::icall_console_stdstream_not_supported_l", 0, true, false, true);
            case "get_Position":
                return I("il2cpp::runtime::icall_console_stdstream_not_supported_l", 0, true, false, true);
            case "Seek":
                return I("il2cpp::runtime::icall_console_stdstream_not_supported_seek", 2, true, false, true,
                    new[] { "", "l", "i" }, "l");
            case "Read":
                return I("il2cpp::runtime::icall_console_stdstream_not_supported_read", 3, true, false, true,
                    new[] { "", "a", "i", "i" });
            case "ReadByte":
                return I("il2cpp::runtime::icall_console_stdstream_not_supported_i", 0, true, false, true);
            case "SetLength":
                return I("il2cpp::runtime::icall_console_stdstream_not_supported_set_length", 1, false, false, true,
                    new[] { "", "l" });
            case "Write":
                // Write(byte[], int, int) -- net48 succeeds; the runtime writes
                // the raw bytes to the stream target (the char[] overload is a
                // different member and does not reach here).
                if (count == 3 && ps[0] == 0x1D && ps[1] == 0x08 && ps[2] == 0x08)
                    return I("il2cpp::runtime::icall_console_stdstream_write_bytes", 3, false, false, true,
                        new[] { "", "a", "i", "i" });
                throw new NotSupportedException(
                    $"LOUD whitelist (net48 __ConsoleStream): Stream.Write with {count} arg(s) on a Console standard " +
                    "stream -- only Write(byte[],int,int) and WriteByte are implemented " +
                    "[src/runtime/include/internal/il2cpp_console.h]");
            default:
                throw new NotSupportedException(
                    $"LOUD whitelist (runtime console standard stream): Stream member '{name}' -- the Console standard " +
                    "stream (__ConsoleStream) implements only the capability flags, WriteByte, Flush and Close/Dispose " +
                    "[src/runtime/include/internal/il2cpp_console.h]");
        }
    }

    // Console STREAM TextWriter members -- the Write/WriteLine surface of the
    // console stream objects (Console.Out / Console.Error / TextWriter.Null,
    // console.cpp icall_console_stream_write[_line]). The receiver (the stream
    // object) passes through as arg[0] with the "inst" shape; the explicit
    // text arg passes as-is (Il2CppObject*; the runtime encodes UTF-8
    // internally). A null text is a no-op (net48 TextWriter.Write/WriteLine
    // (null)); WriteLine() writes just the terminator.
    //
    // Console.In (the "System.Console.InReader" pseudo-type) shares this block:
    // its Read/Peek/ReadLine/ReadToEnd members route to the stdin icalls (the
    // receiver is the reader singletons -- the runtime ignores it).
    private static ResolvedMethod? TryMapConsoleStream(string owner, string name, byte[] ps, int count,
        string? receiverType = null, string? paramTypes = null)
    {
        if (receiverType == "System.Console.InReader")
        {
            switch (name)
            {
                case "Read":
                    return count == 0
                        ? I("il2cpp::runtime::icall_console_in_read", 0, true, false, true, new[] { "drop" })
                        : null;
                case "Peek":
                    return count == 0
                        ? I("il2cpp::runtime::icall_console_in_peek", 0, true, false, true, new[] { "drop" })
                        : null;
                case "ReadLine":
                    return count == 0
                        ? I("il2cpp::runtime::icall_console_in_read_line", 0, true, true, true, new[] { "drop" },
                            returnTypeName: "System.String")
                        : null;
                case "ReadToEnd":
                    return count == 0
                        ? I("il2cpp::runtime::icall_console_in_read_to_end", 0, true, true, true, new[] { "drop" },
                            returnTypeName: "System.String")
                        : null;
                case "Close":
                case "Dispose":
                    return count == 0
                        ? I("il2cpp::runtime::icall_console_stream_write", 0, false, false, true, new[] { "drop" })
                        : null;
                default:
                    throw new NotSupportedException(
                        $"LOUD whitelist (runtime console stream object graph): Console.In TextReader member '{name}' -- " +
                        "the stdin reader is a runtime console stream object (machine state); only Read/Peek/ReadLine/" +
                        "ReadToEnd/Close/Dispose have a runtime icall " +
                        "[src/runtime/include/internal/il2cpp_console.h]");
            }
        }
        // Value-type argument naming for the 0x11 (VALUETYPE) shapes.
        string? vtName = null;
        if (paramTypes is { Length: > 0 })
        {
            var parts = CodeGenerator.SplitTopLevel(paramTypes).ToArray();
            if (parts.Length > 0 && parts[0].StartsWith("V:", StringComparison.Ordinal))
                vtName = parts[0][2..];
        }
        // TextWriter.StringBuilder-shaped stream members: Flush is a no-op
        // (stdio is unbuffered for our purposes) but must still resolve.
        if (name == "Flush" && count == 0)
            return I("il2cpp::runtime::icall_console_stream_write", 0, false, false, true, new[] { "drop" });
        if (name == "get_NewLine")
            return I("il2cpp::runtime::icall_environment_get_newline", 0, true, true, true, new[] { "drop" },
                returnTypeName: "System.String");
        if (name == "Write")
        {
            switch (ps.Length == 0 ? (byte)0 : ps[0])
            {
                case 0x0E when count == 1:
                    return I("il2cpp::runtime::icall_console_stream_write", 1, false, false, true);
                case 0x08 when count == 1:
                    return I("il2cpp::runtime::icall_console_stream_write_i", 1, false, false, true, new[] { "", "i" });
                case 0x02 when count == 1:
                    return I("il2cpp::runtime::icall_console_stream_write_b", 1, false, false, true, new[] { "", "i" });
                case 0x03 when count == 1:
                    return I("il2cpp::runtime::icall_console_stream_write_c", 1, false, false, true, new[] { "", "i" });
                case 0x09 when count == 1:
                    return I("il2cpp::runtime::icall_console_stream_write_u32", 1, false, false, true, new[] { "", "u4" });
                case 0x0A when count == 1:
                    return I("il2cpp::runtime::icall_console_stream_write_l", 1, false, false, true, new[] { "", "l" });
                case 0x0B when count == 1:
                    return I("il2cpp::runtime::icall_console_stream_write_u64", 1, false, false, true, new[] { "", "q" });
                case 0x0D when count == 1:
                    return I("il2cpp::runtime::icall_console_stream_write_d", 1, false, false, true, new[] { "", "d" });
                // miscfmt: net48 TextWriter.Write(float) -> Single.ToString():
                // the FLOAT G7 text, never the double G15 text.
                case 0x0C when count == 1:
                    return I("il2cpp::runtime::icall_console_stream_write_f", 1, false, false, true, new[] { "", "d" });
                case 0x11 when count == 1 && vtName == "System.Decimal":
                    return I("il2cpp::runtime::icall_console_stream_write_decimal", 1, false, false, true, new[] { "", "dec" });
                case 0x1C or 0x12 when count == 1:
                    return I("il2cpp::runtime::icall_console_stream_write_object", 1, false, false, true, new[] { "", "" });
                case 0x1D when count == 1:
                    return I("il2cpp::runtime::icall_console_stream_write_chars", 1, false, false, true, new[] { "", "a" });
                // Composite forms: Write(format, object...) and the params array
                // -- routed through the String.Format kernel so the composite
                // expansion has a single authority.
                case 0x0E when count == 2 && ps[1] == 0x1D:
                    return I("il2cpp::runtime::icall_console_stream_write_fmt_array", 2, false, false, true, new[] { "", "", "a" });
                case 0x0E when count == 2 && ps[1] is 0x1C or 0x12:
                    return I("il2cpp::runtime::icall_console_stream_write_fmt1", 2, false, false, true, new[] { "", "", "" });
                case 0x0E when count == 3 && ps[1] is 0x1C or 0x12 && ps[2] is 0x1C or 0x12:
                    return I("il2cpp::runtime::icall_console_stream_write_fmt2", 3, false, false, true, new[] { "", "", "", "" });
                case 0x0E when count == 4 && ps[1] is 0x1C or 0x12 && ps[2] is 0x1C or 0x12 && ps[3] is 0x1C or 0x12:
                    return I("il2cpp::runtime::icall_console_stream_write_fmt3", 4, false, false, true, new[] { "", "", "", "", "" });
                // char[] slice form: Write(char[] buffer, int index, int count).
                case 0x1D when count == 3 && ps[1] == 0x08 && ps[2] == 0x08:
                    return I("il2cpp::runtime::icall_console_stream_write_chars_range", 3, false, false, true, new[] { "", "a", "i", "i" });
            }
            throw new NotSupportedException(
                $"LOUD whitelist (net48 has no such overload): console stream TextWriter.Write overload (arity {count}, " +
                $"param 0x{(count > 0 ? ps[0] : 0):X2}) -- the net48 TextWriter.Write forms are (bool)/(char)/(char[])/" +
                "(char[],int,int)/(decimal)/(double)/(float)/(int)/(uint)/(long)/(ulong)/(object)/(string) and the " +
                "composite (string,object...) forms [Reference Source mscorlib/system/io/textwriter.cs:193-350]");
        }
        if (name == "WriteLine")
        {
            switch (ps.Length == 0 ? (byte)0 : ps[0])
            {
                case 0x00 when count == 0:
                    return I("il2cpp::runtime::icall_console_stream_write_line", 0, false, false, true);
                case 0x0E when count == 1:
                    return I("il2cpp::runtime::icall_console_stream_write_line", 1, false, false, true);
                case 0x08 when count == 1:
                    return I("il2cpp::runtime::icall_console_stream_write_line_i", 1, false, false, true, new[] { "", "i" });
                case 0x02 when count == 1:
                    return I("il2cpp::runtime::icall_console_stream_write_line_b", 1, false, false, true, new[] { "", "i" });
                case 0x03 when count == 1:
                    return I("il2cpp::runtime::icall_console_stream_write_line_c", 1, false, false, true, new[] { "", "i" });
                case 0x09 when count == 1:
                    return I("il2cpp::runtime::icall_console_stream_write_line_u32", 1, false, false, true, new[] { "", "u4" });
                case 0x0A when count == 1:
                    return I("il2cpp::runtime::icall_console_stream_write_line_l", 1, false, false, true, new[] { "", "l" });
                case 0x0B when count == 1:
                    return I("il2cpp::runtime::icall_console_stream_write_line_u64", 1, false, false, true, new[] { "", "q" });
                case 0x0D when count == 1:
                    return I("il2cpp::runtime::icall_console_stream_write_line_d", 1, false, false, true, new[] { "", "d" });
                // miscfmt: net48 TextWriter.WriteLine(float) -> Single.ToString():
                // the FLOAT G7 text, never the double G15 text.
                case 0x0C when count == 1:
                    return I("il2cpp::runtime::icall_console_stream_write_line_f", 1, false, false, true, new[] { "", "d" });
                case 0x11 when count == 1 && vtName == "System.Decimal":
                    return I("il2cpp::runtime::icall_console_stream_write_line_decimal", 1, false, false, true, new[] { "", "dec" });
                case 0x1C or 0x12 when count == 1:
                    return I("il2cpp::runtime::icall_console_stream_write_line_object", 1, false, false, true, new[] { "", "" });
                case 0x1D when count == 1:
                    return I("il2cpp::runtime::icall_console_stream_write_line_chars", 1, false, false, true, new[] { "", "a" });
                // Composite forms (mirror the Write arms).
                case 0x0E when count == 2 && ps[1] == 0x1D:
                    return I("il2cpp::runtime::icall_console_stream_write_line_fmt_array", 2, false, false, true, new[] { "", "", "a" });
                case 0x0E when count == 2 && ps[1] is 0x1C or 0x12:
                    return I("il2cpp::runtime::icall_console_stream_write_line_fmt1", 2, false, false, true, new[] { "", "", "" });
                case 0x0E when count == 3 && ps[1] is 0x1C or 0x12 && ps[2] is 0x1C or 0x12:
                    return I("il2cpp::runtime::icall_console_stream_write_line_fmt2", 3, false, false, true, new[] { "", "", "", "" });
                case 0x0E when count == 4 && ps[1] is 0x1C or 0x12 && ps[2] is 0x1C or 0x12 && ps[3] is 0x1C or 0x12:
                    return I("il2cpp::runtime::icall_console_stream_write_line_fmt3", 4, false, false, true, new[] { "", "", "", "", "" });
                case 0x1D when count == 3 && ps[1] == 0x08 && ps[2] == 0x08:
                    return I("il2cpp::runtime::icall_console_stream_write_line_chars_range", 3, false, false, true, new[] { "", "a", "i", "i" });
            }
            throw new NotSupportedException(
                $"LOUD whitelist (net48 has no such overload): console stream TextWriter.WriteLine overload (arity {count}, " +
                $"param 0x{(count > 0 ? ps[0] : 0):X2}) -- the net48 TextWriter.WriteLine forms are ()/(bool)/(char)/(char[])/" +
                "(char[],int,int)/(decimal)/(double)/(float)/(int)/(uint)/(long)/(ulong)/(object)/(string) and the " +
                "composite (string,object...) forms [Reference Source mscorlib/system/io/textwriter.cs:360-532]");
        }
        throw new NotSupportedException(
            $"LOUD whitelist (runtime console stream object graph): console stream TextWriter member '{name}' -- " +
            "the console stream is a runtime object (machine state); only Write/WriteLine/Flush have a runtime icall " +
            "[src/runtime/include/internal/il2cpp_console.h]");
    }
}
