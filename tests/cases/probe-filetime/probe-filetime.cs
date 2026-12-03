using System;
using System.IO;

namespace Cases
{
    public static class Prog
    {
        static string F(DateTime dt)
        {
            if (dt == default(DateTime)) return "default";
            string k = dt.Kind == DateTimeKind.Utc ? "Utc"
                    : dt.Kind == DateTimeKind.Local ? "Local" : "Unspecified";
            return dt.ToString("yyyy-MM-dd HH:mm:ss.fffffff") + "/" + k;
        }

        public static void Main()
        {
            string dir = Path.Combine(Path.GetTempPath(), "probe-filetime");
            Directory.CreateDirectory(dir);
            string p = Path.Combine(dir, "t.txt");
            File.WriteAllText(p, "x");
            DateTime baseLocal = new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Local);
            File.SetLastWriteTime(p, baseLocal);
            File.SetCreationTime(p, baseLocal);
            File.SetLastAccessTime(p, baseLocal);

            Console.WriteLine("-- shard filetime start --");
            Console.WriteLine("exists        " + File.Exists(p));
            Console.WriteLine("write.local   " + F(File.GetLastWriteTime(p)));
            Console.WriteLine("write.utc     " + F(File.GetLastWriteTimeUtc(p)));
            Console.WriteLine("create.local  " + F(File.GetCreationTime(p)));
            Console.WriteLine("create.utc    " + F(File.GetCreationTimeUtc(p)));
            Console.WriteLine("access.local  " + F(File.GetLastAccessTime(p)));
            Console.WriteLine("access.utc    " + F(File.GetLastAccessTimeUtc(p)));
            string missing = Path.Combine(dir, "no-such-file.txt");
            Console.WriteLine("miss.write    " + F(File.GetLastWriteTime(missing)));
            Console.WriteLine("miss.create   " + F(File.GetCreationTime(missing)));
            Console.WriteLine("miss.access   " + F(File.GetLastAccessTime(missing)));
            Console.WriteLine("-- shard filetime end --");
        }
    }
}
