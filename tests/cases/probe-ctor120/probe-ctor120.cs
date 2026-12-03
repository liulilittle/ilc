using System;
namespace Cases { public static class ProbeCtor120 {
    public static void Main() {
        var e = new Exception();
        Console.WriteLine("msg_empty=" + (e.Message == ""));
        Console.WriteLine("inner_null=" + (e.InnerException == null));
        var o = new object();
        Console.WriteLine("o_nonnull=" + (o != null));
        Console.WriteLine("o_tostr=" + (o.ToString() == "System.Object"));
    }
}}
