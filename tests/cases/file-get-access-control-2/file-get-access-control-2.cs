using System;
using System.IO;
using System.Security.AccessControl;

namespace Cases
{
    public static class FileGetAccessControl2
    {
        public static void Main()
        {
            File.GetAccessControl("dummy.txt", AccessControlSections.Access);
            Console.WriteLine("should-not-reach");
        }
    }
}
