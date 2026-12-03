using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Il2Cpp.Transpiler.Emit;
using Il2Cpp.Transpiler.Model;
using Xunit;

// 轮225续：System.Collections.Generic.KeyValuePair`2 .ctor(K,V) / ToString()。
// TryMapDictEnumeration 仅覆盖 get_Key/get_Value；.ctor 与 ToString 尚无臂 →
// 落到生成名路径（未链接）。测试先 RED（确认当前无臂），再补臂 → GREEN。
public class MethodMapTestsKeyValuePairCtorToString
{
    const string KvpIntString = "KeyValuePair`2_int_string";
    const string KvpStringInt = "KeyValuePair`2_string_int";
    const string KvpIntStringFull = "System.Collections.Generic.KeyValuePair`2_int_string";
    const string KvpStringIntFull = "System.Collections.Generic.KeyValuePair`2_string_int";

    //--------------------------------------------------------------------------
    // KeyValuePair`2 .ctor(K,V) -- count == 2 (per-field stores via emitter)
    //--------------------------------------------------------------------------
    [Fact]
    public void Resolve_Kvp_IntString_Ctor_MapsToStructCtor()
    {
        // .ctor(int32, string): ps = [0x08, 0x0E]
        var resolved = ResolveMember(Synthesize(KvpIntString, ".ctor",
            Blob(0x20, 0x02, 0x01, 0x08, 0x0E)), ".ctor", KvpIntStringFull);

        Assert.Equal(ValueTupleSupportCtorSuffix(KvpIntStringFull), resolved.CppName);
        Assert.Equal(2, resolved.ParamCount);
        Assert.False(resolved.IsInstance);
        Assert.Equal(new[] { "tupctor", "tupctor" }, resolved.ParamTypeNames);
    }

    [Fact]
    public void Resolve_Kvp_StringInt_Ctor_MapsToStructCtor()
    {
        // .ctor(string, int32): ps = [0x0E, 0x08]
        var resolved = ResolveMember(Synthesize(KvpStringInt, ".ctor",
            Blob(0x20, 0x02, 0x01, 0x0E, 0x08)), ".ctor", KvpStringIntFull);

        Assert.Equal(ValueTupleSupportCtorSuffix(KvpStringIntFull), resolved.CppName);
        Assert.Equal(2, resolved.ParamCount);
        Assert.False(resolved.IsInstance);
        Assert.Equal(new[] { "tupctor", "tupctor" }, resolved.ParamTypeNames);
    }

    //--------------------------------------------------------------------------
    // KeyValuePair`2 .ctor with no args -> LOUD (invalid shape)
    //--------------------------------------------------------------------------
    [Fact]
    public void Resolve_Kvp_Ctor_NoArgs_ThrowsLoud()
    {
        var ex = Assert.Throws<NotSupportedException>(() =>
            ResolveMember(Synthesize(KvpIntString, ".ctor",
                Blob(0x20, 0x00, 0x01)), ".ctor", KvpIntStringFull));

        Assert.Contains("KeyValuePair`2", ex.Message);
    }

    //--------------------------------------------------------------------------
    // KeyValuePair`2 ToString() -- count == 0, ReturnsRef=false
    //--------------------------------------------------------------------------
    [Fact]
    public void Resolve_Kvp_IntString_ToString_MapsToKvpToString()
    {
        // ToString(): count == 0
        var resolved = ResolveMember(Synthesize(KvpIntString, "ToString",
            Blob(0x20, 0x00, 0x0E)), "ToString", KvpIntStringFull);

        Assert.Equal("il2cpp::il2cpp_kvp_gen_int_string_to_string", resolved.CppName);
        Assert.Equal(0, resolved.ParamCount);
        Assert.False(resolved.IsInstance);
        Assert.Equal("System.String", resolved.ReturnTypeName);
    }

    [Fact]
    public void Resolve_Kvp_StringInt_ToString_MapsToKvpToString()
    {
        var resolved = ResolveMember(Synthesize(KvpStringInt, "ToString",
            Blob(0x20, 0x00, 0x0E)), "ToString", KvpStringIntFull);

        Assert.Equal("il2cpp::il2cpp_kvp_si_to_string", resolved.CppName);
        Assert.Equal(0, resolved.ParamCount);
        Assert.False(resolved.IsInstance);
        Assert.Equal("System.String", resolved.ReturnTypeName);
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

    // TypeRef rows: 1=System.Collections.Generic.KeyValuePair`2, 2=System.Int32, 3=System.String
    private static MemoryStream Synthesize(string typeName, string memberName, byte[] signature)
    {
        var mdb = new MetadataBuilder();
        mdb.AddModule(0, mdb.GetOrAddString("synthetic.dll"), mdb.GetOrAddGuid(Guid.NewGuid()),
            default(GuidHandle), default(GuidHandle));
        var asmRef = mdb.AddAssemblyReference(mdb.GetOrAddString("mscorlib"),
            new Version(4, 0, 0, 0), default(StringHandle), default(BlobHandle), 0, default(BlobHandle));
        var kvpRef = mdb.AddTypeReference(asmRef, mdb.GetOrAddString("System.Collections.Generic"),
            mdb.GetOrAddString(typeName));
        var int32Ref = mdb.AddTypeReference(asmRef, mdb.GetOrAddString("System"), mdb.GetOrAddString("Int32"));
        var stringRef = mdb.AddTypeReference(asmRef, mdb.GetOrAddString("System"), mdb.GetOrAddString("String"));
        mdb.AddMemberReference(kvpRef, mdb.GetOrAddString(memberName), mdb.GetOrAddBlob(signature));
        var root = new MetadataRootBuilder(mdb, "v4.0.30319");
        var peBuilder = new ManagedPEBuilder(new PEHeaderBuilder(
                machine: Machine.I386,
                imageCharacteristics: Characteristics.ExecutableImage | Characteristics.Dll),
            root, new BlobBuilder());
        var blob = new BlobBuilder();
        peBuilder.Serialize(blob);
        return new MemoryStream(blob.ToArray());
    }

    static string ValueTupleSupportCtorSuffix(string fullName)
    {
        // Emit's vctor_ arm generates "{T}_ctor" -- for KeyValuePair the
        // emitter folds per-field stores; the resolver returns the struct ctor
        // name with receiverType as instantiation name.
        var cpp = TypeEmitterSanitize(fullName);
        return cpp + "_ctor";
    }

    static string TypeEmitterSanitize(string s)
    {
        return string.Join("_", s.Split('.', '+', '`', '<', '>', ',', '[', ']', '='));
    }
}
