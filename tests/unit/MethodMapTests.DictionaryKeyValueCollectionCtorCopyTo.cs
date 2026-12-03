using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Il2Cpp.Transpiler.Emit;
using Il2Cpp.Transpiler.Model;
using Xunit;

// 轮225续：Dictionary`2+KeyCollection / Dictionary`2+ValueCollection ctor+CopyTo 剩余条目。
// 目前 TryMapDictCollection 只覆盖 GetEnumerator/get_Count；.ctor(IDictionary) 与
// CopyTo(Array,int)/CopyTo(T[],int) 尚无臂 → 落到生成名路径（未链接）。
// 测试先 RED（确认当前无臂），再补臂 → GREEN。
public class MethodMapTestsDictionaryKeyValueCollectionCtorCopyTo
{
    const string KeyCollection = "Dictionary`2+KeyCollection";
    const string ValueCollection = "Dictionary`2+ValueCollection";
    const string DictReceiver = "System.Collections.Generic.Dictionary`2_string_int";

    //--------------------------------------------------------------------------
    // KeyCollection .ctor(IDictionary<string,int>)
    //--------------------------------------------------------------------------
    [Fact]
    public void Resolve_KeyCollection_Ctor_IDictionary_MapsToDictSiCtor()
    {
        // .ctor(IDictionary): CLASS param -> 0x12 0x09 (System.Object TypeRef row2)
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", KeyCollection, ".ctor",
            Blob(0x20, 0x01, 0x01, 0x12, 0x09)), ".ctor", DictReceiver);

        Assert.Equal("il2cpp::runtime::icall_dict_si_keycollection_ctor", resolved.CppName);
        Assert.Equal(1, resolved.ParamCount);
        Assert.Equal(new[] { "", "" }, resolved.ParamTypeNames);
    }

    //--------------------------------------------------------------------------
    // KeyCollection CopyTo(Array, int) -- ICollection non-generic
    //--------------------------------------------------------------------------
    [Fact]
    public void Resolve_KeyCollection_CopyTo_Array_Int_MapsToDictSiCopyToArray()
    {
        // CopyTo(Array, int): SZARRAY(System.Object) 0x1D 0x12 0x09, int32 0x08
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", KeyCollection, "CopyTo",
            Blob(0x20, 0x02, 0x01, 0x1D, 0x12, 0x09, 0x08)), "CopyTo", DictReceiver);

        Assert.Equal("il2cpp::runtime::icall_dict_si_copy_to_array", resolved.CppName);
        Assert.Equal(2, resolved.ParamCount);
        Assert.Equal(new[] { "", "", "i" }, resolved.ParamTypeNames);
    }

    //--------------------------------------------------------------------------
    // ValueCollection .ctor(IDictionary<string,int>)
    //--------------------------------------------------------------------------
    [Fact]
    public void Resolve_ValueCollection_Ctor_IDictionary_MapsToDictSiCtor()
    {
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", ValueCollection, ".ctor",
            Blob(0x20, 0x01, 0x01, 0x12, 0x09)), ".ctor", DictReceiver);

        Assert.Equal("il2cpp::runtime::icall_dict_si_valuecollection_ctor", resolved.CppName);
        Assert.Equal(1, resolved.ParamCount);
        Assert.Equal(new[] { "", "" }, resolved.ParamTypeNames);
    }

    //--------------------------------------------------------------------------
    // ValueCollection CopyTo(Array, int) -- ICollection non-generic
    //--------------------------------------------------------------------------
    [Fact]
    public void Resolve_ValueCollection_CopyTo_Array_Int_MapsToDictSiCopyToArray()
    {
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", ValueCollection, "CopyTo",
            Blob(0x20, 0x02, 0x01, 0x1D, 0x12, 0x09, 0x08)), "CopyTo", DictReceiver);

        Assert.Equal("il2cpp::runtime::icall_dict_si_copy_to_array", resolved.CppName);
        Assert.Equal(2, resolved.ParamCount);
        Assert.Equal(new[] { "", "", "i" }, resolved.ParamTypeNames);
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

    // TypeRef rows: 1=Dictionary`2+KeyCollection/+ValueCollection,
    // 2=System.Object (for CLASS(0x12) params)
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
