using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Il2Cpp.Transpiler.Emit;
using Il2Cpp.Transpiler.Model;
using Xunit;

// 轮 128: System.String.GetEnumerator + System.CharEnumerator 成员.
// net48 实测: Current 在 MoveNext 前/末尾后抛 InvalidOperationException;
// MoveNext 首次到 index 0; Reset 重置; null receiver -> NullReferenceException.
// String.GetEnumerator 签名: () -> CharEnumerator.
// CharEnumerator 成员签名: MoveNext() -> bool, get_Current() -> char,
// Reset() -> void.
public class MethodMapTestsCharEnumerator128
{
    [Fact]
    public void Resolve_StringGetEnumerator_MapsToRuntimeEntry()
    {
        var resolved = ResolveString("GetEnumerator");
        Assert.Equal("il2cpp::runtime::icall_string_get_enumerator", resolved.CppName);
        Assert.True(resolved.ReturnsRef);
        Assert.Equal(0, resolved.ParamCount);
        Assert.Equal("System.CharEnumerator", resolved.ReturnTypeName);
    }

    [Fact]
    public void Resolve_CharEnumeratorMembers_Mapped()
    {
        Assert.Equal("il2cpp::runtime::il2cpp_char_enumerator_move_next",
            ResolveOwner("System", "CharEnumerator", "MoveNext", Sig(0, 0x01)).CppName);
        Assert.Equal("il2cpp::runtime::il2cpp_char_enumerator_get_current",
            ResolveOwner("System", "CharEnumerator", "get_Current", Sig(0, 0x03)).CppName);
        Assert.Equal("il2cpp::runtime::il2cpp_char_enumerator_reset",
            ResolveOwner("System", "CharEnumerator", "Reset", Sig(0, 0x01)).CppName);
    }

    private static ResolvedMethod ResolveString(string memberName)
        => ResolveOwner("System", "String", memberName, Sig(0, 0x01));

    private static ResolvedMethod ResolveOwner(string ns, string ownerType, string memberName, byte[] signature)
    {
        using var pe = new PEReader(Synthesize(ns, ownerType, memberName, signature));
        var md = pe.GetMetadataReader();
        var handle = md.MemberReferences.Single(h => md.GetString(md.GetMemberReference(h).Name) == memberName);
        return MethodRefResolver.Resolve(md, MetadataTokens.GetToken(handle), Array.Empty<TypeDef>());
    }

    private static byte[] Sig(int count, byte ret, bool instance = true)
    {
        var bytes = new byte[3];
        bytes[0] = instance ? (byte)0x20 : (byte)0x00;
        bytes[1] = (byte)count;
        bytes[2] = ret;
        return bytes;
    }

    private static MemoryStream Synthesize(string ownerNamespace, string ownerType, string memberName,
        byte[] signature)
    {
        var mdb = new MetadataBuilder();
        mdb.AddModule(0, mdb.GetOrAddString("synthetic.dll"), mdb.GetOrAddGuid(Guid.NewGuid()),
            default(GuidHandle), default(GuidHandle));
        var asmRef = mdb.AddAssemblyReference(mdb.GetOrAddString("mscorlib"),
            new Version(4, 0, 0, 0), default(StringHandle), default(BlobHandle), 0, default(BlobHandle));
        var typeRef = mdb.AddTypeReference(asmRef, mdb.GetOrAddString(ownerNamespace),
            mdb.GetOrAddString(ownerType));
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
