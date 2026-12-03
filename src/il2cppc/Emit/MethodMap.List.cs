namespace Il2Cpp.Transpiler.Emit;

using Il2Cpp.Transpiler.Model;

//------------------------------------------------------------------------------
// MethodMap.List -- System.Collections.Generic.List`1 (int32 AOT expansion)
// icall mappings (il2cpp_list_i4_*, see src/runtime/include/internal/listi4.h).
// Owners: System.Collections.Generic.List`1
//
// AOT generic expansion convention: only the List<int32> instantiation has a
// runtime icall domain. List<T> calls arrive as MemberRefs (NOT MethodSpecs --
// genArgs is always null), and the T-bearing parameters appear in the
// signature as ELEMENT_TYPE_VAR (0x13), NOT as the instantiated type byte
// (probe of genlist.exe: Add sig=20 01 01 13 00, get_Item sig=20 01 13 00 08
// with parent TypeSpec[15 12 ... 08]). The instantiation itself lives only in
// the TypeSpec parent, which TryMapList does not see -- so the int32-ness is
// enforced by:
//   1. the folded receiver instance name ("System.Collections.Generic.List`1_int",
//      when the fold tracked one); any other name -> LOUD,
//   2. the parameter COUNT (decoded reliably from the signature header),
//   3. the T-bearing parameter shape 0x13 (VAR) where one exists.
// A non-VAR T shape (a signature that cannot be the List`1 definition
// signature) -> LOUD. (Note: get_Item's RETURN type is T (0x13) -- its VAR
// index leaks into ps as a 0x00 artifact because RawSignature's ret handling
// does not consume a VAR-return index; get_Item therefore guards on count
// only. A List<string> instance selects the reference domain through the
// TypeSpec parent -- see the objReceiver classification below.)
//
// Instance methods: the receiver rides in a managed reference slot ("" cast);
// value parameters cast with "i". Method names are unique within List`1.
//
// Wired surface (D-LISTQ-1..5: 2026-08-12): .ctor(parameterless + capacity),
// get_Count / Clear / Add / get_Item / set_Item / RemoveAt / Insert / Remove /
// IndexOf / Contains / ToArray. Capacity ctor, set_Item, Insert, Remove and
// ToArray map to their listi4.cpp icalls (set_Item/Insert/Remove/ToArray were
// implemented in the runtime but unreachable -- no TryMapList arm; the
// capacity ctor runtime icall was added in the same batch).
//------------------------------------------------------------------------------
public static partial class MethodRefResolver
{
    private static ResolvedMethod? TryMapList(string owner, string name, byte[] ps, int count, byte[]? genArgs,
        string? receiverType, bool receiverIsAddress, string? arg0Type, string? arg1Type, string? instName = null)
    {
        // The fold-tracked receiver instance name (when present) must be the int32 AOT
        // expansion name List`1_int. instName (the TypeSpec instantiation, when the
        // call's parent carries one) is authoritative -- it disambiguates the
        // FIRST pass too (a hint-less List<Exception> call must not silently
        // take the int32 arm); otherwise the tracked receiver name decides.
        // A null tag keeps the historical int32 mapping.
        var instTag = instName ?? receiverType;
        // RISK5 R1: a null tag DEFERS (the fold re-resolves with the tracked
        // receiver) instead of silently taking the int32 arm.
        if (instTag is null) return null;
        var i4Receiver = instTag is "System.Collections.Generic.List`1_int";
        // Reference-element instantiations ride the listobj reference domain
        // (listobj.h). The TypeSpec decoder names the element by its metadata
        // form: CLASS (0x12) -> "_class", STRING (0x0E) -> "_string",
        // OBJECT (0x1C) -> "_object", SZARRAY (0x1D) -> "_array". All four
        // are managed references sharing the Il2CppObject* slot ABI, so the
        // domain accepts every one of them (each pinned by a
        // Resolve_List_*_MapsToObj* test). Any other non-int instantiation
        // (a value-type element -- "_long"/"_valuetype"/nested) stays LOUD:
        // no runtime domain exists, and a silent fallback would emit wrong
        // element semantics.
        var objReceiver = instTag is "System.Collections.Generic.List`1_class"
            or "System.Collections.Generic.List`1_string"
            or "System.Collections.Generic.List`1_object"
            or "System.Collections.Generic.List`1_array";
        // G4: the System.Int64 instantiation rides the same listobj storage
        // through the *_long icall variants (box on entry / unbox on exit), so
        // value-touching members dispatch there while T-free members reuse the
        // object-domain entry points.
        var longReceiver = instTag is "System.Collections.Generic.List`1_long";
        // G4: the System.Double instantiation rides the same listobj storage
        // through the *_double icall variants (icall_box_double on entry /
        // icall_unbox_double on exit; the double carrier is ResultKind "d").
        var doubleReceiver = instTag is "System.Collections.Generic.List`1_double";
        // W5 (T2): the small-value instantiations ride the same listobj
        // storage through per-kind box/unbox forwarders (listobj.h), exactly
        // like the G4 long/double precedent. float crosses as the double
        // carrier ("d"); the int32-slot kinds cross as "i".
        var floatReceiver = instTag is "System.Collections.Generic.List`1_float";
        var byteLike = instTag is "System.Collections.Generic.List`1_bool"
            or "System.Collections.Generic.List`1_char"
            or "System.Collections.Generic.List`1_sbyte"
            or "System.Collections.Generic.List`1_byte"
            or "System.Collections.Generic.List`1_short"
            or "System.Collections.Generic.List`1_ushort"
            or "System.Collections.Generic.List`1_uint";
        // G4: a NESTED GenericInst element (e.g. List<List<int>>) is a managed
        // reference -- GenericInstantiationName encodes it as
        // "System.Collections.Generic.List`1_System.Collections.Generic.List`1_int"
        // (the fully nested suffix). It rides the listobj reference domain
        // exactly like the simple reference elements; the element type name
        // (the suffix after the first '_') is tracked on the get_Item result
        // so downstream member calls on the inner list resolve.
        var nestedReceiver = instTag != null
            && instTag.StartsWith("System.Collections.Generic.List`1_System.Collections.Generic.List", StringComparison.Ordinal);
        // nb9: a List`1 whose element is ANY OTHER NESTED GENERIC (GroupBy's
        // IGrouping`2, a Task`1, ...) is still a managed reference -- it rides
        // the listobj reference domain exactly like the simple reference
        // elements. Without this arm the GroupBy(...).ToList() result could
        // not answer Count/indexer/foreach (an untracked-receiver LOUD).
        if (!nestedReceiver && instTag != null
            && instTag.StartsWith("System.Collections.Generic.List`1_", StringComparison.Ordinal)
            && instTag.IndexOf('`', "System.Collections.Generic.List`1_".Length) >= 0)
            nestedReceiver = true;
        if (nestedReceiver) objReceiver = true;
        // Value-type tuple element: the tuple is BOXED into the listobj
        // reference storage through the shared user-struct forwarders (the box
        // is a value-type box -- see il2cpp_valuetuple.h). The element kinds
        // come from the instantiation name; an unsupported element (nested
        // tuple / user struct / BCL value struct) leaves the list unwired.
        var tupleElemName = instTag != null
            && instTag.StartsWith("System.Collections.Generic.List`1_System.ValueTuple`", StringComparison.Ordinal)
            ? instTag["System.Collections.Generic.List`1_".Length..]
            : null;
        var tupleKinds = tupleElemName != null ? ValueTupleSupport.KeyKinds(tupleElemName) : null;
        var tupleReceiver = tupleKinds != null;
        if (tupleReceiver)
        {
            objReceiver = false;
            nestedReceiver = false;
        }
        var tupleCpp = tupleReceiver ? ValueTupleSupport.StructName(tupleElemName!) : null;
        var tupleKlassExpr = tupleReceiver
            ? $"il2cpp::runtime::il2cpp_tuple_box_class(\"{tupleKinds}\")"
            : null;
        // A5/B1/B6 (myIList/baudit2/ilistException): user-class
        // instantiations ("List`1_System.Exception" /
        // "List`1_Cases.Baudit2.P") ride the SHARED listobj reference
        // domain -- every reference element shares the Il2CppObject* slot
        // ABI (the DottedRefArg kind rule, Queue dotted-tag precedent).
        // BCL struct full names stay LOUD (no per-type box domain).
        var dottedElem = DottedRefArg(instTag);
        if (dottedElem != null) objReceiver = true;
        // p0linq4 (D1): the BOXED value instantiations -- List<decimal> /
        // List<DateTime> / List<TimeSpan> / List<user struct>. The listobj
        // storage is a reference array, so every element is a BOX; the
        // element-touching members dispatch to the listobj *_dec/_dt/_ts/
        // _struct forwarders (listobj.h) while T-free members (Count / Clear /
        // RemoveAt / Sort / GetEnumerator) reuse the shared listobj entries.
        var decReceiver = instTag is "System.Collections.Generic.List`1_System.Decimal";
        var dtReceiver = instTag is "System.Collections.Generic.List`1_System.DateTime";
        var tsReceiver = instTag is "System.Collections.Generic.List`1_System.TimeSpan";
        // p0linq4 (D1) follow-up: List<Guid> -- the remaining 16-byte value
        // element. The element is BOXED through icall_box_guid into the listobj
        // reference array; the Guid-touching members dispatch to the listobj
        // *_guid forwarders (listobj.h), the T-free ones to the shared entries.
        var guidReceiver = instTag is "System.Collections.Generic.List`1_System.Guid";
        // delta 2: List<DateTimeOffset> -- the 16-byte BCL value element boxed
        // through icall_box_date_time_offset; the element-touching members ride
        // the listobj *_dtoffset forwarders (listobj.h).
        var dtoReceiver = instTag is "System.Collections.Generic.List`1_System.DateTimeOffset";
        // A user STRUCT element: a dotted full name whose TypeDef is a value
        // type in this assembly. Such an element rides the listobj reference
        // domain only through the boxed *_struct arms below -- never the plain
        // object ones (a raw struct value is not an Il2CppObject*). A user
        // CLASS keeps the existing objReceiver path.
        TypeDef? structDef = null;
        if (dottedElem != null && TypeEmitter.SessionTypes is { } knownTypes)
        {
            structDef = knownTypes.FirstOrDefault(t => t.MatchesFullName(dottedElem)
                && t.IsValueType && t.BaseTypeName != "System.Enum");
        }
        if (structDef != null) objReceiver = false;
        // p0linq4 (D1): the concrete C++ name + box descriptor of a user-struct
        // element. The struct must be laid out before sizeof({T}) is emitted.
        string? structCpp = null;
        if (structDef != null)
        {
            TypeEmitter.LayoutInstanceFields(structDef);
            structCpp = TypeEmitter.TypeCppName(structDef);
        }
        // p0linq4 (D1): the runtime suffix of the BOXED value instantiations
        // (listobj.h *_dec/_dt/_ts forwarders).
        string? boxedKind = decReceiver ? "dec"
            : dtReceiver ? "dt"
            : tsReceiver ? "ts"
            : guidReceiver ? "guid"
            : null;
        // The families that ride the shared listobj reference storage (the
        // T-free members and the newobj shell). A C# bool rather than an
        // instance-name test so the ctor arms below cannot drift from the
        // per-member dispatch.
        var listObjFamily = objReceiver || longReceiver || doubleReceiver || floatReceiver || byteLike
            || decReceiver || dtReceiver || tsReceiver || guidReceiver || dtoReceiver || structDef != null || tupleReceiver;
        ResolvedMethod Loud() => throw new NotSupportedException(
            $"LOUD whitelist (no runtime descriptor/model): List`1 member '{name}' is not a wired instantiation " +
            $"(receiver '{receiverType ?? "<untracked>"}', ps [{BitConverter.ToString(ps)}]) -- only the List<int32> (listi4.h) " +
            "and the listobj reference/value-box instantiations (listobj.h) have a runtime domain " +
            "[Reference Source: net48 mscorlib System.Collections.Generic.List`1]");

        // impl-listrange: the IL2CPP_LIST_KIND_* element-kind literal of this
        // receiver's family (the linq_list.h numbering:
        // 0 int32, 1 reference, 2 int64, 3 float, 4 double, 5 sbyte, 6 byte,
        // 7 bool, 8 short, 9 ushort, 10 char, 11 uint, 12 decimal,
        // 13 DateTime, 14 TimeSpan, 15 Guid, 16 DateTimeOffset).
        // Null for the int32 AOT expansion (listi4 domain) and for a user
        // struct / tuple element (those ride the by-value templates).
        var listKind = objReceiver ? "1"
            : longReceiver ? "2"
            : floatReceiver ? "3"
            : doubleReceiver ? "4"
            : decReceiver ? "12"
            : dtReceiver ? "13"
            : tsReceiver ? "14"
            : guidReceiver ? "15"
            : dtoReceiver ? "16"
            : byteLike ? ListValKind(instTag) switch
            {
                "bool" => "7", "char" => "10", "sbyte" => "5", "byte" => "6",
                "short" => "8", "ushort" => "9", "uint" => "11", _ => null,
            }
            : null;
        // The value carrier suffix of the comparison operators (IndexOf /
        // LastIndexOf / BinarySearch): the runtime entry reads the value in
        // the family's own ABI. Null for int32 / struct / tuple.
        var searchSuffix = longReceiver ? "i8"
            : doubleReceiver || floatReceiver ? "d"
            : byteLike ? "i4"
            : decReceiver ? "dec"
            : dtReceiver ? "dt"
            : tsReceiver ? "ts"
            : guidReceiver ? "guid"
            : dtoReceiver ? "dto"
            : objReceiver ? "ref"
            : null;
        var searchCast = longReceiver ? "l"
            : doubleReceiver || floatReceiver ? "d"
            : byteLike ? "i"
            : decReceiver ? "dec"
            : guidReceiver ? "g"
            : "";
        // Find / FindLast: the C++ return ABI of the family. A null resultKind
        // means the default (int32 for the byte-like families, a plain managed
        // reference for a reference element).
        var findResultKind = longReceiver ? "l"
            : doubleReceiver || floatReceiver ? "d"
            : decReceiver ? "dec"
            : dtReceiver ? "dt"
            : tsReceiver ? "ts"
            : guidReceiver ? "guid"
            : dtoReceiver ? "dto"
            : null;

        switch (name)
        {
            case ".ctor":
                // Parameterless ctor -> create (the runtime
                // create icall takes NO self and RETURNS the new object --
                // Queue/Stack/ArrayList convention; the newobj temp is
                // dropped). The reference instantiation creates through the
                // listobj domain.
                if (count == 0)
                    return listObjFamily
                    ? I("il2cpp::il2cpp_list_obj_create", 0, true, true, true, new[] { "drop" })
                    : i4Receiver
                        ? I("il2cpp::il2cpp_list_i4_create", 0, true, true, true, new[] { "drop" })
                        : Loud();
                // net48 List`1 defines EXACTLY two single-argument ctors, and
                // the parameter-type byte disambiguates them for every element
                // family (verified against the case metadata: List`1::.ctor
                // MemberRefs are 20-01-01-08 = List(int) and
                // 20-01-01-15-12-80-89-01-13-00 = List(IEnumerable<T>)):
                //   ps[0] == 0x08 (ELEMENT_TYPE_I4)        -> List(int capacity)
                //   ps[0] == 0x15 (GENERICINST IEnumerable) -> List(IEnumerable<T>)
                // Both are SELF-MUTATING (the newobj shell is filled in place,
                // the il2cpp_list_i4_create_with_* ABI), so the receiver is
                // passed ("") and the return is void.
                if (count == 1 && ps.Length == 1 && ps[0] == 0x08)
                {
                    if (i4Receiver)
                        return I("il2cpp::il2cpp_list_i4_create_with_capacity", 1, false, false, true, new[] { "", "i" });
                    if (listObjFamily)
                        return I("il2cpp::il2cpp_list_obj_ctor_capacity", 1, false, false, true, new[] { "", "i" });
                    return Loud();
                }
                if (count == 1 && ps.Length == 1)
                {
                    if (i4Receiver)
                        return I("il2cpp::il2cpp_list_i4_create_with_collection", 1, false, false, true, new[] { "", "" });
                    if (listObjFamily)
                    {
                        // A user-struct / ValueTuple element boxes with its OWN
                        // descriptor (the same klass the Add forwarder uses), so
                        // the ctor and the element accessors agree on the box
                        // identity; the source may be a value array (cells boxed
                        // per element) or a List (already boxed -- slots copied).
                        if (structCpp != null)
                            return I($"il2cpp::il2cpp_list_obj_ctor_collection_struct_t<{structCpp}>", 1, false, false, true,
                                new[] { "", "" }, appendLiterals: new[] { $"&{structCpp}_class" });
                        if (tupleReceiver)
                            return I($"il2cpp::il2cpp_list_obj_ctor_collection_struct_t<{tupleCpp}>", 1, false, false, true,
                                new[] { "", "" }, appendLiterals: new[] { tupleKlassExpr! });
                        // Reference elements (class/string/object/array/nested/
                        // dotted class) share the reference storage (kind 0);
                        // every value family carries its own ListObjCtorKind.
                        var ctorKind = objReceiver ? "0" : ListCtorKind(instTag);
                        if (ctorKind != null)
                            return I("il2cpp::il2cpp_list_obj_ctor_collection", 1, false, false, true,
                                new[] { "", "" }, appendLiterals: new[] { ctorKind });
                    }
                    return Loud();
                }
                // net48 List`1 has NO ctor of arity > 1 (only List(), List(int)
                // and List(IEnumerable<T>)). This arm is a model/metadata defect
                // guard, not a real source shape; the message states the actual
                // net48 surface.
                throw new NotSupportedException(
                    $"LOUD whitelist: List`1 ctor arity {count} is not a net48 overload (net48 defines only List(), " +
                    "List(int) and List(IEnumerable<T>)) [Reference Source collections_generic_list.cs:52,60,74]");
            case "get_Count":
                // ilistException: the reference instantiation reads the
                // element-count through the listobj domain (same value
                // contract -- Count is T-free).
                if (count != 0) return Loud();
                return objReceiver || longReceiver || doubleReceiver || floatReceiver || byteLike
                        || decReceiver || dtReceiver || tsReceiver || guidReceiver || dtoReceiver || structDef != null || tupleReceiver
                    ? I("il2cpp::il2cpp_list_obj_get_count", 0, true, false, true)
                    : i4Receiver
                        ? I("il2cpp::il2cpp_list_i4_get_count", 0, true, false, true)
                        : Loud();
            case "get_Capacity":
                // listb1: the allocated items-array length (>= Count). The
                // runtime tracks the length exactly (default 0, first Add -> 4,
                // doubling; ctor(capacity) exact), so this is a T-free read on
                // both domains (the reference instantiation reads the listobj
                // backing array length).
                if (count != 0) return Loud();
                return objReceiver || longReceiver || doubleReceiver || floatReceiver || byteLike
                        || decReceiver || dtReceiver || tsReceiver || guidReceiver || dtoReceiver || structDef != null || tupleReceiver
                    ? I("il2cpp::il2cpp_list_obj_get_capacity", 0, true, false, true)
                    : i4Receiver
                        ? I("il2cpp::il2cpp_list_i4_get_capacity", 0, true, false, true)
                        : Loud();
            case "set_Capacity":
                // listb1: the net48 Capacity setter -- a value below Count
                // raises ArgumentOutOfRangeException("value"); an equal
                // capacity is a no-op; otherwise the items array is rebuilt at
                // exactly 'value' slots. The value is int32 on both domains.
                if (count != 1 || ps.Length != 1 || ps[0] != 0x08) return Loud();
                return objReceiver || longReceiver || doubleReceiver || floatReceiver || byteLike
                        || decReceiver || dtReceiver || tsReceiver || guidReceiver || dtoReceiver || structDef != null || tupleReceiver
                    ? I("il2cpp::il2cpp_list_obj_set_capacity", 1, false, false, true, new[] { "", "i" })
                    : i4Receiver
                        ? I("il2cpp::il2cpp_list_i4_set_capacity", 1, false, false, true, new[] { "", "i" })
                        : Loud();
            case "Clear":
                // D-LISTOBJ-1: void Clear() is T-free, so the reference
                // instantiation simply routes to the listobj domain (the
                // element slots are cleared through write barriers there).
                if (count != 0) return Loud();
                return objReceiver || longReceiver || doubleReceiver || floatReceiver || byteLike
                        || decReceiver || dtReceiver || tsReceiver || guidReceiver || dtoReceiver || structDef != null || tupleReceiver
                    ? I("il2cpp::il2cpp_list_obj_clear", 0, false, false, true)
                    : i4Receiver
                        ? I("il2cpp::il2cpp_list_i4_clear", 0, false, false, true)
                        : Loud();
            case "Add":
                // void Add(T): the single T parameter arrives as VAR (0x13).
                // The reference instantiation adds through the listobj domain
                // (the element rides as a managed reference, "" passthrough).
                if (count == 1 && ps.Length == 1 && ps[0] == 0x13)
                {
                    if (doubleReceiver)
                        return I("il2cpp::il2cpp_list_obj_add_double", 1, false, false, true, new[] { "", "d" });
                    if (longReceiver)
                        return I("il2cpp::il2cpp_list_obj_add_long", 1, false, false, true, new[] { "", "l" });
                    // p0linq4 (D1): the BOXED value instantiations. The element
                    // is a value slot of the runtime struct type (decimal:
                    // "dec"; DateTime/TimeSpan: "dt"/"ts"), so the argument is
                    // passed by address ("dec" / "deref:dt" / "deref:ts") or by
                    // value respectively.
                    if (decReceiver)
                        return I("il2cpp::il2cpp_list_obj_add_dec", 1, false, false, true, new[] { "", "dec" });
                    if (dtReceiver)
                        return I("il2cpp::il2cpp_list_obj_add_dt", 1, false, false, true, new[] { "", "" });
                    if (tsReceiver)
                        return I("il2cpp::il2cpp_list_obj_add_ts", 1, false, false, true, new[] { "", "" });
                    if (guidReceiver)
                        return I("il2cpp::il2cpp_list_obj_add_guid", 1, false, false, true, new[] { "", "g" });
                    if (dtoReceiver)
                        return I("il2cpp::il2cpp_list_obj_add_dtoffset", 1, false, false, true, new[] { "", "" });
                    if (structCpp != null)
                        return I($"il2cpp::il2cpp_list_obj_add_struct_t<{structCpp}>", 1, false, false, true,
                            new[] { "", "addr:v" }, appendLiterals: new[] { $"&{structCpp}_class" });
                    if (tupleReceiver)
                        return I($"il2cpp::il2cpp_list_obj_add_struct_t<{tupleCpp}>", 1, false, false, true,
                            new[] { "", "addr:v" }, appendLiterals: new[] { tupleKlassExpr! });
                    var valKindAdd = ListValKind(instTag);
                    if (valKindAdd != null)
                        return I($"il2cpp::il2cpp_list_obj_add_{valKindAdd}", 1, false, false, true,
                            new[] { "", valKindAdd == "float" ? "d" : "i" });
                    return objReceiver
                        ? I("il2cpp::il2cpp_list_obj_add", 1, false, false, true, new[] { "", "" })
                        : i4Receiver
                            ? I("il2cpp::il2cpp_list_i4_add", 1, false, false, true, new[] { "", "i" })
                            : Loud();
                }
                return Loud();
            case "get_Item":
                // T get_Item(int32): the return T (VAR) index leaks into ps
                // (RawSignature does not consume a VAR-return index), so the
                // shape check is count-only. The reference instantiation
                // returns the element as a managed reference (rr = true).
                if (count != 1) return Loud();
                if (doubleReceiver)
                    return I("il2cpp::il2cpp_list_obj_get_item_double", 1, true, false, true, new[] { "", "i" }, resultKind: "d");
                if (longReceiver)
                    return I("il2cpp::il2cpp_list_obj_get_item_long", 1, true, false, true, new[] { "", "i" }, resultKind: "l");
                // p0linq4 (D1): the BOXED value instantiations. decimal writes
                // through an explicit result slot (ResultKind "dec" -- the
                // emitter prepends (&target)); DateTime/TimeSpan return the
                // runtime struct by value; a user struct returns a value of its
                // own C++ type ("us:{CppName}").
                if (decReceiver)
                    return I("il2cpp::il2cpp_list_obj_get_item_dec", 1, true, false, true,
                        new[] { "", "i" }, resultKind: "dec", returnTypeName: "System.Decimal");
                if (dtReceiver)
                    return I("il2cpp::il2cpp_list_obj_get_item_dt", 1, true, false, true,
                        new[] { "", "i" }, resultKind: "dt", returnTypeName: "System.DateTime");
                if (tsReceiver)
                    return I("il2cpp::il2cpp_list_obj_get_item_ts", 1, true, false, true,
                        new[] { "", "i" }, resultKind: "ts", returnTypeName: "System.TimeSpan");
                if (guidReceiver)
                    return I("il2cpp::il2cpp_list_obj_get_item_guid", 1, true, false, true,
                        new[] { "", "i" }, resultKind: "guid", returnTypeName: "System.Guid");
                if (dtoReceiver)
                    return I("il2cpp::il2cpp_list_obj_get_item_dtoffset", 1, true, false, true,
                        new[] { "", "i" }, resultKind: "dto", returnTypeName: "System.DateTimeOffset");
                if (structCpp != null)
                    return I($"il2cpp::il2cpp_list_obj_get_item_struct_t<{structCpp}>", 1, true, false, true,
                        new[] { "", "i" }, resultKind: "us:" + structCpp,
                        returnTypeName: structDef!.FullName);
                if (tupleReceiver)
                    return I($"il2cpp::il2cpp_list_obj_get_item_struct_t<{tupleCpp}>", 1, true, false, true,
                        new[] { "", "i" }, resultKind: "us:" + tupleCpp,
                        returnTypeName: tupleElemName);
                var valKindGet = ListValKind(instTag);
                if (valKindGet != null)
                    return valKindGet == "float"
                        ? I($"il2cpp::il2cpp_list_obj_get_item_{valKindGet}", 1, true, false, true, new[] { "", "i" }, resultKind: "d")
                        : I($"il2cpp::il2cpp_list_obj_get_item_{valKindGet}", 1, true, false, true, new[] { "", "i" });
                return (objReceiver)
                    ? I("il2cpp::il2cpp_list_obj_get_item", 1, true, true, true, new[] { "", "i" },
                        returnTypeName: nestedReceiver ? instTag!["System.Collections.Generic.List`1_".Length..] : dottedElem)
                    : i4Receiver
                        ? I("il2cpp::il2cpp_list_i4_get_item", 1, true, false, true, new[] { "", "i" })
                        : Loud();
            case "set_Item":
                // D-LISTQ-1: void set_Item(int32 index, T value) -- the index
                // is T-free int32 (0x08) but the value is T and arrives as VAR
                // (0x13), like Add's value (the header's VAR convention); the
                // shape is 08-13 + the receiver gate. The reference
                // instantiation stores the managed reference through listobj.
                if (count != 2 || ps.Length != 2 || ps[0] != 0x08 || ps[1] != 0x13) return Loud();
                if (doubleReceiver)
                    return I("il2cpp::il2cpp_list_obj_set_item_double", 2, false, false, true, new[] { "", "i", "d" });
                if (longReceiver)
                    return I("il2cpp::il2cpp_list_obj_set_item_long", 2, false, false, true, new[] { "", "i", "l" });
                // p0linq4 (D1): boxed value instantiations (Add's value shapes).
                if (decReceiver)
                    return I("il2cpp::il2cpp_list_obj_set_item_dec", 2, false, false, true, new[] { "", "i", "dec" });
                if (dtReceiver)
                    return I("il2cpp::il2cpp_list_obj_set_item_dt", 2, false, false, true, new[] { "", "i", "" });
                if (tsReceiver)
                    return I("il2cpp::il2cpp_list_obj_set_item_ts", 2, false, false, true, new[] { "", "i", "" });
                if (guidReceiver)
                    return I("il2cpp::il2cpp_list_obj_set_item_guid", 2, false, false, true, new[] { "", "i", "g" });
                if (dtoReceiver)
                    return I("il2cpp::il2cpp_list_obj_set_item_dtoffset", 2, false, false, true, new[] { "", "i", "" });
                if (structCpp != null)
                    return I($"il2cpp::il2cpp_list_obj_set_item_struct_t<{structCpp}>", 2, false, false, true,
                        new[] { "", "i", "addr:v" }, appendLiterals: new[] { $"&{structCpp}_class" });
                if (tupleReceiver)
                    return I($"il2cpp::il2cpp_list_obj_set_item_struct_t<{tupleCpp}>", 2, false, false, true,
                        new[] { "", "i", "addr:v" }, appendLiterals: new[] { tupleKlassExpr! });
                var valKindSet = ListValKind(instTag);
                if (valKindSet != null)
                    return I($"il2cpp::il2cpp_list_obj_set_item_{valKindSet}", 2, false, false, true,
                        new[] { "", "i", valKindSet == "float" ? "d" : "i" });
                return objReceiver
                    ? I("il2cpp::il2cpp_list_obj_set_item", 2, false, false, true, new[] { "", "i", "" })
                    : i4Receiver
                        ? I("il2cpp::il2cpp_list_i4_set_item", 2, false, false, true, new[] { "", "i", "i" })
                        : Loud();
            case "Insert":
                // D-LISTQ-2: void Insert(int32 index, T value) -- index is
                // int32 (0x08), value is T (0x13), exactly like set_Item.
                // D-LISTOBJ-2: the reference instantiation inserts a managed
                // reference value ("" passthrough), index stays int32.
                if (count != 2 || ps.Length != 2 || ps[0] != 0x08 || ps[1] != 0x13) return Loud();
                if (doubleReceiver)
                    return I("il2cpp::il2cpp_list_obj_insert_double", 2, false, false, true, new[] { "", "i", "d" });
                if (longReceiver)
                    return I("il2cpp::il2cpp_list_obj_insert_long", 2, false, false, true, new[] { "", "i", "l" });
                if (decReceiver)
                    return I("il2cpp::il2cpp_list_obj_insert_dec", 2, false, false, true, new[] { "", "i", "dec" });
                if (dtReceiver)
                    return I("il2cpp::il2cpp_list_obj_insert_dt", 2, false, false, true, new[] { "", "i", "" });
                if (tsReceiver)
                    return I("il2cpp::il2cpp_list_obj_insert_ts", 2, false, false, true, new[] { "", "i", "" });
                if (guidReceiver)
                    return I("il2cpp::il2cpp_list_obj_insert_guid", 2, false, false, true, new[] { "", "i", "g" });
                if (dtoReceiver)
                    return I("il2cpp::il2cpp_list_obj_insert_dtoffset", 2, false, false, true, new[] { "", "i", "" });
                if (structCpp != null)
                    return I($"il2cpp::il2cpp_list_obj_insert_struct_t<{structCpp}>", 2, false, false, true,
                        new[] { "", "i", "addr:v" }, appendLiterals: new[] { $"&{structCpp}_class" });
                if (tupleReceiver)
                    return I($"il2cpp::il2cpp_list_obj_insert_struct_t<{tupleCpp}>", 2, false, false, true,
                        new[] { "", "i", "addr:v" }, appendLiterals: new[] { tupleKlassExpr! });
                var valKindInsert = ListValKind(instTag);
                if (valKindInsert != null)
                    return I($"il2cpp::il2cpp_list_obj_insert_{valKindInsert}", 2, false, false, true,
                        new[] { "", "i", valKindInsert == "float" ? "d" : "i" });
                return objReceiver
                    ? I("il2cpp::il2cpp_list_obj_insert", 2, false, false, true, new[] { "", "i", "" })
                    : i4Receiver
                        ? I("il2cpp::il2cpp_list_i4_insert", 2, false, false, true, new[] { "", "i", "i" })
                        : Loud();
            case "Remove":
                // D-LISTQ-3 / D-LISTOBJ-3: bool Remove(T value) -- the value
                // parameter arrives as VAR (0x13), like Add/IndexOf/Contains.
                // bool is a value return, so returnsRef stays false on both
                // domains; only the value cast differs ("i" vs "").
                if (count != 1 || ps.Length != 1 || (ps[0] != 0x13 && ps[0] != 0x15)) return Loud();
                if (doubleReceiver)
                    return I("il2cpp::il2cpp_list_obj_remove_double", 1, true, false, true, new[] { "", "d" });
                if (longReceiver)
                    return I("il2cpp::il2cpp_list_obj_remove_long", 1, true, false, true, new[] { "", "l" });
                if (decReceiver)
                    return I("il2cpp::il2cpp_list_obj_remove_dec", 1, true, false, true, new[] { "", "dec" });
                if (dtReceiver)
                    return I("il2cpp::il2cpp_list_obj_remove_dt", 1, true, false, true, new[] { "", "" });
                if (tsReceiver)
                    return I("il2cpp::il2cpp_list_obj_remove_ts", 1, true, false, true, new[] { "", "" });
                if (guidReceiver)
                    return I("il2cpp::il2cpp_list_obj_remove_guid", 1, true, false, true, new[] { "", "g" });
                if (dtoReceiver)
                    return I("il2cpp::il2cpp_list_obj_remove_dtoffset", 1, true, false, true, new[] { "", "" });
                if (structCpp != null)
                    return I($"il2cpp::il2cpp_list_obj_remove_struct_t<{structCpp}>", 1, true, false, true,
                        new[] { "", "addr:v" }, appendLiterals: new[] { $"&{structCpp}_class" });
                if (tupleReceiver)
                    return I($"il2cpp::il2cpp_list_obj_remove_struct_t<{tupleCpp}>", 1, true, false, true,
                        new[] { "", "addr:v" }, appendLiterals: new[] { tupleKlassExpr! });
                var valKindRemove = ListValKind(instTag);
                if (valKindRemove != null)
                    return I($"il2cpp::il2cpp_list_obj_remove_{valKindRemove}", 1, true, false, true,
                        new[] { "", valKindRemove == "float" ? "d" : "i" });
                return objReceiver
                    ? I("il2cpp::il2cpp_list_obj_remove", 1, true, false, true, new[] { "", "" })
                    : i4Receiver
                        ? I("il2cpp::il2cpp_list_i4_remove", 1, true, false, true, new[] { "", "i" })
                        : Loud();
            case "ToArray":
                // D-LISTQ-4: T[] ToArray() -- count-only guard (the SZARRAY
                // return's element byte is consumed by RawSignature). The
                // result is tracked as "System.Int32[]" so a downstream
                // Length/indexer/foreach on the array resolves (linq ToArray
                // precedent).
                // D-LISTOBJ-4: the reference instantiation materialises an
                // object array, tracked as "System.Object[]" so a downstream
                // Length/indexer/foreach resolves.
                if (count != 0) return Loud();
                if (doubleReceiver)
                    return I("il2cpp::il2cpp_list_obj_to_array_double", 0, true, true, true, returnTypeName: "System.Double[]");
                if (longReceiver)
                    return I("il2cpp::il2cpp_list_obj_to_array_long", 0, true, true, true, returnTypeName: "System.Int64[]");
                // p0linq4 (D1): boxed value instantiations -- ToArray unboxes
                // each element into the typed value array.
                if (decReceiver)
                    return I("il2cpp::il2cpp_list_obj_to_array_dec", 0, true, true, true, returnTypeName: "System.Decimal[]");
                if (dtReceiver)
                    return I("il2cpp::il2cpp_list_obj_to_array_dt", 0, true, true, true, returnTypeName: "System.DateTime[]");
                if (tsReceiver)
                    return I("il2cpp::il2cpp_list_obj_to_array_ts", 0, true, true, true, returnTypeName: "System.TimeSpan[]");
                if (guidReceiver)
                    return I("il2cpp::il2cpp_list_obj_to_array_guid", 0, true, true, true, returnTypeName: "System.Guid[]");
                if (dtoReceiver)
                    return I("il2cpp::il2cpp_list_obj_to_array_dtoffset", 0, true, true, true, returnTypeName: "System.DateTimeOffset[]");
                if (structCpp != null)
                    return I($"il2cpp::il2cpp_list_obj_to_array_struct_t<{structCpp}>", 0, true, true, true,
                        returnTypeName: structDef!.FullName + "[]");
                if (tupleReceiver)
                    return I($"il2cpp::il2cpp_list_obj_to_array_struct_t<{tupleCpp}>", 0, true, true, true,
                        returnTypeName: tupleElemName + "[]");
                var valKindToArray = ListValKind(instTag);
                if (valKindToArray != null)
                    return I($"il2cpp::il2cpp_list_obj_to_array_{valKindToArray}", 0, true, true, true,
                        returnTypeName: ListValToArrayType(valKindToArray));
                return objReceiver
                    ? I("il2cpp::il2cpp_list_obj_to_array", 0, true, true, true, returnTypeName: "System.Object[]")
                    : i4Receiver
                        ? I("il2cpp::il2cpp_list_i4_to_array", 0, true, true, true, returnTypeName: "System.Int32[]")
                        : Loud();
            case "RemoveAt":
                // D-LISTOBJ-5: void RemoveAt(int32) -- the index parameter is
                // plain int32 on both domains.
                if (count != 1 || ps.Length != 1 || ps[0] != 0x08) return Loud();
                return objReceiver || longReceiver || doubleReceiver || floatReceiver || byteLike
                        || decReceiver || dtReceiver || tsReceiver || guidReceiver || dtoReceiver || structDef != null || tupleReceiver
                    ? I("il2cpp::il2cpp_list_obj_remove_at", 1, false, false, true, new[] { "", "i" })
                    : i4Receiver
                        ? I("il2cpp::il2cpp_list_i4_remove_at", 1, false, false, true, new[] { "", "i" })
                        : Loud();
            case "IndexOf":
                // D-LISTOBJ-6: int32 IndexOf(T) -- the T parameter arrives as
                // VAR (0x13). int32 is a value return on both domains.
                // impl-listrange: the range overloads IndexOf(T, startIndex)
                // and IndexOf(T, startIndex, count) ride the A-side
                // il2cpp_list_obj_index_of_range_* carriers; the omitted
                // count rides the "through the end" bound marker.
                if (count == 2 && ps.Length == 2 && (ps[0] == 0x13 || ps[0] == 0x15) && ps[1] == 0x08)
                {
                    if (i4Receiver) return Loud();
                    if (searchSuffix != null)
                        return I($"il2cpp::il2cpp_list_obj_index_of_range_{searchSuffix}", 2,
                            true, false, true, new[] { "", searchCast, "i" },
                            appendLiterals: new[] { "-2147483647 - 1", listKind! },
                            argOrder: new[] { 0, 1, 2 });
                    // impl-listrange: the by-value struct / tuple element
                    // rides the same range carrier through the template
                    // (value BY ADDRESS, klass + payload size appended).
                    if (structCpp != null)
                        return I($"il2cpp::il2cpp_list_obj_index_of_struct_range_t<{structCpp}>", 2,
                            true, false, true,
                            new[] { "", "addr:v", $"lit:&{structCpp}_class", "i" },
                            appendLiterals: new[] { "-2147483647 - 1" },
                            argOrder: new[] { 0, 1, 0, 2 });
                    if (tupleReceiver)
                        return I($"il2cpp::il2cpp_list_obj_index_of_struct_range_t<{tupleCpp}>", 2,
                            true, false, true,
                            new[] { "", "addr:v", $"lit:{tupleKlassExpr}", "i" },
                            appendLiterals: new[] { "-2147483647 - 1" },
                            argOrder: new[] { 0, 1, 0, 2 });
                    return Loud();
                }
                if (count == 3 && ps.Length == 3 && (ps[0] == 0x13 || ps[0] == 0x15)
                    && ps[1] == 0x08 && ps[2] == 0x08)
                {
                    if (i4Receiver) return Loud();
                    if (searchSuffix != null)
                        return I($"il2cpp::il2cpp_list_obj_index_of_range_{searchSuffix}", 3,
                            true, false, true, new[] { "", searchCast, "i", "i" },
                            appendLiterals: new[] { listKind! },
                            argOrder: new[] { 0, 1, 2, 3 });
                    if (structCpp != null)
                        return I($"il2cpp::il2cpp_list_obj_index_of_struct_range_t<{structCpp}>", 3,
                            true, false, true,
                            new[] { "", "addr:v", $"lit:&{structCpp}_class", "i", "i" },
                            argOrder: new[] { 0, 1, 0, 2, 3 });
                    if (tupleReceiver)
                        return I($"il2cpp::il2cpp_list_obj_index_of_struct_range_t<{tupleCpp}>", 3,
                            true, false, true,
                            new[] { "", "addr:v", $"lit:{tupleKlassExpr}", "i", "i" },
                            argOrder: new[] { 0, 1, 0, 2, 3 });
                    return Loud();
                }
                if (count != 1 || ps.Length != 1 || (ps[0] != 0x13 && ps[0] != 0x15)) return Loud();
                if (doubleReceiver)
                    return I("il2cpp::il2cpp_list_obj_index_of_double", 1, true, false, true, new[] { "", "d" });
                if (longReceiver)
                    return I("il2cpp::il2cpp_list_obj_index_of_long", 1, true, false, true, new[] { "", "l" });
                if (decReceiver)
                    return I("il2cpp::il2cpp_list_obj_index_of_dec", 1, true, false, true, new[] { "", "dec" });
                if (dtReceiver)
                    return I("il2cpp::il2cpp_list_obj_index_of_dt", 1, true, false, true, new[] { "", "" });
                if (tsReceiver)
                    return I("il2cpp::il2cpp_list_obj_index_of_ts", 1, true, false, true, new[] { "", "" });
                if (guidReceiver)
                    return I("il2cpp::il2cpp_list_obj_index_of_guid", 1, true, false, true, new[] { "", "g" });
                if (dtoReceiver)
                    return I("il2cpp::il2cpp_list_obj_index_of_dtoffset", 1, true, false, true, new[] { "", "" });
                if (structCpp != null)
                    return I($"il2cpp::il2cpp_list_obj_index_of_struct_t<{structCpp}>", 1, true, false, true,
                        new[] { "", "addr:v" }, appendLiterals: new[] { $"&{structCpp}_class" });
                if (tupleReceiver)
                    return I($"il2cpp::il2cpp_list_obj_index_of_struct_t<{tupleCpp}>", 1, true, false, true,
                        new[] { "", "addr:v" }, appendLiterals: new[] { tupleKlassExpr! });
                var valKindIndexOf = ListValKind(instTag);
                if (valKindIndexOf != null)
                    return I($"il2cpp::il2cpp_list_obj_index_of_{valKindIndexOf}", 1, true, false, true,
                        new[] { "", valKindIndexOf == "float" ? "d" : "i" });
                return objReceiver
                    ? I("il2cpp::il2cpp_list_obj_index_of", 1, true, false, true, new[] { "", "" })
                    : i4Receiver
                        ? I("il2cpp::il2cpp_list_i4_index_of", 1, true, false, true, new[] { "", "i" })
                        : Loud();
            case "Contains":
                // D-LISTOBJ-7: bool Contains(T) -- same VAR shape as IndexOf.
                if (count != 1 || ps.Length != 1 || (ps[0] != 0x13 && ps[0] != 0x15)) return Loud();
                if (doubleReceiver)
                    return I("il2cpp::il2cpp_list_obj_contains_double", 1, true, false, true, new[] { "", "d" });
                if (longReceiver)
                    return I("il2cpp::il2cpp_list_obj_contains_long", 1, true, false, true, new[] { "", "l" });
                if (decReceiver)
                    return I("il2cpp::il2cpp_list_obj_contains_dec", 1, true, false, true, new[] { "", "dec" });
                if (dtReceiver)
                    return I("il2cpp::il2cpp_list_obj_contains_dt", 1, true, false, true, new[] { "", "" });
                if (tsReceiver)
                    return I("il2cpp::il2cpp_list_obj_contains_ts", 1, true, false, true, new[] { "", "" });
                if (guidReceiver)
                    return I("il2cpp::il2cpp_list_obj_contains_guid", 1, true, false, true, new[] { "", "g" });
                if (dtoReceiver)
                    return I("il2cpp::il2cpp_list_obj_contains_dtoffset", 1, true, false, true, new[] { "", "" });
                if (structCpp != null)
                    return I($"il2cpp::il2cpp_list_obj_contains_struct_t<{structCpp}>", 1, true, false, true,
                        new[] { "", "addr:v" }, appendLiterals: new[] { $"&{structCpp}_class" });
                if (tupleReceiver)
                    return I($"il2cpp::il2cpp_list_obj_contains_struct_t<{tupleCpp}>", 1, true, false, true,
                        new[] { "", "addr:v" }, appendLiterals: new[] { tupleKlassExpr! });
                var valKindContains = ListValKind(instTag);
                if (valKindContains != null)
                    return I($"il2cpp::il2cpp_list_obj_contains_{valKindContains}", 1, true, false, true,
                        new[] { "", valKindContains == "float" ? "d" : "i" });
                return objReceiver
                    ? I("il2cpp::il2cpp_list_obj_contains", 1, true, false, true, new[] { "", "" })
                    : i4Receiver
                        ? I("il2cpp::il2cpp_list_i4_contains", 1, true, false, true, new[] { "", "i" })
                        : Loud();
            case "GetEnumerator":
                // GetEnumerator() -> snapshot enumerator (Il2CppArrayEnumerator).
                // ReturnTypeName tracks it so the enumerator member dispatch in
                // MethodMap.Collections.cs resolves MoveNext/get_Current/Dispose.
                // D-LISTOBJ-8: the reference instantiation snapshots into the
                // same Il2CppArrayEnumerator object, but its get_Current reads
                // a REFERENCE element (the i4 enumerator reads int32), so the
                // tracked pseudo-type carries the element form
                // (ListEnumeratorTrackedType) and the dispatch picks the
                // listobj enumerator icalls.
                if (count != 0) return Loud();
                return objReceiver || longReceiver || doubleReceiver || floatReceiver || byteLike
                        || decReceiver || dtReceiver || tsReceiver || guidReceiver || dtoReceiver || structDef != null || tupleReceiver
                    ? I("il2cpp::il2cpp_list_obj_get_enumerator", 0, true, true, true,
                        returnTypeName: ListEnumeratorTrackedType(instTag))
                    : i4Receiver
                        ? I("il2cpp::il2cpp_list_i4_get_enumerator", 0, true, true, true,
                            returnTypeName: "System.Collections.Generic.List`1.Enumerator")
                        : Loud();
            case "Sort":
                // D-LISTOBJ-9: void Sort() -- ascending in-place sort
                // [0, count). NOTE: the listobj runtime domain sorts by
                // IComparable; see listobj.cpp (the int domain uses the
                // numeric listi4 sort).
                if (count == 0)
                    // NB: no dtoReceiver arm -- the boxed DateTimeOffset has no
                    // IComparable vtable in this runtime, so Sort() must stay
                    // LOUD rather than silently reordering by reference identity.
                    return objReceiver || longReceiver || doubleReceiver || floatReceiver || byteLike
                            || decReceiver || dtReceiver || tsReceiver || structDef != null || tupleReceiver
                        ? I("il2cpp::il2cpp_list_obj_sort", 0, false, false, true)
                        : i4Receiver
                            ? I("il2cpp::il2cpp_list_i4_sort", 0, false, false, true)
                            : Loud();
                // listb1: the int32 delegate/comparer overloads --
                // Sort(Comparison<int>) (the T parameter is VAR 0x13) and
                // Sort(int32 index, int32 count, IComparer<int> comparer).
                if (count == 1 && ps.Length == 1 && (ps[0] == 0x13 || ps[0] == 0x15))
                {
                    if (i4Receiver)
                        return I("il2cpp::il2cpp_list_i4_sort_comparison", 1, false, false, true, new[] { "", "" });
                    // impl-listrange: Sort(Comparison<T>) for every listobj
                    // element family -- the comparison delegate receives the
                    // elements in the family's own ABI (the kind literal).
                    if (listKind != null)
                        return I("il2cpp::il2cpp_list_obj_sort_comparison", 1, false, false, true,
                            new[] { "", "" }, appendLiterals: new[] { listKind });
                    if (structCpp != null)
                        return I($"il2cpp::il2cpp_list_obj_sort_comparison_struct_t<{structCpp}>", 1,
                            false, false, true, new[] { "", "" });
                    if (tupleReceiver)
                        return I($"il2cpp::il2cpp_list_obj_sort_comparison_struct_t<{tupleCpp}>", 1,
                            false, false, true, new[] { "", "" });
                    return Loud();
                }
                if (count == 3 && ps.Length == 3 && ps[0] == 0x08 && ps[1] == 0x08)
                {
                    if (i4Receiver)
                        return I("il2cpp::il2cpp_list_i4_sort_range_comparer", 3, false, false, true, new[] { "", "i", "i", "" });
                    if (listKind != null)
                        return I("il2cpp::il2cpp_list_obj_sort_range_comparer", 3, false, false, true,
                            new[] { "", "i", "i", "" }, appendLiterals: new[] { listKind });
                    return Loud();
                }
                return Loud();
            case "CopyTo":
                // D-LISTOBJ-10: void CopyTo(T[] array, int32 arrayIndex) --
                // the array is a reference ("" passthrough), the index is
                // int32 ("i") on both domains.
                // impl-listrange: the listobj family was LOUD here even though
                // il2cpp_list_obj_copy_to is family-agnostic; the element now
                // crosses at the family's own destination cell width.
                if (count != 2) return Loud();
                if (i4Receiver)
                    return I("il2cpp::il2cpp_list_i4_copy_to", 2, false, false, true, new[] { "", "", "i" });
                if (listKind != null)
                    return I("il2cpp::il2cpp_list_obj_copy_to_kind", 2, false, false, true,
                        new[] { "", "", "i" }, appendLiterals: new[] { listKind });
                if (structCpp != null)
                    return I($"il2cpp::il2cpp_list_obj_copy_to_struct_t<{structCpp}>", 2,
                        false, false, true, new[] { "", "", "i" });
                if (tupleReceiver)
                    return I($"il2cpp::il2cpp_list_obj_copy_to_struct_t<{tupleCpp}>", 2,
                        false, false, true, new[] { "", "", "i" });
                return Loud();
            //------------------------------------------------------------------
            // listb1: the range / predicate / reverse / binary-search / sort
            // overload surface. The int32 AOT expansion (List<int>) rides the
            // il2cpp_list_i4_* icalls; the reference instantiations stay LOUD
            // (no listobj range/predicate domain exists yet -- the surface is
            // added deliberately, never silently mis-mapped).
            //------------------------------------------------------------------
            case "AddRange":
                // void AddRange(IEnumerable<T> collection): the collection is a
                // managed reference slot ("" passthrough). The runtime copies the
                // elements through the listobj / array / ienum carriers; the
                // element kind drives the box/unbox.
                if (count != 1 || ps.Length != 1) return Loud();
                if (i4Receiver)
                    return I("il2cpp::il2cpp_list_i4_add_range", 1, false, false, true, new[] { "", "" });
                if (listKind != null)
                    return I("il2cpp::il2cpp_list_obj_add_range", 1, false, false, true,
                        new[] { "", "" }, appendLiterals: new[] { listKind });
                if (structCpp != null)
                    return I($"il2cpp::il2cpp_list_obj_add_range_struct_t<{structCpp}>", 1,
                        false, false, true, new[] { "", "" },
                        appendLiterals: new[] { $"&{structCpp}_class" });
                if (tupleReceiver)
                    return I($"il2cpp::il2cpp_list_obj_add_range_struct_t<{tupleCpp}>", 1,
                        false, false, true, new[] { "", "" },
                        appendLiterals: new[] { tupleKlassExpr! });
                return Loud();
            case "InsertRange":
                // void InsertRange(int32 index, IEnumerable<T> collection).
                if (count != 2 || ps.Length != 2 || ps[0] != 0x08) return Loud();
                if (i4Receiver)
                    return I("il2cpp::il2cpp_list_i4_insert_range", 2, false, false, true, new[] { "", "i", "" });
                if (listKind != null)
                    return I("il2cpp::il2cpp_list_obj_insert_range", 2, false, false, true,
                        new[] { "", "i", "" }, appendLiterals: new[] { listKind });
                if (structCpp != null)
                    return I($"il2cpp::il2cpp_list_obj_insert_range_struct_t<{structCpp}>", 2,
                        false, false, true, new[] { "", "i", "" },
                        appendLiterals: new[] { $"&{structCpp}_class" });
                if (tupleReceiver)
                    return I($"il2cpp::il2cpp_list_obj_insert_range_struct_t<{tupleCpp}>", 2,
                        false, false, true, new[] { "", "i", "" },
                        appendLiterals: new[] { tupleKlassExpr! });
                return Loud();
            case "RemoveRange":
                // void RemoveRange(int32 index, int32 count): pure slot move, the
                // element family is irrelevant.
                if (count != 2 || ps.Length != 2 || ps[0] != 0x08 || ps[1] != 0x08) return Loud();
                if (i4Receiver)
                    return I("il2cpp::il2cpp_list_i4_remove_range", 2, false, false, true, new[] { "", "i", "i" });
                return I("il2cpp::il2cpp_list_obj_remove_range", 2, false, false, true, new[] { "", "i", "i" });
            case "TrimExcess":
                // void TrimExcess(): shrink the items array to Count when
                // Count < Capacity * 0.9 (net48 integer form). T-free.
                if (count != 0) return Loud();
                if (i4Receiver)
                    return I("il2cpp::il2cpp_list_i4_trim_excess", 0, false, false, true);
                return I("il2cpp::il2cpp_list_obj_trim_excess", 0, false, false, true);
            case "AsReadOnly":
                // ReadOnlyCollection<T> AsReadOnly(): a VIEW over THIS list
                // (net48 wraps the List<T> itself). T-free; the result tracks
                // the ReadOnlyCollection`1 pseudo-type.
                if (count != 0) return Loud();
                if (i4Receiver)
                    return I("il2cpp::il2cpp_list_i4_as_readonly", 0, true, true, true,
                        returnTypeName: "System.Collections.ObjectModel.ReadOnlyCollection`1");
                return I("il2cpp::il2cpp_list_obj_as_readonly", 0, true, true, true,
                    returnTypeName: "System.Collections.ObjectModel.ReadOnlyCollection`1");
            case "ConvertAll":
                // List<TOutput> ConvertAll<TOutput>(Converter<T,TOutput>):
                // a NEW list whose element i is converter(element i). The
                // generic argument selects the result storage -- int32 rides
                // the listi4 domain, a managed reference rides listobj.
                if (count != 1 || ps.Length != 1 || (ps[0] != 0x13 && ps[0] != 0x15)) return Loud();
                if (genArgs is not { Length: >= 1 }) return Loud();
                var outByte = genArgs[0];
                var outIsInt32 = outByte == 0x08;
                var outIsRef = outByte is 0x0E or 0x12 or 0x13 or 0x15 or 0x1C or 0x1D or 0x1E or 0x14 or 0x1B;
                if (!outIsInt32 && !outIsRef) return Loud();
                if (i4Receiver)
                    return I("il2cpp::il2cpp_list_i4_convert_all", 1, true, true, true,
                        new[] { "", "" },
                        returnTypeName: outIsInt32
                            ? "System.Collections.Generic.List`1_int"
                            : "System.Collections.Generic.List`1_object",
                        appendLiterals: new[] { outIsInt32 ? "0" : "1" });
                if (!outIsRef) return Loud();
                return I("il2cpp::il2cpp_list_obj_convert_all", 1, true, true, true,
                    new[] { "", "" },
                    returnTypeName: "System.Collections.Generic.List`1_object",
                    appendLiterals: new[] { "1" });
            case "GetRange":
                // List<T> GetRange(int32 index, int32 count): a NEW list; the
                // result tracks the SAME instantiation so the downstream
                // Count/indexer resolve.
                if (count != 2 || ps.Length != 2 || ps[0] != 0x08 || ps[1] != 0x08) return Loud();
                if (i4Receiver)
                    return I("il2cpp::il2cpp_list_i4_get_range", 2, true, true, true, new[] { "", "i", "i" },
                        returnTypeName: "System.Collections.Generic.List`1_int");
                return I("il2cpp::il2cpp_list_obj_get_range", 2, true, true, true, new[] { "", "i", "i" },
                    returnTypeName: instTag);
            case "RemoveAll":
                // int32 RemoveAll(Predicate<T> match): the T parameter is VAR
                // (0x13), the delegate rides a managed reference slot.
                if (count != 1 || ps.Length != 1 || (ps[0] != 0x13 && ps[0] != 0x15)) return Loud();
                if (i4Receiver)
                    return I("il2cpp::il2cpp_list_i4_remove_all", 1, true, false, true, new[] { "", "" });
                if (listKind != null)
                    return I("il2cpp::il2cpp_list_obj_remove_all", 1, true, false, true,
                        new[] { "", "" }, appendLiterals: new[] { listKind });
                if (structCpp != null)
                    return I($"il2cpp::il2cpp_list_obj_scan_struct_t<{structCpp}>", 1,
                        true, false, true, new[] { "", "" }, appendLiterals: new[] { "4" });
                if (tupleReceiver)
                    return I($"il2cpp::il2cpp_list_obj_scan_struct_t<{tupleCpp}>", 1,
                        true, false, true, new[] { "", "" }, appendLiterals: new[] { "4" });
                return Loud();
            case "LastIndexOf":
                // int32 LastIndexOf(T value)
                // int32 LastIndexOf(T value, int32 index)
                // int32 LastIndexOf(T value, int32 index, int32 count)
                // The omitted bounds ride the kLrToBound sentinel
                // (INT32_MIN) the runtime reads as "through the end".
                if (count == 1 && ps.Length == 1 && (ps[0] == 0x13 || ps[0] == 0x15))
                {
                    if (i4Receiver)
                        return I("il2cpp::il2cpp_list_i4_last_index_of", 1, true, false, true, new[] { "", "i" });
                    if (searchSuffix != null)
                        return I($"il2cpp::il2cpp_list_obj_last_index_of_range_{searchSuffix}", 1,
                            true, false, true, new[] { "", searchCast },
                            appendLiterals: new[] { "-2147483647 - 1", "-2147483647 - 1", listKind! });
                    if (structCpp != null)
                        return I($"il2cpp::il2cpp_list_obj_last_index_of_struct_range_t<{structCpp}>", 1,
                            true, false, true,
                            new[] { "", "addr:v", $"lit:&{structCpp}_class" },
                            appendLiterals: new[] { "-2147483647 - 1", "-2147483647 - 1" },
                            argOrder: new[] { 0, 1, 0 });
                    if (tupleReceiver)
                        return I($"il2cpp::il2cpp_list_obj_last_index_of_struct_range_t<{tupleCpp}>", 1,
                            true, false, true,
                            new[] { "", "addr:v", $"lit:{tupleKlassExpr}" },
                            appendLiterals: new[] { "-2147483647 - 1", "-2147483647 - 1" },
                            argOrder: new[] { 0, 1, 0 });
                    return Loud();
                }
                if (count == 2 && ps.Length == 2 && (ps[0] == 0x13 || ps[0] == 0x15) && ps[1] == 0x08)
                {
                    if (i4Receiver) return Loud();
                    if (searchSuffix != null)
                        return I($"il2cpp::il2cpp_list_obj_last_index_of_range_{searchSuffix}", 2,
                            true, false, true, new[] { "", searchCast, "i" },
                            appendLiterals: new[] { "-2147483647 - 1", listKind! });
                    if (structCpp != null)
                        return I($"il2cpp::il2cpp_list_obj_last_index_of_struct_range_t<{structCpp}>", 2,
                            true, false, true,
                            new[] { "", "addr:v", $"lit:&{structCpp}_class", "i" },
                            appendLiterals: new[] { "-2147483647 - 1" },
                            argOrder: new[] { 0, 1, 0, 2 });
                    if (tupleReceiver)
                        return I($"il2cpp::il2cpp_list_obj_last_index_of_struct_range_t<{tupleCpp}>", 2,
                            true, false, true,
                            new[] { "", "addr:v", $"lit:{tupleKlassExpr}", "i" },
                            appendLiterals: new[] { "-2147483647 - 1" },
                            argOrder: new[] { 0, 1, 0, 2 });
                    return Loud();
                }
                if (count == 3 && ps.Length == 3 && (ps[0] == 0x13 || ps[0] == 0x15)
                    && ps[1] == 0x08 && ps[2] == 0x08)
                {
                    if (i4Receiver) return Loud();
                    if (searchSuffix != null)
                        return I($"il2cpp::il2cpp_list_obj_last_index_of_range_{searchSuffix}", 3,
                            true, false, true, new[] { "", searchCast, "i", "i" },
                            appendLiterals: new[] { listKind! });
                    if (structCpp != null)
                        return I($"il2cpp::il2cpp_list_obj_last_index_of_struct_range_t<{structCpp}>", 3,
                            true, false, true,
                            new[] { "", "addr:v", $"lit:&{structCpp}_class", "i", "i" },
                            argOrder: new[] { 0, 1, 0, 2, 3 });
                    if (tupleReceiver)
                        return I($"il2cpp::il2cpp_list_obj_last_index_of_struct_range_t<{tupleCpp}>", 3,
                            true, false, true,
                            new[] { "", "addr:v", $"lit:{tupleKlassExpr}", "i", "i" },
                            argOrder: new[] { 0, 1, 0, 2, 3 });
                    return Loud();
                }
                return Loud();
            case "Find":
                if (count != 1 || ps.Length != 1 || (ps[0] != 0x13 && ps[0] != 0x15)) return Loud();
                if (i4Receiver)
                    return I("il2cpp::il2cpp_list_i4_find", 1, true, false, true, new[] { "", "" });
                if (searchSuffix != null)
                    // impl-listrange: the reference carrier returns the element
                    // as a managed reference (Il2CppObject*), so the result
                    // temp must be a reference -- the value families keep the
                    // value slot (rr = false) and select it through
                    // findResultKind.
                    return I($"il2cpp::il2cpp_list_obj_find_{searchSuffix}", 1, true,
                        searchSuffix == "ref", true,
                        new[] { "", "" }, resultKind: findResultKind,
                        appendLiterals: new[] { listKind! });
                if (structCpp != null)
                    return I($"il2cpp::il2cpp_list_obj_find_struct_t<{structCpp}>", 1, true, false, true,
                        new[] { "", "" }, resultKind: "us:" + structCpp,
                        returnTypeName: structDef!.FullName, appendLiterals: new[] { "0" });
                if (tupleReceiver)
                    return I($"il2cpp::il2cpp_list_obj_find_struct_t<{tupleCpp}>", 1, true, false, true,
                        new[] { "", "" }, resultKind: "us:" + tupleCpp,
                        returnTypeName: tupleElemName, appendLiterals: new[] { "0" });
                return Loud();
            case "FindLast":
                if (count != 1 || ps.Length != 1 || (ps[0] != 0x13 && ps[0] != 0x15)) return Loud();
                if (i4Receiver)
                    return I("il2cpp::il2cpp_list_i4_find_last", 1, true, false, true, new[] { "", "" });
                if (searchSuffix != null)
                    return I($"il2cpp::il2cpp_list_obj_find_last_{searchSuffix}", 1, true,
                        searchSuffix == "ref", true,
                        new[] { "", "" }, resultKind: findResultKind,
                        appendLiterals: new[] { listKind! });
                if (structCpp != null)
                    return I($"il2cpp::il2cpp_list_obj_find_struct_t<{structCpp}>", 1, true, false, true,
                        new[] { "", "" }, resultKind: "us:" + structCpp,
                        returnTypeName: structDef!.FullName, appendLiterals: new[] { "1" });
                if (tupleReceiver)
                    return I($"il2cpp::il2cpp_list_obj_find_struct_t<{tupleCpp}>", 1, true, false, true,
                        new[] { "", "" }, resultKind: "us:" + tupleCpp,
                        returnTypeName: tupleElemName, appendLiterals: new[] { "1" });
                return Loud();
            case "FindIndex":
                if (count != 1 || ps.Length != 1 || (ps[0] != 0x13 && ps[0] != 0x15)) return Loud();
                if (i4Receiver)
                    return I("il2cpp::il2cpp_list_i4_find_index", 1, true, false, true, new[] { "", "" });
                if (listKind != null)
                    return I("il2cpp::il2cpp_list_obj_find_index", 1, true, false, true,
                        new[] { "", "" }, appendLiterals: new[] { listKind });
                if (structCpp != null)
                    return I($"il2cpp::il2cpp_list_obj_scan_struct_t<{structCpp}>", 1, true, false, true,
                        new[] { "", "" }, appendLiterals: new[] { "0" });
                if (tupleReceiver)
                    return I($"il2cpp::il2cpp_list_obj_scan_struct_t<{tupleCpp}>", 1, true, false, true,
                        new[] { "" , "" }, appendLiterals: new[] { "0" });
                return Loud();
            case "FindLastIndex":
                if (count != 1 || ps.Length != 1 || (ps[0] != 0x13 && ps[0] != 0x15)) return Loud();
                if (i4Receiver)
                    return I("il2cpp::il2cpp_list_i4_find_last_index", 1, true, false, true, new[] { "", "" });
                if (listKind != null)
                    return I("il2cpp::il2cpp_list_obj_find_last_index", 1, true, false, true,
                        new[] { "", "" }, appendLiterals: new[] { listKind });
                if (structCpp != null)
                    return I($"il2cpp::il2cpp_list_obj_scan_struct_t<{structCpp}>", 1, true, false, true,
                        new[] { "", "" }, appendLiterals: new[] { "1" });
                if (tupleReceiver)
                    return I($"il2cpp::il2cpp_list_obj_scan_struct_t<{tupleCpp}>", 1, true, false, true,
                        new[] { "", "" }, appendLiterals: new[] { "1" });
                return Loud();
            case "Exists":
                if (count != 1 || ps.Length != 1 || (ps[0] != 0x13 && ps[0] != 0x15)) return Loud();
                if (i4Receiver)
                    return I("il2cpp::il2cpp_list_i4_exists", 1, true, false, true, new[] { "", "" });
                if (listKind != null)
                    return I("il2cpp::il2cpp_list_obj_exists", 1, true, false, true,
                        new[] { "", "" }, appendLiterals: new[] { listKind });
                if (structCpp != null)
                    return I($"il2cpp::il2cpp_list_obj_scan_struct_t<{structCpp}>", 1, true, false, true,
                        new[] { "", "" }, appendLiterals: new[] { "2" });
                if (tupleReceiver)
                    return I($"il2cpp::il2cpp_list_obj_scan_struct_t<{tupleCpp}>", 1, true, false, true,
                        new[] { "", "" }, appendLiterals: new[] { "2" });
                return Loud();
            case "TrueForAll":
                if (count != 1 || ps.Length != 1 || (ps[0] != 0x13 && ps[0] != 0x15)) return Loud();
                if (i4Receiver)
                    return I("il2cpp::il2cpp_list_i4_true_for_all", 1, true, false, true, new[] { "", "" });
                if (listKind != null)
                    return I("il2cpp::il2cpp_list_obj_true_for_all", 1, true, false, true,
                        new[] { "", "" }, appendLiterals: new[] { listKind });
                if (structCpp != null)
                    return I($"il2cpp::il2cpp_list_obj_scan_struct_t<{structCpp}>", 1, true, false, true,
                        new[] { "", "" }, appendLiterals: new[] { "3" });
                if (tupleReceiver)
                    return I($"il2cpp::il2cpp_list_obj_scan_struct_t<{tupleCpp}>", 1, true, false, true,
                        new[] { "", "" }, appendLiterals: new[] { "3" });
                return Loud();
            case "ForEach":
                if (count != 1 || ps.Length != 1 || (ps[0] != 0x13 && ps[0] != 0x15)) return Loud();
                if (i4Receiver)
                    return I("il2cpp::il2cpp_list_i4_for_each", 1, false, false, true, new[] { "", "" });
                if (listKind != null)
                    return I("il2cpp::il2cpp_list_obj_for_each", 1, false, false, true,
                        new[] { "", "" }, appendLiterals: new[] { listKind });
                if (structCpp != null)
                    return I($"il2cpp::il2cpp_list_obj_for_each_struct_t<{structCpp}>", 1,
                        false, false, true, new[] { "", "" });
                if (tupleReceiver)
                    return I($"il2cpp::il2cpp_list_obj_for_each_struct_t<{tupleCpp}>", 1,
                        false, false, true, new[] { "", "" });
                return Loud();
            case "FindAll":
                if (count != 1 || ps.Length != 1 || (ps[0] != 0x13 && ps[0] != 0x15)) return Loud();
                if (i4Receiver)
                    return I("il2cpp::il2cpp_list_i4_find_all", 1, true, true, true, new[] { "", "" },
                        returnTypeName: "System.Collections.Generic.List`1_int");
                if (listKind != null)
                    return I("il2cpp::il2cpp_list_obj_find_all", 1, true, true, true,
                        new[] { "", "" }, returnTypeName: instTag,
                        appendLiterals: new[] { listKind });
                if (structCpp != null)
                    return I($"il2cpp::il2cpp_list_obj_find_all_struct_t<{structCpp}>", 1,
                        true, true, true, new[] { "", "" }, returnTypeName: instTag);
                if (tupleReceiver)
                    return I($"il2cpp::il2cpp_list_obj_find_all_struct_t<{tupleCpp}>", 1,
                        true, true, true, new[] { "", "" }, returnTypeName: instTag);
                return Loud();
            case "Reverse":
                // impl-listrange: Reverse() / Reverse(index, count) are pure
                // slot moves, so every listobj element family shares them.
                if (count == 0)
                    return i4Receiver
                        ? I("il2cpp::il2cpp_list_i4_reverse", 0, false, false, true)
                        : I("il2cpp::il2cpp_list_obj_reverse", 0, false, false, true);
                if (count != 2 || ps.Length != 2 || ps[0] != 0x08 || ps[1] != 0x08) return Loud();
                return i4Receiver
                    ? I("il2cpp::il2cpp_list_i4_reverse_range", 2, false, false, true, new[] { "", "i", "i" })
                    : I("il2cpp::il2cpp_list_obj_reverse_range", 2, false, false, true, new[] { "", "i", "i" });
            case "BinarySearch":
                // int32 BinarySearch(T value)
                // int32 BinarySearch(T value, IComparer<T> comparer)
                // int32 BinarySearch(int32 index, int32 count, T item,
                //                    IComparer<T> comparer)
                // The runtime entry is (self, value, comparer, start, count,
                // kind); the omitted comparer is a null literal (= Comparer<
                // T>.Default) and the omitted bounds ride the "through the
                // end" marker. The value crosses in the family's own ABI.
                if (count == 1 && ps.Length == 1 && (ps[0] == 0x13 || ps[0] == 0x15))
                {
                    if (i4Receiver)
                        return I("il2cpp::il2cpp_list_i4_binary_search", 1, true, false, true, new[] { "", "i" });
                    if (searchSuffix != null)
                        return I($"il2cpp::il2cpp_list_obj_binary_search_{searchSuffix}", 1,
                            true, false, true, new[] { "", searchCast },
                            appendLiterals: new[] { "nullptr", "0", "-2147483647 - 1", listKind! });
                    // impl-listrange: the struct / tuple default-order search
                    // rides the template (1-arg = through the end, null
                    // comparer).
                    if (structCpp != null)
                        return I($"il2cpp::il2cpp_list_obj_binary_search_struct_t<{structCpp}>", 1,
                            true, false, true,
                            new[] { "", "addr:v", $"lit:&{structCpp}_class" },
                            appendLiterals: new[] { "nullptr", "0", "-2147483647 - 1" });
                    if (tupleReceiver)
                        return I($"il2cpp::il2cpp_list_obj_binary_search_struct_t<{tupleCpp}>", 1,
                            true, false, true,
                            new[] { "", "addr:v", $"lit:{tupleKlassExpr}" },
                            appendLiterals: new[] { "nullptr", "0", "-2147483647 - 1" });
                    return Loud();
                }
                if (count == 2 && ps.Length == 2 && (ps[0] == 0x13 || ps[0] == 0x15))
                {
                    if (i4Receiver) return Loud();
                    if (searchSuffix != null)
                        return I($"il2cpp::il2cpp_list_obj_binary_search_{searchSuffix}", 2,
                            true, false, true, new[] { "", searchCast, "" },
                            appendLiterals: new[] { "0", "-2147483647 - 1", listKind! });
                    if (structCpp != null)
                        return I($"il2cpp::il2cpp_list_obj_binary_search_struct_t<{structCpp}>", 2,
                            true, false, true,
                            new[] { "", "addr:v", $"lit:&{structCpp}_class", "" },
                            appendLiterals: new[] { "0", "-2147483647 - 1" });
                    if (tupleReceiver)
                        return I($"il2cpp::il2cpp_list_obj_binary_search_struct_t<{tupleCpp}>", 2,
                            true, false, true,
                            new[] { "", "addr:v", $"lit:{tupleKlassExpr}", "" },
                            appendLiterals: new[] { "0", "-2147483647 - 1" });
                    return Loud();
                }
                if (count == 4 && ps.Length == 4 && ps[0] == 0x08 && ps[1] == 0x08
                    && (ps[2] == 0x13 || ps[2] == 0x15))
                {
                    if (i4Receiver) return Loud();
                    if (searchSuffix != null)
                        return I($"il2cpp::il2cpp_list_obj_binary_search_{searchSuffix}", 4,
                            true, false, true, new[] { "", searchCast, "", "i", "i" },
                            appendLiterals: new[] { listKind! },
                            argOrder: new[] { 0, 3, 4, 1, 2 });
                    if (structCpp != null)
                        return I($"il2cpp::il2cpp_list_obj_binary_search_struct_t<{structCpp}>", 4,
                            true, false, true,
                            new[] { "", "i", "i", "addr:v", $"lit:&{structCpp}_class" },
                            argOrder: new[] { 0, 3, 4, 1, 2 });
                    if (tupleReceiver)
                        return I($"il2cpp::il2cpp_list_obj_binary_search_struct_t<{tupleCpp}>", 4,
                            true, false, true,
                            new[] { "", "i", "i", "addr:v", $"lit:{tupleKlassExpr}" },
                            argOrder: new[] { 0, 3, 4, 1, 2 });
                    return Loud();
                }
                return Loud();
            default: return null;
        }
    }

