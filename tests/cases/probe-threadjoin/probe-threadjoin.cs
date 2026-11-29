using System;
using System.Threading;

namespace Cases
{
    public static class Prog
    {
        static int s_worker = 0;

        static void Worker()
        {
            s_worker = 42;
        }

        // Join(TimeSpan) on a RUNNING thread with a generous timeout: returns
        // true and the worker's write is visible.
        static string JoinTsRunning()
        {
            s_worker = 0;
            Thread t = new Thread(new ThreadStart(Worker));
            t.Start();
            bool ok = t.Join(TimeSpan.FromMilliseconds(5000));
            return "ok=" + ok + " worker=" + s_worker;
        }

        // Join(TimeSpan.Zero) on an ALREADY-FINISHED thread: net48 returns true
        // (the thread is terminated, so the zero timeout is satisfied).
        static string JoinTsZeroFinished()
        {
            s_worker = 0;
            Thread t = new Thread(new ThreadStart(Worker));
            t.Start();
            t.Join();
            bool ok = t.Join(TimeSpan.Zero);
            return "ok=" + ok + " worker=" + s_worker;
        }

        // Join(Timeout.Infinite) waits forever: on a short-lived worker it
        // returns true once the worker finishes.
        static string JoinTsInfinite()
        {
            s_worker = 0;
            Thread t = new Thread(new ThreadStart(Worker));
            t.Start();
            bool ok = t.Join(new TimeSpan(-10000));
            return "ok=" + ok + " worker=" + s_worker;
        }

        // Join(TimeSpan) on a thread that OUTLIVES the timeout: returns false
        // while the worker is still running (the timeout is 1ms).
        static string JoinTsTimeout()
        {
            s_worker = 0;
            Thread t = new Thread(new ThreadStart(delegate { Thread.Sleep(300); s_worker = 7; }));
            t.Start();
            bool ok = t.Join(TimeSpan.FromMilliseconds(1));
            string r = "ok=" + ok;
            t.Join();
            return r + " worker=" + s_worker;
        }

        // Join(TimeSpan) on a NEVER-STARTED thread: net48 throws
        // ThreadStateException (joining an unstarted thread is invalid).
        static string JoinTsUnstarted()
        {
            Thread t = new Thread(new ThreadStart(Worker));
            try
            {
                t.Join(TimeSpan.FromMilliseconds(10));
                return "no-throw";
            }
            catch (ThreadStateException)
            {
                return "threadstate";
            }
            catch (Exception e)
            {
                return "other:" + e.GetType().Name;
            }
        }

        // Join(TimeSpan) with an out-of-int32-milliseconds range: net48 throws
        // ArgumentOutOfRangeException.
        static string JoinTsOutOfRange()
        {
            Thread t = new Thread(new ThreadStart(Worker));
            try
            {
                t.Join(TimeSpan.FromMilliseconds(3000000000.0));
                return "no-throw";
            }
            catch (ArgumentOutOfRangeException)
            {
                return "argoutofrange";
            }
            catch (Exception e)
            {
                return "other:" + e.GetType().Name;
            }
        }

        public static void Main()
        {
            Console.WriteLine("-- shard threadjoin start --");
            Console.WriteLine("join.ts.running   " + JoinTsRunning());
            Console.WriteLine("join.ts.zero.fin  " + JoinTsZeroFinished());
            Console.WriteLine("join.ts.infinite  " + JoinTsInfinite());
            Console.WriteLine("join.ts.timeout   " + JoinTsTimeout());
            Console.WriteLine("join.ts.unstarted " + JoinTsUnstarted());
            Console.WriteLine("join.ts.outofrange " + JoinTsOutOfRange());
            Console.WriteLine("-- shard threadjoin end --");
        }
    }
}
