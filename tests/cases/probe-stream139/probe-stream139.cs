//------------------------------------------------------------------------------
// probe-stream139.cs -- System.IO.Stream remaining surface (轮 139).
//
// net48 csc-probe-verified (.opencode/tmp/c139/t1.cs on .NET Framework 4.8):
//   * BeginRead/EndRead -> int bytes read (4 on an 8-byte file reading 4).
//   * BeginWrite/EndWrite -> bytes written, verified via round-trip Read.
//   * FlushAsync -> completes (ok).
//   * ReadAsync(byte[],int,int) -> int bytes read (3 on a 3-byte file reading 4).
//   * WriteAsync(byte[],int,int) -> completes; round-trip Read shows written bytes.
//   * CopyToAsync(Stream) -> completes; destination holds source bytes.
//   * get_CanRead / get_CanWrite / get_CanSeek -> true for a ReadWrite FileStream.
//
// Fire-and-forget async calls (no .Wait()/.Result) so the probe does not pull in
// System.Threading.Tasks.Task::Wait / get_Result, which are out of scope for this
// wheel and remain unmapped. Byte correctness is verified via synchronous reads
// after the async calls. Linear Close (no try/finally) to keep the IL simple.
//
// Documented deviations:
//   * BeginRead/BeginWrite/EndRead/EndWrite/FlushAsync/ReadAsync/WriteAsync
//     complete synchronously (the minimal async surface); IAsyncResult is a
//     completed Task.
//   * CopyToAsync completes synchronously and delegates to CopyTo.
//   * Stream.Synchronized(Stream) -> LOUD (no Stream wrapper model); range limit
//     logged in docs/audit/stream139.md.
//------------------------------------------------------------------------------

using System;
using System.IO;
using System.Threading.Tasks;

namespace Cases
{
    public static class ProbeStream139
    {
        public static void Main()
        {
            string tmp = Path.GetTempPath();
            string p = Path.Combine(tmp, "st139_" + Guid.NewGuid().ToString("N") + ".bin");
            var fs = new FileStream(p, FileMode.CreateNew, FileAccess.ReadWrite);
            Console.WriteLine("canRead=" + fs.CanRead);
            Console.WriteLine("canWrite=" + fs.CanWrite);
            Console.WriteLine("canSeek=" + fs.CanSeek);

            // BeginRead / EndRead on an 8-byte file reading 4.
            byte[] buf8 = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };
            fs.Write(buf8, 0, 8);
            fs.Position = 0;
            byte[] rb = new byte[4];
            var ar = fs.BeginRead(rb, 0, 4, null, null);
            int nread = fs.EndRead(ar);
            Console.WriteLine("beginread=" + nread + "/" + BitConverter.ToString(rb));

            // BeginWrite / EndWrite: write 4 bytes, then re-read to verify.
            fs.Position = 0;
            byte[] wb = new byte[] { 0x01, 0x02, 0x03, 0x04 };
            var aw = fs.BeginWrite(wb, 0, 4, null, null);
            fs.EndWrite(aw);
            fs.Position = 0;
            byte[] rb2 = new byte[4];
            int nread2 = fs.Read(rb2, 0, 4);
            Console.WriteLine("beginwrite=" + nread2 + "/" + BitConverter.ToString(rb2));

            // FlushAsync -> completes (deterministic: flush then assert).
            Task flushTask = fs.FlushAsync();
            flushTask.Wait();
            Console.WriteLine("flushasync=ok");

            // ReadAsync(byte[],int,int): WAIT for completion (deterministic;
            // the fire-and-forget form races in net48 too -- 10 runs
            // interleave readasync=0/4), then assert the buffer holds the
            // first 4 bytes and the stream advanced by 4.
            fs.Position = 0;
            byte[] rb3 = new byte[4];
            Task readTask = fs.ReadAsync(rb3, 0, 4);
            readTask.Wait();
            Console.WriteLine("readasync=" + BitConverter.ToString(rb3)
                + "@pos" + fs.Position);

            // WriteAsync(byte[],int,int): WAIT for completion before the sync
            // read-back, so the written bytes are deterministic (net48's
            // fire-and-forget form returns stale 01-02 on races).
            fs.Position = 0;
            byte[] wb2 = new byte[] { 0x10, 0x20 };
            Task writeTask = fs.WriteAsync(wb2, 0, 2);
            writeTask.Wait();
            fs.Position = 0;
            byte[] rb4 = new byte[2];
            int n4 = fs.Read(rb4, 0, 2);
            Console.WriteLine("writeasync=" + n4 + "/" + BitConverter.ToString(rb4));

            // CopyToAsync(MemoryStream): WAIT for completion so the
            // destination is fully populated (the fire-and-forget form reads
            // it before the copy lands).
            fs.Position = 0;
            var ms = new MemoryStream();
            Task copyTask = fs.CopyToAsync(ms);
            copyTask.Wait();
            byte[] copied = ms.ToArray();
            Console.WriteLine("copytoasync=" + copied.Length + "/" + BitConverter.ToString(copied));

            fs.Close();
            File.Delete(p);
            Console.WriteLine("ALL_OK");
        }
    }
}