    // The listobj element tracking: the element metadata suffix
    // ("class"/"string"/"object"/"array") -> the managed type name downstream
    // member resolution can dispatch on. "_class" keeps the historical
    // System.Exception hint (the ilistException consumer).
    private static string? ListObjElementTypeName(string? suffix) => suffix switch
    {
        "class" => "System.Exception",
        "string" => "System.String",
        "object" => "System.Object",
        "array" => "System.Object[]",
        _ => null,
    };

    // The collection-ctor element-family literal for
    // il2cpp_list_obj_ctor_collection (listobj.h ListObjCtorKind). Only the
    // VALUE families are listed: a reference element (objReceiver) shares the
    // reference storage and is passed as kind 0 by the caller. The values MUST
    // stay in sync with ListObjCtorKind -- this is the one place the transpiler
    // names them.
    private static string? ListCtorKind(string? instTag) => instTag switch
    {
        "System.Collections.Generic.List`1_long" => "1",
        "System.Collections.Generic.List`1_double" => "2",
        "System.Collections.Generic.List`1_float" => "3",
        "System.Collections.Generic.List`1_bool" => "4",
        "System.Collections.Generic.List`1_char" => "5",
        "System.Collections.Generic.List`1_sbyte" => "6",
        "System.Collections.Generic.List`1_byte" => "7",
        "System.Collections.Generic.List`1_short" => "8",
        "System.Collections.Generic.List`1_ushort" => "9",
        "System.Collections.Generic.List`1_uint" => "10",
        "System.Collections.Generic.List`1_System.Decimal" => "11",
        "System.Collections.Generic.List`1_System.DateTime" => "12",
        "System.Collections.Generic.List`1_System.TimeSpan" => "13",
        "System.Collections.Generic.List`1_System.Guid" => "14",
        "System.Collections.Generic.List`1_System.DateTimeOffset" => "15",
        _ => null,
    };

