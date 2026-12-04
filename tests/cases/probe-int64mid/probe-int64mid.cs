using System;

public class Program
{
    public static void Main()
    {
        Console.WriteLine("m1=" + (int.MaxValue + 1L));
        Console.WriteLine("m2=" + (int.MaxValue + 2L));
        Console.WriteLine("m3=" + (int.MinValue - 1L));
        Console.WriteLine("m4=" + (1L + int.MaxValue));
        Console.WriteLine("m5=" + ((long)int.MaxValue + int.MaxValue));
        Console.WriteLine("m6=" + (int.MaxValue * 2L));
        Console.WriteLine("m7=" + ((long)int.MaxValue * 3));
        Console.WriteLine("m8=" + (int.MaxValue + 1.0));
        Console.WriteLine("m9=" + (int.MaxValue - (long)int.MinValue));
        Console.WriteLine("m10=" + ((long)int.MinValue - int.MaxValue));
        long a = int.MaxValue;
        long b = a + 1L;
        Console.WriteLine("m11=" + b);
        int c = 2147483647;
        Console.WriteLine("m12=" + (c + 1L));
    }
}