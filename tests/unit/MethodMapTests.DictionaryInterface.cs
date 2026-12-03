using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Il2Cpp.Transpiler.Emit;
using Il2Cpp.Transpiler.Model;
using Xunit;

// IDictionary`2 / IReadOnlyDictionary`2 / ICollection`1 interface dispatch
// (receiver-gated on "System.Collections.Generic.Dictionary`2_string_int" --
// the dictsi domain). The interface owner is what csc emits when a callvirt
// targets the interface type (e.g. `IDictionary<string,int> d = ...; d["k"]`;
// `((IReadOnlyDictionary<string,int>)d).ContainsKey("k")`; the dictsi wrapper
// surfaces IDictionary/ICollection/IReadOnlyDictionary members on the same
// runtime object).
public class MethodMapTestsDictionaryInterface
{
    //--------------------------------------------------------------------------
    // IDictionary`2<string,int> -- instance members map to icall_dict_si_*
    //--------------------------------------------------------------------------
    [Fact]
    public void Resolve_IDictionary_GetItem_MapsToDictSiGet()
    {
        // instance int get_Item(string): real blob 20 01 13 01 13 00
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "IDictionary`2", "get_Item",
            Blob(0x20, 0x01, 0x13, 0x01, 0x13, 0x00)),
            "get_Item", receiverType: "System.Collections.Generic.Dictionary`2_string_int");

        Assert.Equal("il2cpp::runtime::icall_dict_si_get", resolved.CppName);
        Assert.True(resolved.IsInstance);
        Assert.Equal(1, resolved.ParamCount);
        Assert.Equal(new[] { "", "" }, resolved.ParamTypeNames);
    }

    [Fact]
    public void Resolve_IDictionary_SetItem_MapsToDictSiSet()
    {
        // instance void set_Item(string,int): real blob 20 02 01 13 00 13 01
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "IDictionary`2", "set_Item",
            Blob(0x20, 0x02, 0x01, 0x13, 0x00, 0x13, 0x01)),
            "set_Item", receiverType: "System.Collections.Generic.Dictionary`2_string_int");

        Assert.Equal("il2cpp::runtime::icall_dict_si_set", resolved.CppName);
        Assert.True(resolved.IsInstance);
        Assert.Equal(2, resolved.ParamCount);
        Assert.Equal(new[] { "", "", "i" }, resolved.ParamTypeNames);
    }

    [Fact]
    public void Resolve_IDictionary_Add_MapsToDictSiAdd()
    {
        // instance void Add(string,int): real blob 20 02 01 13 00 13 01
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "IDictionary`2", "Add",
            Blob(0x20, 0x02, 0x01, 0x13, 0x00, 0x13, 0x01)),
            "Add", receiverType: "System.Collections.Generic.Dictionary`2_string_int");

        Assert.Equal("il2cpp::runtime::icall_dict_si_add", resolved.CppName);
        Assert.True(resolved.IsInstance);
        Assert.Equal(2, resolved.ParamCount);
        Assert.Equal(new[] { "", "", "i" }, resolved.ParamTypeNames);
    }

    [Fact]
    public void Resolve_IDictionary_Remove_MapsToDictSiRemove()
    {
        // instance bool Remove(string): real blob 20 01 02 13 00
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "IDictionary`2", "Remove",
            Blob(0x20, 0x01, 0x02, 0x13, 0x00)),
            "Remove", receiverType: "System.Collections.Generic.Dictionary`2_string_int");

        Assert.Equal("il2cpp::runtime::icall_dict_si_remove", resolved.CppName);
        Assert.True(resolved.IsInstance);
        Assert.Equal(1, resolved.ParamCount);
        Assert.Equal(new[] { "", "" }, resolved.ParamTypeNames);
    }

    [Fact]
    public void Resolve_IDictionary_TryGetValue_MapsToDictSiTryGetValue()
    {
        // instance bool TryGetValue(string, int&): real blob 20 02 02 13 00 13 01 0x10 0x08
        // (out int is BYREF int32: 0x10 0x08)
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "IDictionary`2", "TryGetValue",
            Blob(0x20, 0x02, 0x02, 0x13, 0x00, 0x13, 0x01, 0x10, 0x08)),
            "TryGetValue", receiverType: "System.Collections.Generic.Dictionary`2_string_int");

        Assert.Equal("il2cpp::runtime::icall_dict_si_try_get_value", resolved.CppName);
        Assert.True(resolved.IsInstance);
        Assert.Equal(2, resolved.ParamCount);
        Assert.Equal(new[] { "", "", "" }, resolved.ParamTypeNames);
    }

    [Fact]
    public void Resolve_IDictionary_ContainsKey_MapsToDictSiContainsKey()
    {
        // instance bool ContainsKey(string): real blob 20 01 02 13 00
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "IDictionary`2", "ContainsKey",
            Blob(0x20, 0x01, 0x02, 0x13, 0x00)),
            "ContainsKey", receiverType: "System.Collections.Generic.Dictionary`2_string_int");

        Assert.Equal("il2cpp::runtime::icall_dict_si_contains_key", resolved.CppName);
        Assert.True(resolved.IsInstance);
        Assert.Equal(1, resolved.ParamCount);
        Assert.Equal(new[] { "", "" }, resolved.ParamTypeNames);
    }

    [Fact]
    public void Resolve_IDictionary_GetCount_MapsToDictSiGetCount()
    {
        // instance int get_Count(): real blob 20 00 08
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "IDictionary`2", "get_Count",
            Blob(0x20, 0x00, 0x08)),
            "get_Count", receiverType: "System.Collections.Generic.Dictionary`2_string_int");

        Assert.Equal("il2cpp::runtime::icall_dict_si_get_count", resolved.CppName);
        Assert.True(resolved.IsInstance);
        Assert.Equal(0, resolved.ParamCount);
        Assert.Equal(new[] { "" }, resolved.ParamTypeNames);
    }

    [Fact]
    public void Resolve_IDictionary_GetKeys_MapsToDictSiGetKeys()
    {
        // instance string[] get_Keys(): real blob 20 00 08 (return type int,
        // overridden by ReturnTypeName "System.String[]")
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "IDictionary`2", "get_Keys",
            Blob(0x20, 0x00, 0x08)),
            "get_Keys", receiverType: "System.Collections.Generic.Dictionary`2_string_int");

        Assert.Equal("il2cpp::runtime::icall_dict_si_get_keys", resolved.CppName);
        Assert.True(resolved.IsInstance);
        Assert.Equal(0, resolved.ParamCount);
        Assert.True(resolved.ReturnsRef);
        Assert.Equal("System.String[]", resolved.ReturnTypeName);
    }

    [Fact]
    public void Resolve_IDictionary_GetValues_MapsToDictSiGetValues()
    {
        // instance int[] get_Values(): real blob 20 00 08
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "IDictionary`2", "get_Values",
            Blob(0x20, 0x00, 0x08)),
            "get_Values", receiverType: "System.Collections.Generic.Dictionary`2_string_int");

        Assert.Equal("il2cpp::runtime::icall_dict_si_get_values", resolved.CppName);
        Assert.True(resolved.IsInstance);
        Assert.Equal(0, resolved.ParamCount);
        Assert.True(resolved.ReturnsRef);
        Assert.Equal("System.Int32[]", resolved.ReturnTypeName);
    }

    //--------------------------------------------------------------------------
    // IReadOnlyDictionary`2<string,int> -- read-only view over the dictsi wrapper
    //--------------------------------------------------------------------------
    [Fact]
    public void Resolve_IReadOnlyDictionary_GetItem_MapsToDictSiGet()
    {
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "IReadOnlyDictionary`2", "get_Item",
            Blob(0x20, 0x01, 0x13, 0x01, 0x13, 0x00)),
            "get_Item", receiverType: "System.Collections.Generic.Dictionary`2_string_int");

        Assert.Equal("il2cpp::runtime::icall_dict_si_get", resolved.CppName);
        Assert.Equal(1, resolved.ParamCount);
        Assert.Equal(new[] { "", "" }, resolved.ParamTypeNames);
    }

    [Fact]
    public void Resolve_IReadOnlyDictionary_ContainsKey_MapsToDictSiContainsKey()
    {
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "IReadOnlyDictionary`2", "ContainsKey",
            Blob(0x20, 0x01, 0x02, 0x13, 0x00)),
            "ContainsKey", receiverType: "System.Collections.Generic.Dictionary`2_string_int");

        Assert.Equal("il2cpp::runtime::icall_dict_si_contains_key", resolved.CppName);
        Assert.Equal(1, resolved.ParamCount);
        Assert.Equal(new[] { "", "" }, resolved.ParamTypeNames);
    }

    [Fact]
    public void Resolve_IReadOnlyDictionary_TryGetValue_MapsToDictSiTryGetValue()
    {
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "IReadOnlyDictionary`2", "TryGetValue",
            Blob(0x20, 0x02, 0x02, 0x13, 0x00, 0x13, 0x01, 0x10, 0x08)),
            "TryGetValue", receiverType: "System.Collections.Generic.Dictionary`2_string_int");

        Assert.Equal("il2cpp::runtime::icall_dict_si_try_get_value", resolved.CppName);
        Assert.Equal(2, resolved.ParamCount);
        Assert.Equal(new[] { "", "", "" }, resolved.ParamTypeNames);
    }

    [Fact]
    public void Resolve_IReadOnlyDictionary_GetKeys_MapsToDictSiGetKeys()
    {
        // instance string[] get_Keys(): real blob 20 00 08 (return type int,
        // overridden by ReturnTypeName "System.String[]")
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "IReadOnlyDictionary`2", "get_Keys",
            Blob(0x20, 0x00, 0x08)),
            "get_Keys", receiverType: "System.Collections.Generic.Dictionary`2_string_int");

        Assert.Equal("il2cpp::runtime::icall_dict_si_get_keys", resolved.CppName);
        Assert.True(resolved.ReturnsRef);
        Assert.Equal("System.String[]", resolved.ReturnTypeName);
    }

    [Fact]
    public void Resolve_IReadOnlyDictionary_GetValues_MapsToDictSiGetValues()
    {
        // instance int[] get_Values(): real blob 20 00 08
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "IReadOnlyDictionary`2", "get_Values",
            Blob(0x20, 0x00, 0x08)),
            "get_Values", receiverType: "System.Collections.Generic.Dictionary`2_string_int");

        Assert.Equal("il2cpp::runtime::icall_dict_si_get_values", resolved.CppName);
        Assert.True(resolved.ReturnsRef);
        Assert.Equal("System.Int32[]", resolved.ReturnTypeName);
    }

    //--------------------------------------------------------------------------
    // IReadOnlyDictionary`2.get_Count -- the 6th member
    //--------------------------------------------------------------------------
    [Fact]
    public void Resolve_IReadOnlyDictionary_GetCount_MapsToDictSiGetCount()
    {
        // instance int get_Count(): real blob 20 00 08
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "IReadOnlyDictionary`2", "get_Count",
            Blob(0x20, 0x00, 0x08)),
            "get_Count", receiverType: "System.Collections.Generic.Dictionary`2_string_int");

        Assert.Equal("il2cpp::runtime::icall_dict_si_get_count", resolved.CppName);
        Assert.Equal(0, resolved.ParamCount);
        Assert.Equal(new[] { "" }, resolved.ParamTypeNames);
    }

    //--------------------------------------------------------------------------
    // System.Collections.ICollection (non-generic) -- dict wrapper over dictsi
    //--------------------------------------------------------------------------
    [Fact]
    public void Resolve_ICollection_NonGeneric_GetCount_MapsToDictSiGetCount()
    {
        // instance int get_Count(): real blob 20 00 08
        var resolved = ResolveMember(Synthesize("System.Collections", "ICollection", "get_Count",
            Blob(0x20, 0x00, 0x08)),
            "get_Count", receiverType: "System.Collections.Generic.Dictionary`2_string_int");

        Assert.Equal("il2cpp::runtime::icall_dict_si_get_count", resolved.CppName);
        Assert.Equal(0, resolved.ParamCount);
        Assert.Equal(new[] { "" }, resolved.ParamTypeNames);
    }

    [Fact]
    public void Resolve_ICollection_NonGeneric_CopyTo_MapsToDictSiCopyToArray()
    {
        // instance void CopyTo(Array, int): real blob 20 02 01 1D 08 08
        // (SZARRAY(System.Object) + int32)
        var resolved = ResolveMember(Synthesize("System.Collections", "ICollection", "CopyTo",
            Blob(0x20, 0x02, 0x01, 0x1D, 0x08, 0x08)),
            "CopyTo", receiverType: "System.Collections.Generic.Dictionary`2_string_int");

        Assert.Equal("il2cpp::runtime::icall_dict_si_copy_to_array", resolved.CppName);
        Assert.Equal(2, resolved.ParamCount);
        Assert.Equal(new[] { "", "", "i" }, resolved.ParamTypeNames);
    }

    [Fact]
    public void Resolve_ICollection_NonGeneric_GetIsSynchronized_MapsToDictSiGetIsReadOnly()
    {
        // instance bool get_IsSynchronized(): real blob 20 00 02
        var resolved = ResolveMember(Synthesize("System.Collections", "ICollection", "get_IsSynchronized",
            Blob(0x20, 0x00, 0x02)),
            "get_IsSynchronized", receiverType: "System.Collections.Generic.Dictionary`2_string_int");

        Assert.Equal("il2cpp::runtime::icall_dict_si_get_is_read_only", resolved.CppName);
        Assert.Equal(0, resolved.ParamCount);
    }

    [Fact]
    public void Resolve_ICollection_NonGeneric_GetSyncRoot_MapsToDictSiGetSyncRoot()
    {
        // instance object get_SyncRoot(): real blob 20 00 02
        var resolved = ResolveMember(Synthesize("System.Collections", "ICollection", "get_SyncRoot",
            Blob(0x20, 0x00, 0x02)),
            "get_SyncRoot", receiverType: "System.Collections.Generic.Dictionary`2_string_int");

        Assert.Equal("il2cpp::runtime::icall_dict_si_get_sync_root", resolved.CppName);
        Assert.Equal(0, resolved.ParamCount);
        Assert.Equal("System.Object", resolved.ReturnTypeName);
    }

    //--------------------------------------------------------------------------
    // Receiver guard: unknown instantiation receivers stay LOUD
    //--------------------------------------------------------------------------
    // ICollection`1<KeyValuePair<string,int>> -- dict wrapper over dictsi
    //--------------------------------------------------------------------------
    [Fact]
    public void Resolve_ICollection_Add_Kvp_MapsToDictSiAdd()
    {
        // instance void Add(KeyValuePair<string,int>): real blob 20 01 01 12 09
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "ICollection`1", "Add",
            Blob(0x20, 0x01, 0x01, 0x12, 0x09)),
            "Add", receiverType: "System.Collections.Generic.Dictionary`2_string_int");

        Assert.Equal("il2cpp::runtime::icall_dict_si_add", resolved.CppName);
        Assert.Equal(1, resolved.ParamCount);
        Assert.Equal(new[] { "", "" }, resolved.ParamTypeNames);
    }

    [Fact]
    public void Resolve_ICollection_Clear_MapsToDictSiClear()
    {
        // instance void Clear(): real blob 20 00 01
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "ICollection`1", "Clear",
            Blob(0x20, 0x00, 0x01)),
            "Clear", receiverType: "System.Collections.Generic.Dictionary`2_string_int");

        Assert.Equal("il2cpp::runtime::icall_dict_si_clear", resolved.CppName);
        Assert.Equal(0, resolved.ParamCount);
    }

    [Fact]
    public void Resolve_ICollection_Remove_Kvp_MapsToDictSiRemove()
    {
        // instance bool Remove(KeyValuePair<string,int>): real blob 20 01 01 12 09
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "ICollection`1", "Remove",
            Blob(0x20, 0x01, 0x01, 0x12, 0x09)),
            "Remove", receiverType: "System.Collections.Generic.Dictionary`2_string_int");

        Assert.Equal("il2cpp::runtime::icall_dict_si_remove", resolved.CppName);
        Assert.Equal(1, resolved.ParamCount);
        Assert.Equal(new[] { "", "" }, resolved.ParamTypeNames);
    }

    [Fact]
    public void Resolve_ICollection_Contains_Kvp_MapsToDictSiContainsValue()
    {
        // instance bool Contains(KeyValuePair<string,int>): real blob 20 01 01 12 09
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "ICollection`1", "Contains",
            Blob(0x20, 0x01, 0x01, 0x12, 0x09)),
            "Contains", receiverType: "System.Collections.Generic.Dictionary`2_string_int");

        Assert.Equal("il2cpp::runtime::icall_dict_si_contains_value", resolved.CppName);
        Assert.Equal(1, resolved.ParamCount);
        Assert.Equal(new[] { "", "" }, resolved.ParamTypeNames);
    }

    [Fact]
    public void Resolve_ICollection_CopyTo_MapsToDictSiCopyTo()
    {
        // instance void CopyTo(KeyValuePair[], int): real blob 20 02 01 1D 12 09 08
        // (SZARRAY(KeyValuePair) + int32)
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "ICollection`1", "CopyTo",
            Blob(0x20, 0x02, 0x01, 0x1D, 0x12, 0x09, 0x08)),
            "CopyTo", receiverType: "System.Collections.Generic.Dictionary`2_string_int");

        Assert.Equal("il2cpp::runtime::icall_dict_si_copy_to", resolved.CppName);
        Assert.Equal(2, resolved.ParamCount);
        Assert.Equal(new[] { "", "", "i" }, resolved.ParamTypeNames);
    }

    [Fact]
    public void Resolve_ICollection_GetIsReadOnly_MapsToDictSiGetIsReadOnly()
    {
        // instance bool get_IsReadOnly(): real blob 20 00 02
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "ICollection`1", "get_IsReadOnly",
            Blob(0x20, 0x00, 0x02)),
            "get_IsReadOnly", receiverType: "System.Collections.Generic.Dictionary`2_string_int");

        Assert.Equal("il2cpp::runtime::icall_dict_si_get_is_read_only", resolved.CppName);
        Assert.Equal(0, resolved.ParamCount);
    }

    //--------------------------------------------------------------------------
    // Receiver guard: unknown instantiation receivers stay LOUD
    //--------------------------------------------------------------------------
    [Fact]
    public void Resolve_IDictionary_ForeignReceiver_ThrowsLoud()
    {
        var ex = Assert.Throws<NotSupportedException>(() =>
            ResolveMember(Synthesize("System.Collections.Generic", "IDictionary`2", "get_Item",
                Blob(0x20, 0x01, 0x13, 0x01, 0x13, 0x00)),
                "get_Item", receiverType: "System.Collections.Generic.Dictionary`2_string_string"));

        Assert.Contains("IDictionary`2", ex.Message);
    }

    [Fact]
    public void Resolve_IReadOnlyDictionary_ForeignReceiver_ThrowsLoud()
    {
        var ex = Assert.Throws<NotSupportedException>(() =>
            ResolveMember(Synthesize("System.Collections.Generic", "IReadOnlyDictionary`2", "get_Item",
                Blob(0x20, 0x01, 0x13, 0x01, 0x13, 0x00)),
                "get_Item", receiverType: "System.Collections.Generic.Dictionary`2_string_string"));

        Assert.Contains("IReadOnlyDictionary`2", ex.Message);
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

    private static MemoryStream Synthesize(string ns, string typeName, string memberName, byte[] signature)
    {
        var mdb = new MetadataBuilder();
        mdb.AddModule(0, mdb.GetOrAddString("synthetic.dll"), mdb.GetOrAddGuid(Guid.NewGuid()),
            default(GuidHandle), default(GuidHandle));
        var asmRef = mdb.AddAssemblyReference(mdb.GetOrAddString("mscorlib"),
            new Version(4, 0, 0, 0), default(StringHandle), default(BlobHandle), 0, default(BlobHandle));
        // Owner first (row 1); `KeyValuePair`2` second (row 2) for CLASS(0x12)
        // params; `Action` third (row 3); `String`/`Int32` fourth/fifth for
        // CLASS return / SZARRAY element types used by get_Keys/get_Values.
        var typeRef = mdb.AddTypeReference(asmRef, mdb.GetOrAddString(ns), mdb.GetOrAddString(typeName));
        var kvpRef = mdb.AddTypeReference(asmRef, mdb.GetOrAddString("System.Collections.Generic"),
            mdb.GetOrAddString("KeyValuePair`2"));
        var actionRef = mdb.AddTypeReference(asmRef, mdb.GetOrAddString("System"), mdb.GetOrAddString("Action`1"));
        var stringRef = mdb.AddTypeReference(asmRef, mdb.GetOrAddString("System"), mdb.GetOrAddString("String"));
        var int32Ref = mdb.AddTypeReference(asmRef, mdb.GetOrAddString("System"), mdb.GetOrAddString("Int32"));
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
