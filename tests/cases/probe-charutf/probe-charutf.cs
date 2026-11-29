using System;
using System.Globalization;

class ProbeCharUtf
{
    static void W(string k, object v) { Console.WriteLine(k + "=" + v); }

    static string Tsof(char c)
    {
        return c.ToString(CultureInfo.InvariantCulture);
    }

    static void Main()
    {
        Console.WriteLine("=== ConvertFromUtf32 ===");
        W("c1", char.ConvertFromUtf32(0x41));
        W("c2", char.ConvertFromUtf32(0x1F600));
        W("c3", char.ConvertFromUtf32(0x10FFFF).Length);
        try { char.ConvertFromUtf32(-1); } catch (Exception e) { W("cneg", e.GetType().Name); }
        try { char.ConvertFromUtf32(0x110000); } catch (Exception e) { W("chi", e.GetType().Name); }

        Console.WriteLine("=== ConvertToUtf32 ===");
        try { char.ConvertToUtf32('A', 'B'); } catch (Exception e) { W("t1", e.GetType().Name); }
        W("t2", char.ConvertToUtf32("\uD83D\uDE00", 0).ToString("X"));
        W("t3", char.ConvertToUtf32("AB", 1));
        try { char.ConvertToUtf32("AB", 5); } catch (Exception e) { W("tbad", e.GetType().Name); }
        string loneHigh = new string(new[] { (char)0xD83D }, 0, 1);
        try { char.ConvertToUtf32(loneHigh, 0); } catch (Exception e) { W("tlone", e.GetType().Name); }
        try { char.ConvertToUtf32(null, 0); } catch (Exception e) { W("tnull", e.GetType().Name); }

        Console.WriteLine("=== GetUnicodeCategory(char) ===");
        W("u1", (int)char.GetUnicodeCategory('A'));
        W("u2", (int)char.GetUnicodeCategory('1'));
        W("u3", (int)char.GetUnicodeCategory(' '));
        W("u4", (int)char.GetUnicodeCategory('\u01C5'));
        W("u5", (int)char.GetUnicodeCategory('\uD83D'));
        W("u6", (int)char.GetUnicodeCategory('\u00E9'));
        W("u7", (int)char.GetUnicodeCategory('\u20AC'));
        W("u8", (int)char.GetUnicodeCategory('\u0300'));
        W("u9", (int)char.GetUnicodeCategory('\n'));

        Console.WriteLine("=== IsNumber(char) ===");
        W("n1", char.IsNumber('5'));
        W("n2", char.IsNumber('A'));
        W("n3", char.IsNumber('\u00B2'));
        W("n4", char.IsNumber('\u0660'));
        W("n5", char.IsNumber('\u2160'));
        W("n6", char.IsNumber('\u00BD'));

        Console.WriteLine("=== IsLetterOrDigit(string, int) ===");
        W("l1", char.IsLetterOrDigit("A1 ", 0));
        W("l2", char.IsLetterOrDigit("A1 ", 1));
        W("l3", char.IsLetterOrDigit("A1 ", 2));
        try { char.IsLetterOrDigit("A", 5); } catch (Exception e) { W("lbad", e.GetType().Name); }
        try { char.IsLetterOrDigit(null, 0); } catch (Exception e) { W("lnull", e.GetType().Name); }

        Console.WriteLine("=== ToLower/ToUpper(char, CultureInfo) ===");
        W("lo", char.ToLower('I', CultureInfo.InvariantCulture));
        W("up", char.ToUpper('i', CultureInfo.InvariantCulture));
        W("lo2", char.ToLower('A', CultureInfo.InvariantCulture));


        Console.WriteLine("=== ToString(IFormatProvider) ===");
        W("ts1", Tsof('A'));
        W("ts2", Tsof('z'));
        W("ts3", Tsof('!'));

        Console.WriteLine("=== TryParse ===");
        char r;
        W("p1", char.TryParse("A", out r) + ":" + r);
        W("p2", char.TryParse("AB", out r) + ":" + r);
        W("p3", char.TryParse("", out r) + ":" + r);
        W("p4", char.TryParse(null, out r) + ":" + r);
    }
}