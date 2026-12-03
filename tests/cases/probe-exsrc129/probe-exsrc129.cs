//------------------------------------------------------------------------------
// probe-exsrc129.cs -- System.Exception Source / HelpLink（轮 129）.
//
// net48 csc-probe-verified semantics:
//   * a CONSTRUCTED exception's Source / HelpLink default to String.Empty
//     ("", not null);
//   * set_Source(v) / set_HelpLink(v) store on the instance (null stores null);
//   * the getter answers the stored value;
//   * a null receiver's setter throws NullReferenceException.
//------------------------------------------------------------------------------

using System;

namespace Cases
{
    public static class ProbeExSrc129
    {
        public static void Main()
        {
            var e = new Exception("boom");
            Console.WriteLine("src0=[" + e.Source + "] null=" + (e.Source == null));
            Console.WriteLine("hl0=[" + e.HelpLink + "] null=" + (e.HelpLink == null));

            e.Source = "mysrc";
            Console.WriteLine("src1=" + e.Source);
            e.HelpLink = "http://x";
            Console.WriteLine("hl1=" + e.HelpLink);

            e.Source = null;
            Console.WriteLine("src_null_null=" + (e.Source == null));
            e.HelpLink = null;
            Console.WriteLine("hl_null_null=" + (e.HelpLink == null));

            var e2 = new ArgumentException("bad", "p");
            e2.Source = "argSrc";
            e2.HelpLink = "argHl";
            Console.WriteLine("arg_src=" + e2.Source + " arg_hl=" + e2.HelpLink);

            var e3 = new Exception("a", new Exception("b"));
            e3.Source = "s3";
            Console.WriteLine("inner_src=" + e3.Source + " has_inner=" + (e3.InnerException != null));

            try { var n = (Exception)null; n.Source = "z"; Console.WriteLine("null_set_ok"); }
            catch (Exception ex) { Console.WriteLine("null_set_exc=" + ex.GetType().Name); }
            try { var n = (Exception)null; n.HelpLink = "z"; Console.WriteLine("null_set2_ok"); }
            catch (Exception ex) { Console.WriteLine("null_set2_exc=" + ex.GetType().Name); }
        }
    }
}
