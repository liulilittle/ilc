using System;
namespace Cases { public static class ProbeEnv120 {
    public static void Main() {
        Console.WriteLine("sp=" + Environment.SystemPageSize);
        string prev = Environment.CurrentDirectory;
        Environment.CurrentDirectory = @"C:\WINDOWS\Temp";
        Console.WriteLine("after=" + (Environment.CurrentDirectory == @"C:\WINDOWS\Temp"));
        Environment.CurrentDirectory = prev;
        Console.WriteLine("restored=" + (Environment.CurrentDirectory == prev));
    }
}}
