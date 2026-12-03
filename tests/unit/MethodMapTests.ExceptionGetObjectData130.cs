using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Il2Cpp.Transpiler.Emit;
using Il2Cpp.Transpiler.Model;
using Xunit;

// 轮 130: System.Exception.GetObjectData(SerializationInfo, StreamingContext).
// 签名: (CLASS, VALUETYPE) -> void. 合成 PE 用最小 coded index 表达两者.
public class MethodMapTestsExceptionGetObjectData130
{
    [Fact]
    public void Resolve_GetObjectData_MapsToNoopIcall()
    {
        var r = Resolve("GetObjectData", Sig(2, 0x01, new byte[] { 0x12, 0x05, 0x11, 0x05 }));
        Assert.Equal("il2cpp::runtime::icall_exception_get_object_data", r.CppName);
        Assert.False(r.ReturnsValue);
        Assert.Equal(2, r.ParamCount);
        Assert.True(r.IsInstance);
    }

    private static ResolvedMethod Resolve(string memberName, byte[] signature)
    {
        using var pe = new PEReader(Synthesize("System", "Exception", memberName, signature));
        var md = pe.GetMetadataReader();
        var handle = md.MemberReferences.Single(h => md.GetString(md.GetMemberReference(h).Name) == memberName);
        return MethodRefResolver.Resolve(md, MetadataTokens.GetToken(handle), Array.Empty<TypeDef>());
    }

    // (CLASS coded 0x05, VALUETYPE coded 0x05) -- TypeRef row 1 (tag 1) is the
    // owner TypeRef the Synthesize helper adds; coded index (1<<2)|1 == 0x05.
    private static byte[] Sig(int count, byte ret, params byte[] ps)
    {
        var bytes = new byte[3 + ps.Length];
        bytes[0] = 0x20;
        bytes[1] = (byte)count;
        bytes[2] = ret;
        Array.Copy(ps, 0, bytes, 3, ps.Length);
        return bytes;
    }

    private static MemoryStream Synthesize(string ns, string typeName, string memberName, byte[] signature)
    {
        var mdb = new MetadataBuilder();
        mdb.AddModule(0, mdb.GetOrAddString("synthetic.dll"), mdb.GetOrAddGuid(Guid.NewGuid()),
            default(GuidHandle), default(GuidHandle));
        var asmRef = mdb.AddAssemblyReference(mdb.GetOrAddString("mscorlib"),
            new Version(4, 0, 0, 0), default(StringHandle), default(BlobHandle), 0, default(BlobHandle));
        var typeRef = mdb.AddTypeReference(asmRef, mdb.GetOrAddString(ns), mdb.GetOrAddString(typeName));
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
