using System;
using System.Runtime.CompilerServices;

namespace Cases
{
    public static class ProbeCwt
    {
        public static void Main()
        {
            var table = new ConditionalWeakTable<string, object>();
            var k1 = new string(new[] { 'a' });
            var v1 = new object();
            table.Add(k1, v1);
            object outv;
            bool h1 = table.TryGetValue(k1, out outv);
            Console.WriteLine("h1=" + h1 + " same=" + (outv == v1));
            bool h2 = table.TryGetValue("b", out outv);
            Console.WriteLine("h2=" + h2);
            var v2 = new object();
            table.Add("b", v2);
            object ov;
            bool h3 = table.TryGetValue("b", out ov);
            Console.WriteLine("h3=" + h3 + " same2=" + (ov == v2));
            table.Remove("b");
            bool h4 = table.TryGetValue("b", out ov);
            Console.WriteLine("h4=" + h4);
        }
    }
}