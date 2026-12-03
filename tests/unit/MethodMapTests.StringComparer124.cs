using System;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Il2Cpp.Transpiler.Emit;
using Il2Cpp.Transpiler.Model;
using Xunit;

// 轮 124: System.StringComparer.Create(CultureInfo, bool) 的映射断言。
// 运行时把 net48 的 CultureAwareComparer 建模为 CurrentCulture[IgnoreCase]
// 单例, 故 Create 的 ignoreCase 决定返回哪个单例。
public class MethodMapStringComparer124Tests
{
    [Fact]
    public void Resolve_StringComparer_Create_MapsToFactory()
    {
        var m = ResolveMember(Synthesize("System", "StringComparer", "Create",
            Sig(0x12, 0x12, 0x02)), "Create");
        Assert.Equal("il2cpp::il2cpp_string_comparer_create", m.CppName);
        Assert.False(m.IsInstance);
        Assert.True(m.ReturnsValue);
        Assert.Equal(2, m.ParamCount);
        Assert.Equal("System.StringComparer.CurrentCultureIgnoreCase", m.ReturnTypeName);
    }

    // 反证: 元数据里没有的 arity 形态不得套用该臂。
    [Fact]
    public void Resolve_StringComparer_Create_Arity1_NotMapped()
    {
        var m = ResolveMember(Synthesize("System", "StringComparer", "Create",
            Sig(0x12, 0x12)), "Create");
        Assert.NotEqual("il2cpp::il2cpp_string_comparer_create", m.CppName);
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
        var need = 3 + (ret == 0x12 ? 1 : 0) + ps.Length + ps.Count(p => p == 0x12 || p == 0x11);
        var bytes = new byte[need];
        bytes[0] = 0x00;
        bytes[1] = (byte)ps.Length;
        bytes[2] = ret;
        var idx = 3;
        if (ret == 0x12) { bytes[idx++] = 0x05; }
        foreach (var p in ps)
        {
            bytes[idx++] = p;
            if (p == 0x12 || p == 0x11) bytes[idx++] = 0x05;
        }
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