    // W5: the per-kind runtime suffix for a small-value instantiation
    // ("float"/"bool"/...), or null when the tag is not a W5 kind. The suffix
    // selects the il2cpp_list_obj_*_<kind> forwarder family (listobj.h).
    private static string? ListValKind(string? instTag) => instTag switch
    {
        "System.Collections.Generic.List`1_float" => "float",
        "System.Collections.Generic.List`1_bool" => "bool",
        "System.Collections.Generic.List`1_char" => "char",
        "System.Collections.Generic.List`1_sbyte" => "sbyte",
        "System.Collections.Generic.List`1_byte" => "byte",
        "System.Collections.Generic.List`1_short" => "short",
        "System.Collections.Generic.List`1_ushort" => "ushort",
        "System.Collections.Generic.List`1_uint" => "uint",
        _ => null,
    };

    // W5: the ToArray tracking name for a value kind (the materialised typed
    // array element, downstream Length/indexer resolution).
    private static string? ListValToArrayType(string valKind) => valKind switch
    {
        "float" => "System.Single[]",
        "bool" => "System.Boolean[]",
        "char" => "System.Char[]",
        "sbyte" => "System.SByte[]",
        "byte" => "System.Byte[]",
        "short" => "System.Int16[]",
        "ushort" => "System.UInt16[]",
        "uint" => "System.UInt32[]",
        _ => null,
    };

