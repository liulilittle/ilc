//------------------------------------------------------------------------------
// probe-thread135.cs -- System.Threading.Thread: the 21 members the
// core-publicapi gate reported unmapped (轮 135).
//
// net48 csc-probe-verified (c135 t1/t2/t3/t4/t6 on .NET Framework 4.8):
//   * Abort()/Abort(object) never throws on NEW / RUNNING / FINISHED threads;
//   * Suspend() on a NEW or FINISHED thread throws ThreadStateException;
//   * ResetAbort() with no abort request throws ThreadStateException;
//   * GetCompressedStack()/SetCompressedStack() always throw
//     InvalidOperationException;
//   * set_CurrentCulture(null) / set_CurrentUICulture(null) throw
//     ArgumentNullException("value");
//   * get_CurrentCulture / get_CurrentUICulture answer the OS locale when never
//     set (non-null, and the two agree);
//   * get_CurrentPrincipal is a per-thread reference, non-null by default, and
//     a set is visible to the getter (reference identity);
//   * get_ExecutionContext is null for a never-started thread;
//   * get_CurrentContext does not throw.
//
// DOCUMENTED DEVIATIONS (asserted only where the model can answer):
//   * get_CurrentContext answers null (no remoting layer);
//   * Suspend on a RUNNING thread is accepted but does not park it;
//   * a CultureInfo VALUE cannot be constructed here (the runtime has no
//     CultureInfo object model -- it is a name string), so only the null-check
//     and the never-set getters are asserted.
//------------------------------------------------------------------------------

using System;
using System.Threading;

namespace Cases
{
    public static class ProbeThread135
    {
        private static void Run(string name, Action action)
        {
            try
            {
                action();
                Console.WriteLine(name + "=OK");
            }
            catch (Exception e)
            {
                var ae = e as ArgumentException;
                Console.WriteLine(name + "=" + e.GetType().Name + "/" +
                    e.HResult.ToString("X8") +
                    (ae != null ? "/pn:" + (ae.ParamName ?? "<null>") : ""));
            }
        }

        public static void Main()
        {
            // Culture getters: never-set answers the OS locale (non-null, both agree).
            Console.WriteLine("culture-nonnull=" + (Thread.CurrentThread.CurrentCulture != null));
            Console.WriteLine("uiculture-nonnull=" + (Thread.CurrentThread.CurrentUICulture != null));
            Console.WriteLine("culture-agree=" +
                object.Equals(Thread.CurrentThread.CurrentCulture, Thread.CurrentThread.CurrentUICulture));

            // Culture setters: null is rejected with ParamName "value".
            Run("setculture-null", delegate { Thread.CurrentThread.CurrentCulture = null; });
            Run("setuiculture-null", delegate { Thread.CurrentThread.CurrentUICulture = null; });

            // Principal: per-thread reference, non-null by default.
            Console.WriteLine("principal-nonnull=" + (Thread.CurrentPrincipal != null));

            // Unstarted thread: Abort accepted, Suspend throws, ExecutionContext null.
            var unstarted = new Thread((ThreadStart)delegate { });
            Run("abort-new", delegate { unstarted.Abort(); });
            Run("suspend-new", delegate { unstarted.Suspend(); });
            Run("execctx-new", delegate
            {
                Console.WriteLine("ecn=" + (unstarted.ExecutionContext == null));
            });

            // Finished thread: Abort accepted, Suspend throws.
            var finished = new Thread((ThreadStart)delegate { });
            finished.Start();
            finished.Join();
            Run("abort-finished", delegate { finished.Abort(); });
            Run("suspend-finished", delegate { finished.Suspend(); });

            // Current thread: ResetAbort throws, compressed stack always throws.
            Run("resetabort", delegate { Thread.ResetAbort(); });
            Run("get-cs", delegate { Thread.CurrentThread.GetCompressedStack(); });
            Run("set-cs", delegate { Thread.CurrentThread.SetCompressedStack(null); });
        }
    }
}
