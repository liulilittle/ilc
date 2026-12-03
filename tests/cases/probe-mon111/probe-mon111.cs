using System;
using System.Threading;

namespace Cases
{
    // probe-mon111 (轮 111): the Monitor.IsEntered / TryEnter(TimeSpan,
    // ref bool) / Wait(TimeSpan, bool) surface. net48 oracle semantics
    // (measured on v4.0.30319):
    //   IsEntered(obj) -- true when the CALLING thread owns the monitor (any
    //     recursion depth); false when free or owned by another thread;
    //     null -> ArgumentNullException.
    //   TryEnter(obj, TimeSpan, ref bool) -- the flag is written with the
    //     acquire result; an already-true flag throws ArgumentException
    //     BEFORE the null/timeout checks; a TimeSpan outside
    //     [-1ms, int.MaxValue] throws ArgumentOutOfRangeException ("timeout").
    //   Wait(obj, TimeSpan, bool) -- same tick conversion as Wait(TimeSpan);
    //     exitContext is an exact no-op (no sync contexts are modeled);
    //     false on timeout, true when pulsed; requires ownership else
    //     SynchronizationLockException.
    // Every line is deterministic: thread timing is bounded by generous
    // margins (the contended case uses a 20ms budget against a 400ms hold,
    // the waited case a 2000ms budget against the same hold).
    public static class ProbeMon111
    {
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
            // IsEntered
            object o = new object();
            Line("is0", Monitor.IsEntered(o));
            Monitor.Enter(o);
            Line("is1", Monitor.IsEntered(o));
            Monitor.Enter(o);
            Monitor.Enter(o);
            Line("is3", Monitor.IsEntered(o));
            Monitor.Exit(o);
            Monitor.Exit(o);
            Monitor.Exit(o);
            Line("is0b", Monitor.IsEntered(o));
            Line("isNull", CatchName(() => Monitor.IsEntered(null)));

            // 另一线程持有同一监视器时，当前线程 IsEntered 必须为 false
            // （变异 A 覆盖面：仅当实现比较 ownerThreadId 时才能区分）。
            object shared = new object();
            Thread owner = new Thread(() => { Monitor.Enter(shared); Thread.Sleep(400); Monitor.Exit(shared); });
            owner.Start();
            Thread.Sleep(100);
            Line("isOtherThread", Monitor.IsEntered(shared));
            owner.Join();
            Line("isAfterOther", Monitor.IsEntered(shared));

            // TryEnter(obj, TimeSpan, ref bool)
            object k = new object();
            bool t1 = false;
            Monitor.TryEnter(k, TimeSpan.FromMilliseconds(50), ref t1);
            Line("tryTs1", t1);
            bool t2 = false;
            Monitor.TryEnter(k, TimeSpan.Zero, ref t2);
            Line("tryTsReentrant", t2);
            Monitor.Exit(k);
            bool t3 = false;
            Monitor.TryEnter(k, TimeSpan.Zero, ref t3);
            Line("tryTsReentrant2", t3);
            Monitor.Exit(k);
            Monitor.Exit(k);

            bool taken = true;
            Line("tryTsFlagTrue", CatchName(() => Monitor.TryEnter(new object(), TimeSpan.Zero, ref taken)));
            bool t5 = false;
            Line("tryTsNull", CatchName(() => Monitor.TryEnter(null, TimeSpan.Zero, ref t5)));
            bool t6 = true;
            Line("tryTsNullFlagTrue", CatchName(() => Monitor.TryEnter(null, TimeSpan.Zero, ref t6)));
            bool t7 = false;
            Monitor.TryEnter(new object(), TimeSpan.FromMilliseconds(-1), ref t7);
            Line("tryTsInfinite", t7);
            bool t8 = false;
            Line("tryTsNeg", CatchName(() => Monitor.TryEnter(new object(), TimeSpan.FromMilliseconds(-2), ref t8)));
            bool t9 = false;
            Line("tryTsUnder", CatchName(() => Monitor.TryEnter(new object(), TimeSpan.FromMilliseconds(-2147483649.0), ref t9)));
            bool t10 = false;
            Line("tryTsOver", CatchName(() => Monitor.TryEnter(new object(), TimeSpan.FromMilliseconds(2147483648.0), ref t10)));

            // 竞争：别的线程持有 400ms
            object j = new object();
            Thread holder = new Thread(() => { Monitor.Enter(j); Thread.Sleep(400); Monitor.Exit(j); });
            holder.Start();
            Thread.Sleep(100);
            bool c1 = false;
            Monitor.TryEnter(j, TimeSpan.FromMilliseconds(20), ref c1);
            Line("tryTsContended", c1);
            bool c2 = false;
            Monitor.TryEnter(j, TimeSpan.FromMilliseconds(2000), ref c2);
            Line("tryTsWaited", c2);
            Monitor.Exit(j);
            holder.Join();

            // Wait(obj, TimeSpan, bool)
            Line("waitUnowned", CatchName(() => Monitor.Wait(new object(), TimeSpan.Zero, false)));
            object w = new object();
            Monitor.Enter(w);
            Line("waitTs0", Monitor.Wait(w, TimeSpan.Zero, false));
            Line("waitTs1ms", Monitor.Wait(w, TimeSpan.FromMilliseconds(1), false));
            Line("waitTs0ctx", Monitor.Wait(w, TimeSpan.Zero, true));
            Line("waitTsNeg", CatchName(() => Monitor.Wait(w, TimeSpan.FromMilliseconds(-2), false)));
            Line("waitTsUnder", CatchName(() => Monitor.Wait(w, TimeSpan.FromMilliseconds(-2147483649.0), false)));
            Line("waitTsOver", CatchName(() => Monitor.Wait(w, TimeSpan.FromMilliseconds(2147483648.0), false)));
            Line("waitTsNull", CatchName(() => Monitor.Wait(null, TimeSpan.Zero, false)));
            Monitor.Exit(w);

            // 被 pulse 唤醒（exitContext=true）
            object p = new object();
            Thread pulser = new Thread(() => { Thread.Sleep(50); Monitor.Enter(p); Monitor.Pulse(p); Monitor.Exit(p); });
            Monitor.Enter(p);
            pulser.Start();
            Line("waitTsPulsed", Monitor.Wait(p, TimeSpan.FromMilliseconds(2000), true));
            Monitor.Exit(p);
            pulser.Join();
        }
    }
}
