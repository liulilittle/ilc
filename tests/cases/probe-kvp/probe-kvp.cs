using System;
using System.Collections.Generic;

namespace Cases
{
    public static class ProbeKvp
    {
        public static void Main()
        {
            var p1 = new KeyValuePair<string, int>("a", 1);
            Console.WriteLine(p1.ToString());
            var p2 = new KeyValuePair<int, int>(7, 9);
            Console.WriteLine(p2.ToString());
            var p3 = new KeyValuePair<string, string>("x", "y");
            Console.WriteLine(p3.ToString());
        }
    }
}
