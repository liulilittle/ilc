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

            // destination missing -> success (creates it from source)
            string src2 = Path.Combine(root, "source2.txt");
            string dst2 = Path.Combine(root, "dest2.txt");
            File.WriteAllText(src2, "source2 data");
            File.Replace(src2, dst2, null);
            Console.WriteLine("replace.missingdst  " + S(File.ReadAllText(dst2) == "source2 data"));

            // both null paths should fail gracefully (non-zero status mapped)
            try { File.Replace(null, null, null); }
            catch (Exception e) { Console.WriteLine("replace.nullpaths  " + e.GetType().Name); }

            if (Directory.Exists(root)) Directory.Delete(root, true);
            Console.WriteLine("-- shard filereplace end --");
        }
    }
}
