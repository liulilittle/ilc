using System;
using System.IO;
using System.Text;

namespace Cases
{
    public static class Prog
    {
        static string S(bool b) { return b ? "True" : "False"; }

        public static void Main()
        {
            string root = Path.Combine(Path.GetTempPath(), "probe-fileopen");
            if (Directory.Exists(root)) Directory.Delete(root, true);
            Directory.CreateDirectory(root);
            Console.WriteLine("-- shard fileopen start --");

            // ---- OpenRead / OpenWrite / Open(FileMode) ----
            string a = Path.Combine(root, "a.txt");
            File.WriteAllText(a, "hello");
            using (FileStream r = File.OpenRead(a))
            {
                Console.WriteLine("openread.canread   " + S(r.CanRead));
                Console.WriteLine("openread.canwrite  " + S(r.CanWrite == false));
            }
            using (FileStream w = File.OpenWrite(a))
            {
                Console.WriteLine("openwrite.canwrite " + S(w.CanWrite));
                Console.WriteLine("openwrite.canread  " + S(w.CanRead == false));
            }
            using (FileStream o = File.Open(a, FileMode.Open, FileAccess.ReadWrite))
            {
                Console.WriteLine("open.rw.canread    " + S(o.CanRead));
                Console.WriteLine("open.rw.canwrite   " + S(o.CanWrite));
                Console.WriteLine("open.rw.len        " + S(o.Length == 5));
            }
            Console.WriteLine("open.content       " + S(File.ReadAllText(a) == "hello"));

            // ---- Create / CreateText / AppendText / OpenText ----
            string b = Path.Combine(root, "b.txt");
            using (FileStream c = File.Create(b))
            {
                Console.WriteLine("create.canwrite    " + S(c.CanWrite));
                c.WriteByte((byte)'X');
            }
            Console.WriteLine("create.len         " + S(new FileInfo(b).Length == 1));

            using (StreamWriter ct = File.CreateText(b))
            {
                ct.Write("one");
            }
            Console.WriteLine("createtext.reset   " + S(File.ReadAllText(b) == "one"));

            using (StreamWriter at = File.AppendText(b))
            {
                at.Write("two");
            }
            Console.WriteLine("appendtext.append  " + S(File.ReadAllText(b) == "onetwo"));

            using (StreamReader ot = File.OpenText(b))
            {
                Console.WriteLine("opentext.content   " + S(ot.ReadToEnd() == "onetwo"));
            }

            // ---- 异常路径不在本探针范围 ----
            // SCOPE: net48 on this host ABORTS the process during shutdown
            // after an exception has propagated through one of these stream
            // objects (stderr: "Exception.ToString() failed, so the exception
            // string cannot be printed"), so the throw-chains of the File
            // factories cannot be compared byte-exactly here. Recorded as a
            // probe-scope limit, NOT as a runtime divergence; the FileStream /
            // StreamReader ctor throw-chains are covered by ioext's D-IOEXT-1
            // contract (FileNotFoundException on a missing path).

            // ---- 类型可观测面 ----
            // SCOPE: only the `is StreamWriter` shape -- `BaseStream` is a
            // SEPARATE unmapped member (it is not in the publicapi gap set, so
            // it is a coverage hole rather than a registered gap) and is
            // tracked separately.
            using (StreamWriter sw = File.CreateText(b))
            {
                Console.WriteLine("createtext.type    " + S(sw is StreamWriter));
            }

            if (Directory.Exists(root)) Directory.Delete(root, true);
            Console.WriteLine("cleanup            " + S(Directory.Exists(root) == false));
            Console.WriteLine("-- shard fileopen end --");
        }
    }
}
