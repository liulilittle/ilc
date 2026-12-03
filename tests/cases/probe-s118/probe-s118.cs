using System;
using System.Globalization;
namespace Cases { public static class ProbeS118 {
    public static void Main() {
        var s = "Hello World";
        var ci = CultureInfo.InvariantCulture;
        Console.WriteLine("sw_tc=" + s.StartsWith("Hello", false, ci));
        Console.WriteLine("sw_tc2=" + s.StartsWith("hello", false, ci));
        Console.WriteLine("sw_ic=" + s.StartsWith("hello", true, ci));
        Console.WriteLine("ew_tc=" + s.EndsWith("World", false, ci));
        Console.WriteLine("ew_ic=" + s.EndsWith("world", true, ci));
        Console.WriteLine("sw_empty=" + s.StartsWith("", false, ci));
        Console.WriteLine("sw_long=" + s.StartsWith("Hello World Longer", false, ci));
        Console.WriteLine("ew_empty=" + s.EndsWith("", false, ci));
        var st = "Stra?e";
        Console.WriteLine("sw_stra=" + st.StartsWith("STRA", true, ci));
        Console.WriteLine("sw_strasse=" + st.StartsWith("strasse", true, CultureInfo.GetCultureInfo("de-DE")));
        Console.WriteLine("ew_stra=" + st.EndsWith("?E", true, ci));
    }
}}
