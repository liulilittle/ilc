// DIAG (轮198) -- print the raw (ret, ps) bytes MethodRefResolver.BclResolve
// dispatches on for a few representative mscorlib publicapi owners.
//
// WHY: the probe's publicapi rows report "unmapped" when BclResolve returns
// null; to know WHICH arm is missing you need the exact parameter bytes the
// dispatcher would test (e.g. Queue.CopyTo(Array,int) must show ps[0]==0x1D).
// This reads them through MethodRefResolver.RawSignatureDiag -- the SAME
// decoder -- so the diagnosis cannot drift from the real dispatch.

using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Il2Cpp.Transpiler.Emit;

namespace IcallWiringProbe;

internal static class Diag
{
    public static int Run(string[] args)
    {
        if (args.Length < 1) return 2;
        using var fs = File.OpenRead(Path.GetFullPath(args[0]));
        using var pe = new PEReader(fs);
        var md = pe.GetMetadataReader();

        foreach (var th in md.TypeDefinitions)
        {
            var owner = FullName(md, th);
            // 轮 214: the generic tuple families are NOT in the whitelist
            // below (they were added later), so this block must run BEFORE the
            // `owner is not (...)` filter -- otherwise every tuple owner hits
            // `continue` and the diagnosis is silently empty.
            if (owner.StartsWith("System.ValueTuple`", StringComparison.Ordinal)
                || owner.StartsWith("System.Tuple`", StringComparison.Ordinal)
                || owner == "System.Tuple")
            {
                foreach (var mh in md.GetTypeDefinition(th).GetMethods())
                {
                    var m = md.GetMethodDefinition(mh);
                    var name = md.GetString(m.Name);
                    if (name is not ("Equals" or "CompareTo" or "ToString" or "GetHashCode"
                          or ".ctor" or "Create" or "get_Rest" or "get_Item1")) continue;
                    // The real csc call site carries a CLOSED instantiation, so
                    // the raw-shape verdict below would be <null> for every arm
                    // that dispatches on the instance name -- re-resolve with the
                    // synthetic closed name to show what the transpiler sees.
                    var closedOwner = owner + "_int";
                    var (count, ret, ps) = MethodRefResolver.RawSignatureDiag(md, m.Signature);
                    string verdict;
                    try
                    {
                        var r = MethodRefResolver.BclResolve(md, owner, name, m.Signature, null,
                            closedOwner, false, null, null)
                            ?? MethodRefResolver.BclResolve(md, owner, name, m.Signature, null,
                                owner, false, null, null);
                        verdict = r == null ? "<null>" : ("RESOLVED:" + r.CppName);
                    }
                    catch (NotSupportedException ex)
                    {
                        verdict = "LOUD:" + ex.Message.Substring(0, Math.Min(60, ex.Message.Length));
                    }
                    Console.WriteLine($"{owner}\t{name}\tret=0x{ret:X2}\tps=[{string.Join(",", ps.Select(b => "0x" + b.ToString("X2")))}]\t{verdict}");
                }
                continue;
            }
            if (owner is not ("System.Collections.Queue" or "System.Collections.Stack"
                or "System.Attribute" or "System.IO.BinaryReader"
                or "System.Globalization.CultureNotFoundException"
                or "System.FlagsAttribute"
                or "System.IO.MemoryStream" or "System.IO.StreamWriter"
                or "System.Threading.CountdownEvent"
                or "System.AggregateException" or "System.Threading.Mutex"
                or "System.NotFiniteNumberException"
                or "System.Globalization.GregorianCalendar"
                or "System.Security.Cryptography.HMAC"
                or "System.Runtime.InteropServices.SafeHandle"
                or "System.Reflection.MemberInfo"
                or "System.Threading.SemaphoreSlim"
                or "System.Text.EncodingInfo"
                or "System.DBNull"
                or "System.Security.IPermission"
                or "System.Security.Permissions.SecurityAttribute"
                or "System.Runtime.InteropServices.WindowsRuntime.EventRegistrationToken"
                or "System.Threading.HostExecutionContext"
                or "System.Threading.LockCookie"
                or "System.Text.DecoderFallbackBuffer"
                or "System.Reflection.TypeInfo"
                or "System.UIntPtr" or "System.IntPtr"
                or "System.CharEnumerator" or "System.Nullable"))
            {
                continue;
            }
            foreach (var mh in md.GetTypeDefinition(th).GetMethods())
            {
                var m = md.GetMethodDefinition(mh);
                var name = md.GetString(m.Name);
                var (count, ret, ps) = MethodRefResolver.RawSignatureDiag(md, m.Signature);
                string verdict;
                try
                {
                    var r = MethodRefResolver.BclResolve(md, owner, name, m.Signature, null,
                        owner, false, null, null);
                    verdict = r == null ? "<null>" : ("RESOLVED:" + r.CppName);
                }
                catch (NotSupportedException ex)
                {
                    verdict = "LOUD:" + ex.Message.Substring(0, Math.Min(60, ex.Message.Length));
                }
                Console.WriteLine($"{owner}\t{name}\tret=0x{ret:X2}\tps=[{string.Join(",", ps.Select(b => "0x" + b.ToString("X2")))}]\t{verdict}");
            }
        }
        return 0;
    }

    private static string FullName(MetadataReader reader, TypeDefinitionHandle handle)
    {
        var def = reader.GetTypeDefinition(handle);
        var name = reader.GetString(def.Name);
        var declaring = def.GetDeclaringType();
        if (!declaring.IsNil) return FullName(reader, declaring) + "+" + name;
        var ns = reader.GetString(def.Namespace);
        return string.IsNullOrEmpty(ns) ? name : ns + "." + name;
    }
}
