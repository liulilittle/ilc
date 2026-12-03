// probe-grp-lazy-rs.cs -- W11 补红探针 ② (D5 / net48 Q8).
//
// net48: GroupBy(keySelector, resultSelector) is DEFERRED -- the key selector
// (once per source element) AND the result selector (once per bucket) run on
// EVERY enumeration, and 0 times at construction. This runtime now matches:
// the rsKind != 0 form constructs a DEFERRED grouping result (zero selector
// calls) and re-runs both selectors on every top-level enumeration; the
// enumerated elements are the result-selector TResult values. The counts at
// create / pass1 / pass2 are the green signal (was the red SCOPE-GAP probe).
//
// The downstream surface (Count / Any / First / Last / ToArray / ElementAt /
// LastOrDefault over the TResult sequence) is asserted too: those values must
// equal the net48 lazy query's.
//------------------------------------------------------------------------------
using System;
using System.Linq;

namespace Cases
{
    public static class ProbeGrpLazyRs
    {
        static int _keyCalls = 0;
        static int _resCalls = 0;

        static int CountingKey(int x)
        {
            _keyCalls++;
            return x % 2;
        }

        static string ResultSel(int key, System.Collections.Generic.IEnumerable<int> vals)
        {
            _resCalls++;
            return key + ":" + vals.Count();
        }

        public static void Main()
        {
            int[] xs = { 1, 2, 3, 4 };

            _keyCalls = 0; _resCalls = 0;
            var q = xs.GroupBy(CountingKey, ResultSel);
            Console.WriteLine("[create] key=" + _keyCalls + " res=" + _resCalls);

            _keyCalls = 0; _resCalls = 0;
            foreach (var r in q) Console.WriteLine("[p1] " + r);
            Console.WriteLine("[p1_calls] key=" + _keyCalls + " res=" + _resCalls);

            _keyCalls = 0; _resCalls = 0;
            foreach (var r in q) Console.WriteLine("[p2] " + r);
            Console.WriteLine("[p2_calls] key=" + _keyCalls + " res=" + _resCalls);

            // Downstream surface over the deferred TResult sequence must see
            // the same values as net48 (First/Last/Count/Any/ToArray/ElementAt).
            int[] ys = { 1, 2, 3, 4, 5, 6 };
            var q2 = ys.GroupBy(x => x % 2, (k, vals) => k + ":" + vals.Count());
            Console.WriteLine("count=" + q2.Count());
            Console.WriteLine("any=" + q2.Any());
            Console.WriteLine("first=" + q2.First());
            Console.WriteLine("last=" + q2.Last());
            Console.WriteLine("lastdef=" + q2.LastOrDefault());
            Console.WriteLine("elem0=" + q2.ElementAt(0));
            Console.WriteLine("elem1=" + q2.ElementAt(1));
            Console.WriteLine("toarray=" + string.Join(",", q2.ToArray()));

            // rsKind == 0 (key-only) GroupBy result: Last/ElementAt yield the
            // bucket KEY; an empty result's LastOrDefault is null.
            var b = ys.GroupBy(x => x % 2).ToList();
            Console.WriteLine("bucketLastKey=" + b.Last().Key);
            Console.WriteLine("bucketElem1Key=" + b.ElementAt(1).Key);
            var e = new int[0].GroupBy(x => x).LastOrDefault();
            Console.WriteLine("emptyLastDef=" + (e == null ? "null" : ("" + e.Key)));
        }
    }
}