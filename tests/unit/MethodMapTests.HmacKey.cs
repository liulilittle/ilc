using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Il2Cpp.Transpiler.Emit;
using Il2Cpp.Transpiler.Model;
using Xunit;

// KeyedHashAlgorithm.Key is declared on the BCL parent, so csc emits the
// callvirt with the PARENT owner and the concrete algorithm arrives in the
// receiver hint. The concrete HMAC subclasses must dispatch to the HMAC Key
// icalls (icall_hmac_get_key / icall_hmac_set_key -- the runtime dispatches
// the hash from the receiver's class), while the base owner itself (no
// concrete algorithm) stays a LOUD whitelist rejection and the hint-less
// first pass defers (return null) so the receiver-aware re-resolve can run.
public class MethodMapTestsHmacKey
{
    [Fact]
    public void Resolve_GetKey_KeyedHashAlgorithmReceiver_HmacSha256_MapsToHmacGetKey()
    {
        var resolved = ResolveMember(Synthesize("KeyedHashAlgorithm", "get_Key", Sig(B(0x1D, 0x08))),
            "get_Key", receiverType: "System.Security.Cryptography.HMACSHA256");

        Assert.Equal("il2cpp::runtime::icall_hmac_get_key", resolved.CppName);
        Assert.True(resolved.IsInstance);
        Assert.True(resolved.ReturnsValue);
        Assert.True(resolved.ReturnsRef);
        Assert.Equal(new[] { "" }, resolved.ParamTypeNames);
        Assert.Equal("System.Byte[]", resolved.ReturnTypeName);
    }

    [Fact]
    public void Resolve_SetKey_KeyedHashAlgorithmReceiver_HmacSha512_MapsToHmacSetKey()
    {
        var resolved = ResolveMember(Synthesize("KeyedHashAlgorithm", "set_Key",
            Sig(B(0x00), B(0x1D, 0x08))), "set_Key",
            receiverType: "System.Security.Cryptography.HMACSHA512");

        Assert.Equal("il2cpp::runtime::icall_hmac_set_key", resolved.CppName);
        Assert.True(resolved.IsInstance);
        Assert.False(resolved.ReturnsValue);
        Assert.Equal(new[] { "", "a" }, resolved.ParamTypeNames);
    }

    [Fact]
    public void Resolve_GetKey_KeyedHashAlgorithmReceiver_HmacSha1AndSha384_MapsToHmacGetKey()
    {
        foreach (var receiver in new[]
                 {
                     "System.Security.Cryptography.HMACSHA1",
                     "System.Security.Cryptography.HMACSHA384",
                 })
        {
            var resolved = ResolveMember(Synthesize("KeyedHashAlgorithm", "get_Key", Sig(B(0x1D, 0x08))),
                "get_Key", receiverType: receiver);
            Assert.Equal("il2cpp::runtime::icall_hmac_get_key", resolved.CppName);
        }
    }

    [Fact]
    public void Resolve_GetKey_KeyedHashAlgorithmHintless_MapsToHmacGetKey()
    {
        // The runtime icall depends only on the receiver being an HMAC object
        // (the algorithm tag is irrelevant), so KeyedHashAlgorithm::get_Key
        // maps on the hint-less pass too -- the base-class owner IS the HMAC
        // family root, and deferring here would strand every hint-less call.
        var resolved = ResolveMember(Synthesize("KeyedHashAlgorithm", "get_Key", Sig(B(0x1D, 0x08))),
            "get_Key");

        Assert.Equal("il2cpp::runtime::icall_hmac_get_key", resolved.CppName);
        Assert.True(resolved.ReturnsRef);
    }

    [Fact]
    public void Resolve_GetKey_KeyedHashAlgorithmBaseReceiver_MapsToHmacGetKey()
    {
        // The base-class receiver IS the HMAC family root (the icall reads the
        // self HMAC object, not an algorithm tag), so it maps to the same
        // icall -- no guessed algorithm and no generated-name phantom.
        var resolved = ResolveMember(Synthesize("KeyedHashAlgorithm", "get_Key", Sig(B(0x1D, 0x08))),
            "get_Key", receiverType: "System.Security.Cryptography.KeyedHashAlgorithm");

        Assert.Equal("il2cpp::runtime::icall_hmac_get_key", resolved.CppName);
    }

    private static ResolvedMethod ResolveMember(MemoryStream pe, string memberName, string? receiverType = null)
    {
        using var reader = new PEReader(pe);
        var md = reader.GetMetadataReader();
        var handle = md.MemberReferences.Single(h => md.GetString(md.GetMemberReference(h).Name) == memberName);
        return MethodRefResolver.Resolve(md, MetadataTokens.GetToken(handle), Array.Empty<TypeDef>(),
            receiverType, false, null, null);
    }

    private static byte[] B(params byte[] bytes) => bytes;

    private static byte[] Sig(byte[] ret, params byte[][] ps)
    {
        var bytes = new byte[3 + ret.Length + ps.Sum(p => p.Length)];
        bytes[0] = 0x00;
        bytes[1] = (byte)ps.Length;
        bytes[2] = ret[0];
        var at = 3;
        for (var i = 1; i < ret.Length; i++) bytes[at++] = ret[i];
        foreach (var p in ps)
        {
            Array.Copy(p, 0, bytes, at, p.Length);
            at += p.Length;
        }
        return bytes;
    }

    private static MemoryStream Synthesize(string type, string memberName, byte[] signature)
    {
        var mdb = new MetadataBuilder();
        mdb.AddModule(0, mdb.GetOrAddString("synthetic.dll"), mdb.GetOrAddGuid(Guid.NewGuid()),
            default(GuidHandle), default(GuidHandle));
        var asmRef = mdb.AddAssemblyReference(mdb.GetOrAddString("mscorlib"),
            new Version(4, 0, 0, 0), default(StringHandle), default(BlobHandle), 0, default(BlobHandle));
        var typeRef = mdb.AddTypeReference(asmRef, mdb.GetOrAddString("System.Security.Cryptography"),
            mdb.GetOrAddString(type));
        mdb.AddMemberReference(typeRef, mdb.GetOrAddString(memberName), mdb.GetOrAddBlob(signature));
        return Serialize(mdb);
    }

    private static MemoryStream Serialize(MetadataBuilder mdb)
    {
        var root = new MetadataRootBuilder(mdb, "v4.0.30319");
        var peBuilder = new ManagedPEBuilder(new PEHeaderBuilder(
                machine: Machine.I386,
                imageCharacteristics: Characteristics.ExecutableImage | Characteristics.Dll),
            root, new BlobBuilder());
        var blob = new BlobBuilder();
        peBuilder.Serialize(blob);
        return new MemoryStream(blob.ToArray());
    }
}
