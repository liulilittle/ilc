//------------------------------------------------------------------------------
// probe-list125 -- System.Collections.Generic.List`1 TrimExcess / AsReadOnly /
// ConvertAll, pinned byte-for-byte against the net48 oracle.
//
//   * TrimExcess: the 90% threshold (count*10 < capacity*9), Count 0 -> 0,
//     at/above the threshold a no-op; verified on BOTH the int32 and the
//     reference-element domains.
//   * AsReadOnly: the wrapper is a live VIEW over the original list (a later
//     Add is visible), with Count/indexer/Contains/IndexOf following.
//   * ConvertAll: a NEW list (the source is untouched), the result element
//     family is the converter's return type (string and int32 both probed).
//------------------------------------------------------------------------------
using System;
using System.Collections.Generic;

class ProbeList125
{
    static int Main()
    {
        // ---- TrimExcess: int32 domain ----
        var a = new List<int>(100);
        for (int i = 0; i < 8; i++) a.Add(i);
        Console.Write("i4_cap_before=" + a.Capacity);
        a.TrimExcess();
        Console.Write(" i4_cap_after=" + a.Capacity);
        Console.Write(" i4_cnt=" + a.Count);
        Console.Write(" i4_last=" + a[7]);

        var b = new List<int>(100);
        for (int i = 0; i < 9; i++) b.Add(i);
        b.TrimExcess();
        Console.Write(" i4_at_threshold_cap=" + b.Capacity);

        var c = new List<int>(100);
        c.TrimExcess();
        Console.Write(" i4_empty_cap=" + c.Capacity);

        // ---- TrimExcess: reference domain ----
        var r = new List<string>(100);
        for (int i = 0; i < 8; i++) r.Add("e" + i);
        Console.Write(" ref_cap_before=" + r.Capacity);
        r.TrimExcess();
        Console.Write(" ref_cap_after=" + r.Capacity);
        Console.Write(" ref_last=" + r[7]);

        // ---- AsReadOnly: view semantics ----
        var src = new List<int> { 1, 2, 3 };
        var ro = src.AsReadOnly();
        Console.Write(" ro_cnt=" + ro.Count);
        Console.Write(" ro_i0=" + ro[0]);
        Console.Write(" ro_i2=" + ro[2]);
        Console.Write(" ro_contains2=" + ro.Contains(2));
        Console.Write(" ro_indexof3=" + ro.IndexOf(3));
        src.Add(4);
        Console.Write(" ro_after_add_cnt=" + ro.Count);
        Console.Write(" ro_after_add_last=" + ro[3]);

        var src2 = new List<string> { "x", "y" };
        var ro2 = src2.AsReadOnly();
        Console.Write(" ro2_cnt=" + ro2.Count);
        Console.Write(" ro2_i1=" + ro2[1]);
        src2.Add("z");
        Console.Write(" ro2_after_cnt=" + ro2.Count);

        // ---- ConvertAll: int32 -> string ----
        var n = new List<int> { 1, 2, 3 };
        var s = n.ConvertAll<string>(x => "v" + x);
        Console.Write(" conv_cnt=" + s.Count);
        Console.Write(" conv_i0=" + s[0]);
        Console.Write(" conv_i2=" + s[2]);
        Console.Write(" conv_src_untouched=" + n[0] + n[1] + n[2]);

        // ---- ConvertAll: int32 -> int32 ----
        var d = n.ConvertAll<int>(x => x * 2);
        Console.Write(" conv2_cnt=" + d.Count);
        Console.Write(" conv2_i1=" + d[1]);
        Console.Write(" conv2_i2=" + d[2]);

        // ---- ConvertAll: reference source -> string ----
        var rs2 = new List<string> { "a", "b" };
        var up = rs2.ConvertAll<string>(x => x.ToUpperInvariant());
        Console.Write(" conv3_cnt=" + up.Count);
        Console.Write(" conv3_i0=" + up[0]);
        Console.Write(" conv3_i1=" + up[1]);

        Console.WriteLine();
        return 0;
    }
}
