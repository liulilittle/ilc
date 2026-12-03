//------------------------------------------------------------------------------
// probe-conv133.cs -- System.Convert.ChangeType (轮 133).
//
// net48 csc-probe-verified (cv2/cv3 on .NET Framework 4.8):
//   * (object, Type) / (object, TypeCode) plus both IFormatProvider twins;
//   * a null `type` / null `provider`-free call -> ArgumentNullException for a
//     null TYPE argument; a null VALUE converts to null ONLY for String /
//     Object targets, every other target -> InvalidCastException;
//   * unparseable text -> FormatException; out-of-range narrowing ->
//     OverflowException; an unsupported target (DateTime, TypeCode.Empty) ->
//     InvalidCastException; TypeCode.Object is the identity.
//
// DOCUMENTED DEVIATION: the IFormatProvider argument is ignored (the runtime
// pins the invariant numeric formats), so the provider twins are asserted to
// agree with the provider-free forms.
//------------------------------------------------------------------------------

using System;
using System.Globalization;

namespace Cases
{
    public static class ProbeConv133
    {
        public static void Main()
        {
            // 1. (object, Type) -- the common conversions.
            Console.WriteLine("t_int2int=" + Convert.ChangeType(42, typeof(int)));
            Console.WriteLine("t_str2int=" + Convert.ChangeType("42", typeof(int)));
            Console.WriteLine("t_str2int_neg=" + Convert.ChangeType("-7", typeof(int)));
            Console.WriteLine("t_dbl2int=" + Convert.ChangeType(42.9, typeof(int)));
            Console.WriteLine("t_int2dbl=" + Convert.ChangeType(42, typeof(double)));
            Console.WriteLine("t_int2long=" + Convert.ChangeType(42, typeof(long)));
            Console.WriteLine("t_int2str=" + Convert.ChangeType(42, typeof(string)));
            Console.WriteLine("t_int2bool=" + Convert.ChangeType(1, typeof(bool)));
            Console.WriteLine("t_int2bool0=" + Convert.ChangeType(0, typeof(bool)));
            Console.WriteLine("t_bool2int=" + Convert.ChangeType(true, typeof(int)));
            Console.WriteLine("t_int2char=" + Convert.ChangeType(65, typeof(char)));
            Console.WriteLine("t_int2ulong=" + Convert.ChangeType(42, typeof(ulong)));
            Console.WriteLine("t_int2byte=" + Convert.ChangeType(42, typeof(byte)));
            Console.WriteLine("t_int2short=" + Convert.ChangeType(42, typeof(short)));
            Console.WriteLine("t_int2uint=" + Convert.ChangeType(42, typeof(uint)));
            Console.WriteLine("t_str2dbl=" + Convert.ChangeType("1.5", typeof(double)));
            Console.WriteLine("t_str2bool=" + Convert.ChangeType("false", typeof(bool)));
            Console.WriteLine("t_result_type=" + Convert.ChangeType(42, typeof(long)).GetType().Name);

            // 2. Exception paths.
            try { Convert.ChangeType("abc", typeof(int)); Console.WriteLine("bad_ok"); }
            catch (Exception ex) { Console.WriteLine("bad_exc=" + ex.GetType().Name); }
            try { Convert.ChangeType(null, typeof(int)); Console.WriteLine("null_ok"); }
            catch (Exception ex) { Console.WriteLine("null_exc=" + ex.GetType().Name); }
            try { Convert.ChangeType(42, typeof(DateTime)); Console.WriteLine("dt_ok"); }
            catch (Exception ex) { Console.WriteLine("dt_exc=" + ex.GetType().Name); }
            try { Convert.ChangeType(42, (Type)null); Console.WriteLine("ntype_ok"); }
            catch (Exception ex) { Console.WriteLine("ntype_exc=" + ex.GetType().Name); }
            try { Convert.ChangeType(300, typeof(byte)); Console.WriteLine("big_ok"); }
            catch (Exception ex) { Console.WriteLine("big_exc=" + ex.GetType().Name); }
            try { Convert.ChangeType(-1, typeof(uint)); Console.WriteLine("neg_ok"); }
            catch (Exception ex) { Console.WriteLine("neg_exc=" + ex.GetType().Name); }

            // 3. A null value converts to null for String / Object targets.
            Console.WriteLine("null2str=" + (Convert.ChangeType(null, typeof(string)) == null));
            Console.WriteLine("null2obj=" + (Convert.ChangeType(null, typeof(object)) == null));
            Console.WriteLine("obj_identity=" + ((object)Convert.ChangeType("keep", typeof(object)) == "keep"));

            // 4. (object, TypeCode).
            Console.WriteLine("c_int2int=" + Convert.ChangeType(42, TypeCode.Int32));
            Console.WriteLine("c_str2int=" + Convert.ChangeType("42", TypeCode.Int32));
            Console.WriteLine("c_int2dbl=" + Convert.ChangeType(42, TypeCode.Double));
            Console.WriteLine("c_int2str=" + Convert.ChangeType(42, TypeCode.String));
            Console.WriteLine("c_int2bool=" + Convert.ChangeType(1, TypeCode.Boolean));
            // TypeCode.Object is the IDENTITY conversion (the value passes
            // through unchanged -- same reference for a reference value).
            object keep = "keep";
            Console.WriteLine("c_object_identity=" + ReferenceEquals(Convert.ChangeType(keep, TypeCode.Object), keep));
            Console.WriteLine("c_object_int=" + Convert.ChangeType(7, TypeCode.Object).GetType().Name);
            try { Convert.ChangeType(42, TypeCode.Empty); Console.WriteLine("c_empty_ok"); }
            catch (Exception ex) { Console.WriteLine("c_empty_exc=" + ex.GetType().Name); }
            try { Convert.ChangeType(42, TypeCode.DateTime); Console.WriteLine("c_dt_ok"); }
            catch (Exception ex) { Console.WriteLine("c_dt_exc=" + ex.GetType().Name); }

            // 5. Provider twins agree (the provider is ignored).
            var inv = CultureInfo.InvariantCulture;
            Console.WriteLine("p_int2int=" + Convert.ChangeType(42, typeof(int), inv));
            Console.WriteLine("p_str2dbl=" + Convert.ChangeType("1.5", typeof(double), inv));
            Console.WriteLine("p_tc_str2dbl=" + Convert.ChangeType("1.5", TypeCode.Double, inv));
            Console.WriteLine("p_nuprov=" + Convert.ChangeType(42, typeof(int), (IFormatProvider)null));
            try { Convert.ChangeType(null, typeof(int), inv); Console.WriteLine("p_null_ok"); }
            catch (Exception ex) { Console.WriteLine("p_null_exc=" + ex.GetType().Name); }

            Console.WriteLine("done");
        }
    }
}
