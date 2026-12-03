using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Il2Cpp.Transpiler.Emit;
using Il2Cpp.Transpiler.Model;
using Xunit;

// MethodMap.List dispatch tests: prove the System.Collections.Generic.List`1
// domain (MethodMap.List.cs -> TryMapList) maps the int32 AOT expansion to
// the runtime icalls declared in src/runtime/include/internal/listi4.h
// (namespace il2cpp -- note: NOT il2cpp::runtime):
//
//   get_Count()        -> il2cpp::il2cpp_list_i4_get_count
//   Clear()            -> il2cpp::il2cpp_list_i4_clear
//   Add(int32)         -> il2cpp::il2cpp_list_i4_add
//   get_Item(int32)    -> il2cpp::il2cpp_list_i4_get_item
//   set_Item(int32, T) -> il2cpp::il2cpp_list_i4_set_item
//   Insert(int32, T)   -> il2cpp::il2cpp_list_i4_insert
//   Remove(T)          -> il2cpp::il2cpp_list_i4_remove
//   ToArray()          -> il2cpp::il2cpp_list_i4_to_array
//   RemoveAt(int32)    -> il2cpp::il2cpp_list_i4_remove_at
//   IndexOf(int32)     -> il2cpp::il2cpp_list_i4_index_of
//   Contains(int32)    -> il2cpp::il2cpp_list_i4_contains
//   .ctor(int32)       -> il2cpp::il2cpp_list_i4_create_with_capacity
//   .ctor()            -> il2cpp::il2cpp_list_i4_create
//
// The signatures mirror REAL genlist.exe blobs (probe-verified): instance
// methods carry the 0x20 (HAS_THIS) header, and T-bearing parameters appear
// as ELEMENT_TYPE_VAR (0x13 <index>) -- the int32 instantiation lives in the
// TypeSpec parent, which the mapping never sees. get_Item's RETURN type is T
// (0x13): its VAR index leaks into ps (RawSignature's ret handling does not
// consume a VAR-return index), so get_Item guards on count only.
//
// Receiver handling: a List<T> instance rides in a managed reference slot
// (Il2CppObject*), so the instance receiver cast is "" (pass-through) and
// value arguments cast with "i".
//
// Instantiation guard: the int32 AOT expansion ("List`1_int") maps to the
// il2cpp_list_i4_* value domain; the reference instantiations ("_class",
// "_string", "_object", "_array" -- every reference metadata form) map to
// the il2cpp_list_obj_* reference domain (listobj.h). Any OTHER
// instantiation (a value-type element -- "_long" etc.) is known-unwireable
// and must fail LOUDLY (NotSupportedException), never silently fall to the
// generated-name path (and the .ctor must not silently take the i4 create).
// A T-shaped parameter that is not VAR (0x13) is not the List`1 definition
// signature at all and must also be LOUD.
public class MethodMapTestsList
{
    //--------------------------------------------------------------------------
    // int32 AOT expansion -- instance members map to il2cpp_list_i4_*
    //--------------------------------------------------------------------------
    [Fact]
    public void Resolve_List_GetCount_MapsToI4GetCount()
    {
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "List`1", "get_Count", Sig(0x20,0x00,0x08)),
            "get_Count", receiverType: "System.Collections.Generic.List`1_int");

        Assert.Equal("il2cpp::il2cpp_list_i4_get_count", resolved.CppName);
        Assert.True(resolved.IsInstance);
        Assert.True(resolved.ReturnsValue);
        Assert.Equal(0, resolved.ParamCount);
    }

    [Fact]
    public void Resolve_List_Clear_MapsToI4Clear()
    {
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "List`1", "Clear", Sig(0x20,0x00,0x01)),
            "Clear", receiverType: "System.Collections.Generic.List`1_int");

        Assert.Equal("il2cpp::il2cpp_list_i4_clear", resolved.CppName);
        Assert.True(resolved.IsInstance);
        Assert.False(resolved.ReturnsValue);
        Assert.Equal(0, resolved.ParamCount);
    }

    [Fact]
    public void Resolve_List_Add_MapsToI4Add()
    {
        // instance void Add(T): the real blob is 20 01 01 13 00 (param VAR 0)
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "List`1", "Add", Sig(0x20,0x01,0x01,0x13,0x00)),
            "Add", receiverType: "System.Collections.Generic.List`1_int");

        Assert.Equal("il2cpp::il2cpp_list_i4_add", resolved.CppName);
        Assert.True(resolved.IsInstance);
        Assert.False(resolved.ReturnsValue);
        Assert.Equal(1, resolved.ParamCount);
        Assert.Equal("", resolved.ParamTypeNames![0]);   // receiver: managed ref, no cast
        Assert.Equal("i", resolved.ParamTypeNames![1]);  // int32 value
    }

    [Fact]
    public void Resolve_List_GetItem_MapsToI4GetItem()
    {
        // instance T get_Item(int32): real blob 20 01 13 00 08 (ret VAR 0).
        // The VAR-return index leaks into ps (RawSignature does not consume
        // it) -- the mapping guards on count, which is decoded correctly.
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "List`1", "get_Item", Sig(0x20,0x01,0x13,0x00,0x08)),
            "get_Item", receiverType: "System.Collections.Generic.List`1_int");

        Assert.Equal("il2cpp::il2cpp_list_i4_get_item", resolved.CppName);
        Assert.True(resolved.IsInstance);
        Assert.True(resolved.ReturnsValue);
        Assert.Equal(1, resolved.ParamCount);
        Assert.Equal("", resolved.ParamTypeNames![0]);
        Assert.Equal("i", resolved.ParamTypeNames![1]);
    }

    [Fact]
    public void Resolve_List_RemoveAt_MapsToI4RemoveAt()
    {
        // instance void RemoveAt(int32): real blob 20 01 01 08 (plain int)
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "List`1", "RemoveAt", Sig(0x20,0x01,0x01,0x08)),
            "RemoveAt", receiverType: "System.Collections.Generic.List`1_int");

        Assert.Equal("il2cpp::il2cpp_list_i4_remove_at", resolved.CppName);
        Assert.True(resolved.IsInstance);
        Assert.False(resolved.ReturnsValue);
        Assert.Equal("", resolved.ParamTypeNames![0]);
        Assert.Equal("i", resolved.ParamTypeNames![1]);
    }

    [Fact]
    public void Resolve_List_IndexOf_MapsToI4IndexOf()
    {
        // instance int32 IndexOf(T): real blob 20 01 08 13 00 (param VAR 0)
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "List`1", "IndexOf", Sig(0x20,0x01,0x08,0x13,0x00)),
            "IndexOf", receiverType: "System.Collections.Generic.List`1_int");

        Assert.Equal("il2cpp::il2cpp_list_i4_index_of", resolved.CppName);
        Assert.True(resolved.IsInstance);
        Assert.True(resolved.ReturnsValue);
        Assert.Equal("", resolved.ParamTypeNames![0]);
        Assert.Equal("i", resolved.ParamTypeNames![1]);
    }

    [Fact]
    public void Resolve_List_Contains_MapsToI4Contains()
    {
        // instance bool Contains(T): real blob 20 01 02 13 00 (param VAR 0)
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "List`1", "Contains", Sig(0x20,0x01,0x02,0x13,0x00)),
            "Contains", receiverType: "System.Collections.Generic.List`1_int");

        Assert.Equal("il2cpp::il2cpp_list_i4_contains", resolved.CppName);
        Assert.True(resolved.IsInstance);
        Assert.True(resolved.ReturnsValue);
        Assert.Equal("", resolved.ParamTypeNames![0]);
        Assert.Equal("i", resolved.ParamTypeNames![1]);
    }

    //--------------------------------------------------------------------------
    // Reference-element instantiations -- the listobj reference domain
    // (src/runtime/include/internal/listobj.h). The TypeSpec decoder names the
    // element by its metadata form: CLASS (0x12) -> "_class", STRING (0x0E) ->
    // "_string", OBJECT (0x1C) -> "_object", SZARRAY (0x1D) -> "_array". All
    // four are managed references sharing the Il2CppObject* slot ABI, so every
    // one of them must route to il2cpp_list_obj_*.
    //--------------------------------------------------------------------------
    [Fact]
    public void Resolve_List_GetCount_StringReceiver_MapsToObjGetCount()
    {
        // get_Count has no T-bearing parameter, so the domain selection falls
        // back to the folded receiver instance name.
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "List`1", "get_Count", Sig(0x20,0x00,0x08)),
            "get_Count", receiverType: "System.Collections.Generic.List`1_string");

        Assert.Equal("il2cpp::il2cpp_list_obj_get_count", resolved.CppName);
        Assert.True(resolved.IsInstance);
        Assert.True(resolved.ReturnsValue);
        Assert.False(resolved.ReturnsRef);
        Assert.Equal(0, resolved.ParamCount);
    }

    [Fact]
    public void Resolve_List_Add_StringReceiver_MapsToObjAdd()
    {
        // Add(T) with a List`1_string receiver: the element crosses as a
        // managed reference ("" passthrough -- no int32 cast).
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "List`1", "Add", Sig(0x20,0x01,0x01,0x13,0x00)),
            "Add", receiverType: "System.Collections.Generic.List`1_string");

        Assert.Equal("il2cpp::il2cpp_list_obj_add", resolved.CppName);
        Assert.True(resolved.IsInstance);
        Assert.False(resolved.ReturnsValue);
        Assert.Equal(1, resolved.ParamCount);
        Assert.Equal("", resolved.ParamTypeNames![0]);
        Assert.Equal("", resolved.ParamTypeNames![1]);
    }

    [Fact]
    public void Resolve_List_GetItem_ObjectReceiver_MapsToObjGetItem()
    {
        // get_Item on a List`1_object receiver returns the element as a
        // managed reference (ReturnsRef true).
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "List`1", "get_Item", Sig(0x20,0x01,0x13,0x00,0x08)),
            "get_Item", receiverType: "System.Collections.Generic.List`1_object");

        Assert.Equal("il2cpp::il2cpp_list_obj_get_item", resolved.CppName);
        Assert.True(resolved.ReturnsValue);
        Assert.True(resolved.ReturnsRef);
        Assert.Equal("", resolved.ParamTypeNames![0]);
        Assert.Equal("i", resolved.ParamTypeNames![1]);
    }

    [Fact]
    public void Resolve_List_Add_ArrayReceiver_MapsToObjAdd()
    {
        // SZARRAY element (0x1D -> "_array"), e.g. List<string[]>: still a
        // managed reference slot.
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "List`1", "Add", Sig(0x20,0x01,0x01,0x13,0x00)),
            "Add", receiverType: "System.Collections.Generic.List`1_array");

        Assert.Equal("il2cpp::il2cpp_list_obj_add", resolved.CppName);
        Assert.Equal("", resolved.ParamTypeNames![1]);
    }

    [Fact]
    public void Resolve_List_Ctor_StringReceiver_MapsToObjCreate()
    {
        // Parameterless .ctor on a reference instantiation creates through the
        // listobj domain (the newobj temp is dropped; the create icall returns
        // the new object).
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "List`1", ".ctor", Sig(0x20,0x00,0x01)),
            ".ctor", receiverType: "System.Collections.Generic.List`1_string");

        Assert.Equal("il2cpp::il2cpp_list_obj_create", resolved.CppName);
        Assert.True(resolved.ReturnsValue);
        Assert.True(resolved.ReturnsRef);
        Assert.Equal("drop", resolved.ParamTypeNames![0]);
    }

    //--------------------------------------------------------------------------
    // Instantiation guard -- an instantiation that is neither the int32 AOT
    // expansion nor a reference element is LOUD, not silent
    //--------------------------------------------------------------------------
    [Fact]
    public void Resolve_List_Ctor_LongReceiver_MapsToObjCreate()
    {
        // G4: List<long> rides the listobj storage domain -- the parameterless
        // ctor creates through the object-domain create (the *_long value
        // icalls box/unbox at the member boundary).
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "List`1", ".ctor", Sig(0x20,0x00,0x01)),
            ".ctor", receiverType: "System.Collections.Generic.List`1_long");

        Assert.Equal("il2cpp::il2cpp_list_obj_create", resolved.CppName);
        Assert.Equal(0, resolved.ParamCount);
        Assert.Equal(new[] { "drop" }, resolved.ParamTypeNames);
    }

    [Fact]
    public void Resolve_List_Ctor_DoubleReceiver_MapsToObjCreate()
    {
        // G4: List<double> rides the listobj storage domain -- the parameterless
        // ctor creates through the object-domain create (the *_double value
        // icalls box/unbox at the member boundary).
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "List`1", ".ctor", Sig(0x20,0x00,0x01)),
            ".ctor", receiverType: "System.Collections.Generic.List`1_double");

        Assert.Equal("il2cpp::il2cpp_list_obj_create", resolved.CppName);
        Assert.Equal(0, resolved.ParamCount);
        Assert.Equal(new[] { "drop" }, resolved.ParamTypeNames);
    }

    [Fact]
    public void Resolve_List_Ctor_NestedListReceiver_MapsToObjCreate()
    {
        // G4: List<List<int>> -- the nested GenericInst element is a managed
        // reference, so the instantiation rides the listobj domain (its
        // instance name carries the fully nested suffix).
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "List`1", ".ctor", Sig(0x20,0x00,0x01)),
            ".ctor", receiverType: "System.Collections.Generic.List`1_System.Collections.Generic.List`1_int");

        Assert.Equal("il2cpp::il2cpp_list_obj_create", resolved.CppName);
    }

    [Fact]
    public void Resolve_List_GetItem_NestedListReceiver_TracksInnerList()
    {
        // The get_Item result tracks the INNER instantiation name so member
        // calls on the returned list resolve against List<int>.
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "List`1", "get_Item", Sig(0x20,0x01,0x13,0x00,0x08)),
            "get_Item", receiverType: "System.Collections.Generic.List`1_System.Collections.Generic.List`1_int");

        Assert.Equal("il2cpp::il2cpp_list_obj_get_item", resolved.CppName);
        Assert.Equal("System.Collections.Generic.List`1_int", resolved.ReturnTypeName);
    }

    [Fact]
    public void Resolve_List_Add_DoubleReceiver_MapsToAddDouble()
    {
        // instance void Add(T): real blob 20 01 01 13 00; the double domain
        // boxes on entry (icall_box_double), so the value cast is "d".
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "List`1", "Add", Sig(0x20,0x01,0x01,0x13,0x00)),
            "Add", receiverType: "System.Collections.Generic.List`1_double");

        Assert.Equal("il2cpp::il2cpp_list_obj_add_double", resolved.CppName);
        Assert.Equal(new[] { "", "d" }, resolved.ParamTypeNames);
    }

    [Fact]
    public void Resolve_List_GetItem_DoubleReceiver_ResultKindDouble()
    {
        // instance T get_Item(int32): real blob 20 01 13 00 08; the element
        // leaves as the double carrier (ResultKind "d" -- the emitter declares
        // a double local and unboxes on exit).
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "List`1", "get_Item", Sig(0x20,0x01,0x13,0x00,0x08)),
            "get_Item", receiverType: "System.Collections.Generic.List`1_double");

        Assert.Equal("il2cpp::il2cpp_list_obj_get_item_double", resolved.CppName);
        Assert.Equal("d", resolved.ResultKind);
    }

    [Fact]
    public void Resolve_List_Add_NonVarTShape_ThrowsLoud()
    {
        // A string-shaped parameter (0x0E) is NOT the List`1 definition
        // signature (T always arrives as VAR 0x13) -- LOUD, not mapped.
        var ex = Assert.Throws<NotSupportedException>(() =>
            ResolveMember(Synthesize("System.Collections.Generic", "List`1", "Add", Sig(0x20,0x01,0x01,0x0E)), "Add",
                receiverType: "System.Collections.Generic.List`1_int"));

        Assert.Contains("System.Collections.Generic.List`1::Add", ex.Message);
    }

    //--------------------------------------------------------------------------
    // D-LISTQ-1..5: the previously-unwired members now map (2026-08-12)
    //--------------------------------------------------------------------------
    [Fact]
    public void Resolve_List_SetItem_MapsToI4SetItem()
    {
        // instance void set_Item(int32 index, T value): index is plain int32
        // (0x08), the value is T and arrives as VAR (0x13 <0>) -- the same
        // T-bearing convention as Add's value.
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "List`1", "set_Item", Sig(0x20,0x02,0x01,0x08,0x13,0x00)),
            "set_Item", receiverType: "System.Collections.Generic.List`1_int");

        Assert.Equal("il2cpp::il2cpp_list_i4_set_item", resolved.CppName);
        Assert.True(resolved.IsInstance);
        Assert.False(resolved.ReturnsValue);
        Assert.Equal(2, resolved.ParamCount);
        Assert.Equal("", resolved.ParamTypeNames![0]);
        Assert.Equal("i", resolved.ParamTypeNames![1]);
        Assert.Equal("i", resolved.ParamTypeNames![2]);
    }

    [Fact]
    public void Resolve_List_Insert_MapsToI4Insert()
    {
        // instance void Insert(int32 index, T value): same 08-13 shape as
        // set_Item (index is plain int32, value is T).
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "List`1", "Insert", Sig(0x20,0x02,0x01,0x08,0x13,0x00)),
            "Insert", receiverType: "System.Collections.Generic.List`1_int");

        Assert.Equal("il2cpp::il2cpp_list_i4_insert", resolved.CppName);
        Assert.True(resolved.IsInstance);
        Assert.False(resolved.ReturnsValue);
        Assert.Equal(2, resolved.ParamCount);
        Assert.Equal("i", resolved.ParamTypeNames![2]);
    }

    [Fact]
    public void Resolve_List_Remove_MapsToI4Remove()
    {
        // instance bool Remove(T value): the value is T (VAR 0x13), like
        // Add/IndexOf/Contains.
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "List`1", "Remove", Sig(0x20,0x01,0x02,0x13,0x00)),
            "Remove", receiverType: "System.Collections.Generic.List`1_int");

        Assert.Equal("il2cpp::il2cpp_list_i4_remove", resolved.CppName);
        Assert.True(resolved.IsInstance);
        Assert.True(resolved.ReturnsValue);
        Assert.Equal(1, resolved.ParamCount);
        Assert.Equal("", resolved.ParamTypeNames![0]);
        Assert.Equal("i", resolved.ParamTypeNames![1]);
    }

    [Fact]
    public void Resolve_List_ToArray_MapsToI4ToArray()
    {
        // instance T[] ToArray(): zero params; the SZARRAY return's element
        // byte is consumed by RawSignature, so ps is empty. The result is
        // tracked as System.Int32[] (downstream Length/indexer resolution).
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "List`1", "ToArray", Sig(0x20,0x00,0x1D,0x13,0x00)),
            "ToArray", receiverType: "System.Collections.Generic.List`1_int");

        Assert.Equal("il2cpp::il2cpp_list_i4_to_array", resolved.CppName);
        Assert.True(resolved.IsInstance);
        Assert.True(resolved.ReturnsValue);
        Assert.True(resolved.ReturnsRef);
        Assert.Equal(0, resolved.ParamCount);
        Assert.Equal("System.Int32[]", resolved.ReturnTypeName);
    }

    [Fact]
    public void Resolve_List_CapacityCtor_MapsToI4CreateWithCapacity()
    {
        // instance void .ctor(int32 capacity): the capacity parameter is
        // T-free int32 (0x08). The capacity ctor is SELF-MUTATING (the
        // il2cpp_sortedlist_create precedent): the transpiler's newobj
        // allocates the shell and the ctor call fills it, so the receiver is
        // passed ("") and the return is void. The runtime icall is
        // il2cpp_list_i4_create_with_capacity(Il2CppObject* self, int32_t).
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "List`1", ".ctor", Sig(0x20,0x01,0x01,0x08)),
            ".ctor", receiverType: "System.Collections.Generic.List`1_int");

        Assert.Equal("il2cpp::il2cpp_list_i4_create_with_capacity", resolved.CppName);
        Assert.True(resolved.IsInstance);
        Assert.False(resolved.ReturnsValue);   // self-mutating ctor -> void
        Assert.False(resolved.ReturnsRef);
        Assert.Equal(1, resolved.ParamCount);
        Assert.Equal("", resolved.ParamTypeNames![0]); // receiver passed
        Assert.Equal("i", resolved.ParamTypeNames![1]); // capacity
    }

    //--------------------------------------------------------------------------
    // Enumerator dispatch over a reference List receiver: the tracked
    // pseudo-type carries the element form ("...List`1.Enumerator_string"),
    // so get_Current returns a managed reference and the listobj enumerator
    // icalls are selected (listrefdeep foreach).
    //--------------------------------------------------------------------------
    [Fact]
    public void Resolve_ListEnumerator_StringReceiver_GetCurrent_MapsToObj()
    {
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "List`1+Enumerator", "get_Current", Sig(0x20,0x00,0x13,0x00)),
            "get_Current", receiverType: "System.Collections.Generic.List`1.Enumerator_string");

        Assert.Equal("il2cpp::il2cpp_list_obj_enumerator_get_current", resolved.CppName);
        Assert.True(resolved.ReturnsRef);
        Assert.Equal("System.String", resolved.ReturnTypeName);
    }

    [Fact]
    public void Resolve_ListEnumerator_StringReceiver_MoveNext_MapsToObj()
    {
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "List`1+Enumerator", "MoveNext", Sig(0x20,0x00,0x02)),
            "MoveNext", receiverType: "System.Collections.Generic.List`1.Enumerator_string");

        Assert.Equal("il2cpp::il2cpp_list_obj_enumerator_move_next", resolved.CppName);
        Assert.False(resolved.ReturnsRef);
    }

    [Fact]
    public void Resolve_IDisposable_StringEnumeratorDispose_MapsToObj()
    {
        var resolved = ResolveMember(Synthesize("System", "IDisposable", "Dispose", Sig(0x20,0x00,0x01)),
            "Dispose", receiverType: "System.Collections.Generic.List`1.Enumerator_string");

        Assert.Equal("il2cpp::il2cpp_list_obj_enumerator_dispose", resolved.CppName);
    }

    //--------------------------------------------------------------------------
    // Generic interface owners over a reference List receiver
    // (TryMapListInterface): `ilist[i]` / `ilist.Count` on IList`1<T> where T
    // is a reference type. The tracked element type follows the receiver
    // instance suffix so downstream member resolution sees the right type.
    //--------------------------------------------------------------------------
    [Fact]
    public void Resolve_IListGetItem_StringListReceiver_MapsToObjGetItem()
    {
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "IList`1", "get_Item", Sig(0x20,0x01,0x13,0x00,0x08)),
            "get_Item", receiverType: "System.Collections.Generic.List`1_string");

        Assert.Equal("il2cpp::il2cpp_list_obj_get_item", resolved.CppName);
        Assert.True(resolved.ReturnsRef);
        Assert.Equal("System.String", resolved.ReturnTypeName);
    }

    //--------------------------------------------------------------------------
    // Generic interface owners over a reference List receiver -- remaining
    // IList`1<T> surface (TryMapListInterface)
    //--------------------------------------------------------------------------
    [Fact]
    public void Resolve_IListSetItem_StringListReceiver_MapsToObjSetItem()
    {
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "IList`1", "set_Item", Sig(0x20,0x02,0x01,0x13,0x00,0x08)),
            "set_Item", receiverType: "System.Collections.Generic.List`1_string");

        Assert.Equal("il2cpp::il2cpp_list_obj_set_item", resolved.CppName);
        Assert.Equal(2, resolved.ParamCount);
    }

    [Fact]
    public void Resolve_IListAdd_StringListReceiver_MapsToObjAdd()
    {
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "IList`1", "Add", Sig(0x20,0x01,0x01,0x08)),
            "Add", receiverType: "System.Collections.Generic.List`1_string");

        Assert.Equal("il2cpp::il2cpp_list_obj_add", resolved.CppName);
        Assert.Equal(1, resolved.ParamCount);
    }

    [Fact]
    public void Resolve_IListContains_StringListReceiver_MapsToObjContains()
    {
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "IList`1", "Contains", Sig(0x20,0x01,0x01,0x02,0x08)),
            "Contains", receiverType: "System.Collections.Generic.List`1_string");

        Assert.Equal("il2cpp::il2cpp_list_obj_contains", resolved.CppName);
        Assert.Equal(1, resolved.ParamCount);
    }

    [Fact]
    public void Resolve_IListIndexOf_StringListReceiver_MapsToObjIndexOf()
    {
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "IList`1", "IndexOf", Sig(0x20,0x01,0x01,0x08,0x08)),
            "IndexOf", receiverType: "System.Collections.Generic.List`1_string");

        Assert.Equal("il2cpp::il2cpp_list_obj_index_of", resolved.CppName);
        Assert.Equal(1, resolved.ParamCount);
    }

    [Fact]
    public void Resolve_IListInsert_StringListReceiver_MapsToObjInsert()
    {
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "IList`1", "Insert", Sig(0x20,0x02,0x01,0x13,0x00,0x08)),
            "Insert", receiverType: "System.Collections.Generic.List`1_string");

        Assert.Equal("il2cpp::il2cpp_list_obj_insert", resolved.CppName);
        Assert.Equal(2, resolved.ParamCount);
    }

    [Fact]
    public void Resolve_IListRemove_StringListReceiver_MapsToObjRemove()
    {
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "IList`1", "Remove", Sig(0x20,0x01,0x01,0x02,0x08)),
            "Remove", receiverType: "System.Collections.Generic.List`1_string");

        Assert.Equal("il2cpp::il2cpp_list_obj_remove", resolved.CppName);
        Assert.Equal(1, resolved.ParamCount);
    }

    [Fact]
    public void Resolve_IListRemoveAt_StringListReceiver_MapsToObjRemoveAt()
    {
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "IList`1", "RemoveAt", Sig(0x20,0x01,0x01,0x02,0x13,0x00)),
            "RemoveAt", receiverType: "System.Collections.Generic.List`1_string");

        Assert.Equal("il2cpp::il2cpp_list_obj_remove_at", resolved.CppName);
        Assert.Equal(1, resolved.ParamCount);
    }

    //--------------------------------------------------------------------------
    // Generic interface owners over an int32 List receiver
    //--------------------------------------------------------------------------
    [Fact]
    public void Resolve_IListSetItem_IntListReceiver_MapsToI4SetItem()
    {
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "IList`1", "set_Item", Sig(0x20,0x02,0x01,0x13,0x00,0x08)),
            "set_Item", receiverType: "System.Collections.Generic.List`1_int");

        Assert.Equal("il2cpp::il2cpp_list_i4_set_item", resolved.CppName);
        Assert.Equal(2, resolved.ParamCount);
        Assert.Equal(new[] { "", "i", "i" }, resolved.ParamTypeNames);
    }

    [Fact]
    public void Resolve_IListAdd_IntListReceiver_MapsToI4Add()
    {
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "IList`1", "Add", Sig(0x20,0x01,0x01,0x13,0x00)),
            "Add", receiverType: "System.Collections.Generic.List`1_int");

        Assert.Equal("il2cpp::il2cpp_list_i4_add", resolved.CppName);
        Assert.Equal(1, resolved.ParamCount);
        Assert.Equal(new[] { "", "i" }, resolved.ParamTypeNames);
    }

    //--------------------------------------------------------------------------
    // Receiver guard: an untracked receiver resolves to the FINAL interface
    // DISPATCH marker (774), not a fictional phantom: the marker is lowered by
    // CodeGenerator through the runtime's vtable walk, so a hint-less call on
    // an interface-typed value still reaches the concrete implementation.
    //--------------------------------------------------------------------------
    [Fact]
    public void Resolve_IListSetItem_UntrackedReceiver_IsInterfaceDispatchMarker()
    {
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "IList`1", "set_Item", Sig(0x20,0x02,0x01,0x08,0x13,0x00)),
            "set_Item", receiverType: null);

        Assert.NotNull(resolved);
        Assert.Equal("il2cpp_interface_dispatch", resolved.CppName);
        Assert.Equal("iface:System.Collections.Generic.IList`1", resolved.ResultKind);
    }

    //--------------------------------------------------------------------------
    // Receiver guard: a foreign List-prefixed receiver is a REAL gap -- the
    // interface-dispatch marker only covers hint-less/interface-typed
    // receivers, so this one must reject LOUD (never a phantom).
    //--------------------------------------------------------------------------
    [Fact]
    public void Resolve_IListGetItem_LongListReceiver_ThrowsLoud()
    {
        var ex = Assert.Throws<NotSupportedException>(() =>
            ResolveMember(Synthesize("System.Collections.Generic", "IList`1", "get_Item", Sig(0x20,0x01,0x13,0x00,0x08)),
                "get_Item", receiverType: "System.Collections.Generic.List`1_long"));

        Assert.Contains("IList`1::get_Item", ex.Message);
        Assert.Contains("whitelist", ex.Message);
    }

    [Fact]
    public void Resolve_ICollectionGetCount_ClassListReceiver_MapsToObjGetCount()
    {
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "ICollection`1", "get_Count", Sig(0x20,0x00,0x08)),
            "get_Count", receiverType: "System.Collections.Generic.List`1_class");

        Assert.Equal("il2cpp::il2cpp_list_obj_get_count", resolved.CppName);
        Assert.Equal(0, resolved.ParamCount);
    }

    [Fact]
    public void Resolve_IListGetItem_UntrackedReceiver_IsInterfaceDispatchMarker()
    {
        // 774: a hint-less IList`1 member resolves to the FINAL interface
        // DISPATCH marker (CodeGenerator lowers it via owner.IsInterface ->
        // il2cpp_interface_dispatch), so an interface-typed value still reaches
        // the concrete implementation through the runtime vtable walk. A
        // hint-less pass must never throw -- that would kill the whole method
        // before the tracked re-resolve could run.
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "IList`1", "get_Item", Sig(0x20,0x01,0x13,0x00,0x08)),
            "get_Item", receiverType: null);

        Assert.Equal("il2cpp_interface_dispatch", resolved.CppName);
        Assert.Equal("iface:System.Collections.Generic.IList`1", resolved.ResultKind);
    }

    //--------------------------------------------------------------------------
    // Dotted user-class instantiations (A5/B1/B6 myIList/baudit2/
    // ilistException): "List`1_System.Exception" / "List`1_Cases.Baudit2.P"
    // ride the SHARED listobj reference domain (the Queue dotted-tag
    // precedent) -- every reference element shares the Il2CppObject* slot
    // ABI. BCL struct full names stay LOUD (no per-type box domain).
    //--------------------------------------------------------------------------
    [Fact]
    public void Resolve_List_Add_DottedClassReceiver_MapsToObjAdd()
    {
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "List`1", "Add", Sig(0x20,0x01,0x01,0x13,0x00)),
            "Add", receiverType: "System.Collections.Generic.List`1_System.Exception");

        Assert.Equal("il2cpp::il2cpp_list_obj_add", resolved.CppName);
        Assert.Equal(new[] { "", "" }, resolved.ParamTypeNames);
    }

    [Fact]
    public void Resolve_List_Ctor_DottedClassReceiver_MapsToObjCreate()
    {
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "List`1", ".ctor", Sig(0x20,0x00,0x01)),
            ".ctor", receiverType: "System.Collections.Generic.List`1_Cases.Baudit2.P");

        Assert.Equal("il2cpp::il2cpp_list_obj_create", resolved.CppName);
    }

    [Fact]
    public void Resolve_List_GetCount_DottedClassReceiver_MapsToObjGetCount()
    {
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "List`1", "get_Count", Sig(0x20,0x00,0x08)),
            "get_Count", receiverType: "System.Collections.Generic.List`1_System.Exception");

        Assert.Equal("il2cpp::il2cpp_list_obj_get_count", resolved.CppName);
    }

    [Fact]
    public void Resolve_List_GetItem_DottedClassReceiver_ReturnsRefTracked()
    {
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "List`1", "get_Item", Sig(0x20,0x01,0x13,0x00,0x08)),
            "get_Item", receiverType: "System.Collections.Generic.List`1_System.Exception");

        Assert.Equal("il2cpp::il2cpp_list_obj_get_item", resolved.CppName);
        Assert.True(resolved.ReturnsRef);
        Assert.Equal("System.Exception", resolved.ReturnTypeName);
    }

    [Fact]
    public void Resolve_IListGetItem_DottedClassReceiver_MapsToObjGetItem()
    {
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "IList`1", "get_Item", Sig(0x20,0x01,0x13,0x00,0x08)),
            "get_Item", receiverType: "System.Collections.Generic.List`1_System.Exception");

        Assert.Equal("il2cpp::il2cpp_list_obj_get_item", resolved.CppName);
        Assert.Equal("System.Exception", resolved.ReturnTypeName);
    }

    [Fact]
    public void Resolve_List_Guid_Add_MapsToBoxedGuid()
    {
        // p0linq4 (D1) follow-up: List<Guid> is the remaining 16-byte value
        // element -- the element is BOXED through icall_box_guid into the
        // listobj reference array, so Add dispatches to the *_guid forwarder
        // (the Guid value crosses with the "g" byte-pointer cast).
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "List`1", "Add", Sig(0x20,0x01,0x01,0x13,0x00)),
            "Add", receiverType: "System.Collections.Generic.List`1_System.Guid");

        Assert.Equal("il2cpp::il2cpp_list_obj_add_guid", resolved.CppName);
        Assert.Equal(new[] { "", "g" }, resolved.ParamTypeNames);
    }

    [Fact]
    public void Resolve_List_Guid_GetItem_MapsToBoxedGuidResultSlot()
    {
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "List`1", "get_Item", Sig(0x20,0x01,0x13,0x00,0x08)),
            "get_Item", receiverType: "System.Collections.Generic.List`1_System.Guid");

        Assert.Equal("il2cpp::il2cpp_list_obj_get_item_guid", resolved.CppName);
        // the 16-byte Guid cannot ride the return register: the icall writes
        // through an explicit result slot ("guid" ResultKind).
        Assert.Equal("guid", resolved.ResultKind);
        Assert.Equal("System.Guid", resolved.ReturnTypeName);
    }

    [Fact]
    public void Resolve_List_Guid_ToArray_MapsToBoxedGuidArray()
    {
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "List`1", "ToArray", Sig(0x20,0x00,0x1D,0x13,0x00)),
            "ToArray", receiverType: "System.Collections.Generic.List`1_System.Guid");

        Assert.Equal("il2cpp::il2cpp_list_obj_to_array_guid", resolved.CppName);
        Assert.Equal("System.Guid[]", resolved.ReturnTypeName);
    }

    [Fact]
    public void Resolve_List_OtherStructReceiver_StaysLoud()
    {
        // A BCL struct full name that is NOT one of the boxed-list families
        // (decimal/DateTime/TimeSpan/Guid) still has no per-type box domain --
        // it stays LOUD, never silently takes the reference domain (a raw
        // struct value is not an Il2CppObject*).
        Assert.Throws<NotSupportedException>(() =>
            ResolveMember(Synthesize("System.Collections.Generic", "List`1", "Add", Sig(0x20,0x01,0x01,0x13,0x00)),
                "Add", receiverType: "System.Collections.Generic.List`1_System.IntPtr"));
    }

    //--------------------------------------------------------------------------
    // p0linq4 (D1): the BOXED value instantiations. List<decimal> /
    // List<DateTime> / List<TimeSpan> ride the shared listobj storage through
    // the *_dec/_dt/_ts forwarders (box on entry, unbox on exit).
    //--------------------------------------------------------------------------
    [Fact]
    public void Resolve_List_Decimal_Add_MapsToBoxedDec()
    {
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "List`1", "Add", Sig(0x20,0x01,0x01,0x13,0x00)),
            "Add", receiverType: "System.Collections.Generic.List`1_System.Decimal");

        Assert.Equal("il2cpp::il2cpp_list_obj_add_dec", resolved.CppName);
        Assert.Equal(new[] { "", "dec" }, resolved.ParamTypeNames);
    }

    [Fact]
    public void Resolve_List_Decimal_GetItem_MapsToBoxedDecResultSlot()
    {
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "List`1", "get_Item", Sig(0x20,0x01,0x13,0x00,0x08)),
            "get_Item", receiverType: "System.Collections.Generic.List`1_System.Decimal");

        Assert.Equal("il2cpp::il2cpp_list_obj_get_item_dec", resolved.CppName);
        // the 16-byte decimal cannot ride the return register: the icall
        // writes through an explicit result slot ("dec" ResultKind).
        Assert.Equal("dec", resolved.ResultKind);
    }

    [Fact]
    public void Resolve_List_DateTime_Add_MapsToBoxedDt()
    {
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "List`1", "Add", Sig(0x20,0x01,0x01,0x13,0x00)),
            "Add", receiverType: "System.Collections.Generic.List`1_System.DateTime");

        Assert.Equal("il2cpp::il2cpp_list_obj_add_dt", resolved.CppName);
    }

    [Fact]
    public void Resolve_List_TimeSpan_GetItem_MapsToBoxedTs()
    {
        var resolved = ResolveMember(Synthesize("System.Collections.Generic", "List`1", "get_Item", Sig(0x20,0x01,0x13,0x00,0x08)),
            "get_Item", receiverType: "System.Collections.Generic.List`1_System.TimeSpan");

        Assert.Equal("il2cpp::il2cpp_list_obj_get_item_ts", resolved.CppName);
        Assert.Equal("ts", resolved.ResultKind);
    }

    //--------------------------------------------------------------------------
    // Helpers -- synthetic PE construction (same pipeline as the resolver)
    //--------------------------------------------------------------------------
    private static ResolvedMethod ResolveMember(MemoryStream pe, string memberName, string? receiverType = null)
    {
        using var reader = new PEReader(pe);
        var md = reader.GetMetadataReader();
        var handle = md.MemberReferences.Single(h => md.GetString(md.GetMemberReference(h).Name) == memberName);
        return MethodRefResolver.Resolve(md, MetadataTokens.GetToken(handle), Array.Empty<TypeDef>(),
            receiverType, false, null, null);
    }

    // Signature blob -- the raw bytes verbatim (the real genlist.exe blobs,
    // probe-verified): header 0x20 (HAS_THIS), param count, return byte,
    // params. T-bearing parameters carry the VAR (0x13) byte AND its
    // compressed index (0x00) -- MethodSignatureCoder.Decode consumes both
    // before BclResolve runs. get_Item's RETURN is T (0x13 0x00) -- that VAR
    // index leaks into RawSignature's ps (it is not consumed for returns).
    private static byte[] Sig(params byte[] bytes) => bytes;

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

