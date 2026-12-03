using System;
using System.Collections;
using System.Collections.Generic;

namespace Cases
{
    public static class ProbeInterface
    {
        public static void Main()
        {
            IDictionary<string, int> id = new Dictionary<string, int>();
            id.Add("one", 1);
            id["two"] = 2;
            Console.WriteLine("count=" + id.Count + " one=" + id["one"] + " has2=" + id.ContainsKey("two") + " has3=" + id.ContainsKey("three"));
            id.Remove("one");
            Console.WriteLine("afterrm=" + id.Count + " one=" + id.ContainsKey("one"));

            ICollection<string> ic = new List<string>(new[] { "a", "b", "c" });
            Console.WriteLine("icount=" + ic.Count);
            ic.Add("d");
            Console.WriteLine("iadd=" + ic.Count + " hasB=" + ic.Contains("b"));
            ic.Remove("a");
            Console.WriteLine("irm=" + ic.Count);

            IList<int> il = new List<int>(new[] { 1, 2, 3 });
            Console.WriteLine("il0=" + il[0] + " il2=" + il[2] + " iln=" + il.Count);
            il[1] = 7;
            Console.WriteLine("ilu=" + il[1]);
            il.Insert(1, 9);
            Console.WriteLine("ilins=" + il[1] + " n=" + il.Count);
            il.RemoveAt(0);
            Console.WriteLine("ilrm0=" + il[0] + " n=" + il.Count);

            IEnumerator e = ((IEnumerable)id).GetEnumerator();
            int steps = 0;
            while (e.MoveNext()) steps++;
            Console.WriteLine("enum=" + steps);

            IReadOnlyDictionary<string, int> rod = new Dictionary<string, int>
            {
                { "one", 1 },
                { "two", 2 },
                { "three", 3 },
            };
            int rv;
            bool gt = rod.TryGetValue("two", out rv);
            Console.WriteLine("rod=" + gt + " v=" + rv + " item=" + rod["two"]);
            int kc = 0;
            foreach (string k in rod.Keys) kc++;
            Console.WriteLine("keys=" + kc);
        }
    }
}