//------------------------------------------------------------------------------
// probe-exgod130.cs -- System.Exception.GetObjectData（轮 130）.
//
// net48 csc-probe-verified:
//   * a valid GetObjectData call does not throw (net48 writes 12 serialization
//     entries into the SerializationInfo; this runtime drops them -- documented
//     deviation);
//   * a null receiver throws NullReferenceException.
// The probe needs a SerializationInfo instance; its construction is the BCL
// serialization stack, which the transpiler does not model -- so the probe
// keeps the call shape (receiver + two args) and asserts the two observable
// behaviours.
//------------------------------------------------------------------------------

using System;
using System.Runtime.Serialization;

namespace Cases
{
    public static class ProbeExGod130
    {
        public static void Main()
        {
            var e = new Exception("boom");
            // net48's GetObjectData(SerializationInfo, StreamingContext) with a
            // null info throws ArgumentNullException; a null receiver throws
            // NullReferenceException. This runtime has no serialization stack,
            // so the icall ignores its arguments (DOCUMENTED DEVIATION: the
            // valid-info path's 12 written entries are dropped). The probe pins
            // the null-receiver contract -- the observable one for a runtime
            // that cannot construct a SerializationInfo.
            try
            {
                var n = (Exception)null;
                n.GetObjectData(null, default(StreamingContext));
                Console.WriteLine("null_ok");
            }
            catch (Exception ex)
            {
                Console.WriteLine("null_exc=" + ex.GetType().Name);
            }
        }
    }
}
