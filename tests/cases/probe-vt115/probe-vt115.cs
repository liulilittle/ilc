using System;
namespace Cases { public static class ProbeVt115 {
    public static void Main() {
        Console.WriteLine("vt0=" + ValueTuple.Create().ToString());
        Console.WriteLine("vt0h=" + ValueTuple.Create().GetHashCode());
        Console.WriteLine("vt1=" + ValueTuple.Create(7).ToString());
        Console.WriteLine("vt2=" + ValueTuple.Create(1, "a").ToString());
        Console.WriteLine("vt8=" + ValueTuple.Create(1,2,3,4,5,6,7,8).ToString());
        Console.WriteLine("t1=" + Tuple.Create(7).ToString());
        Console.WriteLine("t2=" + Tuple.Create(1, "a").ToString());
        Console.WriteLine("t8=" + Tuple.Create(1,2,3,4,5,6,7,8).ToString());
        var v = ValueTuple.Create(1, "a");
        Console.WriteLine("vt2_eq=" + v.Equals(ValueTuple.Create(1, "a")) + " h=" + v.GetHashCode());
    }
}}
