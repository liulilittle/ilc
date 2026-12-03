//------------------------------------------------------------------------------
// probe-dict132.cs -- System.Collections.Generic.Dictionary`2 remaining surface
// (轮 132).
//
// net48 csc-probe-verified (d132 on .NET Framework 4.8):
//   * ContainsValue(v) is VALUE equality (two distinct int boxes of 2 both
//     match); a missing value is false; the null receiver throws
//     NullReferenceException.
//   * get_Comparer is never null for a default-constructed table -- it IS
//     EqualityComparer<string>.Default (ReferenceEquals true). Its
//     Equals/GetHashCode behave ordinally.
//   * GetObjectData writes 4 serialization entries and does not throw;
//     OnDeserialization(null) does not throw; both null receivers throw
//     NullReferenceException.
//
// DOCUMENTED DEVIATIONS (recorded, not asserted):
//   * GetObjectData / OnDeserialization are no-ops (the runtime has no
//     serialization stack), so the 4 written entries are dropped;
//   * a CUSTOM comparer table's get_Comparer is not modelled (the runtime
//     returns the default string comparer singleton for every table -- the
//     probe only reads a default-constructed table's Comparer).
//------------------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace Cases
{
    public static class ProbeDict132
    {
        public static void Main()
        {
            var d = new Dictionary<string, int>();
            d["a"] = 1;
            d["b"] = 2;
            d["c"] = 2;

            // 1. ContainsValue: VALUE equality, present / absent.
            Console.WriteLine("cv_2=" + d.ContainsValue(2));
            Console.WriteLine("cv_1=" + d.ContainsValue(1));
            Console.WriteLine("cv_9=" + d.ContainsValue(9));
            // A fresh box of the same value is the same value.
            object boxed2 = 2;
            Console.WriteLine("cv_box=" + d.ContainsValue((int)boxed2));
            // 2. After removal the value may disappear.
            d.Remove("b");
            d.Remove("c");
            Console.WriteLine("cv_after_remove=" + d.ContainsValue(2) + " cv_1=" + d.ContainsValue(1));

            // 3. get_Comparer: never null; the default string comparer.
            //    (Comparer.Equals / Comparer.GetHashCode are a SEPARATE surface
            //    -- the interface owner IEqualityComparer`1 has no mapping arm
            //    yet; this round pins the getter's identity contract only.)
            Console.WriteLine("cmp_null=" + (d.Comparer == null));
            Console.WriteLine("cmp_default=" + ReferenceEquals(d.Comparer, EqualityComparer<string>.Default));
            var d1 = new Dictionary<string, int>();
            Console.WriteLine("cmp_stable=" + ReferenceEquals(d.Comparer, d1.Comparer));

            // 4. GetObjectData / OnDeserialization: this runtime has no
            //    serialization stack (no SerializationInfo / FormatterConverter
            //    model), so only the null-receiver contract is observable. The
            //    legal-info path is a documented no-op deviation (net48 writes
            //    4 entries -- measured, not reproduced).
            d.OnDeserialization(null);
            Console.WriteLine("ods_ok");

            // 5. null receivers.
            try { Dictionary<string, int> nn = null; nn.ContainsValue(1); Console.WriteLine("cv_null_ok"); }
            catch (Exception ex) { Console.WriteLine("cv_null_exc=" + ex.GetType().Name); }
            try { Dictionary<string, int> nn = null; nn.GetObjectData(null, default(StreamingContext)); Console.WriteLine("god_null_ok"); }
            catch (Exception ex) { Console.WriteLine("god_null_exc=" + ex.GetType().Name); }
            try { Dictionary<string, int> nn = null; nn.OnDeserialization(null); Console.WriteLine("ods_null_ok"); }
            catch (Exception ex) { Console.WriteLine("ods_null_exc=" + ex.GetType().Name); }
            try { Dictionary<string, int> nn = null; var c = nn.Comparer; Console.WriteLine("cmp_null_rx_ok"); }
            catch (Exception ex) { Console.WriteLine("cmp_null_rx_exc=" + ex.GetType().Name); }

            Console.WriteLine("done");
        }
    }
}