    // Enumerator receiver pseudo-type for a reference-element instantiation:
    // the element form rides the suffix so the enumerator-member dispatch
    // (MethodMap.Collections.cs TryMapListEnumerator) selects the listobj
    // enumerator icalls (get_Current returns a managed reference). The int32
    // expansion keeps the historical
    // "System.Collections.Generic.List`1.Enumerator".
    private static string? ListEnumeratorTrackedType(string? instTag) => instTag switch
    {
        // Value-type tuple element: the tracked suffix carries the tuple's
        // closed name so TryMapListEnumerator resolves the struct C++ type.
        _ when instTag != null
            && instTag.StartsWith("System.Collections.Generic.List`1_System.ValueTuple`", StringComparison.Ordinal)
            => "System.Collections.Generic.List`1.Enumerator_" + instTag["System.Collections.Generic.List`1_".Length..],
        "System.Collections.Generic.List`1_class" => "System.Collections.Generic.List`1.Enumerator_class",
        "System.Collections.Generic.List`1_string" => "System.Collections.Generic.List`1.Enumerator_string",
        "System.Collections.Generic.List`1_object" => "System.Collections.Generic.List`1.Enumerator_object",
        "System.Collections.Generic.List`1_array" => "System.Collections.Generic.List`1.Enumerator_array",
        "System.Collections.Generic.List`1_long" => "System.Collections.Generic.List`1.Enumerator_long",
        "System.Collections.Generic.List`1_double" => "System.Collections.Generic.List`1.Enumerator_double",
        "System.Collections.Generic.List`1_float" => "System.Collections.Generic.List`1.Enumerator_float",
        "System.Collections.Generic.List`1_bool" => "System.Collections.Generic.List`1.Enumerator_bool",
        "System.Collections.Generic.List`1_char" => "System.Collections.Generic.List`1.Enumerator_char",
        "System.Collections.Generic.List`1_sbyte" => "System.Collections.Generic.List`1.Enumerator_sbyte",
        "System.Collections.Generic.List`1_byte" => "System.Collections.Generic.List`1.Enumerator_byte",
        "System.Collections.Generic.List`1_short" => "System.Collections.Generic.List`1.Enumerator_short",
        "System.Collections.Generic.List`1_ushort" => "System.Collections.Generic.List`1.Enumerator_ushort",
        "System.Collections.Generic.List`1_uint" => "System.Collections.Generic.List`1.Enumerator_uint",
        // p0linq4 (D1): the BOXED value instantiations track their element
        // form verbatim ("System.Decimal" / "System.DateTime" / "System.TimeSpan"
        // / a user-struct full name); TryMapListEnumerator dispatches on it.
        // A dotted USER CLASS keeps the historical null (the object-element
        // enumerator arms already cover it through ListObjElementTypeName).
        "System.Collections.Generic.List`1_System.Decimal"
            => "System.Collections.Generic.List`1.Enumerator_System.Decimal",
        "System.Collections.Generic.List`1_System.DateTime"
            => "System.Collections.Generic.List`1.Enumerator_System.DateTime",
        "System.Collections.Generic.List`1_System.TimeSpan"
            => "System.Collections.Generic.List`1.Enumerator_System.TimeSpan",
        "System.Collections.Generic.List`1_System.Guid"
            => "System.Collections.Generic.List`1.Enumerator_System.Guid",
        "System.Collections.Generic.List`1_System.DateTimeOffset"
            => "System.Collections.Generic.List`1.Enumerator_System.DateTimeOffset",
        _ => ListStructEnumeratorTrackedType(instTag),
    };

