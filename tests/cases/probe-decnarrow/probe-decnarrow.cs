//------------------------------------------------------------------------------
// probe-decnarrow.cs -- System.Decimal narrow-integral explicit/implicit
// conversion surface (net48 oracle, byte-for-byte).
//
//   1. op_Explicit(decimal) -> byte / sbyte / short / ushort / char: net48
//      TRUNCATES toward zero then range-checks (OverflowException). The
//      truncating forms are the op_Explicit conversions; the ROUNDING forms
//      (Convert.ToByte(decimal) etc.) are a different contract and are NOT
//      probed here.
//   2. op_Implicit(byte/sbyte/short/ushort/char) -> decimal: a widening copy.
//   3. Boundary/negative paths: 255/256, -128/-129, 32767/32768, 65535/65536,
//      char 0xFFFF / a > 0xFFFF value, and a truncated fraction (1.9 -> 1,
//      -1.9 -> -1).
//
// Every value is a NAMED decimal local first; results land in named locals;
// output rides Console.WriteLine label=value. No boxed Equals/CompareTo.
//------------------------------------------------------------------------------
using System;

namespace Cases
{
    public static class ProbeDecNarrow
    {
        private static void W(string k, object v) { Console.WriteLine(k + "=" + v); }

        public static void Main()
        {
            Console.WriteLine("=== explicit decimal -> byte ===");
            decimal b255 = 255m, b256 = 256m, bfrac = 1.9m, bneg = -1.9m;
            W("b_255", (byte)b255);
            try { W("b_256", (byte)b256); } catch (Exception e) { W("b_256", e.GetType().Name); }
            W("b_frac", (byte)bfrac);
            try { W("b_neg", (byte)bneg); } catch (Exception e) { W("b_neg", e.GetType().Name); }
            decimal bneg1 = -1m;
            try { W("b_neg1", (byte)bneg1); } catch (Exception e) { W("b_neg1", e.GetType().Name); }

            Console.WriteLine("=== explicit decimal -> sbyte ===");
            decimal s127 = 127m, s128 = 128m, sneg128 = -128m, sneg129 = -129m;
            W("s_127", (sbyte)s127);
            try { W("s_128", (sbyte)s128); } catch (Exception e) { W("s_128", e.GetType().Name); }
            W("s_n128", (sbyte)sneg128);
            try { W("s_n129", (sbyte)sneg129); } catch (Exception e) { W("s_n129", e.GetType().Name); }

            Console.WriteLine("=== explicit decimal -> short ===");
            decimal i32767 = 32767m, i32768 = 32768m, ineg = -32768m, ineg32769 = -32769m;
            W("i_32767", (short)i32767);
            try { W("i_32768", (short)i32768); } catch (Exception e) { W("i_32768", e.GetType().Name); }
            W("i_n32768", (short)ineg);
            try { W("i_n32769", (short)ineg32769); } catch (Exception e) { W("i_n32769", e.GetType().Name); }

            Console.WriteLine("=== explicit decimal -> ushort ===");
            decimal u65535 = 65535m, u65536 = 65536m;
            W("u_65535", (ushort)u65535);
            try { W("u_65536", (ushort)u65536); } catch (Exception e) { W("u_65536", e.GetType().Name); }
            decimal uneg = -1m;
            try { W("u_neg1", (ushort)uneg); } catch (Exception e) { W("u_neg1", e.GetType().Name); }

            Console.WriteLine("=== explicit decimal -> char ===");
            decimal c65 = 65m, c65535 = 65535m, c65536 = 65536m, cfrac = 65.9m;
            W("c_65", (int)(char)c65);
            W("c_65535", (int)(char)c65535);
            try { W("c_65536", (int)(char)c65536); } catch (Exception e) { W("c_65536", e.GetType().Name); }
            W("c_frac", (int)(char)cfrac);

            Console.WriteLine("=== implicit byte/sbyte/short/ushort/char -> decimal ===");
            byte srcB = 200;
            sbyte srcS = -50;
            short srcI = -1234;
            ushort srcU = 40000;
            char srcC = 'Z';
            decimal dB = srcB, dS = srcS, dI = srcI, dU = srcU, dC = srcC;
            W("imp_b", dB);
            W("imp_s", dS);
            W("imp_i", dI);
            W("imp_u", dU);
            W("imp_c", (int)dC);
            W("imp_b_eq", dB == 200m);
            W("imp_s_eq", dS == -50m);
            W("imp_c_eq", dC == 90m);
        }
    }
}
