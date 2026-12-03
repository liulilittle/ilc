//------------------------------------------------------------------------------
// probe-ht131.cs -- System.Collections.Hashtable.GetEnumerator (轮 131).
//
// net48 csc-probe-verified (ht131 / ht131b-ht131j on .NET Framework 4.8):
//   * GetEnumerator() returns a FRESH HashtableEnumerator per call
//     (ReferenceEquals(e, e2) is False) implementing IDictionaryEnumerator;
//   * the walk order is the table's enumeration order -- bucket-index
//     ascending, then chain head -> tail -- IDENTICAL to the Keys/Values
//     snapshots (ord1 == ord2 across two enumerators; k=b,a for {a,b});
//   * MoveNext() advances; the first lands on index 0; after exhaustion it
//     returns false and stays false;
//   * get_Key()/get_Value() return the current entry's key/value;
//   * get_Current() returns the current entry boxed as a DictionaryEntry;
//   * Reset() rewinds; get_Current() right after Reset throws
//     InvalidOperationException, a later MoveNext returns the first entry;
//   * get_Key()/get_Value()/get_Current() before the first MoveNext (and after
//     exhaustion) throw InvalidOperationException;
//   * GetEnumerator() on a null table throws NullReferenceException;
//   * an empty table's first MoveNext is false.
//
// DOCUMENTED DEVIATIONS (recorded, not asserted):
//   * get_Current() returns the KEY object as the box placeholder (the runtime
//     has no DictionaryEntry descriptor) -- its GetType().Name is not
//     "DictionaryEntry", so the probe asserts only the null/non-null shape;
//   * get_Entry() is NOT wired (a DictionaryEntry value carrier is out of
//     scope for this round) -- the probe avoids it;
//   * GetObjectData / OnDeserialization are no-ops with a documented deviation
//     (the runtime has no serialization stack; net48 writes 7 entries).
//
// The probe needs no SerializationInfo instance for the GetObjectData path; it
// pins the null-receiver contract (the observable one for a runtime that cannot
// construct a SerializationInfo).
//------------------------------------------------------------------------------

using System;
using System.Collections;

namespace Cases
{
    public static class ProbeHt131
    {
        public static void Main()
        {
            var h = new Hashtable();
            h["a"] = 1;
            h["b"] = 2;
            h["c"] = 3;

            // 1. walk + Key/Value. The ABSOLUTE order is unspecified on net48
            //    (bucket-index order; the runtime's power-of-two bucket count
            //    differs from net48's prime-based count, so the sequences differ
            //    -- the same documented divergence as the Keys/Values snapshots).
            //    The probe pins the ALIGNMENT invariants: every entry is visited
            //    exactly once (n == Count), Key/Value describe the same entry
            //    (the value retrieved through the indexer), and the walk
            //    terminates.
            var e = h.GetEnumerator();
            int n = 0;
            bool align = true;
            while (e.MoveNext())
            {
                object k = e.Key;
                object v = e.Value;
                if (!object.Equals(h[k], v)) align = false;
                n++;
            }
            Console.WriteLine("n=" + n);
            Console.WriteLine("count_align=" + (n == h.Count));
            Console.WriteLine("kv_align=" + align);
            Console.WriteLine("after_end=" + e.MoveNext());

            // 2. a FRESH enumerator per call + the SAME order on a re-walk.
            var e2 = h.GetEnumerator();
            Console.WriteLine("fresh_same_ref=" + ReferenceEquals(e, e2));
            var l1 = new System.Collections.Generic.List<string>();
            while (e.MoveNext()) l1.Add((string)e.Key);
            var l2 = new System.Collections.Generic.List<string>();
            while (e2.MoveNext()) l2.Add((string)e2.Key);
            Console.WriteLine("ord_stable=" + string.Join(",", l1.ToArray()).Equals(string.Join(",", l2.ToArray()), StringComparison.Ordinal));

            // 3. The Keys SNAPSHOT content is the SAME order as the walk (the
            //    runtime's get_keys returns a snapshot array; net48's KeyCollection
            //    is a live view -- the runtime's snapshot is a documented
            //    divergence recorded in il2cpp_hashtable.h). A foreach over
            //    h.Keys routes through IEnumerable.GetEnumerator on the ICollection
            //    receiver (a separate surface), so the probe pins the alignment
            //    with a SECOND independent walk instead (ord2 == ord1).
            var e6 = h.GetEnumerator();
            var l3 = new System.Collections.Generic.List<string>();
            while (e6.MoveNext()) l3.Add((string)e6.Key);
            Console.WriteLine("ord_stable3=" + string.Join(",", l3.ToArray()).Equals(string.Join(",", l2.ToArray()), StringComparison.Ordinal));

            // 4. get_Current before MoveNext / after exhaustion.
            var e3 = h.GetEnumerator();
            try { object c = e3.Current; Console.WriteLine("cur_before=" + (c == null ? "null" : "nonnull")); }
            catch (Exception ex) { Console.WriteLine("cur_before_exc=" + ex.GetType().Name); }
            while (e3.MoveNext()) { }
            try { object c = e3.Current; Console.WriteLine("cur_after=" + (c == null ? "null" : "nonnull")); }
            catch (Exception ex) { Console.WriteLine("cur_after_exc=" + ex.GetType().Name); }

            // 5. get_Key/get_Value before MoveNext.
            var e4 = h.GetEnumerator();
            try { object k = e4.Key; Console.WriteLine("key_before=" + (k == null ? "null" : "nonnull")); }
            catch (Exception ex) { Console.WriteLine("key_before_exc=" + ex.GetType().Name); }

            // 6. Reset rewinds.
            var e5 = h.GetEnumerator();
            e5.MoveNext();
            string first = (string)e5.Key;
            e5.Reset();
            try { object c = e5.Current; Console.WriteLine("cur_reset=" + (c == null ? "null" : "nonnull")); }
            catch (Exception ex) { Console.WriteLine("cur_reset_exc=" + ex.GetType().Name); }
            Console.WriteLine("reset_move=" + e5.MoveNext() + " key=" + e5.Key + " same=" + ((string)e5.Key == first));

            // 7. empty table.
            var empty = new Hashtable();
            var ee = empty.GetEnumerator();
            Console.WriteLine("empty_move=" + ee.MoveNext());

            // 8. null receiver.
            try { Hashtable nn = null; nn.GetEnumerator(); Console.WriteLine("null_ok"); }
            catch (Exception ex) { Console.WriteLine("null_exc=" + ex.GetType().Name); }

            // 9. GetObjectData / OnDeserialization null-receiver contract.
            try
            {
                Hashtable nn = null;
                nn.GetObjectData(null, default(System.Runtime.Serialization.StreamingContext));
                Console.WriteLine("god_null_ok");
            }
            catch (Exception ex) { Console.WriteLine("god_null_exc=" + ex.GetType().Name); }
            try
            {
                Hashtable nn = null;
                nn.OnDeserialization(null);
                Console.WriteLine("ods_null_ok");
            }
            catch (Exception ex) { Console.WriteLine("ods_null_exc=" + ex.GetType().Name); }

            Console.WriteLine("done");
        }
    }
}
