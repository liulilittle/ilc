using System;
using System.IO;
using System.Security.AccessControl;

namespace Cases
{
    public static class FileGetAccessControl1
    {
        public static void Main()
        {
            File.GetAccessControl("dummy.txt");
            Console.WriteLine("should-not-reach");
        }
    }
}
