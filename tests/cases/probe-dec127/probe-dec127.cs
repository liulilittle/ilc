using System;
namespace Cases { public static class ProbeDec127 {
    public static void Main() {
        Console.WriteLine("a=" + new decimal(new int[]{ 1, 2, 3, 0x00000000 }));
        Console.WriteLine("b=" + new decimal(new int[]{ 1, 2, 3, 0x00010000 }));
        Console.WriteLine("c=" + new decimal(new int[]{ 1, 2, 3, 0x001C0000 }));
        Console.WriteLine("d=" + new decimal(new int[]{ -1, -1, -1, 0x00000000 }));
        Console.WriteLine("e=" + new decimal(new int[]{ -1, -1, -1, unchecked((int)0x80000000u) }));
        Console.WriteLine("f=" + new decimal(new int[]{ 5, 0, 0, unchecked((int)0x80010000u) }));
        try { Console.WriteLine("g=" + new decimal(new int[]{ 1, 2, 3, 0x001D0000 })); } catch (Exception ex) { Console.WriteLine("g_EXC=" + ex.GetType().Name); }
        try { Console.WriteLine("h=" + new decimal(null)); } catch (Exception ex) { Console.WriteLine("h_EXC=" + ex.GetType().Name); }
        try { Console.WriteLine("i=" + new decimal(new int[]{ 1, 2, 3 })); } catch (Exception ex) { Console.WriteLine("i_EXC=" + ex.GetType().Name); }
        try { Console.WriteLine("j=" + new decimal(new int[]{ 1, 2, 3, 0x00010001 })); } catch (Exception ex) { Console.WriteLine("j_EXC=" + ex.GetType().Name); }
        try { Console.WriteLine("k=" + new decimal(new int[]{ 1, 2, 3, 0x00000002 })); } catch (Exception ex) { Console.WriteLine("k_EXC=" + ex.GetType().Name); }
        try { Console.WriteLine("l=" + new decimal(new int[0])); } catch (Exception ex) { Console.WriteLine("l_EXC=" + ex.GetType().Name); }
        var d = new decimal(new int[]{ 1, 2, 3, 0x00000000 });
        var bits = decimal.GetBits(d);
        Console.WriteLine("bits=" + bits[0] + "," + bits[1] + "," + bits[2] + "," + bits[3]);
        Console.WriteLine("rt=" + new decimal(new int[]{ bits[0], bits[1], bits[2], bits[3] }));
        Console.WriteLine("zero=" + new decimal(new int[]{ 0, 0, 0, unchecked((int)0x80000000u) }));
    }
}}
