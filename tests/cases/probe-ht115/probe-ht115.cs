using System;
using System.Collections;
namespace Cases { public static class ProbeHt115 {
    public static void Main() {
        var h = new Hashtable();
        h["a"] = 1; h["b"] = 2; h["c"] = 3;
        Console.WriteLine("clone=" + (((Hashtable)h.Clone()).Count == 3));
        Console.WriteLine("contains_a=" + h.Contains("a") + " contains_z=" + h.Contains("z"));
        Console.WriteLine("isfixed=" + h.IsFixedSize + " ro=" + h.IsReadOnly + " issync=" + h.IsSynchronized);
        Console.WriteLine("syncroot_stable=" + (h.SyncRoot == h.SyncRoot));
        var s = Hashtable.Synchronized(h);
        Console.WriteLine("sync_count=" + s.Count + " is_sync=" + s.IsSynchronized + " same=" + (s == h));
        Console.WriteLine("sync_root_eq_plain=" + ReferenceEquals(s.SyncRoot, h.SyncRoot));
        s["d"] = 4;
        Console.WriteLine("live_view=" + (s.Count == 4 && h.Count == 4 && (int)h["d"] == 4));
        var c = (Hashtable)h.Clone();
        c["a"] = 99;
        Console.WriteLine("clone_set=" + ((int)c["a"] == 99 && (int)h["a"] == 1));
        c["z"] = 1;
        Console.WriteLine("clone_insert=" + (c.Count == 5 && h.Count == 4));
    }
}}

