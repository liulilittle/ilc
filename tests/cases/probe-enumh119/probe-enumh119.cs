using System;
namespace Cases { enum EH { A = 1, B = 2 }
enum EL : long { A = 1, B = 1L << 40 }
public static class ProbeEnumh119 {
    public static void Main() {
        Console.WriteLine("i=" + ((object)EH.A).GetHashCode());
        Console.WriteLine("i2=" + ((object)EH.B).GetHashCode());
        Console.WriteLine("l=" + ((object)EL.B).GetHashCode());
        Console.WriteLine("l2=" + ((object)EL.A).GetHashCode());
    }
}}