    // p0linq4 (D1): the enumerator pseudo-type for a List<user struct>
    // instantiation -- the element full name is carried verbatim so the
    // enumerator dispatch can resolve the struct's C++ type.
    private static string? ListStructEnumeratorTrackedType(string? instTag)
    {
        if (instTag == null || TypeEmitter.SessionTypes is not { } knownTypes) return null;
        var dotted = DottedRefArg(instTag);
        if (dotted == null) return null;
        var def = knownTypes.FirstOrDefault(t => t.MatchesFullName(dotted)
            && t.IsValueType && t.BaseTypeName != "System.Enum");
        return def == null ? null : "System.Collections.Generic.List`1.Enumerator_" + dotted;
    }

    //--------------------------------------------------------------------------
    // TryMapListInterface -- ilistException: the GENERIC list interface owners
    // with a tracked List receiver. IList`1.get_Item is the indexer the C#
    // compiler emits for `ilist[i]` on an interface-typed local (the concrete
    // List`1.get_Item arm never sees it -- the declaring owner differs);
    // ICollection`1.get_Count is the Count property getter on the same path.
    // The receiver instantiation selects the carrier: List`1_int -> the i4
    // value arms, the reference instantiations (listobj domain -- the same
    // "_class"/"_string"/"_object"/"_array" naming as TryMapList's
    // objReceiver) -> the listobj reference arms. The tracked element type
    // follows the suffix: "_string" -> System.String, "_object" ->
    // System.Object, "_array" -> System.Object[]; "_class" keeps the
    // historical System.Exception hint (the ilistException consumer). A null
    // (first-pass) or foreign receiver DEFERS (null -- the TextReader/sldeep
    // precedent), so a genuinely unknown shape stays loud at final resolution
    // instead of mis-mapping.
    //--------------------------------------------------------------------------
    private static ResolvedMethod? TryMapListInterface(string owner, string name, byte[] ps, int count, byte[]? genArgs,
        string? receiverType, bool receiverIsAddress, string? arg0Type, string? arg1Type)
    {
        if (receiverType == null) return null;
        var isI4 = receiverType == "System.Collections.Generic.List`1_int";
        var objElemType = receiverType switch
        {
            "System.Collections.Generic.List`1_class" => "System.Exception",
            "System.Collections.Generic.List`1_string" => "System.String",
            "System.Collections.Generic.List`1_object" => "System.Object",
            "System.Collections.Generic.List`1_array" => "System.Object[]",
            _ => null,
        };
        // B6 (ilistException): a dotted user-class receiver
        // ("List`1_System.Exception") tracks its exact element type --
        // downstream member calls (e.g. Exception.get_Message) resolve on
        // it. BCL struct full names stay untracked (LOUD downstream).
        objElemType ??= DottedRefArg(receiverType);
        var isObj = objElemType != null;
        if (!isI4 && !isObj) return null;
        if (owner == "System.Collections.Generic.IList`1" && name == "get_Item" && count == 1)
            return isObj
                ? I("il2cpp::il2cpp_list_obj_get_item", 1, true, true, true, new[] { "", "i" }, returnTypeName: objElemType)
                : I("il2cpp::il2cpp_list_i4_get_item", 1, true, false, true, new[] { "", "i" });
        if (owner == "System.Collections.Generic.IList`1" && name == "set_Item" && count == 2)
            return isObj
                ? I("il2cpp::il2cpp_list_obj_set_item", 2, false, false, true, new[] { "", "i", "" }, returnTypeName: objElemType)
                : I("il2cpp::il2cpp_list_i4_set_item", 2, false, false, true, new[] { "", "i", "i" });
        if (owner == "System.Collections.Generic.IList`1" && name == "Add" && count == 1)
            return isObj
                ? I("il2cpp::il2cpp_list_obj_add", 1, false, false, true, new[] { "", "" }, returnTypeName: objElemType)
                : I("il2cpp::il2cpp_list_i4_add", 1, false, false, true, new[] { "", "i" });
        if (owner == "System.Collections.Generic.IList`1" && name == "Contains" && count == 1)
            return isObj
                ? I("il2cpp::il2cpp_list_obj_contains", 1, true, false, true, new[] { "", "" })
                : I("il2cpp::il2cpp_list_i4_contains", 1, true, false, true, new[] { "", "i" });
        if (owner == "System.Collections.Generic.IList`1" && name == "IndexOf" && count == 1)
            return isObj
                ? I("il2cpp::il2cpp_list_obj_index_of", 1, true, false, true, new[] { "", "" })
                : I("il2cpp::il2cpp_list_i4_index_of", 1, true, false, true, new[] { "", "i" });
        if (owner == "System.Collections.Generic.IList`1" && name == "Insert" && count == 2)
            return isObj
                ? I("il2cpp::il2cpp_list_obj_insert", 2, false, false, true, new[] { "", "i", "" })
                : I("il2cpp::il2cpp_list_i4_insert", 2, false, false, true, new[] { "", "i", "i" });
        if (owner == "System.Collections.Generic.IList`1" && name == "Remove" && count == 1)
            return isObj
                ? I("il2cpp::il2cpp_list_obj_remove", 1, true, false, true, new[] { "", "" })
                : I("il2cpp::il2cpp_list_i4_remove", 1, true, false, true, new[] { "", "i" });
        if (owner == "System.Collections.Generic.IList`1" && name == "RemoveAt" && count == 1)
            return isObj
                ? I("il2cpp::il2cpp_list_obj_remove_at", 1, false, false, true, new[] { "", "i" })
                : I("il2cpp::il2cpp_list_i4_remove_at", 1, false, false, true, new[] { "", "i" });
        if (owner == "System.Collections.Generic.IList`1" && name == "CopyTo" && count == 2)
            return isObj
                ? I("il2cpp::il2cpp_list_obj_copy_to", 2, false, false, true, new[] { "", "", "i" })
                : I("il2cpp::il2cpp_list_i4_copy_to", 2, false, false, true, new[] { "", "", "i" });
        if (owner == "System.Collections.Generic.ICollection`1" && name == "get_Count" && count == 0)
            return isObj
                ? I("il2cpp::il2cpp_list_obj_get_count", 0, true, false, true)
                : I("il2cpp::il2cpp_list_i4_get_count", 0, true, false, true);
        if (owner == "System.Collections.Generic.ICollection`1" && name == "Add" && count == 1)
            return isObj
                ? I("il2cpp::il2cpp_list_obj_add", 1, false, false, true, new[] { "", "" }, returnTypeName: objElemType)
                : I("il2cpp::il2cpp_list_i4_add", 1, false, false, true, new[] { "", "i" });
        if (owner == "System.Collections.Generic.ICollection`1" && name == "Contains" && count == 1)
            return isObj
                ? I("il2cpp::il2cpp_list_obj_contains", 1, true, false, true, new[] { "", "" })
                : I("il2cpp::il2cpp_list_i4_contains", 1, true, false, true, new[] { "", "i" });
        if (owner == "System.Collections.Generic.ICollection`1" && name == "Remove" && count == 1)
            return isObj
                ? I("il2cpp::il2cpp_list_obj_remove", 1, true, false, true, new[] { "", "" })
                : I("il2cpp::il2cpp_list_i4_remove", 1, true, false, true, new[] { "", "i" });
        if (owner == "System.Collections.Generic.ICollection`1" && name == "Clear" && count == 0)
            return isObj
                ? I("il2cpp::il2cpp_list_obj_clear", 0, false, false, true)
                : I("il2cpp::il2cpp_list_i4_clear", 0, false, false, true);
        return null;
    }
}

