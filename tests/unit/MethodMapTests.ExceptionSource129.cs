using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Il2Cpp.Transpiler.Emit;
using Il2Cpp.Transpiler.Model;
using Xunit;

// 轮 129: System.Exception 的 Source / HelpLink 属性 (get + set).
// net48 实测: 构造后默认 null; set 可写; null receiver setter 抛 NullReferenceException.
// get_Source/get_HelpLink: () -> string; set_Source/set_HelpLink: (string) -> void.
public class MethodMapTestsExceptionSource129
{
    [Fact]
    public void Resolve_GetSource_MapsToInstanceGetter()
    {
        var r = Resolve("get_Source", Sig(0, 0x0E));
        Assert.Equal("il2cpp::runtime::icall_exception_get_source", r.CppName);
        Assert.True(r.ReturnsRef);
        Assert.Equal("System.String", r.ReturnTypeName);
    }

    [Fact]
    public void Resolve_GetHelpLink_MapsToInstanceGetter()
    {
        var r = Resolve("get_HelpLink", Sig(0, 0x0E));
        Assert.Equal("il2cpp::runtime::icall_exception_get_help_link", r.CppName);
        Assert.True(r.ReturnsRef);
        Assert.Equal("System.String", r.ReturnTypeName);
    }

    [Fact]
    public void Resolve_SetSource_MapsToInstanceSetter()
    {
        var r = Resolve("set_Source", Sig(1, 0x01, 0x0E));
        Assert.Equal("il2cpp::runtime::icall_exception_set_source", r.CppName);
        Assert.False(r.ReturnsValue);
        Assert.Equal(1, r.ParamCount);
    }

    [Fact]
    public void Resolve_SetHelpLink_MapsToInstanceSetter()
    {
        var r = Resolve("set_HelpLink", Sig(1, 0x01, 0x0E));
        Assert.Equal("il2cpp::runtime::icall_exception_set_help_link", r.CppName);
        Assert.False(r.ReturnsValue);
        Assert.Equal(1, r.ParamCount);
    }

    private static ResolvedMethod Resolve(string memberName, byte[] signature)
    {
        using var pe = new PEReader(Synthesize("System", "Exception", memberName, signature));
        var md = pe.GetMetadataReader();
        var handle = md.MemberReferences.Single(h => md.GetString(md.GetMemberReference(h).Name) == memberName);
        return MethodRefResolver.Resolve(md, MetadataTokens.GetToken(handle), Array.Empty<TypeDef>());
    }

    private static byte[] Sig(int count, byte ret, params byte[] ps)
    {
        var bytes = new byte[3 + ps.Length];
        bytes[0] = 0x20; // instance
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
