using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Il2Cpp.Transpiler.Emit;
using Il2Cpp.Transpiler.Model;
using Xunit;

// 轮 120: Environment.set_CurrentDirectory / get_SystemPageSize 与
// System.Object::.ctor() / System.Exception::.ctor() 的 owner 级映射。
//
// net48（v4.0.30319 实测）:
//   Environment.SystemPageSize = 4096
//   Environment.CurrentDirectory = path  -> 属性 setter set_CurrentDirectory
//   new Exception().Message 为空、不抛（无参 ctor 载体 no-op）
//   new object() 不抛（基类 ctor 载体 no-op）
//
// 同 MethodMapTests.Enum 的合成 PE 管线。
public class MethodMapTestsEnvCtor120
{
    [Fact]
    public void Resolve_Environment_SetCurrentDirectory_MapsToStatusIcall()
    {
        var resolved = ResolveMember("System", "Environment", "set_CurrentDirectory", Sig(0x11, 0x0E));

        Assert.Equal("il2cpp::runtime::icall_environment_set_current_directory", resolved.CppName);
        Assert.False(resolved.ReturnsValue);
        Assert.Equal(1, resolved.ParamCount);
    }

    [Fact]
    public void Resolve_Environment_GetSystemPageSize_MapsToPageSizeIcall()
    {
        var resolved = ResolveMember("System", "Environment", "get_SystemPageSize", Sig(0x08));

        Assert.Equal("il2cpp::runtime::icall_environment_get_system_page_size", resolved.CppName);
        Assert.True(resolved.ReturnsValue);
        Assert.Equal(0, resolved.ParamCount);
    }

    [Fact]
    public void Resolve_Object_Ctor_MapsToCtorNop()
    {
        var resolved = ResolveMember("System", "Object", ".ctor", Sig(0x11));

        Assert.Equal("il2cpp::runtime::il2cpp_object_ctor_nop", resolved.CppName);
        Assert.False(resolved.ReturnsValue);
        Assert.True(resolved.IsInstance);
    }

    [Fact]
    public void Resolve_Exception_CtorParameterless_MapsToCtorNop()
    {
        var resolved = ResolveMember("System", "Exception", ".ctor", Sig(0x11));

        Assert.Equal("il2cpp::runtime::il2cpp_object_ctor_nop", resolved.CppName);
        Assert.False(resolved.ReturnsValue);
        Assert.True(resolved.IsInstance);
    }

    // 既有 Object 成员不得被 .ctor 臂截断（回归）。
    [Fact]
    public void Resolve_Object_GetHashCode_StillMapsToObjectHashCode()
    {
        var resolved = ResolveMember("System", "Object", "GetHashCode", Sig(0x08));

        Assert.Equal("il2cpp::runtime::icall_object_get_hash_code", resolved.CppName);
    }

    // 既有 IConvertible 成员不得被截断（同一共用 body）。
    [Fact]
    public void Resolve_IConvertible_GetTypeCode_StillMaps()
    {
        var resolved = ResolveMember("System", "IConvertible", "GetTypeCode", Sig(0x11));

        Assert.Equal("il2cpp::runtime::icall_object_get_type_code", resolved.CppName);
    }

    private static ResolvedMethod ResolveMember(string ns, string typeName, string memberName, byte[] signature)
    {
        using var reader = new PEReader(Synthesize(ns, typeName, memberName, signature));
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
        var sysTypeRef = mdb.AddTypeReference(asmRef, mdb.GetOrAddString("System"), mdb.GetOrAddString("Type"));
        var typeCoded = (byte)((MetadataTokens.GetRowNumber(sysTypeRef) << 2) | 1);
        var fixedSig = signature.SelectMany(b => b is 0x11 or 0x12
            ? new[] { b, typeCoded }
            : new[] { b }).ToArray();
        var typeRef = mdb.AddTypeReference(asmRef, mdb.GetOrAddString(ns), mdb.GetOrAddString(typeName));
        mdb.AddMemberReference(typeRef, mdb.GetOrAddString(memberName), mdb.GetOrAddBlob(fixedSig));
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
