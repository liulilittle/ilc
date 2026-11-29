//------------------------------------------------------------------------------
// probe-decrem.cs -- System.Decimal remainder surface (轮 96): op_Increment /
// op_Decrement / op_UnaryPlus, the named narrowing entry points ToByte/ToSByte/
// ToInt16/ToUInt16, Round(decimal, MidpointRounding), the static
// Equals(decimal, decimal), GetTypeCode, GetBits, FromOACurrency/ToOACurrency
// and the op_Explicit double/single -> decimal casts -- byte-exact vs the
// net48 oracle.
//
// Every value is a NAMED decimal local first; results land in named locals;
// output rides Console.WriteLine label=value. No boxed Equals/CompareTo.
//
// net48 oracle facts pinned here (reflection + execution on .NET Framework
// 4.8, see docs/audit/decimal-remainder.md):
//   * op_Increment(d) == Add(d, 1); op_Decrement(d) == Subtract(d, 1);
//     op_UnaryPlus(d) == d. decimal.MaxValue ++ / MinValue -- throw
//     OverflowException.
//   * ToByte/ToSByte/ToInt16/ToUInt16 TRUNCATE toward zero then range-check.
//   * Round(d, mode) == Round(d, 0, mode) -- only 0 (ToEven) / 1
//     (AwayFromZero) are accepted; (MidpointRounding)2 throws
//     ArgumentException.
//   * GetTypeCode() == TypeCode.Decimal == 15.
//   * GetBits(d) == int[4] { lo, mid, hi, flags } (1234.5678m ->
//     {12345678, 0, 0, 0x00040000}; -1.5m -> flags 0x80010000).
//   * FromOACurrency strips trailing zeros into the scale (0 -> "0.0000",
//     129900 -> "12.99"); ToOACurrency rounds half-to-even to 4 digits then
//     scales by 10000 (0.00005m -> 0).
//   * (decimal)double / (decimal)single round to 15 / 7 significant digits.
//------------------------------------------------------------------------------
using System;

namespace Cases
{
    public static class ProbeDecRem
    {
        private static void W(string k, object v) { Console.WriteLine(k + "=" + v); }

