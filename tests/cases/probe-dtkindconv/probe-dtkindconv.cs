using System;

namespace Cases
{
    public static class Prog
    {
        static string K(DateTime dt)
        {
            return (int)dt.Kind + "|" + dt.ToString("yyyy-MM-dd HH:mm:ss.fffffff");
        }

        public static void Main()
        {
            Console.WriteLine("-- shard dtkindconv start --");
            DateTime u = new DateTime(2020, 6, 1, 12, 0, 0, DateTimeKind.Utc);
            DateTime l = new DateTime(2020, 6, 1, 20, 0, 0, DateTimeKind.Local);
            DateTime n = new DateTime(2020, 6, 1, 12, 0, 0, DateTimeKind.Unspecified);
            Console.WriteLine("u.local     " + K(u.ToLocalTime()));
            Console.WriteLine("u.utc       " + K(u.ToUniversalTime()));
            Console.WriteLine("l.local     " + K(l.ToLocalTime()));
            Console.WriteLine("l.utc       " + K(l.ToUniversalTime()));
            Console.WriteLine("n.local     " + K(n.ToLocalTime()));
            Console.WriteLine("n.utc       " + K(n.ToUniversalTime()));
            Console.WriteLine("-- shard dtkindconv end --");
        }
    }
}
