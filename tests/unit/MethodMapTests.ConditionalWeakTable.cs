using System;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Il2Cpp.Transpiler.Emit;
using Il2Cpp.Transpiler.Model;
using Xunit;

// 轮225→本轮：ConditionalWeakTable`2 从整 owner LOUD 切为真实 icall 映射。
// 本运行时模型用退化 N:M 弱表实现（src/runtime/src/cwt.cpp：key 弱槽 + value
// 强 root range），Run Action/Add/TryGetValue/Remove 均映射 icall_cwt_*。
// GetKeys/GetValues/GetValue 保留 LOUD（需要数组分配/抛-if-absent，未建模）。
public class MethodMapTestsConditionalWeakTable
{
    // CLASS object param = 0x12 + TypeRefRow2(0x09)
    private const byte TrefObject = 0x09;

    [Fact]
    public void Resolve_ConditionalWeakTable_Add_Resolves()
    {
        // CLASS object param = 0x12 + TypeRefRow2(0x09), twice (K,V)
        var resolved = ResolveMember(Synthesize("System.Runtime.CompilerServices", "ConditionalWeakTable`2", "Add",
            Blob(0x20, 0x02, 0x01, 0x12, TrefObject, 0x12, TrefObject)), "Add");

        Assert.Equal("il2cpp::runtime::icall_cwt_add", resolved.CppName);
        Assert.Equal(2, resolved.ParamCount);
        Assert.True(resolved.IsInstance); // instance receiver is args[0] (the CWT object)
        Assert.Equal("", resolved.ParamTypeNames![0]);
        Assert.Equal("", resolved.ParamTypeNames![1]);
        Assert.Equal("", resolved.ParamTypeNames![2]);
    }

    [Fact]
    public void Resolve_ConditionalWeakTable_TryGetValue_Resolves()
    {
        // CLASS object param = 0x12 + TypeRefRow2(0x09), BYREF CLASS object = 0x10 0x12 0x09
        var resolved = ResolveMember(Synthesize("System.Runtime.CompilerServices", "ConditionalWeakTable`2", "TryGetValue",
            Blob(0x20, 0x02, 0x02, 0x12, TrefObject, 0x10, 0x12, TrefObject)), "TryGetValue");

        Assert.Equal("il2cpp::runtime::icall_cwt_try_get_value", resolved.CppName);
        Assert.Equal(2, resolved.ParamCount);
        Assert.Equal("", resolved.ParamTypeNames![0]);
        Assert.Equal("", resolved.ParamTypeNames![1]);
        Assert.Equal("addr:o", resolved.ParamTypeNames![2]);
    }

    [Fact]
    public void Resolve_ConditionalWeakTable_Remove_Resolves()
    {
        var resolved = ResolveMember(Synthesize("System.Runtime.CompilerServices", "ConditionalWeakTable`2", "Remove",
            Blob(0x20, 0x01, 0x01, 0x12, TrefObject)), "Remove");

        Assert.Equal("il2cpp::runtime::icall_cwt_remove", resolved.CppName);
        Assert.Equal(1, resolved.ParamCount);
        Assert.Equal("", resolved.ParamTypeNames![0]);
        Assert.Equal("", resolved.ParamTypeNames![1]);
    }

    [Fact]
    public void Resolve_ConditionalWeakTable_GetKeys_ThrowsLoud()
    {
        // CLASS object return = 0x12 + TypeRefRow2(0x09)
        var ex = Assert.Throws<NotSupportedException>(() =>
            ResolveMember(Synthesize("System.Runtime.CompilerServices", "ConditionalWeakTable`2", "GetKeys",
                Blob(0x20, 0x00, 0x12, TrefObject)), "GetKeys"));

        Assert.Contains("LOUD whitelist", ex.Message);
        Assert.Contains("ConditionalWeakTable`2", ex.Message);
        Assert.Contains("GetKeys", ex.Message);
    }

    [Fact]
    public void Resolve_ConditionalWeakTable_GetValues_ThrowsLoud()
    {
        var ex = Assert.Throws<NotSupportedException>(() =>
            ResolveMember(Synthesize("System.Runtime.CompilerServices", "ConditionalWeakTable`2", "GetValues",
                Blob(0x20, 0x00, 0x12, TrefObject)), "GetValues"));

        Assert.Contains("LOUD whitelist", ex.Message);
        Assert.Contains("ConditionalWeakTable`2", ex.Message);
        Assert.Contains("GetValues", ex.Message);
    }

    [Fact]
    public void Resolve_ConditionalWeakTable_GetValue_ThrowsLoud()
    {
        var ex = Assert.Throws<NotSupportedException>(() =>
            ResolveMember(Synthesize("System.Runtime.CompilerServices", "ConditionalWeakTable`2", "GetValue",
                Blob(0x20, 0x01, 0x01, 0x12, TrefObject)), "GetValue"));

        Assert.Contains("LOUD whitelist", ex.Message);
        Assert.Contains("ConditionalWeakTable`2", ex.Message);
        Assert.Contains("GetValue", ex.Message);
    }

    private static ResolvedMethod ResolveMember(MemoryStream pe, string memberName)
    {
        using var reader = new PEReader(pe);
        var md = reader.GetMetadataReader();
        var handle = md.MemberReferences.Single(h => md.GetString(md.GetMemberReference(h).Name) == memberName);
        return MethodRefResolver.Resolve(md, MetadataTokens.GetToken(handle), Array.Empty<TypeDef>(),
            null, false, null, null);
    }

    private static byte[] Blob(params byte[] bytes) => bytes;

    // TypeRef row 1 = ConditionalWeakTable`2, row 2 = System.Object
    private static MemoryStream Synthesize(string ns, string typeName, string memberName, byte[] signature)
    {
        var mdb = new MetadataBuilder();
        mdb.AddModule(0, mdb.GetOrAddString("synthetic.dll"), mdb.GetOrAddGuid(Guid.NewGuid()),
            default(GuidHandle), default(GuidHandle));
        var asmRef = mdb.AddAssemblyReference(mdb.GetOrAddString("mscorlib"),
            new Version(4, 0, 0, 0), default(StringHandle), default(BlobHandle), 0, default(BlobHandle));
        var typeRef = mdb.AddTypeReference(asmRef, mdb.GetOrAddString(ns), mdb.GetOrAddString(typeName));
        var objectRef = mdb.AddTypeReference(asmRef, mdb.GetOrAddString("System"), mdb.GetOrAddString("Object"));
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
