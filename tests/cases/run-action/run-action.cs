using System;
using System.Threading.Tasks;

namespace Cases
{
    public static class RunAction
    {
        static int side = 0;
        static void Work() { side = 42; }
        public static void Main()
        {
            Task t = Task.Run(Work);
            Console.WriteLine(t.IsCompleted ? "completed" : "incomplete");
            Console.WriteLine(side);
        }
    }
}
