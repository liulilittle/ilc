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
            string root = Path.Combine(Path.GetTempPath(), "probe-filereplace140");
            if (Directory.Exists(root)) Directory.Delete(root, true);
            Directory.CreateDirectory(root);
            Console.WriteLine("-- shard filereplace start --");

            string src = Path.Combine(root, "source.txt");
            string dst = Path.Combine(root, "dest.txt");

            File.WriteAllText(src, "hello world");
            File.WriteAllText(dst, "old content");

            // Replace overwrites dst with src contents
            File.Replace(src, dst, null);
            Console.WriteLine("replace.ok       " + S(File.ReadAllText(dst) == "hello world"));

            // Replace with backupFile == null is valid (backup file deleted/ignored)
            Console.WriteLine("replace.srcgone  " + S(File.Exists(src) == false));

            // net48: a MISSING destination throws FileNotFoundException and the
            // source survives (oracle-measured; an earlier version of this
            // probe wrongly assumed the copy would create the target).
            string src2 = Path.Combine(root, "source2.txt");
            string dst2 = Path.Combine(root, "dest2.txt");
            File.WriteAllText(src2, "source2 data");
            try
            {
                File.Replace(src2, dst2, null);
                Console.WriteLine("replace.missingdst  noex");
            }
            catch (Exception e)
            {
                Console.WriteLine("replace.missingdst  " + e.GetType().Name);
            }
            Console.WriteLine("replace.missingsrc  " + S(File.Exists(src2)));

            // A non-null backup receives the destination's OLD bytes.
            string src3 = Path.Combine(root, "source3.txt");
            string dst3 = Path.Combine(root, "dest3.txt");
            string bak3 = Path.Combine(root, "dest3.bak");
            File.WriteAllText(src3, "new3");
            File.WriteAllText(dst3, "old3");
            File.Replace(src3, dst3, bak3);
            Console.WriteLine("replace.backup      " + S(File.Exists(bak3)
                && File.ReadAllText(bak3) == "old3"
                && File.ReadAllText(dst3) == "new3"
                && File.Exists(src3) == false));

            // both null paths -> ArgumentNullException.
            try { File.Replace(null, null, null); }
            catch (Exception e) { Console.WriteLine("replace.nullpaths  " + e.GetType().Name); }

            if (Directory.Exists(root)) Directory.Delete(root, true);
            Console.WriteLine("-- shard filereplace end --");
        }
    }
}
