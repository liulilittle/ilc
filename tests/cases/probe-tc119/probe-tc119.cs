using System;
namespace Cases { public static class ProbeTc119 {
    public static void Main() {
        Console.WriteLine((int)true.GetTypeCode());
        Console.WriteLine((int)'a'.GetTypeCode());
        Console.WriteLine((int)1.5.GetTypeCode());
        Console.WriteLine((int)1.5f.GetTypeCode());
        Console.WriteLine((int)1.GetTypeCode());
        Console.WriteLine((int)1L.GetTypeCode());
        Console.WriteLine((int)((sbyte)-1).GetTypeCode());
        Console.WriteLine((int)((byte)1).GetTypeCode());
        Console.WriteLine((int)((short)-1).GetTypeCode());
        Console.WriteLine((int)((ushort)1).GetTypeCode());
        Console.WriteLine((int)((uint)1).GetTypeCode());
        Console.WriteLine((int)((ulong)1).GetTypeCode());
    }
}}
