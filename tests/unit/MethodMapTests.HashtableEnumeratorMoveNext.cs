using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Il2Cpp.Transpiler.Emit;
using Il2Cpp.Transpiler.Model;
using Xunit;

// 轮225续：System.Collections.IDictionaryEnumerator (Hashtable+Enumerator)
// MoveNext() → icall_hashtable_enumerator_move_next。
// TryMapHashtableEnumerator 现有 get_Key/get_Value/get_Current/Reset；
// MoveNext 尚无臂 → 落到生成名路径（未链接）。测试先 RED（确认当前无臂），再补臂 → GREEN。
public class MethodMapTestsHashtableEnumeratorMoveNext
{
    const string Owner = "System.Collections.IDictionaryEnumerator";
    const string Receiver = "System.Collections.Hashtable+Enumerator";

    [Fact]
    public void Resolve_HashtableEnumerator_MoveNext_MapsToMoveNextIcall()
    {
        var resolved = ResolveMember(Synthesize(Owner, "MoveNext",
            Blob(0x20, 0x00, 0x01)), "MoveNext", Receiver);

        Assert.Equal("il2cpp::runtime::icall_hashtable_enumerator_move_next", resolved.CppName);
        Assert.Equal(0, resolved.ParamCount);
        Assert.True(resolved.ReturnsValue);
        Assert.False(resolved.ReturnsRef);
    }

    private static ResolvedMethod ResolveMember(MemoryStream pe, string memberName, string? receiverType = null)
    {
        using var reader = new PEReader(pe);
        var md = reader.GetMetadataReader();
        var handle = md.MemberReferences.Single(h => md.GetString(md.GetMemberReference(h).Name) == memberName);
        return MethodRefResolver.Resolve(md, MetadataTokens.GetToken(handle), Array.Empty<TypeDef>(),
            receiverType, false, null, null);
    }

    private static byte[] Blob(params byte[] bytes) => bytes;

    // TypeRef rows: 1=IDictionaryEnumerator
    private static MemoryStream Synthesize(string typeName, string memberName, byte[] signature)
    {
        var mdb = new MetadataBuilder();
        mdb.AddModule(0, mdb.GetOrAddString("synthetic.dll"), mdb.GetOrAddGuid(Guid.NewGuid()),
            default(GuidHandle), default(GuidHandle));
        var asmRef = mdb.AddAssemblyReference(mdb.GetOrAddString("mscorlib"),
            new Version(4, 0, 0, 0), default(StringHandle), default(BlobHandle), 0, default(BlobHandle));
        var enumRef = mdb.AddTypeReference(asmRef, mdb.GetOrAddString("System.Collections"),
            mdb.GetOrAddString(typeName.Substring(typeName.LastIndexOf('.') + 1)));
        mdb.AddMemberReference(enumRef, mdb.GetOrAddString(memberName), mdb.GetOrAddBlob(signature));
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
