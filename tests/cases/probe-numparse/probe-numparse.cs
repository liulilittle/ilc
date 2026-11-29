using System;
using System.Globalization;

public static class Probe
{
    static void W(string k, string v) { Console.WriteLine(k + "=" + v); }

    static string Eby(Action a)
    {
        try { a(); return "none"; }
        catch (Exception e) { return e.GetType().Name; }
    }

    public static void Main()
    {
        IFormatProvider inv = CultureInfo.InvariantCulture;

        // Int16 Parse (string, NumberStyles, IFormatProvider)
        W("i16.p_plain", Eby(delegate { short.Parse("-1234", (NumberStyles)7, inv); }));
        W("i16.p_ws", Eby(delegate { short.Parse("  42  ", (NumberStyles)7, inv); }));
        W("i16.p_plus", Eby(delegate { short.Parse("+77", (NumberStyles)7, inv); }));
        W("i16.p_comma", Eby(delegate { short.Parse("1,000", (NumberStyles)7, inv); }));
        W("i16.p_hex", Eby(delegate { short.Parse("FF", (NumberStyles)512, inv); }));
        W("i16.p_hexneg", Eby(delegate { short.Parse("FFFF", (NumberStyles)512, inv); }));
        W("i16.p_bad", Eby(delegate { short.Parse("abc", (NumberStyles)7, inv); }));
        W("i16.p_over", Eby(delegate { short.Parse("99999", (NumberStyles)7, inv); }));
        W("i16.p_null", Eby(delegate { short.Parse(null, (NumberStyles)7, inv); }));
        // Int16 Parse (string, IFormatProvider)
        W("i16.p2_plain", Eby(delegate { short.Parse("-5", inv); }));
        W("i16.p2_comma", Eby(delegate { short.Parse("1,000", inv); }));
        W("i16.p2_hex", Eby(delegate { short.Parse("FF", inv); }));
        W("i16.p2_null", Eby(delegate { short.Parse(null, inv); }));
        // Int16 TryParse
        { short o = 0; W("i16.t_plain", (short.TryParse("-1234", out o) ? "ok:" : "fail:") + o); }
        { short o = 0; W("i16.t_bad", (short.TryParse("abc", out o) ? "ok:" : "fail:") + o); }
        { short o = 0; W("i16.t_over", (short.TryParse("99999", out o) ? "ok:" : "fail:") + o); }
        { short o = 0; W("i16.t_null", (short.TryParse(null, out o) ? "ok:" : "fail:") + o); }
        { short o = 0; W("i16.t4_plain", (short.TryParse("-1234", (NumberStyles)7, inv, out o) ? "ok:" : "fail:") + o); }
        { short o = 0; W("i16.t4_hex", (short.TryParse("FFFF", (NumberStyles)512, inv, out o) ? "ok:" : "fail:") + o); }

        // SByte
        W("sb.p_plain", Eby(delegate { sbyte.Parse("-120", (NumberStyles)7, inv); }));
        W("sb.p_over", Eby(delegate { sbyte.Parse("200", (NumberStyles)7, inv); }));
        { sbyte o = 0; W("sb.t_plain", (sbyte.TryParse("-120", out o) ? "ok:" : "fail:") + o); }
        { sbyte o = 0; W("sb.t_over", (sbyte.TryParse("200", out o) ? "ok:" : "fail:") + o); }
        { sbyte o = 0; W("sb.t_hex", (sbyte.TryParse("FF", (NumberStyles)512, inv, out o) ? "ok:" : "fail:") + o); }

        // UInt16
        W("u16.p_plain", Eby(delegate { ushort.Parse("65535", (NumberStyles)7, inv); }));
        W("u16.p_neg", Eby(delegate { ushort.Parse("-1", (NumberStyles)7, inv); }));
        W("u16.p_hex", Eby(delegate { ushort.Parse("FFFF", (NumberStyles)512, inv); }));
        { ushort o = 0; W("u16.t_plain", (ushort.TryParse("65535", out o) ? "ok:" : "fail:") + o); }
        { ushort o = 0; W("u16.t_neg", (ushort.TryParse("-1", out o) ? "ok:" : "fail:") + o); }
        { ushort o = 0; W("u16.t_hex", (ushort.TryParse("FFFF", (NumberStyles)512, inv, out o) ? "ok:" : "fail:") + o); }

        // UInt32
        W("u32.p_plain", Eby(delegate { uint.Parse("4294967295", (NumberStyles)7, inv); }));
        W("u32.p_neg", Eby(delegate { uint.Parse("-1", (NumberStyles)7, inv); }));
        { uint o = 0; W("u32.t_plain", (uint.TryParse("4294967295", out o) ? "ok:" : "fail:") + o); }
        { uint o = 0; W("u32.t_neg", (uint.TryParse("-1", out o) ? "ok:" : "fail:") + o); }

        // UInt64
        W("u64.p_plain", Eby(delegate { ulong.Parse("18446744073709551615", (NumberStyles)7, inv); }));
        W("u64.p_neg", Eby(delegate { ulong.Parse("-1", (NumberStyles)7, inv); }));
        W("u64.p_over", Eby(delegate { ulong.Parse("18446744073709551616", (NumberStyles)7, inv); }));
        { ulong o = 0; W("u64.t_plain", (ulong.TryParse("18446744073709551615", out o) ? "ok:" : "fail:") + o); }
        { ulong o = 0; W("u64.t_over", (ulong.TryParse("18446744073709551616", out o) ? "ok:" : "fail:") + o); }

        // Byte
        W("b.p_plain", Eby(delegate { byte.Parse("255", (NumberStyles)7, inv); }));
        W("b.p_over", Eby(delegate { byte.Parse("256", (NumberStyles)7, inv); }));
        W("b.p_neg", Eby(delegate { byte.Parse("-1", (NumberStyles)7, inv); }));
        W("b.p_hex", Eby(delegate { byte.Parse("FF", (NumberStyles)512, inv); }));
        { byte o = 0; W("b.t_plain", (byte.TryParse("255", out o) ? "ok:" : "fail:") + o); }
        { byte o = 0; W("b.t_over", (byte.TryParse("256", out o) ? "ok:" : "fail:") + o); }
        { byte o = 0; W("b.t_neg", (byte.TryParse("-1", out o) ? "ok:" : "fail:") + o); }
        { byte o = 0; W("b.t_hex", (byte.TryParse("FF", (NumberStyles)512, inv, out o) ? "ok:" : "fail:") + o); }

        // Int32 / Int64
        W("i32.p_styles", Eby(delegate { int.Parse("-1234", (NumberStyles)7, inv); }));
        W("i32.p_hex", Eby(delegate { int.Parse("FFFFFFFF", (NumberStyles)512, inv); }));
        W("i32.p2", Eby(delegate { int.Parse("-5", inv); }));
        { int o = 0; W("i32.t4", (int.TryParse("-1234", (NumberStyles)7, inv, out o) ? "ok:" : "fail:") + o); }
        W("i64.p_styles", Eby(delegate { long.Parse("-9000000000000", (NumberStyles)7, inv); }));
        W("i64.p2", Eby(delegate { long.Parse("-5", inv); }));
        { long o = 0; W("i64.t4", (long.TryParse("-9000000000000", (NumberStyles)7, inv, out o) ? "ok:" : "fail:") + o); }

        // GetTypeCode (INSTANCE form -- the IConvertible implementation each
        // primitive carries; the static Type.GetTypeCode(Type) overload is a
        // separate slice).
        W("tc.sbyte", ((int)((IConvertible)(sbyte)0).GetTypeCode()).ToString());
        W("tc.byte", ((int)((IConvertible)(byte)0).GetTypeCode()).ToString());
        W("tc.i16", ((int)((IConvertible)(short)0).GetTypeCode()).ToString());
        W("tc.u16", ((int)((IConvertible)(ushort)0).GetTypeCode()).ToString());
        W("tc.i32", ((int)((IConvertible)(int)0).GetTypeCode()).ToString());
        W("tc.u32", ((int)((IConvertible)(uint)0).GetTypeCode()).ToString());
        W("tc.i64", ((int)((IConvertible)(long)0).GetTypeCode()).ToString());
        W("tc.u64", ((int)((IConvertible)(ulong)0).GetTypeCode()).ToString());
        W("tc.single", ((int)((IConvertible)(float)0).GetTypeCode()).ToString());
        W("tc.double", ((int)((IConvertible)(double)0).GetTypeCode()).ToString());
        W("tc.bool", ((int)((IConvertible)(bool)false).GetTypeCode()).ToString());
        W("tc.char", ((int)((IConvertible)(char)65).GetTypeCode()).ToString());
        W("tc.string", ((int)((IConvertible)(string)"x").GetTypeCode()).ToString());
        W("tc.object", ((int)((IConvertible)(object)5).GetTypeCode()).ToString());
        // Convert.GetTypeCode(int) only: the string/null object shapes need
        // the runtime box->TypeCode dispatch (icall_object_get_type_code on a
        // String/NullReference carrier), registered as a follow-up slice.
        W("tc.convert_int", ((int)Convert.GetTypeCode(5)).ToString());

        // Double/Single comparison operators: Roslyn folds the literal /
        // local cases to IL constants and the runtime StackFold folds the
        // variable cases, so no op_* arm is reached from this source shape.
        // Registered as a follow-up slice (needs a fold-resistant source or a
        // StackFold change). The 12 arms are wired for the non-folded shape.

    }
}
