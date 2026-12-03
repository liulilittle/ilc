//------------------------------------------------------------------------------
// probe-str128.cs -- String.GetEnumerator / System.CharEnumerator (轮 128).
//
// net48 csc-probe-verified semantics:
//   * MoveNext advances; the FIRST MoveNext moves to index 0.
//   * get_Current BEFORE the first MoveNext throws InvalidOperationException.
//   * get_Current after MoveNext returns the char16_t at the cursor.
//   * get_Current AFTER exhaustion (MoveNext returned false) throws
//     InvalidOperationException.
//   * Reset rewinds (get_Current right after Reset throws; MoveNext then
//     returns the first char).
//   * GetEnumerator on a null string throws NullReferenceException.
//   * An empty string: the first MoveNext returns false.
//------------------------------------------------------------------------------

using System;

namespace Cases
{
    public static class ProbeStr128
    {
        public static void Main()
        {
            string s = "abc";
            var e = s.GetEnumerator();
            Console.WriteLine("type=" + e.GetType().FullName);

            try { Console.WriteLine("cur_before=[" + e.Current + "]"); }
            catch (Exception ex) { Console.WriteLine("cur_before_exc=" + ex.GetType().Name); }

            Console.WriteLine("mn1=" + e.MoveNext());
            Console.WriteLine("cur1=[" + e.Current + "]");
            Console.WriteLine("mn2=" + e.MoveNext());
            Console.WriteLine("cur2=[" + e.Current + "]");
            Console.WriteLine("mn3=" + e.MoveNext());
            Console.WriteLine("cur3=[" + e.Current + "]");
            Console.WriteLine("mn4=" + e.MoveNext());
            try { Console.WriteLine("cur_after=[" + e.Current + "]"); }
            catch (Exception ex) { Console.WriteLine("cur_after_exc=" + ex.GetType().Name); }

            e.Reset();
            try { Console.WriteLine("cur_reset=[" + e.Current + "]"); }
            catch (Exception ex) { Console.WriteLine("cur_reset_exc=" + ex.GetType().Name); }
            Console.WriteLine("mn_reset=" + e.MoveNext());
            Console.WriteLine("cur_reset2=[" + e.Current + "]");

            string empty = "";
            var ee = empty.GetEnumerator();
            Console.WriteLine("empty_mn=" + ee.MoveNext());
            try { Console.WriteLine("empty_cur=[" + ee.Current + "]"); }
            catch (Exception ex) { Console.WriteLine("empty_cur_exc=" + ex.GetType().Name); }

            try { string null_s = null; var en = null_s.GetEnumerator(); Console.WriteLine("null_ok"); }
            catch (Exception ex) { Console.WriteLine("null_exc=" + ex.GetType().Name); }

            string u = "a\uD83D\uDE00b";
            var ue = u.GetEnumerator();
            while (ue.MoveNext())
                Console.WriteLine("u_cur=" + ((int)ue.Current).ToString("X4"));
        }
    }
}
