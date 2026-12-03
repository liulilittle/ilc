using System;
using System.Threading.Tasks;

namespace Cases
{
    public static class RunAction
    {
        static int side = 0;
        static void Work() { side = 42; }

        // The probe pins DETERMINISTIC facts only: Task.Run returns a task, and
        // once it completes (Wait) the queued delegate has run. The side-effect
        // read racing with the pool worker is NOT asserted -- the oracle itself
        // flips between incomplete/0 and incomplete/42 on this host, so the
        // racy value cannot be byte-compared.
        public static void Main()
        {
            Task t = Task.Run(Work);
            Console.WriteLine("returned " + (t == null ? "null" : "task"));
            t.Wait();
            Console.WriteLine("completed " + (t.IsCompleted ? "true" : "false"));
            Console.WriteLine("side " + side);
        }
    }
}
