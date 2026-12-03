using System;
using System.Threading.Tasks;

namespace Cases
{
    public static class RunFuncTask
    {
        static int side = 0;
        static Task Inner() { side = 7; return Task.FromResult(42); }

        // The probe pins DETERMINISTIC facts only: Task.Run returns a non-null
        // task, and once it completes (Wait) the queued delegate has run. The
        // side-effect read racing with the pool worker is NOT asserted -- the
        // oracle itself flips between incomplete/0 and incomplete/7 (2/40 runs
        // on this host), so the racy value cannot be byte-compared.
        public static void Main()
        {
            Task t = Task.Run(Inner);
            if (t == null) { Console.WriteLine("returned null"); return; }
            Console.WriteLine("returned task");
            t.Wait();
            Console.WriteLine("completed " + (t.IsCompleted ? "true" : "false"));
            Console.WriteLine("side " + side);
        }
    }
}