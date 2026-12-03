using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Il2Cpp.Transpiler.Emit;
using Il2Cpp.Transpiler.Model;
using Xunit;

// 轮 132: Dictionary`2 remaining surface -- ContainsValue / get_Comparer /
// GetObjectData / OnDeserialization. The receiver hint is the tracked
// "Dictionary`2_string_int" instance name (the dictsi domain), the same
// convention MethodMapTests.Dictionary uses for every other dictionary arm.
//
// Real net48 MemberRef blobs (generic definition signatures, probe-verified):
//   ContainsValue(TValue)              20 01 02 13 01      -> ps [13]
//   get_Comparer()                     20 00 12 15 12 ... -> ps [] (count 0)
//   GetObjectData(SerializationInfo, StreamingContext)
//                                      20 02 01 12 11 12 0C -> ps [12,11]
//   OnDeserialization(object)          20 01 01 1C          -> ps [1C]
public class MethodMapTestsDictionary132
{
    [Fact]
    public void Resolve_ContainsValue_MapsToValueScan()
    {
        var r = ResolveMember(Synthesize("ContainsValue", Blob(0x20, 0x01, 0x02, 0x13, 0x01)), "ContainsValue");
        Assert.Equal("il2cpp::runtime::icall_dict_si_contains_value", r.CppName);
        Assert.True(r.IsInstance);
        Assert.True(r.ReturnsValue);
        Assert.False(r.ReturnsRef);
        Assert.Equal(1, r.ParamCount);
        Assert.Equal(new[] { "", "i" }, r.ParamTypeNames);
    }

    [Fact]
    public void Resolve_GetComparer_MapsToDefaultStringComparer()
    {
        var r = ResolveMember(Synthesize("get_Comparer", Blob(0x20, 0x00, 0x12, 0x05)), "get_Comparer");
        Assert.Equal("il2cpp::runtime::icall_dict_si_get_comparer", r.CppName);
        Assert.True(r.IsInstance);
        Assert.True(r.ReturnsRef);
        Assert.Equal("System.Collections.Generic.EqualityComparer`1_string", r.ReturnTypeName);
    }

    [Fact]
    public void Resolve_GetObjectData_MapsToNoopIcall()
    {
        var r = ResolveMember(Synthesize("GetObjectData", Blob(0x20, 0x02, 0x01, 0x12, 0x05, 0x11, 0x05)), "GetObjectData");
        Assert.Equal("il2cpp::runtime::icall_dict_si_get_object_data", r.CppName);
        Assert.True(r.IsInstance);
        Assert.False(r.ReturnsValue);
        Assert.Equal(2, r.ParamCount);
    }

    [Fact]
    public void Resolve_OnDeserialization_MapsToNoopIcall()
    {
        var r = ResolveMember(Synthesize("OnDeserialization", Blob(0x20, 0x01, 0x01, 0x1C)), "OnDeserialization");
        Assert.Equal("il2cpp::runtime::icall_dict_si_on_deserialization", r.CppName);
        Assert.True(r.IsInstance);
        Assert.False(r.ReturnsValue);
        Assert.Equal(1, r.ParamCount);
    }

    private static ResolvedMethod ResolveMember(MemoryStream pe, string memberName)
    {
        using var reader = new PEReader(pe);
        var md = reader.GetMetadataReader();
        var handle = md.MemberReferences.Single(h => md.GetString(md.GetMemberReference(h).Name) == memberName);
        return MethodRefResolver.Resolve(md, MetadataTokens.GetToken(handle), Array.Empty<TypeDef>(),
            "System.Collections.Generic.Dictionary`2_string_int", false, null, null);
    }

    private static byte[] Blob(params byte[] bytes) => bytes;

    private static MemoryStream Synthesize(string memberName, byte[] signature)
    {
        var mdb = new MetadataBuilder();
        mdb.AddModule(0, mdb.GetOrAddString("synthetic.dll"), mdb.GetOrAddGuid(Guid.NewGuid()),
            default(GuidHandle), default(GuidHandle));
        var asmRef = mdb.AddAssemblyReference(mdb.GetOrAddString("mscorlib"),
            new Version(4, 0, 0, 0), default(StringHandle), default(BlobHandle), 0, default(BlobHandle));
        var typeRef = mdb.AddTypeReference(asmRef,
            mdb.GetOrAddString("System.Collections.Generic"), mdb.GetOrAddString("Dictionary`2"));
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
