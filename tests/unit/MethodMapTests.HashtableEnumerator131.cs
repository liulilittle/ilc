using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Il2Cpp.Transpiler.Emit;
using Il2Cpp.Transpiler.Model;
using Xunit;

// 轮 131: System.Collections.Hashtable.GetEnumerator / GetObjectData /
// OnDeserialization + the enumerator's IDictionaryEnumerator surface.
// 合成 PE 用最小 coded index 表达 owner/参数类型。
public class MethodMapTestsHashtableEnumerator131
{
    [Fact]
    public void Resolve_GetEnumerator_MapsToEnumeratorIcall()
    {
        var r = Resolve("System.Collections.Hashtable", "GetEnumerator", Sig(0, 0x01, Array.Empty<byte>()));
        Assert.Equal("il2cpp::runtime::icall_hashtable_get_enumerator", r.CppName);
        Assert.True(r.ReturnsRef);
        Assert.True(r.ReturnsValue);
        Assert.True(r.IsInstance);
        Assert.Equal("System.Collections.Hashtable+Enumerator", r.ReturnTypeName);
    }

    [Fact]
    public void Resolve_GetObjectData_MapsToNoopIcall()
    {
        // (SerializationInfo CLASS, StreamingContext VALUETYPE) -- TypeRef row 1
        // (tag 1) == 0x05 for both.
        var r = Resolve("System.Collections.Hashtable", "GetObjectData", Sig(2, 0x01, new byte[] { 0x05, 0x05 }));
        Assert.Equal("il2cpp::runtime::icall_hashtable_get_object_data", r.CppName);
        Assert.False(r.ReturnsValue);
        Assert.Equal(2, r.ParamCount);
    }

    [Fact]
    public void Resolve_OnDeserialization_MapsToNoopIcall()
    {
        var r = Resolve("System.Collections.Hashtable", "OnDeserialization", Sig(1, 0x01, new byte[] { 0x05 }));
        Assert.Equal("il2cpp::runtime::icall_hashtable_on_deserialization", r.CppName);
        Assert.False(r.ReturnsValue);
        Assert.Equal(1, r.ParamCount);
    }

    private static ResolvedMethod Resolve(string ownerName, string memberName, byte[] signature)
    {
        using var pe = new PEReader(Synthesize(ownerName, memberName, signature));
        var md = pe.GetMetadataReader();
        var handle = md.MemberReferences.Single(h => md.GetString(md.GetMemberReference(h).Name) == memberName);
        return MethodRefResolver.Resolve(md, MetadataTokens.GetToken(handle), Array.Empty<TypeDef>());
    }

    private static byte[] Sig(int count, byte ret, params byte[] ps)
    {
        var bytes = new byte[3 + ps.Length];
        bytes[0] = 0x20;
        bytes[1] = (byte)count;
        bytes[2] = ret;
        Array.Copy(ps, 0, bytes, 3, ps.Length);
        return bytes;
    }

    private static MemoryStream Synthesize(string ownerName, string memberName, byte[] signature)
    {
        var mdb = new MetadataBuilder();
        mdb.AddModule(0, mdb.GetOrAddString("synthetic.dll"), mdb.GetOrAddGuid(Guid.NewGuid()),
            default(GuidHandle), default(GuidHandle));
        var asmRef = mdb.AddAssemblyReference(mdb.GetOrAddString("mscorlib"),
            new Version(4, 0, 0, 0), default(StringHandle), default(BlobHandle), 0, default(BlobHandle));
        var typeRef = mdb.AddTypeReference(asmRef, mdb.GetOrAddString("System.Collections"),
            mdb.GetOrAddString(ownerName.Substring(ownerName.LastIndexOf('.') + 1)));
        mdb.AddMemberReference(typeRef, mdb.GetOrAddString(memberName), mdb.GetOrAddBlob(signature));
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
