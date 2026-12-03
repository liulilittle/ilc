using System;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Il2Cpp.Transpiler.Emit;
using Il2Cpp.Transpiler.Model;
using Xunit;

// 轮 123: System.Type 的 6 条 core unmapped 面单元断言。
//   ToString                -> ::identity:: (Type 值是 full-name string)
//   GetHashCode             -> icall_string_get_hash_code
//   get_MemberType          -> il2cpp_memberinfo_get_member_type
//   get_DeclaringType       -> il2cpp_memberinfo_get_declaring_type
//   get_ReflectedType       -> il2cpp_memberinfo_get_reflected_type
//   get_UnderlyingSystemType-> ::identity::
// 这些是 owner 级臂: csc 的真实调用点把 ToString/GetHashCode 发到
// Object、把 MemberType/DeclaringType/ReflectedType 发到 MemberInfo,
// 故 difftest 的真实路径不经 Type 臂; 探测的 owner 级查询才是红证来源。
public class MethodMapType123Tests
{
    [Fact]
    public void Resolve_Type_ToString_IsIdentity()
    {
        var m = ResolveMember(Synthesize("System", "Type", "ToString", Sig(0x0E)), "ToString");
        Assert.Equal(ResolvedMethod.IdentityMarker, m.CppName);
        Assert.True(m.IsInstance);
        Assert.Equal("System.String", m.ReturnTypeName);
    }

    [Fact]
    public void Resolve_Type_GetHashCode_MapsToStringHash()
    {
        var m = ResolveMember(Synthesize("System", "Type", "GetHashCode", Sig(0x08)), "GetHashCode");
        Assert.Equal("il2cpp::runtime::icall_string_get_hash_code", m.CppName);
        Assert.True(m.IsInstance);
        Assert.True(m.ReturnsValue);
    }

    [Fact]
    public void Resolve_Type_get_MemberType_MapsToMemberInfoKind()
    {
        var m = ResolveMember(Synthesize("System", "Type", "get_MemberType", SigClassReturn()), "get_MemberType");
        Assert.Equal("il2cpp::il2cpp_memberinfo_get_member_type", m.CppName);
        Assert.True(m.IsInstance);
        Assert.True(m.ReturnsValue);
    }

    [Fact]
    public void Resolve_Type_get_DeclaringType_MapsToMemberInfoDeclaring()
    {
        var m = ResolveMember(Synthesize("System", "Type", "get_DeclaringType", SigClassReturn()), "get_DeclaringType");
        Assert.Equal("il2cpp::il2cpp_memberinfo_get_declaring_type", m.CppName);
        Assert.True(m.IsInstance);
        Assert.Equal("System.Type", m.ReturnTypeName);
    }

    [Fact]
    public void Resolve_Type_get_ReflectedType_MapsToMemberInfoReflected()
    {
        var m = ResolveMember(Synthesize("System", "Type", "get_ReflectedType", SigClassReturn()), "get_ReflectedType");
        Assert.Equal("il2cpp::il2cpp_memberinfo_get_reflected_type", m.CppName);
        Assert.True(m.IsInstance);
        Assert.Equal("System.Type", m.ReturnTypeName);
    }

    [Fact]
    public void Resolve_Type_get_UnderlyingSystemType_IsIdentity()
    {
        var m = ResolveMember(Synthesize("System", "Type", "get_UnderlyingSystemType", SigClassReturn()), "get_UnderlyingSystemType");
        Assert.Equal(ResolvedMethod.IdentityMarker, m.CppName);
        Assert.True(m.IsInstance);
        Assert.Equal("System.Type", m.ReturnTypeName);
    }

    private static byte[] SigClassReturn() { var b = Sig(0x12); return b; }

    private static ResolvedMethod ResolveMember(MemoryStream pe, string memberName, string? receiverType = null)
    {
        using var reader = new PEReader(pe);
        var md = reader.GetMetadataReader();
        var handle = md.MemberReferences.Single(h => md.GetString(md.GetMemberReference(h).Name) == memberName);
        return MethodRefResolver.Resolve(md, MetadataTokens.GetToken(handle), Array.Empty<TypeDef>(),
            receiverType, false, receiverType);
    }

    private static byte[] Sig(byte ret, params byte[] ps)
    {
        var extra = ret == 0x12 || (ps.Length > 0 && ps[0] == 0x12) ? 1 : 0;
        var bytes = new byte[3 + ps.Length + extra];
        bytes[0] = 0x00;
        bytes[1] = (byte)ps.Length;
        bytes[2] = ret;
        var idx = 3;
        if (ret == 0x12) { bytes[idx++] = 0x05; }
        Array.Copy(ps, 0, bytes, idx, ps.Length);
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
