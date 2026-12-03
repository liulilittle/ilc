using System;

class Prog
{
    static void Main()
    {
        Console.WriteLine("cmp_a_b=" + StringComparer.Ordinal.Compare("a", "b"));
        Console.WriteLine("cmp_B_a=" + StringComparer.Ordinal.Compare("B", "a"));
        Console.WriteLine("cmp_a_c=" + StringComparer.Ordinal.Compare("a", "c"));
        Console.WriteLine("cmp_ab_a=" + StringComparer.Ordinal.Compare("ab", "a"));
        Console.WriteLine("cmp_empty_a=" + StringComparer.Ordinal.Compare("", "a"));
        Console.WriteLine("cmp_null_null=" + StringComparer.Ordinal.Compare((string)null, (string)null));
        Console.WriteLine("cmp_null_a=" + StringComparer.Ordinal.Compare((string)null, "a"));
        Console.WriteLine("cmp_a_null=" + StringComparer.Ordinal.Compare("a", (string)null));
        Console.WriteLine("eq_A_a=" + (StringComparer.Ordinal.Equals("A", "a") ? 1 : 0));
        Console.WriteLine("eq_a_a=" + (StringComparer.Ordinal.Equals("a", "a") ? 1 : 0));
        Console.WriteLine("eq_obj_a_a=" + (StringComparer.Ordinal.Equals((object)"a", (object)"a") ? 1 : 0));
        Console.WriteLine("h_a=" + StringComparer.Ordinal.GetHashCode("a"));
        Console.WriteLine("h_empty=" + StringComparer.Ordinal.GetHashCode(""));
        Console.WriteLine("ic_cmp_A_a=" + StringComparer.OrdinalIgnoreCase.Compare("A", "a"));
        Console.WriteLine("ic_cmp_a_c=" + StringComparer.OrdinalIgnoreCase.Compare("a", "c"));
        Console.WriteLine("ic_eq_A_a=" + (StringComparer.OrdinalIgnoreCase.Equals("A", "a") ? 1 : 0));
        Console.WriteLine("ic_h_a=" + StringComparer.OrdinalIgnoreCase.GetHashCode("a"));
        Console.WriteLine("ic_h_A=" + StringComparer.OrdinalIgnoreCase.GetHashCode("A"));
        Console.WriteLine("ic_h_empty=" + StringComparer.OrdinalIgnoreCase.GetHashCode(""));
        Console.WriteLine("ic_h_ab=" + StringComparer.OrdinalIgnoreCase.GetHashCode("ab"));
        Console.WriteLine("cc_cmp_B_a=" + StringComparer.CurrentCulture.Compare("B", "a"));
        Console.WriteLine("cc_h_a=" + StringComparer.CurrentCulture.GetHashCode("a"));
        Console.WriteLine("inv_cmp_B_a=" + StringComparer.InvariantCulture.Compare("B", "a"));
        Console.WriteLine("inv_h_a=" + StringComparer.InvariantCulture.GetHashCode("a"));
        Console.WriteLine("ccic_cmp_A_a=" + StringComparer.CurrentCultureIgnoreCase.Compare("A", "a"));
        Console.WriteLine("invic_eq_A_a=" + (StringComparer.InvariantCultureIgnoreCase.Equals("A", "a") ? 1 : 0));
        Console.WriteLine("invic_h_a=" + StringComparer.InvariantCultureIgnoreCase.GetHashCode("a"));
        Console.WriteLine("done");
    }
}
