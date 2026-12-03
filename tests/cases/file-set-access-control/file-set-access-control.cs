using System;
using System.IO;
using System.Security.AccessControl;

namespace Cases
{
    public static class FileSetAccessControl
    {
        public static void Main()
        {
            File.SetAccessControl("dummy.txt", new FileSecurity());
            Console.WriteLine("should-not-reach");
        }
    }
}
