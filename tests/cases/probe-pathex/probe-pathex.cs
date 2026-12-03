using System;
using System.IO;

namespace Cases
{
    // probe-pathex (轮 112): the Path.GetInvalidFileNameChars /
    // GetInvalidPathChars / GetPathRoot / IsPathRooted / GetRandomFileName /
    // GetTempFileName surface. net48 oracle semantics (measured on
    // v4.0.30319):
    //   GetInvalidFileNameChars -> the 41 Windows-invalid code units
    //     (34,60,62,124,0..31,58,42,63,92,47); GetInvalidPathChars -> the same
    //     set minus ':', '*', '?', '\\', '/' (36). Both return a FRESH array.
    //   GetPathRoot: "C:\" / "\" / "\\srv\share"; "" for a relative path;
    //     null input -> null; EMPTY input -> ArgumentException.
    //   IsPathRooted: false for null/empty/relative, true for a drive, a
    //     leading '\' and a UNC.
    //   GetRandomFileName: 12 chars, dot at index 8, lower-alphanumeric.
    //   GetTempFileName: creates a 0-byte tmpXXXX.tmp under the temp dir.
    // Deterministic lines only (random values are asserted by shape; the temp
    // file is deleted immediately).
    public static class ProbePathEx
    {
        private static void Line(string name, object value)
        {
            Console.WriteLine(name + "=" + value);
        }

        private static string CodeUnits(char[] chars)
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < chars.Length; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append((int)chars[i]);
            }
            return sb.ToString();
        }

        private static string CatchName(Func<object> f)
        {
            try
            {
                return "[" + f() + "]";
            }
            catch (ArgumentException)
            {
                return "AE";
            }
            catch (Exception e)
            {
                return e.GetType().Name;
            }
        }

        public static void Main()
        {
            // invalid char sets (code points in return order)
            var fnChars = Path.GetInvalidFileNameChars();
            var pcChars = Path.GetInvalidPathChars();
            Line("fnCount", fnChars.Length);
            Line("fnSet", CodeUnits(fnChars));
            Line("pcCount", pcChars.Length);
            Line("pcSet", CodeUnits(pcChars));
            // fresh array per call
            var a1 = Path.GetInvalidFileNameChars();
            var a2 = Path.GetInvalidFileNameChars();
            Line("fnFresh", !object.ReferenceEquals(a1, a2));
            var p1 = Path.GetInvalidPathChars();
            var p2 = Path.GetInvalidPathChars();
            Line("pcFresh", !object.ReferenceEquals(p1, p2));

            // GetPathRoot
            Line("rootDrive", CatchName(() => Path.GetPathRoot(@"C:\a\b")));
            Line("rootSlash", CatchName(() => Path.GetPathRoot("/")));
            Line("rootUNCSlash", CatchName(() => Path.GetPathRoot(@"/a/b")));
            Line("rootRel", CatchName(() => Path.GetPathRoot("a\\b")));
            Line("rootRelSlash", CatchName(() => Path.GetPathRoot("a/b")));
            Line("rootEmpty", CatchName(() => Path.GetPathRoot("")));
            Line("rootNull", CatchName(() => Path.GetPathRoot(null)));
            Line("rootUNC", CatchName(() => Path.GetPathRoot(@"\\srv\share\a")));
            Line("rootUNConly", CatchName(() => Path.GetPathRoot(@"\\srv")));

            // IsPathRooted
            Line("rootedDrive", Path.IsPathRooted(@"C:\a"));
            Line("rootedRel", Path.IsPathRooted("a\\b"));
            Line("rootedRelSlash", Path.IsPathRooted("a/b"));
            Line("rootedSlash", Path.IsPathRooted("/a"));
            Line("rootedUNC", Path.IsPathRooted(@"\\srv\share"));
            Line("rootedEmpty", Path.IsPathRooted(""));
            Line("rootedNull", Path.IsPathRooted(null));

            // GetRandomFileName shape (three samples)
            for (int i = 0; i < 3; i++)
            {
                string r = Path.GetRandomFileName();
                bool alnum = true;
                for (int j = 0; j < r.Length; j++)
                {
                    char c = r[j];
                    if (j == 8) continue;
                    bool ok = (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9');
                    if (!ok) alnum = false;
                }
                Line("rnd" + i, r.Length == 12 && r[8] == '.' && alnum);
            }
            Line("rndDiff", Path.GetRandomFileName() != Path.GetRandomFileName());

            // GetTempFileName: exists, .tmp extension, deleted after
            string tmp = Path.GetTempFileName();
            Line("tmpExt", Path.GetExtension(tmp) == ".tmp");
            Line("tmpExists", File.Exists(tmp));
            Line("tmpDir", Path.GetDirectoryName(tmp) == Path.GetTempPath().TrimEnd('\\', '/'));
            File.Delete(tmp);
            Line("tmpGone", !File.Exists(tmp));
        }
    }
}
