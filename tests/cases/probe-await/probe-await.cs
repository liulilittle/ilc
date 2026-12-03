using System;
using System.Threading.Tasks;

namespace Cases
{
    public static class ProbeAwait
    {
        public static void Main()
        {
            var t = Task.FromResult(42);
            int r1 = t.Result;
            Console.WriteLine("r1=" + r1);
            bool done = t.IsCompleted;
            Console.WriteLine("done=" + done);
            int status = (int)t.Status;
            Console.WriteLine("status=" + status);
            var completed = Task.FromResult("hi");
            string s = completed.Result;
            Console.WriteLine("s=" + s);
            }
    }
}