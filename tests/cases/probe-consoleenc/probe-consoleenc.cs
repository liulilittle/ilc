using System;
using System.Text;

namespace Cases
{
    public static class Prog
    {
        static string EncName(Encoding e)
        {
            if (e == null) return "<null>";
            return e.WebName + "/" + e.CodePage;
        }

        static string RoundTrip(Encoding e)
        {
            if (e == null) return "<null>";
            byte[] b = e.GetBytes("Aé中");
            return b.Length + ":" + e.GetString(b).Length;
        }

        public static void Main()
        {
            Console.WriteLine("-- shard consoleenc start --");
            Console.WriteLine("out.name   " + EncName(Console.OutputEncoding));
            Console.WriteLine("out.rt     " + RoundTrip(Console.OutputEncoding));
            Console.WriteLine("in.name    " + EncName(Console.InputEncoding));
            Console.WriteLine("in.rt      " + RoundTrip(Console.InputEncoding));
            Console.WriteLine("out==in    " + (Console.OutputEncoding == Console.InputEncoding));
            Console.WriteLine("out==utf8  " + (Console.OutputEncoding == Encoding.UTF8));
            Console.WriteLine("in==utf8   " + (Console.InputEncoding == Encoding.UTF8));
            Console.WriteLine("-- shard consoleenc end --");
        }
    }
}
