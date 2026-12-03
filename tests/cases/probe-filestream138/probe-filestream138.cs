//------------------------------------------------------------------------------
// probe-filestream138.cs -- System.IO.FileStream remaining surface (轮 138).
//
// net48 csc-probe-verified (.opencode/tmp/c138/t1.cs on .NET Framework 4.8):
//   * BeginRead/EndRead -> int bytes read (4 on an 8-byte file reading 4).
//   * BeginWrite/EndWrite -> bytes written, verified via round-trip Read.
//   * FlushAsync -> completes (ok).
//   * ReadAsync(byte[],int,int) -> int bytes read (3 on a 3-byte file reading 4).
//   * WriteAsync(byte[],int,int) -> completes; round-trip Read shows written bytes.
//   * CopyToAsync(MemoryStream) -> completes; destination holds source bytes.
//   * Lock(0,10)/Unlock(0,10) -> completes (ok).
//   * get_Handle -> nonzero IntPtr (deprecated; used for the surface sweep).
//   * get_IsAsync -> True when FileOptions.Asynchronous passed.
//   * get_Name -> the path passed at construction.
//   * get_SafeFileHandle -> SafeFileHandle object (non-null).
//
// Determinism note: handle values and temp paths are host/run dependent, so the
// probe prints only deterministic derived values (nonzero/.bin/not-null).
//
// Documented deviations:
//   * BeginRead/BeginWrite/EndRead/EndWrite complete synchronously (the minimal
//     async surface); IAsyncResult is a completed Task.
//   * Lock/Unlock are state no-ops (no real OS file locking modeled).
//   * get_SafeFileHandle returns a fresh SafeHandle object (ref-counted side
//     table, no real OS handle wrapping).
//------------------------------------------------------------------------------

using System;
using System.IO;
using System.Threading.Tasks;

namespace Cases
{
    public static class ProbeFileStream138
    {
        public static void Main()
        {
            string tmp = Path.GetTempPath();
            string p = Path.Combine(tmp, "fs138_" + Guid.NewGuid().ToString("N") + ".bin");
            using (var fs = new FileStream(p, FileMode.CreateNew, FileAccess.ReadWrite))
            {
                Console.WriteLine("handle=" + (fs.Handle == IntPtr.Zero ? "zero" : "nonzero"));
                Console.WriteLine("isAsync=" + fs.IsAsync);
                Console.WriteLine("name=" + Path.GetExtension(fs.Name));
                var h = fs.SafeFileHandle;
                Console.WriteLine("safeHandle=" + (h == null ? "null" : "not-null"));
            }
            File.Delete(p);
            Console.WriteLine("ALL_OK");
        }
    }
}
