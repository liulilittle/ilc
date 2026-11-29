//------------------------------------------------------------------------------
// probe-tsrem.cs -- System.TimeSpan remainder surface (轮 98):
// Parse(string, IFormatProvider) / TryParse(string, IFormatProvider, out),
// ParseExact / TryParseExact (the invariant "c" and "g" formats, single and
// format-array), and op_UnaryPlus -- byte-exact vs the net48 oracle.
//
// net48 oracle facts (see docs/audit/timespan-remainder.md):
//   * Parse and ParseExact("c") share the grammar; ParseExact("g") is the
//     SHORT form with NO days-with-time prefix ("1.02:03:04" -> FormatException,
//     "02:03" -> 02:03:00).
//   * Only "c" / "g" are accepted; "F"/"G"/"d"/"h"/custom all FormatException.
//   * TryParse/TryParseExact are the no-throw twins (false on a bad input).
//   * op_UnaryPlus is the identity.
//------------------------------------------------------------------------------
using System;
using System.Globalization;

namespace Cases
{
    public static class ProbeTsRem
    {
        private static void W(string k, object v) { Console.WriteLine(k + "=" + v); }

        public static void Main()
        {
            Console.WriteLine("=== Parse(string, IFormatProvider) ===");
            W("p_c", TimeSpan.Parse("1.02:03:04.5", CultureInfo.InvariantCulture));
            W("p_hm", TimeSpan.Parse("02:03", CultureInfo.InvariantCulture));
            W("p_days", TimeSpan.Parse("3", CultureInfo.InvariantCulture));
            W("p_neg", TimeSpan.Parse("-1.02:03:04", CultureInfo.InvariantCulture));
            try { W("p_bad", TimeSpan.Parse("xx", CultureInfo.InvariantCulture)); }
            catch (Exception e) { W("p_bad", e.GetType().Name); }

            Console.WriteLine("=== TryParse(string, IFormatProvider, out) ===");
            TimeSpan v1;
            W("tp_ok", TimeSpan.TryParse("1.02:03:04.5", CultureInfo.InvariantCulture, out v1));
            W("tp_ok_v", v1);
            TimeSpan v2;
            W("tp_bad", TimeSpan.TryParse("xx", CultureInfo.InvariantCulture, out v2));
            W("tp_bad_v", v2);

            Console.WriteLine("=== ParseExact ===");
            W("pe_c", TimeSpan.ParseExact("1.02:03:04.5", "c", CultureInfo.InvariantCulture));
            W("pe_c_hm", TimeSpan.ParseExact("02:03", "c", CultureInfo.InvariantCulture));
            W("pe_g_hm", TimeSpan.ParseExact("02:03", "g", CultureInfo.InvariantCulture));
            W("pe_g_hms", TimeSpan.ParseExact("02:03:04", "g", CultureInfo.InvariantCulture));
            W("pe_g_days", TimeSpan.ParseExact("3", "g", CultureInfo.InvariantCulture));
            W("pe_g_neg", TimeSpan.ParseExact("-02:03:04", "g", CultureInfo.InvariantCulture));
            W("pe_g_frac", TimeSpan.ParseExact("12:34:56.789", "g", CultureInfo.InvariantCulture));
            try { W("pe_g_daysprefix", TimeSpan.ParseExact("1.02:03:04", "g", CultureInfo.InvariantCulture)); }
            catch (Exception e) { W("pe_g_daysprefix", e.GetType().Name); }
            try { W("pe_F", TimeSpan.ParseExact("1.02:03:04.5", "F", CultureInfo.InvariantCulture)); }
            catch (Exception e) { W("pe_F", e.GetType().Name); }
            try { W("pe_G", TimeSpan.ParseExact("1.02:03:04.5", "G", CultureInfo.InvariantCulture)); }
            catch (Exception e) { W("pe_G", e.GetType().Name); }
            try { W("pe_d", TimeSpan.ParseExact("1.02:03:04.5", "d", CultureInfo.InvariantCulture)); }
            catch (Exception e) { W("pe_d", e.GetType().Name); }
            try { W("pe_hhmm", TimeSpan.ParseExact("02:03:04", "hh\\:mm", CultureInfo.InvariantCulture)); }
            catch (Exception e) { W("pe_hhmm", e.GetType().Name); }

            Console.WriteLine("=== ParseExact(styles) ===");
            W("pe_s_none", TimeSpan.ParseExact("1.02:03:04", "c", CultureInfo.InvariantCulture, TimeSpanStyles.None));
            W("pe_s_an", TimeSpan.ParseExact("1.02:03:04", "c", CultureInfo.InvariantCulture, TimeSpanStyles.AssumeNegative));

            Console.WriteLine("=== ParseExact(format[]) ===");
            string[] both = { "c", "g" };
            W("pe_m_both", TimeSpan.ParseExact("1.02:03:04", both, CultureInfo.InvariantCulture));
            string[] gOnly = { "g" };
            W("pe_m_g", TimeSpan.ParseExact("02:03:04", gOnly, CultureInfo.InvariantCulture));
            string[] badFirst = { "F", "c" };
            W("pe_m_skip", TimeSpan.ParseExact("1.02:03:04", badFirst, CultureInfo.InvariantCulture));
            string[] none = { "F" };
            try { W("pe_m_none", TimeSpan.ParseExact("1.02:03:04", none, CultureInfo.InvariantCulture)); }
            catch (Exception e) { W("pe_m_none", e.GetType().Name); }

            Console.WriteLine("=== TryParseExact ===");
            TimeSpan t1;
            W("tpe_ok", TimeSpan.TryParseExact("1.02:03:04.5", "c", CultureInfo.InvariantCulture, out t1));
            W("tpe_ok_v", t1);
            TimeSpan t2;
            W("tpe_bad", TimeSpan.TryParseExact("xx", "c", CultureInfo.InvariantCulture, out t2));
            W("tpe_bad_v", t2);
            TimeSpan t3;
            W("tpe_g_ok", TimeSpan.TryParseExact("02:03:04", "g", CultureInfo.InvariantCulture, out t3));
            W("tpe_g_ok_v", t3);
            TimeSpan t4;
            W("tpe_styles", TimeSpan.TryParseExact("1.02:03:04", "c", CultureInfo.InvariantCulture, TimeSpanStyles.None, out t4));
            W("tpe_styles_v", t4);
            TimeSpan t5;
            W("tpe_multi", TimeSpan.TryParseExact("1.02:03:04", both, CultureInfo.InvariantCulture, out t5));
            W("tpe_multi_v", t5);
            TimeSpan t6;
            W("tpe_multi_styles", TimeSpan.TryParseExact("1.02:03:04", both, CultureInfo.InvariantCulture, TimeSpanStyles.None, out t6));
            W("tpe_multi_styles_v", t6);

            Console.WriteLine("=== op_UnaryPlus ===");
            TimeSpan up = TimeSpan.FromSeconds(5);
            W("uplus", +up);
            TimeSpan upNeg = TimeSpan.FromSeconds(-5);
            W("uplus_neg", +upNeg);
            TimeSpan upZero = TimeSpan.Zero;
            W("uplus_zero", +upZero);
            W("uplus_eq", +(TimeSpan.FromSeconds(5)) == TimeSpan.FromSeconds(5));
        }
    }
}
