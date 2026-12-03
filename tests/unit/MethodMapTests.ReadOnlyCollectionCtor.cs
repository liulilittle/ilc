using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Il2Cpp.Transpiler.Emit;
using Il2Cpp.Transpiler.Model;
using Xunit;

// 轮225续：System.Collections.ObjectModel.ReadOnlyCollection`1 .ctor(IList<T>)。
// TryMapReadOnlyCollection 只覆盖 get_Count/get_Item/Contains/IndexOf/CopyTo/GetEnumerator；
// .ctor(IList<T>) 尚无臂 → 落到生成名路径（未链接）。测试先 RED（确认当前无臂），再补臂 → GREEN。
public class MethodMapTestsReadOnlyCollectionCtor
{
    const string RoCInt = "ReadOnlyCollection`1_int";
    const string RoCString = "ReadOnlyCollection`1_string";

    //--------------------------------------------------------------------------
    // ReadOnlyCollection`1<int>.ctor(IList<int>)
    //--------------------------------------------------------------------------
    [Fact]
    public void Resolve_ReadOnlyCollection_Int_Ctor_IList_MapsToCreateList()
    {
        // .ctor(IList<int>): CLASS param -> 0x12 0x09 (System.Object TypeRef row2)
        var resolved = ResolveMember(Synthesize(RoCInt, ".ctor",
            Blob(0x20, 0x01, 0x01, 0x12, 0x09)), ".ctor", RoCInt);

        Assert.Equal("il2cpp::il2cpp_readonlycollection_create_list", resolved.CppName);
        Assert.Equal(1, resolved.ParamCount);
        Assert.Equal(new[] { "", "" }, resolved.ParamTypeNames);
    }

    //--------------------------------------------------------------------------
    // ReadOnlyCollection`1<string>.ctor(IList<string>)
    //--------------------------------------------------------------------------
    [Fact]
    public void Resolve_ReadOnlyCollection_String_Ctor_IList_MapsToCreateList()
    {
        var resolved = ResolveMember(Synthesize(RoCString, ".ctor",
            Blob(0x20, 0x01, 0x01, 0x12, 0x09)), ".ctor", RoCString);

        Assert.Equal("il2cpp::il2cpp_readonlycollection_create_list", resolved.CppName);
        Assert.Equal(1, resolved.ParamCount);
        Assert.Equal(new[] { "", "" }, resolved.ParamTypeNames);
    }

    //--------------------------------------------------------------------------
    // ReadOnlyCollection`1 .ctor with no args -> LOUD (invalid shape)
    //--------------------------------------------------------------------------
    [Fact]
    public void Resolve_ReadOnlyCollection_Ctor_NoArgs_ThrowsLoud()
    {
        var ex = Assert.Throws<NotSupportedException>(() =>
            ResolveMember(Synthesize(RoCInt, ".ctor",
                Blob(0x20, 0x00, 0x01)), ".ctor", RoCInt));

        Assert.Contains("ReadOnlyCollection`1", ex.Message);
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

    // TypeRef rows: 1=ReadOnlyCollection`1, 2=System.Object (for CLASS(0x12) params)
    private static MemoryStream Synthesize(string typeName, string memberName, byte[] signature)
    {
        var mdb = new MetadataBuilder();
        mdb.AddModule(0, mdb.GetOrAddString("synthetic.dll"), mdb.GetOrAddGuid(Guid.NewGuid()),
            default(GuidHandle), default(GuidHandle));
        var asmRef = mdb.AddAssemblyReference(mdb.GetOrAddString("mscorlib"),
            new Version(4, 0, 0, 0), default(StringHandle), default(BlobHandle), 0, default(BlobHandle));
        var rocRef = mdb.AddTypeReference(asmRef, mdb.GetOrAddString("System.Collections.ObjectModel"),
            mdb.GetOrAddString(typeName));
        var objectRef = mdb.AddTypeReference(asmRef, mdb.GetOrAddString("System"), mdb.GetOrAddString("Object"));
        mdb.AddMemberReference(rocRef, mdb.GetOrAddString(memberName), mdb.GetOrAddBlob(signature));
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
