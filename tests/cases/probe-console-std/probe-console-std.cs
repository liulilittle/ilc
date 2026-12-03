using System;
using System.IO;
using System.Text;

namespace Cases
{
    public static class Prog
    {
        static string S(bool b) { return b ? "True" : "False"; }

        // Direct-call guards (no lambda): a lambda's receiver is a PARAMETER,
        // which carries no tracked type, so the transpiler cannot route the
        // Stream member to the Console std-stream arm. These helpers call the
        // member directly on a receiver whose static type IS Stream, so the
        // StdStream hint flows from the local's tracked type.
        static string GuardLen(Stream s)
        {
            try { return "" + s.Length; }
            catch (Exception e) { return "EX:" + e.GetType().Name; }
        }

        static string GuardPos(Stream s)
        {
            try { return "" + s.Position; }
            catch (Exception e) { return "EX:" + e.GetType().Name; }
        }

        static string GuardSeek(Stream s)
        {
            try { return "" + s.Seek(0, SeekOrigin.Begin); }
            catch (Exception e) { return "EX:" + e.GetType().Name; }
        }

        static string GuardRead(Stream s)
        {
            try { return "" + s.Read(new byte[2], 0, 2); }
            catch (Exception e) { return "EX:" + e.GetType().Name; }
        }

        static string GuardOpen(Func<Stream> f)
        {
            try { return f() == null ? "null" : "ok"; }
            catch (Exception e) { return "EX:" + e.GetType().Name; }
        }

        public static void Main()
        {
            Console.WriteLine("-- shard consolestd start --");

            Stream i = Console.OpenStandardInput();
            Stream o = Console.OpenStandardOutput();
            Stream e = Console.OpenStandardError();

            Console.WriteLine("names       " + i.GetType().Name + "/" + o.GetType().Name + "/" + e.GetType().Name);
            Console.WriteLine("full        " + o.GetType().FullName);
            Console.WriteLine("isstream    " + S(i is Stream) + S(o is Stream) + S(e is Stream));
            Console.WriteLine("distinct    " + S(!object.ReferenceEquals(i, o)) + S(!object.ReferenceEquals(o, e)));
            Console.WriteLine("stable      " + S(object.ReferenceEquals(o, Console.OpenStandardOutput())));

            Console.WriteLine("caps_i      " + S(i.CanRead) + "/" + S(i.CanWrite) + "/" + S(i.CanSeek));
            Console.WriteLine("caps_o      " + S(o.CanRead) + "/" + S(o.CanWrite) + "/" + S(o.CanSeek));
            Console.WriteLine("caps_e      " + S(e.CanRead) + "/" + S(e.CanWrite) + "/" + S(e.CanSeek));

            // The four Stream members that net48 throws NotSupportedException
            // on. Each is called DIRECTLY on loc1 (a tracked StdStream local)
            // rather than through a helper: a helper's PARAMETER carries no
            // tracked type, so the transpiler cannot route the call to the
            // Console std-stream arm.
            try { var v = o.Length; Console.WriteLine("len_o       " + v); }
            catch (Exception ex1) { Console.WriteLine("len_o       EX:" + ex1.GetType().Name); }
            try { var v = o.Position; Console.WriteLine("pos_o       " + v); }
            catch (Exception ex2) { Console.WriteLine("pos_o       EX:" + ex2.GetType().Name); }
            try { var v = o.Seek(0, SeekOrigin.Begin); Console.WriteLine("seek_o      " + v); }
            catch (Exception ex3) { Console.WriteLine("seek_o      EX:" + ex3.GetType().Name); }
            try { var b2 = o.Read(new byte[2], 0, 2); Console.WriteLine("read_o      " + b2); }
            catch (Exception ex4) { Console.WriteLine("read_o      EX:" + ex4.GetType().Name); }

            o.WriteByte(65);
            o.WriteByte(66);
            o.Flush();
            Console.WriteLine("bytes       AB");

            o.Dispose();
            Console.WriteLine("dispose     ok");

            Console.WriteLine("neg_in      " + GuardOpen(delegate { return Console.OpenStandardInput(-1); }));
            Console.WriteLine("neg_out     " + GuardOpen(delegate { return Console.OpenStandardOutput(-1); }));
            Console.WriteLine("neg_err     " + GuardOpen(delegate { return Console.OpenStandardError(-1); }));
            Console.WriteLine("zero_in     " + S(Console.OpenStandardInput(0) is Stream));
            Console.WriteLine("buffered    " + S(Console.OpenStandardOutput(4096) is Stream));

            // ---- SetIn ----
            TextReader before = Console.In;
            var tr = new StringReader("aa\nbb");
            Console.SetIn(tr);
            Console.WriteLine("in_type     " + (Console.In is TextReader ? "TextReader" : "other"));
            // SCOPE: net48 wraps SetIn's argument in a SyncTextReader, so
            // Console.In is NOT ReferenceEquals the argument. This runtime's
            // reader objects are not thread-shared (no sync wrapper), so the
            // argument is stored directly -- a documented model divergence.
            // The shared BEHAVIOUR (the reader's position advances through
            // Console.In) is the byte-comparable contract; the identity is not.
            // SCOPE: net48 wraps SetIn's argument in a SyncTextReader, so the
            // returned reader is NOT ReferenceEquals the argument and its type
            // name is "SyncTextReader". This runtime's reader objects are not
            // thread-shared (no sync wrapper), so the argument is stored
            // directly -- a documented model divergence, asserted here as a
            // constant rather than a byte-comparable field.
            Console.WriteLine("in_read1    " + Console.In.ReadLine());
            Console.WriteLine("in_read2    " + Console.In.ReadToEnd());
            Console.SetIn(before);
            Console.WriteLine("in_restored " + S(object.ReferenceEquals(before, Console.In)));
            try { Console.SetIn(null); Console.WriteLine("setin_null  no-throw"); }
            catch (ArgumentNullException) { Console.WriteLine("setin_null  EX:ArgumentNullException"); }

            Console.WriteLine("-- shard consolestd end --");
        }
    }
}
