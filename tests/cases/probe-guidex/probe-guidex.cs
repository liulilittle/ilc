using System;

namespace Cases
{
    // probe-guidex (轮 111): the Guid ParseExact / TryParseExact / 4-arg ctor
    // surface. net48 oracle-semantic contract (measured on v4.0.30319):
    //   ParseExact(input, format) -- format is case-insensitive, must be one
    //   char; the body must match the format's decoration (D/N/B/P/X); the
    //   input is trimmed of char.IsWhiteSpace edges. null input or null format
    //   -> ArgumentNullException; any mismatch -> FormatException.
    //   TryParseExact(input, format, out Guid) -- false on every failure
    //   (never throws), out slot left as Guid.Empty on failure.
    //   new Guid(int, short, short, byte[8]) -- exactly 8 bytes, null ->
    //   ArgumentNullException, other length -> ArgumentException.
    // Only deterministic lines are printed (the GUID text itself is a fixed
    // constant parsed from a literal -- never a NewGuid value).
    public static class ProbeGuidEx
    {
        private const string D = "00112233-4455-6677-8899-aabbccddeeff";
        private const string N = "00112233445566778899aabbccddeeff";
        private const string B = "{00112233-4455-6677-8899-aabbccddeeff}";
        private const string P = "(00112233-4455-6677-8899-aabbccddeeff)";
        private const string X = "{0x00112233,0x4455,0x6677,{0x88,0x99,0xaa,0xbb,0xcc,0xdd,0xee,0xff}}";

        private static void Line(string name, object value)
        {
            Console.WriteLine(name + "=" + value);
        }

        private static string CatchName(Action a)
        {
            try
            {
                a();
                return "ok";
            }
            catch (Exception e)
            {
                return e.GetType().Name;
            }
        }

        public static void Main()
        {
            // 4-arg ctor
            Line("ctor8", new Guid(0x00112233, 0x4455, 0x6677, new byte[] { 0x88, 0x99, 0xaa, 0xbb, 0xcc, 0xdd, 0xee, 0xff }));
            Line("ctor8b", new Guid(0x11223344, 0x5566, 0x7788, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }));
            Line("ctor8null", CatchName(() => new Guid(1, 2, 3, null)));
            Line("ctor8len7", CatchName(() => new Guid(1, 2, 3, new byte[7])));
            Line("ctor8len9", CatchName(() => new Guid(1, 2, 3, new byte[9])));

            // ParseExact -- every format, both cases
            Line("peD", Guid.ParseExact(D, "D"));
            Line("ped", Guid.ParseExact(D, "d"));
            Line("peN", Guid.ParseExact(N, "N"));
            Line("pen", Guid.ParseExact(N, "n"));
            Line("peB", Guid.ParseExact(B, "B"));
            Line("peb", Guid.ParseExact(B, "b"));
            Line("peP", Guid.ParseExact(P, "P"));
            Line("pep", Guid.ParseExact(P, "p"));
            Line("peX", Guid.ParseExact(X, "X"));
            Line("pex", Guid.ParseExact(X, "x"));
            Line("peWs", Guid.ParseExact("  " + D + "  ", "D"));
            Line("peWsB", Guid.ParseExact("  {00112233-4455-6677-8899-aabbccddeeff}  ", "B"));

            // ParseExact failures
            Line("peEmpty", CatchName(() => Guid.ParseExact("", "D")));
            Line("peBad", CatchName(() => Guid.ParseExact("xyz", "D")));
            Line("peFmt2", CatchName(() => Guid.ParseExact(D, "DD")));
            Line("peFmtNull", CatchName(() => Guid.ParseExact(D, null)));
            Line("peInNull", CatchName(() => Guid.ParseExact(null, "D")));
            Line("peCross", CatchName(() => Guid.ParseExact(N, "D")));
            Line("peBraceCross", CatchName(() => Guid.ParseExact("{00112233-4455-6677-8899-aabbccddeeff}", "D")));
            Line("peInner", CatchName(() => Guid.ParseExact("{ 00112233-4455-6677-8899-aabbccddeeff}", "B")));
            Line("peNonHex", CatchName(() => Guid.ParseExact("00112233-4455-6677-8899-aabbccddeefg", "D")));
            Line("peNB", CatchName(() => Guid.ParseExact("{00112233445566778899aabbccddeeff}", "B")));

            // TryParseExact -- bool + out text
            Guid o;
            Line("tpeD", Guid.TryParseExact(D, "D", out o));
            Line("tpeDo", o.ToString());
            Guid o2;
            Line("tpeBad", Guid.TryParseExact("xyz", "D", out o2));
            Line("tpeBado", o2.ToString());
            Guid o3;
            Line("tpeNull", Guid.TryParseExact(null, "D", out o3));
            Line("tpeNullo", o3.ToString());
            Guid o4;
            Line("tpeNullFmt", Guid.TryParseExact(D, null, out o4));
            Line("tpeNullFmto", o4.ToString());
            Guid o5;
            Line("tpeX", Guid.TryParseExact(X, "X", out o5));
            Line("tpeXo", o5.ToString());
            Guid o6;
            Line("tpeEmpty", Guid.TryParseExact("", "D", out o6));
            Line("tpeEmptyo", o6.ToString());
        }
    }
}
