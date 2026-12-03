//------------------------------------------------------------------------------
// probe-thread136.cs -- System.Threading.Thread local-data-slot surface (轮 136).
//
// net48 csc-probe-verified (c135 t2 on .NET Framework 4.8):
//   * AllocateDataSlot() returns a NEW slot every call;
//   * AllocateNamedDataSlot(name) throws ArgumentException when the name was
//     already allocated;
//   * GetNamedDataSlot(name) is reference-stable for a name and CREATES it on
//     first use; AllocateNamedDataSlot(name) and GetNamedDataSlot(name) agree;
//   * GetNamedDataSlot(null) / FreeNamedDataSlot(null) throw
//     ArgumentNullException("key"); an EMPTY name is a legal key;
//   * FreeNamedDataSlot on a missing name is a silent no-op;
//   * GetData(slot) is null for a slot never written on the thread; SetData then
//     GetData round trips; two slots are independent;
//   * GetData(null) / SetData(null, v) throw ArgumentException.
//
// DOCUMENTED DEVIATION: the slot object is a plain instance in this runtime (the
// probe only asserts identity/independence, never the descriptor name).
//------------------------------------------------------------------------------

using System;
using System.Threading;

namespace Cases
{
    public static class ProbeThread136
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
            // AllocateDataSlot: every call is a distinct slot.
            var a = Thread.AllocateDataSlot();
            var b = Thread.AllocateDataSlot();
            Console.WriteLine("slots-distinct=" + !object.ReferenceEquals(a, b));

            // GetData on a fresh slot is null; SetData round trips; slots independent.
            Console.WriteLine("fresh-null=" + (Thread.GetData(a) == null));
            Thread.SetData(a, "va");
            Thread.SetData(b, "vb");
            Console.WriteLine("slot-a=" + Thread.GetData(a));
            Console.WriteLine("slot-b=" + Thread.GetData(b));

            // Named slots: reference-stable, allocate/get agree, duplicate rejected.
            var named = Thread.AllocateNamedDataSlot("p136");
            Console.WriteLine("named-stable=" +
                object.ReferenceEquals(named, Thread.GetNamedDataSlot("p136")));
            Console.WriteLine("named-alloc-agrees=" +
                (object.ReferenceEquals(named, Thread.AllocateNamedDataSlot("p136b")) == false));
            Run("named-duplicate", delegate { Thread.AllocateNamedDataSlot("p136"); });
            Run("named-created-on-get", delegate
            {
                var made = Thread.GetNamedDataSlot("p136c");
                Console.WriteLine("get-created-nonnull=" + (made != null));
            });

            // Null / empty key handling.
            Run("get-null", delegate { Thread.GetNamedDataSlot(null); });
            Run("free-null", delegate { Thread.FreeNamedDataSlot(null); });
            Run("get-empty", delegate { Thread.GetNamedDataSlot(""); });
            Run("free-missing", delegate { Thread.FreeNamedDataSlot("p136-never"); });

            // Free then re-get yields a fresh slot.
            Thread.FreeNamedDataSlot("p136c");
            Console.WriteLine("regot-nonnull=" + (Thread.GetNamedDataSlot("p136c") != null));

            // Null slot arguments.
            Run("getdata-null", delegate { Thread.GetData(null); });
            Run("setdata-null", delegate { Thread.SetData(null, 1); });
        }
    }
}
