using System;
using System.Globalization;

namespace Cases
{
    // probe-sc124 -- System.StringComparer.Create(CultureInfo, bool)
    // net48 返回 CultureAwareComparer; 运行时以 CurrentCulture[IgnoreCase]
    // 单例建模(见 arraysort.cpp)。全部记录 host-invariant 的形状/常量。
    public static class ProbeSc124
    {
        public static void Main()
        {
            var c = StringComparer.Create(CultureInfo.InvariantCulture, true);
            Console.WriteLine("cmp_aA=" + c.Compare("a", "A"));
            Console.WriteLine("eq_aA=" + c.Equals("a", "A"));
            Console.WriteLine("hash_a=" + (c.GetHashCode("a") != 0));
            Console.WriteLine("hash_aA_eq=" + (c.GetHashCode("a") == c.GetHashCode("A")));

            var d = StringComparer.Create(CultureInfo.InvariantCulture, false);
            Console.WriteLine("cmp_ab=" + d.Compare("a", "b"));
            Console.WriteLine("hash_ab_ne=" + (d.GetHashCode("a") != d.GetHashCode("b")));
            Console.WriteLine("eq_ab=" + d.Equals("a", "b"));
        }
    }
}
