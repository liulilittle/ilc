//------------------------------------------------------------------------------
// probe-cons134.cs -- System.Console device surface (轮 134): the 24 members
// the core-publicapi gate reported unmapped.
//
// net48 csc-probe-verified (c134 f2/f4/f5/f6 on .NET Framework 4.8, BOTH stdio
// redirected -- the difftest harness):
//   * every console DEVICE member throws System.IO.IOException with HResult
//     0x80070006; the message is the Win32 text for error 6, so only its
//     LENGTH + trailing CRLF are asserted (the text itself is host-localised);
//   * managed validation still runs FIRST:
//       - Console.CursorSize outside 1..100 -> ArgumentOutOfRangeException
//         (ParamName "value"), in-range -> IOException;
//       - SetCursorPosition with a negative coordinate ->
//         ArgumentOutOfRangeException (ParamName "left" then "top");
//       - SetWindowSize with width/height < 1 -> ArgumentOutOfRangeException
//         (ParamName "width" then "height"); a valid size -> IOException;
//     SetBufferSize has NO managed validation -> straight IOException;
//   * Console.KeyAvailable raises InvalidOperationException (stdin redirected,
//     checked BEFORE the device);
//   * CapsLock / NumberLock / LargestWindowWidth / LargestWindowHeight touch no
//     handle: they answer 0 and never throw;
//   * add_/remove_CancelKeyPress accept and drop the handler.
//------------------------------------------------------------------------------

using System;
using System.IO;

namespace Cases
{
    public static class ProbeCons134
    {
        private static void Run(string name, Action action)
        {
            try
            {
                action();
                Console.WriteLine(name + "=OK");
            }
            catch (Exception e)
            {
                var ae = e as ArgumentException;
                Console.WriteLine(name + "=" + e.GetType().Name + "/" +
                    e.HResult.ToString("X8") +
                    (ae != null ? "/pn:" + (ae.ParamName ?? "<null>") : "") +
                    (e is IOException ? "/len:" + e.Message.Length +
                        "/crlf:" + (e.Message.EndsWith("\r\n") ? "1" : "0") +
                        "/txt:" + e.Message.Replace("\r", "\\r").Replace("\n", "\\n") : ""));
            }
        }

        public static void Main()
        {
            // No handle involved: constants, no throw.
            Console.WriteLine("caps=" + Console.CapsLock.ToString());
            Console.WriteLine("num=" + Console.NumberLock.ToString());
            Console.WriteLine("lww=" + Console.LargestWindowWidth.ToString());
            Console.WriteLine("lwh=" + Console.LargestWindowHeight.ToString());

            // Redirected stdin is detected before the device call.
            Run("keyavail", delegate { bool v = Console.KeyAvailable; Console.WriteLine("kv=" + v.ToString()); });

            // CursorSize: managed range check first, device second.
            Run("cursorSize0", delegate { Console.CursorSize = 0; });
            Run("cursorSize101", delegate { Console.CursorSize = 101; });
            Run("cursorSize50", delegate { Console.CursorSize = 50; });
            Run("getCursorSize", delegate { int v = Console.CursorSize; Console.WriteLine("cs=" + v.ToString()); });

            // Plain device members: IOException.
            Run("getTreatCtrlC", delegate { bool v = Console.TreatControlCAsInput; Console.WriteLine("tc=" + v.ToString()); });
            Run("setTreatCtrlC", delegate { Console.TreatControlCAsInput = true; });
            Run("getWindowLeft", delegate { int v = Console.WindowLeft; Console.WriteLine("wl=" + v.ToString()); });
            Run("getWindowTop", delegate { int v = Console.WindowTop; Console.WriteLine("wt=" + v.ToString()); });
            Run("setWindowLeft", delegate { Console.WindowLeft = 0; });
            Run("setWindowTop", delegate { Console.WindowTop = 0; });
            Run("setWindowWidth", delegate { Console.WindowWidth = 80; });
            Run("setWindowHeight", delegate { Console.WindowHeight = 25; });
            Run("setBufferWidth", delegate { Console.BufferWidth = 80; });
            Run("setBufferHeight", delegate { Console.BufferHeight = 300; });

            // Set* family.
            Run("setBufferSize", delegate { Console.SetBufferSize(80, 300); });
            Run("setBufferSize0", delegate { Console.SetBufferSize(0, 0); });
            Run("setWindowSize", delegate { Console.SetWindowSize(80, 25); });
            Run("winSize0W", delegate { Console.SetWindowSize(0, 25); });
            Run("winSize0H", delegate { Console.SetWindowSize(80, 0); });
            Run("setWindowPos", delegate { Console.SetWindowPosition(0, 0); });
            Run("moveBuf6", delegate { Console.MoveBufferArea(0, 0, 1, 1, 1, 1); });
            Run("moveBuf9", delegate
            {
                Console.MoveBufferArea(0, 0, 1, 1, 1, 1, 'x', ConsoleColor.Black, ConsoleColor.Black);
            });

            // Subscription surface: accepted and dropped.
            ConsoleCancelEventHandler handler = delegate { };
            Run("addCancel", delegate { Console.CancelKeyPress += handler; });
            Run("removeCancel", delegate { Console.CancelKeyPress -= handler; });
        }
    }
}
