using System;

public class Program
{
    public static void Main()
    {
        Console.WriteLine("u1=" + "中文测试");
        Console.WriteLine("u2=" + "hello");
        Console.WriteLine("u3=" + "混合中文abc123");
        Console.WriteLine("u4=" + "😀");
        Console.WriteLine("u5=" + "\u4E2D\u6587");
        Console.WriteLine("u6=" + "A中B文C");
        Console.WriteLine("u7=" + "\u00E9");
        Console.WriteLine("u8=" + "caf\u00E9");
        Console.WriteLine("u9=" + "‰‰");
    }
}