//------------------------------------------------------------------------------
// probe-nullable139.cs -- System.Nullable`1<T> conversion operators (轮 139).
//
// Invokes op_Implicit/op_Explicit through implicit/explicit cast syntax (C#
// forbids explicit operator calls). Byte-exact deterministic output vs net48
// oracle.
//
// net48 csc-probe-verified (.opencode/tmp/c139/t1.cs on .NET Framework 4.8):
//   * Nullable<int>.op_Implicit(int)  -> HasValue=true, Value=source   (implicit cast)
//   * Nullable<int>.op_Explicit(Nullable<int>) -> source value          (explicit cast)
//   * Nullable<int>.op_Explicit(default) -> InvalidOperationException
//------------------------------------------------------------------------------

using System;

namespace Cases
{
    public static class ProbeNullable139
    {
        static int failures = 0;

        static void Check(string name, bool cond)
        {
            if (cond) Console.WriteLine(name + "=OK");
            else { Console.WriteLine(name + "=FAIL"); failures++; }
        }

        public static void Main()
        {
            // op_Implicit(int) -> Non-null nullable carrying the value (implicit cast).
            int? a = 5;
            Check("implicit_int_hasvalue", a.HasValue);
            Check("implicit_int_value", a.Value == 5);

            // op_Implicit(int) with zero -> HasValue=true, Value=0.
            int? b = 0;
            Check("implicit_zero_hasvalue", b.HasValue);
            Check("implicit_zero_value", b.Value == 0);

            // op_Implicit with negative value.
            int? c = -42;
            Check("implicit_neg_hasvalue", c.HasValue);
            Check("implicit_neg_value", c.Value == -42);

            // op_Implicit with large int32.
            int? d = int.MaxValue;
            Check("implicit_max_hasvalue", d.HasValue);
            Check("implicit_max_value", d.Value == int.MaxValue);

            // op_Implicit with large int32 (min).
            int? e = int.MinValue;
            Check("implicit_min_hasvalue", e.HasValue);
            Check("implicit_min_value", e.Value == int.MinValue);

            // op_Explicit(Nullable<int>) -> back to int (explicit cast).
            int f = (int)a;
            Check("explicit_value", f == 5);

            int g = (int)b;
            Check("explicit_zero", g == 0);

            int h = (int)c;
            Check("explicit_neg", h == -42);

            int i = (int)d;
            Check("explicit_max", i == int.MaxValue);

            int j = (int)e;
            Check("explicit_min", j == int.MinValue);

            // op_Explicit(default(Nullable<int>)) -> InvalidOperationException.
            int? empty = default(int?);
            try
            {
                int k = (int)empty;
                Check("explicit_empty_threw", false);
            }
            catch (InvalidOperationException)
            {
                Check("explicit_empty_threw", true);
            }
            catch (Exception ex)
            {
                Console.WriteLine("explicit_empty_wrong=" + ex.GetType().Name);
                failures++;
            }

            // Nullable<int?> with null reference -> op_Explicit throws.
            int? l = null;
            try
            {
                int m = (int)l;
                Check("explicit_null_threw", false);
            }
            catch (InvalidOperationException)
            {
                Check("explicit_null_threw", true);
            }
            catch (Exception ex)
            {
                Console.WriteLine("explicit_null_wrong=" + ex.GetType().Name);
                failures++;
            }

            Console.WriteLine(failures == 0 ? "ALL_OK" : "FAILURES=" + failures);
        }
    }
}
