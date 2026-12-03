using System;
using System.Threading.Tasks;

namespace Cases
{
    public static class RunFuncTask
    {
        static int side = 0;
        static Task Inner() { side = 7; return Task.FromResult(42); }
        public static void Main()
        {
            Task t = Task.Run(Inner);
            Console.WriteLine(t.IsCompleted ? "completed" : "incomplete");
            Console.WriteLine(side);
        }
    }
}
