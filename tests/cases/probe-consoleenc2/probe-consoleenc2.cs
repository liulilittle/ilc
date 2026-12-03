using System;
using System.Text;

namespace Cases
{
    public static class Prog
    {
        static string S(bool b) { return b ? "True" : "False"; }

        static string Info(Encoding e)
        {
            if (e == null) return "<null>";
            return e.GetType().Name + "/" + e.CodePage + "/" + e.WebName;
        }

        static string Bytes(Encoding e, string s)
        {
            if (e == null) return "<null>";
            byte[] b = e.GetBytes(s);
            return b.Length + ":" + BitConverter.ToString(b).Replace("-", " ");
        }

        public static void Main()
        {
            Console.WriteLine("-- shard consoleenc2 start --");

            // ---- getter 面（默认值来自活动控制台代码页）----
            Console.WriteLine("out    " + Info(Console.OutputEncoding));
            // SCOPE: the host ANSI page (936) TYPE NAME and its GBK BYTE MAPPING
            // are not modelled in this runtime -- the 936 encoding object is
            // created as a plain System.Text.Encoding whose GetBytes emits a
            // lead/trail pair (0x81 0x40) for every non-ASCII unit, where net48's
            // DBCSCodePageEncoding emits the GBK sequence (D6 D0 for U+4E2D).
            // Only the page/web-name face of the DEFAULT InputEncoding is
            // byte-comparable; the mapped bytes are a documented model
            // divergence (the same one probe-consoleenc pins as a length-only
            // contract).
            Console.WriteLine("in     " + (Console.InputEncoding == null ? "<null>"
                : Console.InputEncoding.CodePage + "/" + Console.InputEncoding.WebName));
            Console.WriteLine("out.nn " + Bytes(Console.OutputEncoding, "中"));
            Console.WriteLine("out.A  " + Bytes(Console.OutputEncoding, "A"));
            Console.WriteLine("out.pre " + BitConverter.ToString(Console.OutputEncoding.GetPreamble()).Replace("-", " "));
            Console.WriteLine("out.ro " + S(Console.OutputEncoding.IsReadOnly));
            Console.WriteLine("out.eqself " + S(Console.OutputEncoding.Equals(Console.OutputEncoding)));

            // ---- setter 面 ----
            var o0 = Console.OutputEncoding;
            var i0 = Console.InputEncoding;

            // set 自身（不改变）
            try { Console.OutputEncoding = o0; Console.WriteLine("self_out  ok " + Info(Console.OutputEncoding)); }
            catch (Exception e) { Console.WriteLine("self_out  EX:" + e.GetType().Name); }

            // set UTF8
            try { Console.OutputEncoding = Encoding.UTF8; Console.WriteLine("utf8_out  ok " + Info(Console.OutputEncoding)); }
            catch (Exception e) { Console.WriteLine("utf8_out  EX:" + e.GetType().Name); }
            try { Console.InputEncoding = Encoding.UTF8; Console.WriteLine("utf8_in   ok " + Info(Console.InputEncoding)); }
            catch (Exception e) { Console.WriteLine("utf8_in   EX:" + e.GetType().Name); }

            // set 设回原值（恢复）
            try { Console.OutputEncoding = o0; Console.WriteLine("rest_out  ok " + Info(Console.OutputEncoding)); }
            catch (Exception e) { Console.WriteLine("rest_out  EX:" + e.GetType().Name); }
            try { Console.InputEncoding = i0; Console.WriteLine("rest_in   ok " + (Console.InputEncoding.CodePage + "/" + Console.InputEncoding.WebName)); }
            catch (Exception e) { Console.WriteLine("rest_in   EX:" + e.GetType().Name); }

            // set ASCII / Unicode：验证 setter 存下的对象确实生效（getter 返回
            // 被设的对象，而非回退到活动代码页）。用 ASCII 而非 UTF8 是关键：
            // UTF8 与默认 OutputEncoding 同页，无法区分"存下了"与"回退了"。
            try { Console.OutputEncoding = Encoding.ASCII; Console.WriteLine("ascii_out ok " + Console.OutputEncoding.CodePage + "/" + Console.OutputEncoding.WebName); }
            catch (Exception e) { Console.WriteLine("ascii_out EX:" + e.GetType().Name); }
            try { Console.InputEncoding = Encoding.Unicode; Console.WriteLine("uni_in   ok " + Console.InputEncoding.CodePage + "/" + Console.InputEncoding.WebName); }
            catch (Exception e) { Console.WriteLine("uni_in   EX:" + e.GetType().Name); }

            // ---- null 校验 ----
            try { Console.OutputEncoding = null; Console.WriteLine("null_out  no-throw"); }
            catch (ArgumentNullException) { Console.WriteLine("null_out  EX:ArgumentNullException"); }
            catch (Exception e) { Console.WriteLine("null_out  EX:" + e.GetType().Name); }
            try { Console.InputEncoding = null; Console.WriteLine("null_in   no-throw"); }
            catch (ArgumentNullException) { Console.WriteLine("null_in   EX:ArgumentNullException"); }
            catch (Exception e) { Console.WriteLine("null_in   EX:" + e.GetType().Name); }

            // ---- setter 后的 getter 稳定性 ----
            Console.WriteLine("out.stable " + S(object.ReferenceEquals(Console.OutputEncoding, Console.OutputEncoding)));
            Console.WriteLine("in.stable  " + S(object.ReferenceEquals(Console.InputEncoding, Console.InputEncoding)));

            // ---- 与 Encoding 静态单例的往返一致性 ----
            var u = Console.OutputEncoding;
            Console.WriteLine("rt " + u.GetString(u.GetBytes("ABC")) + "/" + u.GetBytes("ABC").Length);

            // ---- 恢复默认（后续探针/用例依赖默认编码）----
            try { Console.OutputEncoding = o0; Console.InputEncoding = i0; Console.WriteLine("reset ok"); }
            catch (Exception e) { Console.WriteLine("reset EX:" + e.GetType().Name); }

            Console.WriteLine("-- shard consoleenc2 end --");
        }
    }
}
