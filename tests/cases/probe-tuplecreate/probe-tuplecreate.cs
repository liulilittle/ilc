using System;

namespace Cases
{
    public static class ProbeTupleCreate
    {
        public static void Main()
        {
            Console.WriteLine(Tuple.Create(42));
            var t2 = Tuple.Create(1, 2);
            Console.WriteLine("t2=" + t2.ToString());
            Console.WriteLine(t2.Item1 + "," + t2.Item2);
            Console.WriteLine(Tuple.Create("a", 1, 2L));
            Console.WriteLine("t4=" + Tuple.Create(1, 2, 3, 4));
            Console.WriteLine("t5=" + Tuple.Create(1, 2, 3, 4, 5));
            Console.WriteLine("t6=" + Tuple.Create(1, 2, 3, 4, 5, 6));
            Console.WriteLine(t2.GetHashCode());
        }
    }
}
