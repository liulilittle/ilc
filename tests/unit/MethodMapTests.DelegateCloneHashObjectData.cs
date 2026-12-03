using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Il2Cpp.Transpiler.Emit;
using Il2Cpp.Transpiler.Model;
using Xunit;

// 轮225续：System.Delegate Clone/GetHashCode/GetObjectData。
// TryMapDelegate 覆盖 Combine/Remove/GetInvocationList/Equals/DynamicInvoke/CreateDelegate/Internal*；
// GetHashCode 尚无臂 → LOUD；Clone/GetObjectData 无运行时对象模型 → LOUD。
// 测试先 RED（确认当前无臂），再补臂 → GREEN。
public class MethodMapTestsDelegateCloneHashObjectData
{
    //--------------------------------------------------------------------------
    // Delegate.GetHashCode() -> icall_delegate_get_hash_code
    //--------------------------------------------------------------------------
    [Fact]
    public void Resolve_Delegate_GetHashCode_MapsToHashCodeIcall()
    {
        // GetHashCode(): ret = int32 (0x08), no params
        var resolved = ResolveMember(Synthesize("System", "Delegate", "GetHashCode", Sig(0x08)), "GetHashCode");

        Assert.Equal("il2cpp::runtime::icall_delegate_get_hash_code", resolved.CppName);
        Assert.Equal(0, resolved.ParamCount);
        Assert.True(resolved.ReturnsValue);
        Assert.False(resolved.ReturnsRef);
    }

    //--------------------------------------------------------------------------
    // Delegate.Clone() -> LOUD (no runtime icall)
    //--------------------------------------------------------------------------
    [Fact]
    public void Resolve_Delegate_Clone_ThrowsLoud()
    {
        var ex = Assert.Throws<NotSupportedException>(() =>
            ResolveMember(Synthesize("System", "Delegate", "Clone", Sig(0x01)), "Clone"));

        Assert.Contains("Delegate::Clone", ex.Message);
    }

    //--------------------------------------------------------------------------
    // Delegate.GetObjectData() -> LOUD (no runtime icall)
    //--------------------------------------------------------------------------
    [Fact]
    public void Resolve_Delegate_GetObjectData_ThrowsLoud()
    {
        var ex = Assert.Throws<NotSupportedException>(() =>
            ResolveMember(Synthesize("System", "Delegate", "GetObjectData", Sig(0x01)), "GetObjectData"));

        Assert.Contains("Delegate::GetObjectData", ex.Message);
    }

    private static ResolvedMethod ResolveMember(MemoryStream pe, string memberName)
    {
        using var reader = new PEReader(pe);
        var md = reader.GetMetadataReader();
        var handle = md.MemberReferences.Single(h => md.GetString(md.GetMemberReference(h).Name) == memberName);
        return MethodRefResolver.Resolve(md, MetadataTokens.GetToken(handle), Array.Empty<TypeDef>());
    }

    private static byte[] Sig(byte ret, params byte[] ps)
    {
        var bytes = new byte[3 + ps.Length];
        bytes[0] = 0x00;
        bytes[1] = (byte)ps.Length;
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
