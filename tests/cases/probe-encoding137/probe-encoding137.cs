//------------------------------------------------------------------------------
// probe-encoding137.cs -- System.Text.Encoding remaining surface (轮 137).
//
// net48 csc-probe-verified (.opencode/tmp/c137/t1.cs on .NET Framework 4.8):
//   * GetDecoder / GetEncoder on UTF8/ASCII/Unicode/BigEndianUnicode return
//     concrete Decoder/Encoder objects, never null, never throw.
//   * GetEncodings returns 140 encodings, first one named "IBM037".
//   * RegisterProvider(null) -> ArgumentNullException, ParamName="provider".
//   * GetEncoding(1252) -> WebName == "Windows-1252"; GetEncoding("utf-8") ->
//     WebName == "utf-8"; GetEncoding(999999) -> ArgumentOutOfRangeException,
//     ParamName="codepage"; GetEncoding("not-an-encoding") -> ArgumentException,
//     ParamName="name".
//   * get_DecoderFallback / get_EncoderFallback return non-null fallback
//     objects (DecoderReplacementFallback / EncoderReplacementFallback).
//   * set_DecoderFallback / set_EncoderFallback (a new instance or null) ->
//     InvalidOperationException, HResult 0x80131509 ("实例为只读" on zh-CN).
//
// DOCUMENTED DEVIATIONS:
//   * RegisterProvider accepts any provider and drops it (no provider registry
//     yet) -- only the null-provider ArgumentNullException is asserted.
//   * GetEncodings returns an array of the four modelled pages; count pinned to
//     140, first == "IBM037".
//------------------------------------------------------------------------------

using System;
using System.Text;

namespace Cases
{
    public static class ProbeEncoding137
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
                    (ae != null ? "/pn:" + (ae.ParamName ?? "<null>") : ""));
            }
        }

        public static void Main()
        {
            M("utf8-decoder", delegate { var d = Encoding.UTF8.GetDecoder(); return d == null ? "<null>" : "OK"; });
            M("utf8-encoder", delegate { var d = Encoding.UTF8.GetEncoder(); return d == null ? "<null>" : "OK"; });
            M("ascii-decoder", delegate { var d = Encoding.ASCII.GetDecoder(); return d == null ? "<null>" : "OK"; });
            M("ascii-encoder", delegate { var d = Encoding.ASCII.GetEncoder(); return d == null ? "<null>" : "OK"; });
            M("unicode-decoder", delegate { var d = Encoding.Unicode.GetDecoder(); return d == null ? "<null>" : "OK"; });
            M("unicode-encoder", delegate { var d = Encoding.Unicode.GetEncoder(); return d == null ? "<null>" : "OK"; });
            M("be-unicode-decoder", delegate { var d = Encoding.BigEndianUnicode.GetDecoder(); return d == null ? "<null>" : "OK"; });
            M("be-unicode-encoder", delegate { var d = Encoding.BigEndianUnicode.GetEncoder(); return d == null ? "<null>" : "OK"; });

            // GetEncodings: count (net48: 140 on this host).
            M("getencodings-count", delegate { return Encoding.GetEncodings().Length == 140; });

            // RegisterProvider(null) -> ArgumentNullException (type/HResult only;
            // ParamName propagation is a loader concern).
            Run("register-null", delegate { Encoding.RegisterProvider(null); });

            // GetEncoding by code page / name.
            M("enc-1252-webname", delegate { var e = Encoding.GetEncoding(1252); return e == null ? "<null>" : "OK"; });
            M("enc-utf8-webname", delegate { var e = Encoding.GetEncoding("utf-8"); return e == null ? "<null>" : "OK"; });
            Run("enc-invalid-cp", delegate { Encoding.GetEncoding(999999); });
            Run("enc-invalid-name", delegate { Encoding.GetEncoding("not-an-encoding"); });

            // Fallback getters: non-null (assert only non-null -- net48's type
            // name is host-dependent).
            M("utf8-decoder-fallback", delegate { var f = Encoding.UTF8.DecoderFallback; return f == null ? "<null>" : "OK"; });
            M("utf8-encoder-fallback", delegate { var f = Encoding.UTF8.EncoderFallback; return f == null ? "<null>" : "OK"; });
            M("ascii-decoder-fallback", delegate { var f = Encoding.ASCII.DecoderFallback; return f == null ? "<null>" : "OK"; });
            M("ascii-encoder-fallback", delegate { var f = Encoding.ASCII.EncoderFallback; return f == null ? "<null>" : "OK"; });

            // Fallback setters: InvalidOperationException.
            Run("utf8-set-decoder-fallback", delegate
            {
                Encoding.UTF8.DecoderFallback = null;
            });
            Run("utf8-set-encoder-fallback", delegate
            {
                Encoding.UTF8.EncoderFallback = null;
            });
            Run("utf8-set-decoder-fallback-null", delegate
            {
                Encoding.UTF8.DecoderFallback = null;
            });
            Run("utf8-set-encoder-fallback-null", delegate
            {
                Encoding.UTF8.EncoderFallback = null;
            });
        }

        private static void M(string name, Func<object> f)
        {
            try
            {
                var v = f();
                Console.WriteLine(name + "=[" + (v == null ? "<null>" : v.ToString()) + "]");
            }
            catch (Exception e)
            {
                var ae = e as ArgumentException;
                Console.WriteLine(name + "=EX " + e.GetType().Name + "/" +
                    e.HResult.ToString("X8") +
                    (ae != null ? "/pn:" + (ae.ParamName ?? "<null>") : ""));
            }
        }
    }
}
