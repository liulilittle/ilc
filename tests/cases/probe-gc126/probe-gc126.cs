using System;
namespace Cases { public static class ProbeGc126 {
    public static void Main() {
        try { Console.WriteLine("t1=" + GC.TryStartNoGCRegion(1L)); } catch (Exception e) { Console.WriteLine("t1_EXC=" + e.GetType().Name); }
        try { GC.EndNoGCRegion(); Console.WriteLine("e1=ret"); } catch (Exception e) { Console.WriteLine("e1_EXC=" + e.GetType().Name); }
        try { Console.WriteLine("t2=" + GC.TryStartNoGCRegion(1L, false)); } catch (Exception e) { Console.WriteLine("t2_EXC=" + e.GetType().Name); }
        try { GC.EndNoGCRegion(); Console.WriteLine("e2=ret"); } catch (Exception e) { Console.WriteLine("e2_EXC=" + e.GetType().Name); }
        try { Console.WriteLine("t3=" + GC.TryStartNoGCRegion(1L, 0L)); } catch (Exception e) { Console.WriteLine("t3_EXC=" + e.GetType().Name); }
        try { GC.EndNoGCRegion(); Console.WriteLine("e3=ret"); } catch (Exception e) { Console.WriteLine("e3_EXC=" + e.GetType().Name); }
        try { Console.WriteLine("t4=" + GC.TryStartNoGCRegion(1L, 0L, true)); } catch (Exception e) { Console.WriteLine("t4_EXC=" + e.GetType().Name); }
        try { GC.EndNoGCRegion(); Console.WriteLine("e4=ret"); } catch (Exception e) { Console.WriteLine("e4_EXC=" + e.GetType().Name); }
        try { Console.WriteLine("t1b=" + GC.TryStartNoGCRegion(1L)); } catch (Exception e) { Console.WriteLine("t1b_EXC=" + e.GetType().Name); }
        try { GC.EndNoGCRegion(); Console.WriteLine("e1b=ret"); } catch (Exception e) { Console.WriteLine("e1b_EXC=" + e.GetType().Name); }
        try { Console.WriteLine("tneg=" + GC.TryStartNoGCRegion(-5L)); } catch (Exception e) { Console.WriteLine("tneg_EXC=" + e.GetType().Name); }
        try { Console.WriteLine("tlohtoo=" + GC.TryStartNoGCRegion(1000L, 2000L)); } catch (Exception e) { Console.WriteLine("tlohtoo_EXC=" + e.GetType().Name); }
        try { Console.WriteLine("tlohneg=" + GC.TryStartNoGCRegion(1000L, -1L)); } catch (Exception e) { Console.WriteLine("tlohneg_EXC=" + e.GetType().Name); }
        try { Console.WriteLine("tlarge=" + GC.TryStartNoGCRegion(2147483647L)); } catch (Exception e) { Console.WriteLine("tlarge_EXC=" + e.GetType().Name); }
        try { GC.EndNoGCRegion(); Console.WriteLine("e_no_region=ret"); } catch (Exception e) { Console.WriteLine("e_no_region_EXC=" + e.GetType().Name); }
        Console.WriteLine("w_a0=" + (int)GC.WaitForFullGCApproach());
        Console.WriteLine("w_a1=" + (int)GC.WaitForFullGCApproach(1));
        Console.WriteLine("w_c0=" + (int)GC.WaitForFullGCComplete());
        Console.WriteLine("w_c1=" + (int)GC.WaitForFullGCComplete(1));
        Console.WriteLine("w_a_neg1=" + (int)GC.WaitForFullGCApproach(-1));
        try { Console.WriteLine("w_a_neg2=" + (int)GC.WaitForFullGCApproach(-2)); } catch (Exception e) { Console.WriteLine("w_a_neg2_EXC=" + e.GetType().Name); }
        try { Console.WriteLine("w_c_neg2=" + (int)GC.WaitForFullGCComplete(-2)); } catch (Exception e) { Console.WriteLine("w_c_neg2_EXC=" + e.GetType().Name); }
    }
}}
