using System;
using System.IO;

public class Program
{
    public static void Main()
    {
        using (var ms = new MemoryStream())
        {
            var sr = new StreamReader(ms);
            Console.WriteLine("sr_base_null=" + (sr.BaseStream == null));
            Console.WriteLine("sr_base_identity=" + ReferenceEquals(sr.BaseStream, ms));
            using (var sw = new StreamWriter(ms))
            {
                Console.WriteLine("sw_base_identity=" + ReferenceEquals(sw.BaseStream, ms));
            }
        }
        using (var ms2 = new MemoryStream())
        {
            var sw2 = new StreamWriter(ms2);
            Console.WriteLine("sw2_base_identity=" + ReferenceEquals(sw2.BaseStream, ms2));
            Console.WriteLine("sw2_write=" + (sw2.BaseStream.CanWrite));
            sw2.Write("h");
            sw2.Flush();
            Console.WriteLine("sw2_len=" + ms2.Length);
        }
        using (var ms3 = new MemoryStream())
        {
            var sr3 = new StreamReader(ms3, Console.OutputEncoding);
            Console.WriteLine("sr3_base_identity=" + ReferenceEquals(sr3.BaseStream, ms3));
        }
        // publicapi gate NEW: StreamReader.EndOfStream.
        using (var ms4 = new MemoryStream())
        {
            var sw4 = new StreamWriter(ms4);
            sw4.Write("xyz");
            sw4.Flush();
            ms4.Position = 0;
            var sr4 = new StreamReader(ms4);
            Console.WriteLine("eos_init=" + sr4.EndOfStream);
            sr4.Read();
            Console.WriteLine("eos_mid=" + sr4.EndOfStream);
            sr4.Read();
            sr4.Read();
            Console.WriteLine("eos_end=" + sr4.EndOfStream);
            sr4.Read();
            Console.WriteLine("eos_past=" + sr4.EndOfStream);
        }
    }
}