        public static void Main()
        {
            Console.WriteLine("=== op_Increment / op_Decrement / op_UnaryPlus ===");
            decimal a = 1.5m;
            decimal ai = a; ai++;
            W("inc", ai);
            decimal ad = a; ad--;
            W("dec", ad);
            W("uplus", +a);
            decimal z = 0m;
            decimal zi = z; zi++;
            W("inc0", zi);
            decimal zd = z; zd--;
            W("dec0", zd);
            decimal neg = -0.5m;
            decimal ni = neg; ni++;
            W("incneg", ni);
            W("upneg", +(-1.5m));
            decimal frac = 1.9m;
            decimal fi = frac; fi++;
            W("incfrac", fi);
            try { decimal mx = decimal.MaxValue; mx++; W("incmax", mx); }
            catch (Exception e) { W("incmax", e.GetType().Name); }
            try { decimal mn = decimal.MinValue; mn--; W("decmin", mn); }
            catch (Exception e) { W("decmin", e.GetType().Name); }

            Console.WriteLine("=== named ToByte/ToSByte/ToInt16/ToUInt16 ===");
            decimal b255 = 255m, b256 = 256m, bfrac = 1.9m;
            W("tb_255", decimal.ToByte(b255));
            try { W("tb_256", decimal.ToByte(b256)); } catch (Exception e) { W("tb_256", e.GetType().Name); }
            W("tb_frac", decimal.ToByte(bfrac));
            decimal s127 = 127m, s128 = 128m, sn128 = -128m, sn129 = -129m;
            W("ts_127", decimal.ToSByte(s127));
            try { W("ts_128", decimal.ToSByte(s128)); } catch (Exception e) { W("ts_128", e.GetType().Name); }
            W("ts_n128", decimal.ToSByte(sn128));
            try { W("ts_n129", decimal.ToSByte(sn129)); } catch (Exception e) { W("ts_n129", e.GetType().Name); }
            decimal i32767 = 32767m, i32768 = 32768m, in32768 = -32768m, in32769 = -32769m;
            W("ti_32767", decimal.ToInt16(i32767));
            try { W("ti_32768", decimal.ToInt16(i32768)); } catch (Exception e) { W("ti_32768", e.GetType().Name); }
            W("ti_n32768", decimal.ToInt16(in32768));
            try { W("ti_n32769", decimal.ToInt16(in32769)); } catch (Exception e) { W("ti_n32769", e.GetType().Name); }
            decimal u65535 = 65535m, u65536 = 65536m, uneg = -1m;
            W("tu_65535", decimal.ToUInt16(u65535));
            try { W("tu_65536", decimal.ToUInt16(u65536)); } catch (Exception e) { W("tu_65536", e.GetType().Name); }
            try { W("tu_neg1", decimal.ToUInt16(uneg)); } catch (Exception e) { W("tu_neg1", e.GetType().Name); }

            Console.WriteLine("=== Round(decimal, MidpointRounding) ===");
            W("r_1_5_even", decimal.Round(1.5m, MidpointRounding.ToEven));
            W("r_1_5_away", decimal.Round(1.5m, MidpointRounding.AwayFromZero));
            W("r_n1_5_even", decimal.Round(-1.5m, MidpointRounding.ToEven));
            W("r_n1_5_away", decimal.Round(-1.5m, MidpointRounding.AwayFromZero));
            W("r_2_5_even", decimal.Round(2.5m, MidpointRounding.ToEven));
            W("r_2_5_away", decimal.Round(2.5m, MidpointRounding.AwayFromZero));
            W("r_0_4_even", decimal.Round(0.4m, MidpointRounding.ToEven));
            W("r_0_6_even", decimal.Round(0.6m, MidpointRounding.ToEven));
            W("r_0_even", decimal.Round(0m, MidpointRounding.ToEven));
            try { W("r_bad", decimal.Round(1.5m, (MidpointRounding)2)); }
            catch (Exception e) { W("r_bad", e.GetType().Name); }

            Console.WriteLine("=== static Equals(decimal, decimal) ===");
            W("eq_same", decimal.Equals(1.0m, 1.00m));
            W("eq_diff", decimal.Equals(1.0m, 2.0m));
            W("eq_zero", decimal.Equals(0m, 0.00m));
            W("eq_neg", decimal.Equals(-1.5m, -1.50m));
            W("eq_max", decimal.Equals(decimal.MaxValue, decimal.MaxValue));

            Console.WriteLine("=== GetTypeCode ===");
            decimal tc = 1.5m;
            W("tc", (int)tc.GetTypeCode());
            W("tc_boxed", (int)((IConvertible)tc).GetTypeCode());

            Console.WriteLine("=== GetBits ===");
            int[] bits = decimal.GetBits(1234.5678m);
            W("bits0", bits[0]); W("bits1", bits[1]); W("bits2", bits[2]); W("bits3", bits[3]);
            int[] bz = decimal.GetBits(0m);
            W("bitsz0", bz[0]); W("bitsz3", bz[3]);
            int[] bn = decimal.GetBits(-1.5m);
            W("bitsn0", bn[0]); W("bitsn3", bn[3]);
            int[] bmax = decimal.GetBits(decimal.MaxValue);
            W("bitsmax0", bmax[0]); W("bitsmax1", bmax[1]); W("bitsmax2", bmax[2]); W("bitsmax3", bmax[3]);

            Console.WriteLine("=== FromOACurrency / ToOACurrency ===");
            W("foa_129900", decimal.FromOACurrency(129900L));
            W("foa_1", decimal.FromOACurrency(1L));
            W("foa_0", decimal.FromOACurrency(0L));
            W("foa_neg", decimal.FromOACurrency(-129900L));
            W("foa_10000", decimal.FromOACurrency(10000L));
            W("foa_big", decimal.FromOACurrency(9999999999999999L));
            W("oa_12_99", decimal.ToOACurrency(12.99m));
            W("oa_1", decimal.ToOACurrency(1m));
            W("oa_0", decimal.ToOACurrency(0m));
            W("oa_neg", decimal.ToOACurrency(-12.99m));
            W("oa_00001", decimal.ToOACurrency(0.00001m));
            W("oa_00005", decimal.ToOACurrency(0.00005m));
            W("oa_0001", decimal.ToOACurrency(0.0001m));
            W("oa_big", decimal.ToOACurrency(123456789.1234m));
            try { W("oa_max", decimal.ToOACurrency(decimal.MaxValue)); }
            catch (Exception e) { W("oa_max", e.GetType().Name); }

            Console.WriteLine("=== op_Explicit double/single -> decimal ===");
            double d1 = 1.5;
            W("cast_d", (decimal)d1);
            double d2 = 0.1;
            W("cast_d2", (decimal)d2);
            float f1 = 1f / 3f;
            W("cast_f", (decimal)f1);
            float f2 = 16777216f;
            W("cast_f2", (decimal)f2);
            W("cast_d_eq", (decimal)1.5 == 1.5m);
            W("cast_f_eq", (decimal)(1f / 3f) == 0.3333333m);
        }
    }
}
