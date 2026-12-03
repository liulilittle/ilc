using System.Reflection.Metadata;

namespace Il2Cpp.Transpiler.Emit;

//------------------------------------------------------------------------------
// MethodMap.Type -- System.Type icall mappings (il2cpp_typeext.h).
// Owners: System.Type
//
// Simplified Type model (il2cpp_typeext.h): a Type VALUE is the full type
// NAME as a managed string -- the same shape icall_object_get_type produces
// for GetType().ToString(). The typeext primitives CONSUME runtime
// descriptors (Il2CppClass* -- the address of the static {Type}_class
// descriptor the transpiler emits per translated type), the transpiler
// passes the descriptor where the IL holds a RuntimeTypeHandle/typeof
// value. GetTypeFromHandle converts a descriptor to the name string; the
// result is recorded as "System.Type" (ReturnTypeName -> the fold's
// objTypes) so later get_Name/GetTypeCode/Equals/IsAssignableFrom calls on
// it resolve -- the GetType()-linkage the fold already uses.
//------------------------------------------------------------------------------
//
// LOUD classification (impl-type2): every remaining LOUD throw in
// this file is a WHITELIST guard -- the arity/signature shape is compile-time
// known but the member is NOT a net48 overload, or the receiver is a runtime
// value the registry cannot classify. None is a statically-analyzable net48
// statement left unimplemented: the analyzable net48 overloads (Equals(Type),
// GetMember 3-param, GetProperty 4/6-param, GetMethod 5/6-param, GetConstructor
// 4/5-param, GetNestedTypes(BindingFlags), GetEvent(string, BindingFlags),
// the instance GetTypeCode(), Assembly.GetName(bool), Assembly.GetType
// 3-param) are all wired. Categories (Reference Source line numbers,
// verified against microsoft/referencesource master -- mscorlib/system/
// type.cs 1895 lines, reflection/assembly.cs 3240, assemblyname.cs 567):
//   (1) machine state -- GetTypeFromProgID/GetTypeFromCLSID extra overloads
//       (the COM registry; net48 type.cs:167-194/207-221).
//   (2) runtime type unknown -- get_IsGenericTypeDefinition on a
//       GetType-derived receiver (net48 type.cs:1166 -- the registry cannot
//       tell a generic definition from its closed clones).
//   (3) no runtime descriptor/object model -- MakeGenericType (net48
//       type.cs:1317; the runtime has no generic-argument fabrication, so the
//       (Type[]) overload maps to the explicit LOUD stub
//       il2cpp_makegenerictype_loud), MethodInfo.MakeGenericMethod (net48
//       reflection/methodinfo.cs:93 -- no runtime generic-method
//       instantiation), and the InvokeMember CultureInfo/activationAttributes
//       forms (net48 type.cs:299-311 -- the COM RCW/IDispatch domain; audit
//       correction: statically-known net48 members, so the blocker is the
//       missing object model (3), not machine state (1)).
//   (4) net48-nonexistent arity -- every other catch-all; the net48 overload
//       sets are: GetTypeCode type.cs:234; GetProperty 645/656/666/674/684/694/
//       714; GetMethod 474/492/509/522/535/543; GetField 569/572; GetMethods 561/
//       565; GetFields 579/582; GetProperties 729/730; GetConstructors 451/456;
//       GetConstructor 405/422/434; GetInterfaces 595; GetInterface 587/590;
//       GetNestedTypes 739/744; GetNestedType 749/754; GetMembers 776/779;
//       GetMember 759/763/768; GetEvents 637/640; GetEvent 629/632;
//       GetArrayRank 386; MakeArrayType 153/154; MakeByRefType 152;
//       MakePointerType 150; GetEnumNames 1386; GetEnumValues 1400;
//       GetEnumName 1535; GetEnumUnderlyingType 1468; GetGenericArguments 1344;
//       GetGenericTypeDefinition 1362; op_Equality 1808; the Assembly/
//       AssemblyName property/arity guards (assembly.cs:712/720, 748/753/758,
//       800, 725, 643, 661; assemblyname.cs:71, 295).
//------------------------------------------------------------------------------
public static partial class MethodRefResolver
{
    private static ResolvedMethod? TryMapType(string owner, string name, byte[] ps, int count, byte[]? genArgs,
        string? receiverType, bool receiverIsAddress, string? arg0Type, string? arg1Type)
    {
        switch (name)
        {
            // Type.GetTypeFromHandle(RuntimeTypeHandle) -- static. The handle
            // IS the runtime descriptor address; the icall returns the type
            // NAME string (managed ref). ReturnTypeName records the result as
            // "System.Type" (same tracked shape as icall_object_get_type), so
            // .Name/.GetTypeCode/.Equals/.IsAssignableFrom on the result
            // resolve through this domain (the fold records it in objTypes).
            case "GetTypeFromHandle":
                // p-refl2-gapmatrix (E01/E02): the handle VALUE is an intptr_t
                // slot (reflecthandle.h's value model), so the icall takes the
                // intptr and casts to the descriptor. The FOLDED typeof chain
                // is handled by StackFold (ldtoken + GetTypeFromHandle -> the
                // full-name string); this mapping serves a handle obtained at
                // runtime (obj.GetType().TypeHandle / a stored handle).
                return I("il2cpp::runtime::il2cpp_type_get_type_from_handle_value", 1, true, true, false,
                    new[] { "" }, returnTypeName: "System.Type");
            // Type.GetTypeHandle(Object o) -- STATIC overload: returns the
            // RuntimeTypeHandle VALUE of the argument. net48 throws
            // ArgumentNullException on a null argument (probe-pinned). The
            // runtime primitive il2cpp_typeinfo_get_type_handle (typeinfo.h:1124,
            // typeinfo.cpp:5917) resolves the typeName to a descriptor and
            // returns its address as intptr_t -- the RuntimeTypeHandle VALUE
            // model (one intptr_t field). ReturnTypeName "System.RuntimeTypeHandle"
            // keeps the handle domain folded (ldtoken + GetTypeFromHandle ->
            // the full-name string) intact.
            case "GetTypeHandle":
                if (ps.Length == 1 && ps[0] == 0x1C)
                    return I("il2cpp::il2cpp_typeinfo_get_type_handle", 1, true, true, true,
                        new[] { "", "ptr" }, returnTypeName: "System.RuntimeTypeHandle");
                throw new NotSupportedException($"Type.GetTypeHandle with {ps.Length} parameter(s) not wired in M5 -- only the (object) overload maps to il2cpp_typeinfo_get_type_handle -- LOUD whitelist (net48 has no such member/arity) [Reference Source mscorlib/system/type.cs]");
            // p-refl2-gapmatrix (E01/E02): Type.get_TypeHandle -- the handle
            // VALUE is the type descriptor's ADDRESS as an intptr_t (the
            // System.IntPtr slot the transpiler gives the handle type; the
            // reflecthandle.h value model). The receiver is the Type VALUE
            // (full-name string); the runtime resolves the descriptor through
            // il2cpp_class_by_name (user types + BCL builtins).
            case "get_TypeHandle":
                return I("il2cpp::il2cpp_typeinfo_get_type_handle", 0, true, false, true,
                    new[] { "" }, "ptr");
            // Type.Name -- TWO paths (the Type-value model split):
            //   * RUNTIME receivers (a GetType() result -- the FULL-name
            //     string the runtime icall produces from klass->name, e.g.
            //     "System.Int32"): the runtime truncation primitive
            //     (il2cpp_type_get_short_name: "System.Int32" -> "Int32" --
            //     net48 Type.Name semantics). The old identity was wrong
            //     here: the runtime value is the FULL name and .NET Name is
            //     the SHORT name (the boxing2/boxdeep GetType mismatch).
            //   * FOLDED receivers (typeof(X) -- the full-name string the
            //     ldtoken fold produces): StackFold intercepts get_Name
            //     BEFORE this mapping and truncates to the SHORT name
            //     (net48: typeof(int).Name == "Int32").
            case "get_Name":
                return I("il2cpp::runtime::il2cpp_type_get_short_name", 0, true, true, true, returnTypeName: "System.String");
            // refl2 (item 5): Type.get_Namespace -- the FULL-name string
            // truncated at the LAST '.' (net48 Namespace of the outermost
            // declaring type; a global-namespace type -> null). The runtime
            // name-string wrapper (il2cpp_typeinfo_get_namespace) does the
            // truncation -- the pre-refl2 surface had no get_Namespace arm
            // (the receiver fell to the generated-member phantom).
            case "get_Namespace":
                return I("il2cpp::il2cpp_typeinfo_get_namespace", 0, true, true, true, returnTypeName: "System.String");
            // Type.GetTypeCode(Type) -- STATIC overload: int32 TypeCode from
            // the descriptor's name (net48 values, identical table to
            // icall_object_get_type_code). TWO paths:
            //   * FOLDED argument (typeof(X)): StackFold intercepts and
            //     folds the full-name string to the typecode CONSTANT
            //     (no call emitted -- the runtime primitive takes a
            //     DESCRIPTOR, not the name string).
            //   * RUNTIME argument: the descriptor-ABI icall is emitted
            //     (the name-string receiver does not compile -- the Type
            //     domain's documented runtime-path limitation).
            case "GetTypeCode":
                if (ps.Length == 1)
                    return I("il2cpp::runtime::il2cpp_type_get_typecode", 1, true, false, false, new[] { "" });
                // REFL-ARITY: the INSTANCE Type.GetTypeCode() on a RUNTIME
                // receiver (a GetType() result -- the Type VALUE full-name
                // string). The static primitive takes a descriptor; this maps
                // the NAME string to the net48 TypeCode (the same table as
                // il2cpp_type_get_typecode) -- the pre-refl2 surface had no
                // string->TypeCode path (the catch-all LOUD).
                if (ps.Length == 0)
                    return I("il2cpp::il2cpp_typeinfo_get_typecode_from_name", 0, true, false, true);
                throw new NotSupportedException("Type.GetTypeCode() (instance) with >= 2 parameter(s) not wired in M5 -- LOUD whitelist (net48 has no such member/arity; audit-correction: the ps.Length==0 instance path is wired via il2cpp_typeinfo_get_typecode_from_name and the static (Type) overload via il2cpp_type_get_typecode, so this catch-all only covers net48-nonexistent arities) [Reference Source mscorlib/system/type.cs:234]");
            // Type.IsAssignableFrom(Type c) -- instance: target = this,
            // source = c (runtime conformance model: identity, array prefix,
            // baseClass chain, interface scan). refl2: the receiver AND the
            // argument are name-string Type VALUES; the runtime wrapper
            // (il2cpp_typeinfo_is_assignable_from) resolves both names to
            // descriptors and delegates -- the pre-refl2 mapping passed the
            // receiver name-string straight to il2cpp_type_is_assignable_from
            // (Il2CppClass*) and failed to compile.
            case "IsAssignableFrom":
                return I("il2cpp::il2cpp_typeinfo_is_assignable_from", 1, true, false, true,
                    new[] { "", "" });
            // Type.Equals(object o) -- instance type identity (icall_type_equals:
            // descriptor identity fast path, else name equality).
            // refl2 (A): net48 Type.Equals(object) returns FALSE for a non-Type
            // argument (never an exception) -- `typeof(int).Equals("x")` is
            // False, `typeof(int).Equals(null)` is False. A TRACKED Type
            // argument keeps the name-equality icall; every other argument
            // (including an untracked one) folds to the constant 0, which is the
            // exact net48 answer and needs no runtime type test.
            case "Equals":
                // net48 Type declares BOTH Equals(Object o) (type.cs:1781) and
                // the virtual Equals(Type o) (type.cs:1792). The (Type)
                // overload rides the CLASS signature byte 0x12 -- distinct from
                // the Object overload's 0x1C -- so the signature byte alone
                // identifies it. Both the receiver and the argument are Type
                // VALUES (full-name strings in the simplified model), so type
                // identity reduces to ORDINAL name equality (the same
                // icall_string_equals_static the Type domain's op_Equality
                // uses); the descriptor-taking icall_type_equals would not
                // compile against the string receiver.
                if (ps.Length == 1 && ps[0] == 0x12)
                    return I("il2cpp::runtime::icall_string_equals_static", 1, true, false, true, new[] { "", "" });
                if (ps.Length == 1 && arg0Type == "System.Type")
                    return I("il2cpp::runtime::icall_type_equals", 1, true, false, true, new[] { "", "" });
                if (ps.Length == 1 && ps[0] == 0x1C)
                    return I("il2cpp::il2cpp_typeinfo_equals_non_type", 1, true, false, true,
                        new[] { "", "" });
                throw new NotSupportedException($"Type.Equals(object) with {(arg0Type == null ? "untracked" : $"non-Type argument {arg0Type}")} not wired in M5 -- LOUD whitelist (net48 has no such member/arity; audit-correction: the (object) overload is wired unconditionally via il2cpp_typeinfo_equals_non_type and the (Type) overload via the name-equality arms, so this catch-all only covers net48-nonexistent argument shapes) [Reference Source mscorlib/system/type.cs:1781,1792] -- ps=[{string.Join(",", ps.Select(b => b.ToString("x2")))}] count={ps.Length}");
            // Type.GetProperty/GetMethod/GetField(string name) -- M5.5
            // typeinfo queries (see typeinfo.h managed-string ABI). The
            // receiver is the Type VALUE (the full-name string, same shape
            // as GetTypeFromHandle produces); the runtime resolves the type
            // through the typeinfo registry, scans the member table (own
            // table first, baseType chain second) and returns the MEMBER-NAME
            // string on a hit -- the simplified member model (the member
            // VALUE is its name string, like the Type model) -- or null
            // when the type is not reflected / the member is absent (.NET
            // "not found -> null" contract, no throw). ReturnTypeName
            // "System.String" keeps WriteLine(object)/Concat linkage working
            // on the result. Only the (string) overload is wired; the
            // BindingFlags overloads have no runtime support in M5.5.
            case "GetProperty":
                if (ps.Length == 1 && ps[0] == 0x0E)
                    return I("il2cpp::il2cpp_typeinfo_get_property", 1, true, true, true,
                        new[] { "", "" }, returnTypeName: "System.String");
                // GAP-1 (P0): Type.GetProperty(string, BindingFlags) -- the
                // runtime flags-aware query (Public/NonPublic/Instance/Static
                // filter). The BindingFlags enum rides the validation-stage
                // int32 value; the transpiler passes it through ("i").
                if (ps.Length == 2 && ps[0] == 0x0E && ps[1] == 0x11)
                    return I("il2cpp::il2cpp_typeinfo_get_property_flags", 2, true, true, true,
                        new[] { "", "", "i" }, returnTypeName: "System.String");
                // refl2 (R2-G-1): Type.GetProperty(string, Type[]) -- the
                // exact-signature indexer query. The Type[] argument is an
                // SZARRAY (0x1D) -- a REFERENCE array (rides as Il2CppArray*,
                // the "a" cast -- the GetConstructor (Type[]) precedent), NOT
                // the int32-riding BindingFlags enum (ps[1]==0x11 arm above).
                if (ps.Length == 2 && ps[0] == 0x0E && ps[1] == 0x1D)
                    return I("il2cpp::il2cpp_typeinfo_get_property_types", 2, true, true, true,
                        new[] { "", "", "a" }, returnTypeName: "System.String");
                // refl5 (item 2): Type.GetProperty(string, Type returnType) --
                // the net48 arity-2 return-type disambiguator (there is NO
                // (string, Type[], Type[]) 3-param form -- refl4 note; the
                // 3-param overload is (string, Type, Type[])). The Type
                // argument is a CLASS (0x12) already folded to a Type VALUE
                // string; the runtime matches by property-type equality.
                if (ps.Length == 2 && ps[0] == 0x0E && ps[1] == 0x12)
                    return I("il2cpp::il2cpp_typeinfo_get_property_return_type", 2, true, true, true,
                        new[] { "", "", "" }, returnTypeName: "System.String");
                // refl5 (item 2): Type.GetProperty(string, Type returnType,
                // Type[] types) -- name + return type + indexer params.
                if (ps.Length == 3 && ps[0] == 0x0E && ps[1] == 0x12 && ps[2] == 0x1D)
                    return I("il2cpp::il2cpp_typeinfo_get_property_types_ret", 3, true, true, true,
                        new[] { "", "", "", "a" }, returnTypeName: "System.String");
                // REFL-ARITY: Type.GetProperty(string, Type returnType, Type[]
                // types, ParameterModifier[] modifiers) -- the 4-param form
                // net48 HAS (the modifier array only encodes by-ref modifiers,
                // which the match ignores -- W7). Drop the modifier slot and
                // reuse the exact-signature primitive unchanged.
                if (ps.Length == 4 && ps[0] == 0x0E && ps[1] == 0x12 && ps[2] == 0x1D && ps[3] == 0x1D)
                    return I("il2cpp::il2cpp_typeinfo_get_property_types_ret", 4, true, true, true,
                        new[] { "", "", "", "a", "drop" }, returnTypeName: "System.String");
                // REFL-ARITY: Type.GetProperty(string, BindingFlags, Binder,
                // Type returnType, Type[] types, ParameterModifier[]) -- the
                // 6-param form net48 HAS. Binder/modifiers are ignored by the
                // match, but the BindingFlags DOES filter, so this routes to
                // the flags-aware exact-signature kernel. The IL order is
                // [receiver, name, flags, binder, returnType, types, mods],
                // so argOrder maps slot2 (returnType) <- IL4, slot3 (types)
                // <- IL5, slot4 (flags) <- IL2.
                if (ps.Length == 6 && ps[0] == 0x0E && ps[1] == 0x11 && ps[2] == 0x12 && ps[3] == 0x12 && ps[4] == 0x1D && ps[5] == 0x1D)
                    return I("il2cpp::il2cpp_typeinfo_get_property_types_ret_flags", 6, true, true, true,
                        new[] { "", "", "", "a", "i" }, returnTypeName: "System.String",
                        argOrder: new[] { 0, 1, 4, 5, 2 });
                throw new NotSupportedException($"Type.GetProperty with {ps.Length} parameter(s) not wired in M5.5/refl5/refl-arity -- the (string) / (string, BindingFlags) / (string, Type[]) / (string, Type) / (string, Type, Type[]) / (string, Type, Type[], ParameterModifier[]) / (string, BindingFlags, Binder, Type, Type[], ParameterModifier[]) overloads map to il2cpp_typeinfo_get_property(_flags/_types/_return_type/_types_ret/_types_ret_flags) -- LOUD whitelist (net48 has no such member/arity) [Reference Source mscorlib/system/type.cs:645,656,666,674,684,694,714]");
            case "GetMethod":
                if (ps.Length == 1 && ps[0] == 0x0E)
                    return I("il2cpp::il2cpp_typeinfo_get_method", 1, true, true, true,
                        new[] { "", "" }, returnTypeName: "System.String");
                // GAP-1 (P0) / refl2: the two 2-parameter overloads are SPLIT
                // on ps[1] -- BindingFlags (0x11, the int32-riding enum) vs
                // Type[] (0x1D, SZARRAY). The pre-refl2 code matched BOTH with
                // the flags arm, so a Type[] argument was static_cast<int32_t>
                // (the reflected array -> int C++ error).
                if (ps.Length == 2 && ps[0] == 0x0E && ps[1] == 0x11)
                    return I("il2cpp::il2cpp_typeinfo_get_method_flags", 2, true, true, true,
                        new[] { "", "", "i" }, returnTypeName: "System.String");
                if (ps.Length == 2 && ps[0] == 0x0E && ps[1] == 0x1D)
                    return I("il2cpp::il2cpp_typeinfo_get_method_types", 2, true, true, true,
                        new[] { "", "", "a" }, returnTypeName: "System.String");
                // refl5 (item 2): Type.GetMethod(string, Type[],
                // ParameterModifier[]) -- reuse the exact-signature matcher
                // (parameter modifiers are ignored by net48's match, W7; the
                // modifier ARGUMENT is dropped from the emitted icall call).
                if (ps.Length == 3 && ps[0] == 0x0E && ps[1] == 0x1D && ps[2] == 0x1D)
                    return I("il2cpp::il2cpp_typeinfo_get_method_types", 3, true, true, true,
                        new[] { "", "", "a", "drop" }, returnTypeName: "System.String");
                // REFL-ARITY: Type.GetMethod(string, BindingFlags, Binder,
                // Type[], ParameterModifier[]) -- the 5-param form net48 HAS.
                // The binder and modifiers are ignored by the match (default
                // binder; modifiers encode by-ref only -- W7), but the
                // BindingFlags DOES filter, so this routes to the flags-aware
                // exact-signature kernel. The icall slots are
                // (typeName, memberName, types, bindingAttr); the IL order is
                // [receiver, name, flags, binder, types, modifiers], so
                // argOrder maps slot2 (types) <- IL4 and slot3 (flags) <- IL2.
                if (ps.Length == 5 && ps[0] == 0x0E && ps[1] == 0x11 && ps[2] == 0x12 && ps[3] == 0x1D && ps[4] == 0x1D)
                    return I("il2cpp::il2cpp_typeinfo_get_method_types_flags", 5, true, true, true,
                        new[] { "", "", "a", "i" }, returnTypeName: "System.String",
                        argOrder: new[] { 0, 1, 4, 2 });
                // REFL-ARITY: Type.GetMethod(string, BindingFlags, Binder,
                // CallingConventions, Type[], ParameterModifier[]) -- the 6-param
                // form net48 HAS. CallingConventions/Binder/modifiers are ignored
                // by the match; the BindingFlags filter. Same kernel as the
                // 5-param form; the IL order is
                // [receiver, name, flags, binder, callConv, types, modifiers],
                // so slot2 (types) <- IL5 and slot3 (flags) <- IL2.
                if (ps.Length == 6 && ps[0] == 0x0E && ps[1] == 0x11 && ps[2] == 0x12 && ps[3] == 0x11 && ps[4] == 0x1D && ps[5] == 0x1D)
                    return I("il2cpp::il2cpp_typeinfo_get_method_types_flags", 6, true, true, true,
                        new[] { "", "", "a", "i" }, returnTypeName: "System.String",
                        argOrder: new[] { 0, 1, 5, 2 });
                throw new NotSupportedException($"Type.GetMethod with {ps.Length} parameter(s) not wired in M5.5/refl5/refl-arity -- the (string) / (string, BindingFlags) / (string, Type[]) / (string, Type[], ParameterModifier[]) / (string, BindingFlags, Binder, Type[], ParameterModifier[]) / (string, BindingFlags, Binder, CallingConventions, Type[], ParameterModifier[]) overloads map to il2cpp_typeinfo_get_method(_flags/_types/_types_flags) -- LOUD whitelist (net48 has no such member/arity) [Reference Source mscorlib/system/type.cs:474,492,509,522,535,543]");
            case "GetField":
                if (ps.Length == 1 && ps[0] == 0x0E)
                    return I("il2cpp::il2cpp_typeinfo_get_field", 1, true, true, true,
                        new[] { "", "" }, returnTypeName: "System.String");
                if (ps.Length == 2 && ps[0] == 0x0E)
                    return I("il2cpp::il2cpp_typeinfo_get_field_flags", 2, true, true, true,
                        new[] { "", "", "i" }, returnTypeName: "System.String");
                throw new NotSupportedException($"Type.GetField with {ps.Length} parameter(s) not wired in M5.5 -- the (string) / (string, BindingFlags) overloads map to il2cpp_typeinfo_get_field(_flags) -- LOUD whitelist (net48 has no such member/arity) [Reference Source mscorlib/system/type.cs:569,572]");
            // R2 (B2): member ENUMERATION -- GetMethods()/GetFields()/
            // GetProperties()/GetConstructors()/GetInterfaces(). Each maps to
            // a runtime icall that materialises an Il2CppArray* of member-NAME
            // strings (the simplified member model -- a member VALUE is its
            // name string, typeinfo.h). ReturnTypeName "...[]" keeps the
            // Array-domain folds (.Length / element read / foreach) resolved.
            // Only the 0-param overloads are wired; the BindingFlags overloads
            // have no runtime support and fail LOUD.
            case "GetMethods":
                if (ps.Length == 0)
                    return I("il2cpp::il2cpp_typeinfo_get_methods", 0, true, true, true,
                        returnTypeName: "System.String[]");
                // refl5 (item 1): GetMethods(BindingFlags) -- the arity-1
                // filtered enumeration (net48 no-FlattenHierarchy semantics:
                // inherited static/private base members excluded, own table +
                // base chain public/protected/internal instance members).
                if (ps.Length == 1 && ps[0] == 0x11)
                    return I("il2cpp::il2cpp_typeinfo_get_methods_flags", 1, true, true, true,
                        new[] { "", "i" }, returnTypeName: "System.String[]");
                throw new NotSupportedException($"Type.GetMethods with {ps.Length} parameter(s) not wired in R2/refl5 -- the () overload maps to il2cpp_typeinfo_get_methods; the (BindingFlags) overload to il2cpp_typeinfo_get_methods_flags -- LOUD whitelist (net48 has no such member/arity) [Reference Source mscorlib/system/type.cs:561,565]");
            case "GetFields":
                if (ps.Length == 0)
                    return I("il2cpp::il2cpp_typeinfo_get_fields", 0, true, true, true,
                        returnTypeName: "System.String[]");
                if (ps.Length == 1 && ps[0] == 0x11)
                    return I("il2cpp::il2cpp_typeinfo_get_fields_flags", 1, true, true, true,
                        new[] { "", "i" }, returnTypeName: "System.String[]");
                throw new NotSupportedException($"Type.GetFields with {ps.Length} parameter(s) not wired in R2/refl5 -- the () overload maps to il2cpp_typeinfo_get_fields; the (BindingFlags) overload to il2cpp_typeinfo_get_fields_flags -- LOUD whitelist (net48 has no such member/arity) [Reference Source mscorlib/system/type.cs:579,582]");
            case "GetProperties":
                if (ps.Length == 0)
                    return I("il2cpp::il2cpp_typeinfo_get_properties", 0, true, true, true,
                        returnTypeName: "System.String[]");
                if (ps.Length == 1 && ps[0] == 0x11)
                    return I("il2cpp::il2cpp_typeinfo_get_properties_flags", 1, true, true, true,
                        new[] { "", "i" }, returnTypeName: "System.String[]");
                throw new NotSupportedException($"Type.GetProperties with {ps.Length} parameter(s) not wired in R2/refl5 -- the () overload maps to il2cpp_typeinfo_get_properties; the (BindingFlags) overload to il2cpp_typeinfo_get_properties_flags -- LOUD whitelist (net48 has no such member/arity) [Reference Source mscorlib/system/type.cs:729,730]");
            case "GetConstructors":
                if (ps.Length == 0)
                    return I("il2cpp::il2cpp_typeinfo_get_constructors", 0, true, true, true,
                        returnTypeName: "System.String[]");
                if (ps.Length == 1 && ps[0] == 0x11)
                    return I("il2cpp::il2cpp_typeinfo_get_constructors_flags", 1, true, true, true,
                        new[] { "", "i" }, returnTypeName: "System.String[]");
                throw new NotSupportedException($"Type.GetConstructors with {ps.Length} parameter(s) not wired in R2/refl5 -- the () overload maps to il2cpp_typeinfo_get_constructors; the (BindingFlags) overload to il2cpp_typeinfo_get_constructors_flags -- LOUD whitelist (net48 has no such member/arity) [Reference Source mscorlib/system/type.cs:451,456]");
            // GAP-5 (P1): Type.GetConstructor(Type[]) -- the single-ctor query
            // by arity. The receiver is the Type VALUE (full-name string);
            // the runtime matches a PUBLIC ctor of the types array length and
            // returns the DISAMBIGUATED ctor member value
            // "<FullName>::.ctor" (the carrier ConstructorInfo.Invoke
            // resolves) or null. ReturnTypeName "System.Reflection.
            // ConstructorInfo" keeps the downstream Invoke receiver tracked.
            case "GetConstructor":
                if (ps.Length == 1 && ps[0] == 0x1D)
                    return I("il2cpp::il2cpp_typeinfo_get_constructor", 1, true, true, true,
                        new[] { "", "a" }, returnTypeName: "System.Reflection.ConstructorInfo");
                if (ps.Length == 1 && ps[0] == 0x0E)
                    throw new NotSupportedException("Type.GetConstructor(string) does not exist in net48 (the ctor name overload is .NET Core-only) -- LOUD whitelist (net48 has no such member/arity) [Reference Source mscorlib/system/type.cs:405,422,434]");
                // REFL-ARITY: Type.GetConstructor(BindingFlags, Binder, Type[],
                // ParameterModifier[]) -- the 4-param form net48 HAS. The binder
                // and modifiers are ignored by the match (default binder; by-ref
                // modifiers only -- W7); the BindingFlags DOES filter, so this
                // routes to the flags-aware ctor kernel. The icall slots are
                // (typeName, types, bindingAttr); the IL order is
                // [receiver, flags, binder, types, modifiers], so argOrder maps
                // slot1 (types) <- IL3 and slot2 (flags) <- IL1.
                if (ps.Length == 4 && ps[0] == 0x11 && ps[1] == 0x12 && ps[2] == 0x1D && ps[3] == 0x1D)
                    return I("il2cpp::il2cpp_typeinfo_get_constructor_flags", 4, true, true, true,
                        new[] { "", "a", "i" }, returnTypeName: "System.Reflection.ConstructorInfo",
                        argOrder: new[] { 0, 3, 1 });
                // REFL-ARITY: Type.GetConstructor(BindingFlags, Binder,
                // CallingConventions, Type[], ParameterModifier[]) -- the 5-param
                // form net48 HAS. CallingConventions/Binder/modifiers are ignored
                // by the match; the BindingFlags filter. Same kernel as the
                // 4-param form; the IL order is
                // [receiver, flags, binder, callConv, types, modifiers], so
                // slot1 (types) <- IL4 and slot2 (flags) <- IL1.
                if (ps.Length == 5 && ps[0] == 0x11 && ps[1] == 0x12 && ps[2] == 0x11 && ps[3] == 0x1D && ps[4] == 0x1D)
                    return I("il2cpp::il2cpp_typeinfo_get_constructor_flags", 5, true, true, true,
                        new[] { "", "a", "i" }, returnTypeName: "System.Reflection.ConstructorInfo",
                        argOrder: new[] { 0, 4, 1 });
                throw new NotSupportedException($"Type.GetConstructor with {ps.Length} parameter(s) not wired in GAP-5/refl-arity -- only the (Type[]), (BindingFlags, Binder, Type[], ParameterModifier[]) and (BindingFlags, Binder, CallingConventions, Type[], ParameterModifier[]) overloads map to il2cpp_typeinfo_get_constructor(_flags) -- LOUD whitelist (net48 has no such member/arity) [Reference Source mscorlib/system/type.cs:405,422,434]");
            case "GetInterfaces":
                if (ps.Length == 0)
                    return I("il2cpp::il2cpp_typeinfo_get_interfaces", 0, true, true, true,
                        returnTypeName: "System.Type[]");
                throw new NotSupportedException($"Type.GetInterfaces with {ps.Length} parameter(s) not wired in R2 -- only the () overload maps to il2cpp_typeinfo_get_interfaces -- LOUD whitelist (net48 has no such member/arity) [Reference Source mscorlib/system/type.cs:595]");
            // refl2 (item 6): Type.GetInterface(string[, bool]) -- the single-
            // interface query by FULL or SIMPLE name across the type's own +
            // base chain. The receiver is the Type VALUE (name string); the
            // runtime wrapper matches the name against the interface full/simple
            // name (net48 full-name compare is always case-sensitive, the
            // simple-name compare follows ignoreCase) and returns the interface
            // FULL-NAME string (a Type VALUE) or null on a miss.
            case "GetInterface":
                if (ps.Length == 1 && ps[0] == 0x0E)
                    return I("il2cpp::il2cpp_typeinfo_get_interface", 1, true, true, true,
                        new[] { "", "" }, returnTypeName: "System.Type", appendZero: true);
                if (ps.Length == 2 && ps[0] == 0x0E && ps[1] == 0x02)
                    return I("il2cpp::il2cpp_typeinfo_get_interface", 2, true, true, true,
                        new[] { "", "", "i" }, returnTypeName: "System.Type");
                throw new NotSupportedException($"Type.GetInterface with {ps.Length} parameter(s) not wired in refl2 -- only the (string) / (string, bool) overloads map to il2cpp_typeinfo_get_interface -- LOUD whitelist (net48 has no such member/arity) [Reference Source mscorlib/system/type.cs:587,590]");
            // RF-N5 (NEXT2-DECISION section ② RF-N5): GetNestedTypes() -- the
            // typeinfo's nested sub-table (own nested types only, metadata
            // declaration order; net48 never inherits nested types). Each
            // element is the nested type's REFLECTION full name ("Cases.Outer+
            // Inner" -- the '+' form), i.e. a Type VALUE (full-name string)
            // like GetInterfaces/GetGenericArguments -- ReturnTypeName
            // "System.Type[]" keeps the Array-domain folds (get_FullName on
            // the elements) resolved.
            case "GetNestedTypes":
                if (ps.Length == 0)
                    return I("il2cpp::il2cpp_typeinfo_get_nested_types", 0, true, true, true,
                        returnTypeName: "System.Type[]");
                // REFL-ARITY: Type.GetNestedTypes(BindingFlags) -- the arity-1
                // filtered enumeration (net48 HAS it; the default () overload is
                // Public-only). The BindingFlags enum rides as the int32 slot
                // ("i") -- the runtime filters the nested sub-table by
                // visibility (Public(16) admits NestedPublic; NonPublic(32)
                // admits every non-public entry).
                if (ps.Length == 1 && ps[0] == 0x11)
                    return I("il2cpp::il2cpp_typeinfo_get_nested_types_flags", 1, true, true, true,
                        new[] { "", "i" }, returnTypeName: "System.Type[]");
                throw new NotSupportedException($"Type.GetNestedTypes with {ps.Length} parameter(s) not wired in RF-N5/refl-arity -- the () overload maps to il2cpp_typeinfo_get_nested_types; the (BindingFlags) overload to il2cpp_typeinfo_get_nested_types_flags -- LOUD whitelist (net48 has no such member/arity) [Reference Source mscorlib/system/type.cs:739,744]");
            // REFL6B (item A): Type.GetNestedType(string) / (string,
            // BindingFlags) -- ONE runtime filter icall over the nested
            // sub-table (il2cpp_typeinfo_get_nested_type: simple-name match on
            // the segment after the LAST '+', visibility filter, returns the
            // nested type's FULL '+' reflection name -- a Type VALUE -- or
            // null). net48 DEFAULT binding for the 1-arg overload is Public
            // (16) -- the transpiler appends the binding constant; the 2-arg
            // overload rides the BindingFlags int32 slot ("i"). Exception /
            // miss contract lives in the runtime (null name ->
            // ArgumentNullException; null receiver -> NullReferenceException;
            // empty/absent/visibility-miss -> null, no throw -- probe-pinned).
            case "GetNestedType":
                if (ps.Length == 1 && ps[0] == 0x0E)
                    return I("il2cpp::il2cpp_typeinfo_get_nested_type", 1, true, true, true,
                        new[] { "", "" }, returnTypeName: "System.Type",
                        appendLiterals: new[] { "16" });
                if (ps.Length == 2 && ps[0] == 0x0E && ps[1] == 0x11)
                    return I("il2cpp::il2cpp_typeinfo_get_nested_type", 2, true, true, true,
                        new[] { "", "", "i" }, returnTypeName: "System.Type");
                throw new NotSupportedException($"Type.GetNestedType with {ps.Length} parameter(s) not wired in refl6b -- only the (string) / (string, BindingFlags) overloads map to il2cpp_typeinfo_get_nested_type -- LOUD whitelist (net48 has no such member/arity) [Reference Source mscorlib/system/type.cs:749,754]");
            // RF-N5 (NEXT2-DECISION section ② RF-N5): GetMembers() -- the
            // five-enumeration union (the runtime concats the public methods
            // WITH their property/event accessors -- net48 returns accessors
            // as method members -- then the public ctors, then properties,
            // then events, then fields; own + base chain). Elements are
            // member-NAME strings, the same carrier as GetMethods/GetFields,
            // so ReturnTypeName "System.String[]" keeps the Array-domain
            // folds (.Length / foreach / element read) resolved.
            case "GetMembers":
                if (ps.Length == 0)
                    return I("il2cpp::il2cpp_typeinfo_get_members", 0, true, true, true,
                        returnTypeName: "System.String[]");
                // refl5 (item 1): GetMembers(BindingFlags) -- the five-slice
                // union under the binding filter.
                if (ps.Length == 1 && ps[0] == 0x11)
                    return I("il2cpp::il2cpp_typeinfo_get_members_flags", 1, true, true, true,
                        new[] { "", "i" }, returnTypeName: "System.String[]");
                throw new NotSupportedException($"Type.GetMembers with {ps.Length} parameter(s) not wired in RF-N5/refl5 -- the () overload maps to il2cpp_typeinfo_get_members; the (BindingFlags) overload to il2cpp_typeinfo_get_members_flags -- LOUD whitelist (net48 has no such member/arity) [Reference Source mscorlib/system/type.cs:776,779]");
            // refl6a (item B, probe p-refl6-gmember): Type.GetMember(string) /
            // GetMember(string, BindingFlags). ONE runtime filter icall
            // (il2cpp_typeinfo_get_members_flags_name) over the refl5
            // members_flags union + an exact SIMPLE-name strcmp (net48
            // GetMember matches by simple member name). net48 DEFAULT binding
            // for the 1-arg overload is Public|Instance|Static (28 = 16+4+8)
            // -- the transpiler appends the binding constant; the 2-arg
            // overload rides the BindingFlags int32 slot ("i"). Exception
            // contract lives in the runtime (null memberName ->
            // ArgumentNullException; empty memberName -> EMPTY array, no
            // throw). Elements are member-NAME strings (the same carrier as
            // GetMembers), so the probe's element .Name/.MemberType/
            // .DeclaringType resolve via the refl4/5 member arms.
            case "GetMember":
                if (ps.Length == 1 && ps[0] == 0x0E)
                    return I("il2cpp::il2cpp_typeinfo_get_members_flags_name", 1, true, true, true,
                        new[] { "", "" }, returnTypeName: "System.String[]",
                        appendLiterals: new[] { "28" });
                if (ps.Length == 2 && ps[0] == 0x0E && ps[1] == 0x11)
                    return I("il2cpp::il2cpp_typeinfo_get_members_flags_name", 2, true, true, true,
                        new[] { "", "", "i" }, returnTypeName: "System.String[]");
                // REFL-ARITY: Type.GetMember(string name, MemberTypes type,
                // BindingFlags bindingAttr) -- net48's 3-param form
                // (type.cs:768). MemberTypes and BindingFlags are both int32
                // enums ("i"); the runtime filters the five-slice union by
                // BOTH (each slice gated by its dedicated MemberTypes bit).
                if (ps.Length == 3 && ps[0] == 0x0E && ps[1] == 0x11 && ps[2] == 0x11)
                    return I("il2cpp::il2cpp_typeinfo_get_members_flags_name_types", 3, true, true, true,
                        new[] { "", "", "i", "i" }, returnTypeName: "System.String[]");
                throw new NotSupportedException($"Type.GetMember with {ps.Length} parameter(s) not wired in refl6a/refl-arity -- the (string) / (string, BindingFlags) overloads map to il2cpp_typeinfo_get_members_flags_name; the (string, MemberTypes, BindingFlags) overload to il2cpp_typeinfo_get_members_flags_name_types -- LOUD whitelist (net48 has no such member/arity) [Reference Source mscorlib/system/type.cs:759,763,768]");
            // RF-N7 (NEXT2-DECISION section 2 RF-N7): Type.MakeGenericType
            // -- explicit LOUD. The runtime has no generic-argument fabrication
            // (no fabrication, the genericArgNames Plan B stays deferred) and no SRE-like
            // type loading, so the (Type[]) overload maps to a runtime stub that
            // ALWAYS throws NotSupportedException (il2cpp_makegenerictype_loud)
            // -- never a silent spelling generated-member name. Receiver =
            // Type VALUE (full-name string); the typeArgs array rides as a ref.
            case "MakeGenericType":
                if (ps.Length == 1 && ps[0] == 0x1D)
                    return I("il2cpp::il2cpp_makegenerictype_loud", 1, true, true, true,
                        new[] { "", "a" }, returnTypeName: "System.Type");
                throw new NotSupportedException($"Type.MakeGenericType with {ps.Length} parameter(s) not wired in RF-N7 -- only the (Type[]) overload maps to the LOUD stub il2cpp_makegenerictype_loud -- LOUD whitelist (3: no runtime generic-argument fabrication/type-loading model, the (Type[]) overload itself always throws the stub's NotSupportedException; audit-correction: object-model category 3, not machine state) [Reference Source mscorlib/system/type.cs:1317]");
            // C3-1 (COM-C3) / RF-N1: GetEvents() -- the event-table member
            // enumeration (own + base chain, ALL events -- Il2CppEventInfo has
            // no flags field, the documented simplification). The events
            // sub-table is the shared piece with the COM-C3 event metadata
            // pipeline (event name + add/remove accessors + the folded event
            // IID). ReturnTypeName "System.String[]" keeps the Array-domain
            // folds (.Length / element read / foreach) resolved.
            case "GetEvents":
                if (ps.Length == 0)
                    return I("il2cpp::il2cpp_typeinfo_get_events", 0, true, true, true,
                        returnTypeName: "System.String[]");
                if (ps.Length == 1 && ps[0] == 0x11)
                    return I("il2cpp::il2cpp_typeinfo_get_events_flags", 1, true, true, true,
                        new[] { "", "i" }, returnTypeName: "System.String[]");
                throw new NotSupportedException($"Type.GetEvents with {ps.Length} parameter(s) not wired in C3-1/refl5 -- the () overload maps to il2cpp_typeinfo_get_events; the (BindingFlags) overload to il2cpp_typeinfo_get_events_flags -- LOUD whitelist (net48 has no such member/arity) [Reference Source mscorlib/system/type.cs:637,640]");
            // C3-1 (COM-C3): Type.GetEvent(string) -- the single-event member
            // query (own + base chain), the M5.5 get_property/get_method/get_field
            // shape: the receiver is the Type VALUE (full-name string), the
            // runtime returns the EVENT-NAME string on a hit or null (the
            // simplified member model -- a member VALUE is its name string).
            case "GetEvent":
                if (ps.Length == 1 && ps[0] == 0x0E)
                    return I("il2cpp::il2cpp_typeinfo_get_event", 1, true, true, true,
                        new[] { "", "" }, returnTypeName: "System.String");
                // REFL-ARITY: Type.GetEvent(string, BindingFlags) -- the 2-param
                // flags-aware query net48 HAS (the (string) overload binds
                // Public|Instance|Static). The BindingFlags enum rides the
                // int32 slot ("i"); the runtime filters the event by its add
                // accessor's visibility/static (the events_flags precedent).
                if (ps.Length == 2 && ps[0] == 0x0E && ps[1] == 0x11)
                    return I("il2cpp::il2cpp_typeinfo_get_event_flags", 2, true, true, true,
                        new[] { "", "", "i" }, returnTypeName: "System.String");
                throw new NotSupportedException($"Type.GetEvent with {ps.Length} parameter(s) not wired in C3-1/refl-arity -- the (string) overload maps to il2cpp_typeinfo_get_event; the (string, BindingFlags) overload to il2cpp_typeinfo_get_event_flags -- LOUD whitelist (net48 has no such member/arity) [Reference Source mscorlib/system/type.cs:629,632]");
            // Type.op_Equality(Type, Type) -- the C# == operator (csc emits
            // `call`, never callvirt; the resolver's default op_* heuristic
            // classifies it INSTANCE and the call path would throw "pops this
            // on empty stack" -- delechain's op_Equality precedent). The
            // simplified Type model (il2cpp_typeext.h) makes a Type VALUE the
            // full-name string, so equality is STRING content equality -- the
            // same icall_string_equals_static the String domain uses. net48
            // reference semantics reduce to name equality (one RuntimeType
            // instance per type): typeof(int) == typeof(int) -> "System.Int32"
            // vs "System.Int32" -> True, typeof(int) == typeof(string) ->
            // "System.Int32" vs "System.String" -> False.
            case "op_Equality":
                if (ps.Length == 2)
                    return I("il2cpp::runtime::icall_string_equals_static", 2, true, false, false);
                throw new NotSupportedException($"Type.op_Equality with {ps.Length} arg(s) not wired in M5 -- only the 2-arg (Type, Type) overload maps to string equality -- LOUD whitelist (net48 has no such member/arity) [Reference Source mscorlib/system/type.cs:1808]");
            // P6: Type.GetTypeFromHandleUnsafe (stub: returns nullptr).
            case "GetTypeFromHandleUnsafe": return I("il2cpp::runtime::icall_type_get_type_from_handle_unsafe", 1, true, true, false, new[] { "i" });
            // P6: Type.op_Inequality (stub: returns 0).
            case "op_Inequality": return I("il2cpp::runtime::icall_type_op_inequality", 2, true, false, false);
            // Type.GetElementType() -- instance: the element type of an array type
            // (e.g., int[] -> int). The receiver is the Type value (name string);
            // the refl2 name-string wrapper strips the array '['-prefix and
            // returns the element's full name as the Type VALUE (or null for a
            // non-array -- net48 typeof(int).GetElementType() -> null).
            case "GetElementType":
                return I("il2cpp::il2cpp_typeinfo_get_element_type", 0, true, true, true, returnTypeName: "System.Type");
            // Type.FullName -- instance: the full ECMA name of the type (e.g.,
            // "System.Int32"). Contrast with get_Name (short name). The receiver
            // is the Type value (name string); the runtime returns the full name.
            case "get_FullName":
                // raudit3 (2026-09-13): the simplified Type VALUE is its
                // FULL-name string (typeof folds and il2cpp_type_get_type both
                // carry the canonical name), so FullName is the receiver
                // itself. The descriptor-taking il2cpp_type_get_full_name
                // (Il2CppClass*) cannot consume the string-model receiver --
                // raudit3 cmake: "cannot convert 'Il2CppObject*' to
                // 'Il2CppClass*'". Identity via the shared marker (the
                // CultureInfo.get_Name precedent, MethodMap.CultureInfo.cs).
                return new ResolvedMethod(ResolvedMethod.IdentityMarker, 0, false, true, true, Array.Empty<bool>(), true);
            // 轮 123: Type.ToString() -- the Type VALUE is the full-name string
            // (the same model as get_FullName), so net48's
            // `typeof(int).ToString() == "System.Int32"` is the receiver
            // itself. csc emits callvirt Object::ToString (ildasm: parent
            // System.Object), so the owner-level probe names Type::ToString;
            // the real call site resolves through the Object arm's mangled
            // fallback (CodeGenerator's System_Object_ToString_ special case).
            case "ToString":
                return new ResolvedMethod(ResolvedMethod.IdentityMarker, 0, false, true, true, Array.Empty<bool>(), true,
                    ReturnTypeName: "System.String");
            // 轮 123: Type.GetHashCode() -- the receiver is the full-name STRING
            // (the simplified Type model), so the ordinal string content hash
            // is the value; net48's RuntimeType hash differs in value but the
            // only byte-stable observable is equality/inequality (reflect2's
            // hc_* probes, p-refl2-a2's a29), which the stable string hash
            // satisfies. csc emits callvirt Object::GetHashCode.
            case "GetHashCode":
                return I("il2cpp::runtime::icall_string_get_hash_code", 0, true, false, true);
            // 轮 123: Type.get_MemberType / get_DeclaringType /
            // get_ReflectedType -- the MemberInfo domain icalls already answer
            // a TYPE receiver (typeinfo.cpp: a registered name -> TypeInfo(32)
            // / NestedType(128); a top-level type -> DeclaringType null;
            // ReflectedType == the type itself). csc declares them on
            // MemberInfo (ildasm: parent System.Reflection.MemberInfo), so
            // the owner-level probe names Type::; the real call site resolves
            // through the MemberInfo arm.
            case "get_MemberType":
                return I("il2cpp::il2cpp_memberinfo_get_member_type", 0, true, false, true, new[] { "" });
            case "get_DeclaringType":
                return I("il2cpp::il2cpp_memberinfo_get_declaring_type", 0, true, true, true,
                    new[] { "" }, returnTypeName: "System.Type");
            case "get_ReflectedType":
                return I("il2cpp::il2cpp_memberinfo_get_reflected_type", 0, true, true, true,
                    new[] { "" }, returnTypeName: "System.Type");
            // 轮 123: Type.get_UnderlyingSystemType -- net48 returns the SAME
            // Type object (ReferenceEquals True); the simplified model's Type
            // VALUE is the name string, so the identity marker is exact.
            case "get_UnderlyingSystemType":
                return new ResolvedMethod(ResolvedMethod.IdentityMarker, 0, false, true, true, Array.Empty<bool>(), true,
                    ReturnTypeName: "System.Type");
            // Type.IsInstanceOfType(object o) -- instance: whether the OBJECT
            // argument o is an instance of this type (the .NET isinst
            // conformance test). refl2: the receiver is the name-string Type
            // VALUE; the runtime wrapper resolves the name to a descriptor and
            // delegates to the typecheck conformance test (obj first, klass
            // second -- same signature as the descriptor primitive).
            case "IsInstanceOfType":
                return I("il2cpp::il2cpp_typeinfo_is_instance", 1, true, false, true,
                    new[] { "", "" }, argOrder: new[] { 1, 0 });
            // Type.IsSubclassOf(Type c) -- instance: whether this type derives
            // from c. refl2: BOTH the receiver and the argument are name-string
            // Type VALUES -- the wrapper resolves the names and delegates to the
            // subclass primitive (NOT-of-ITSELF semantics). The pre-refl2
            // mapping required a tracked System.Type IL argument (the typeof-
            // in-local shapes were untracked -> LOUD) AND passed the string to
            // the descriptor primitive (fail-to-compile); both are gone.
            case "IsSubclassOf":
                return I("il2cpp::il2cpp_typeinfo_is_subclass_of", 1, true, false, true,
                    new[] { "", "" });
            // A-class predicates (bool Type properties backed by existing
            // descriptor fields -- name / baseClass chain / instanceSize).
            // Each is a 0-arg instance getter returning int32 1/0. refl2:
            // the RECEIVER is the name-string Type VALUE (the simplified Type
            // model), so each maps to the refl2 NAME-STRING WRAPPER in
            // typeinfo.cpp (il2cpp_typeinfo_is_* / has_element) -- NOT the
            // descriptor primitives (il2cpp_type_is_* take Il2CppClass*, which
            // would not compile with a string receiver).
            case "get_IsArray":
                return I("il2cpp::il2cpp_typeinfo_is_array", 0, true, false, true);
            // refl2 (A): the TypeAttributes-derived Type predicates. The FOLDED
            // typeof chains answer these at transpile time (StackFold decodes the
            // exact metadata bits); these arms serve a RUNTIME receiver (a
            // GetType() result) through the typeinfo typeFlags column. The
            // pre-refl2 surface had NO arm, so the call fell to a phantom
            // generated-name symbol ("System_Type_get_IsAbstract_<hash>" was
            // never declared -> the cmake build FAILED, not merely wrong output).
            case "get_IsAbstract":
                return I("il2cpp::il2cpp_typeinfo_is_abstract", 0, true, false, true);
            case "get_IsSealed":
                return I("il2cpp::il2cpp_typeinfo_is_sealed", 0, true, false, true);
            case "get_IsPublic":
                return I("il2cpp::il2cpp_typeinfo_is_public", 0, true, false, true);
            case "get_IsNested":
                return I("il2cpp::il2cpp_typeinfo_is_nested", 0, true, false, true);
            // refl2 (A): Type.MetadataToken (the ECMA token; the AOT runtime
            // answers the transpiler-baked row for a registered type).
            case "get_MetadataToken":
                return I("il2cpp::il2cpp_typeinfo_get_metadata_token", 0, true, false, true);
            // refl2 (A): Type.Attributes -- the RAW ECMA TypeAttributes int32.
            // The pre-refl2 surface had no arm, so `(int)(t.Attributes &
            // VisibilityMask)` fell to a phantom generated-name symbol.
            case "get_Attributes":
                return I("il2cpp::il2cpp_typeinfo_get_attributes", 0, true, false, true);
            // refl2 (A): the exact nested-visibility predicates (net48 compares
            // TypeAttributes & 0x7 to the ECMA value) + IsVisible.
            case "get_IsNestedPublic":
                return I("il2cpp::il2cpp_typeinfo_is_nested_public", 0, true, false, true);
            case "get_IsNestedPrivate":
                return I("il2cpp::il2cpp_typeinfo_is_nested_private", 0, true, false, true);
            case "get_IsVisible":
                return I("il2cpp::il2cpp_typeinfo_is_visible", 0, true, false, true);
            // typeattrs (轮 102): the REMAINING TypeAttributes bit predicates.
            // net48 defines each as `(Attributes & Mask) == 0` or `!= 0`
            // (IsAnsiClass is the inverted one: LayoutMask==Ansi(0) -> true);
            // the runtime's il2cpp_typeinfo_get_attributes returns the RAW
            // TypeDef.Attributes (the transpiler bakes t.RawAttributes), so the
            // mask is applied at the call site. ECMA-335 TypeAttributes masks:
            //   VisibilityMask 0x00000007, NotPublic 0x00000001(? no -- the
            //   visibility bits: Public 0x1 / NotPublic 0x0), LayoutMask 0x18,
            //   AutoLayout 0x00000000, Sequential 0x00000008, Explicit 0x00000010,
            //   ClassSemanticsMask 0x20 (Interface), SpecialName 0x00000400,
            //   Import 0x00001000, Serializable 0x00002000, ReservedMask 0x00030000
            //   (Unicode 0x10000 / Auto 0x20000), SecurityMask 0x000C0000
            //   (Transparent 0x00000000 / Critical 0x00020000).
            // The predicate arms are named by the runtime helpers below so the
            // mask lives in ONE place (the runtime), not duplicated per arm.
            case "get_IsAnsiClass":
                return I("il2cpp::il2cpp_typeinfo_is_ansi_class", 0, true, false, true);
            case "get_IsAutoClass":
                return I("il2cpp::il2cpp_typeinfo_is_auto_class", 0, true, false, true);
            case "get_IsAutoLayout":
                return I("il2cpp::il2cpp_typeinfo_is_auto_layout", 0, true, false, true);
            case "get_IsByRef":
                return I("il2cpp::il2cpp_typeinfo_is_by_ref", 0, true, false, true);
            case "get_IsCOMObject":
                return I("il2cpp::il2cpp_typeinfo_is_com_object", 0, true, false, true);
            case "get_IsContextful":
                return I("il2cpp::il2cpp_typeinfo_is_contextful", 0, true, false, true);
            case "get_IsExplicitLayout":
                return I("il2cpp::il2cpp_typeinfo_is_explicit_layout", 0, true, false, true);
            case "get_IsGenericParameter":
                return I("il2cpp::il2cpp_typeinfo_is_generic_parameter", 0, true, false, true);
            case "get_IsImport":
                return I("il2cpp::il2cpp_typeinfo_is_import", 0, true, false, true);
            case "get_IsLayoutSequential":
                return I("il2cpp::il2cpp_typeinfo_is_layout_sequential", 0, true, false, true);
            case "get_IsMarshalByRef":
                return I("il2cpp::il2cpp_typeinfo_is_marshal_by_ref", 0, true, false, true);
            case "get_IsNestedAssembly":
                return I("il2cpp::il2cpp_typeinfo_is_nested_assembly", 0, true, false, true);
            case "get_IsNestedFamANDAssem":
                return I("il2cpp::il2cpp_typeinfo_is_nested_fam_and_assem", 0, true, false, true);
            case "get_IsNestedFamORAssem":
                return I("il2cpp::il2cpp_typeinfo_is_nested_fam_or_assem", 0, true, false, true);
            case "get_IsNestedFamily":
                return I("il2cpp::il2cpp_typeinfo_is_nested_family", 0, true, false, true);
            case "get_IsNotPublic":
                return I("il2cpp::il2cpp_typeinfo_is_not_public", 0, true, false, true);
            case "get_IsPointer":
                return I("il2cpp::il2cpp_typeinfo_is_pointer", 0, true, false, true);
            case "get_IsSecurityCritical":
                return I("il2cpp::il2cpp_typeinfo_is_security_critical", 0, true, false, true);
            case "get_IsSecuritySafeCritical":
                return I("il2cpp::il2cpp_typeinfo_is_security_safe_critical", 0, true, false, true);
            case "get_IsSecurityTransparent":
                return I("il2cpp::il2cpp_typeinfo_is_security_transparent", 0, true, false, true);
            case "get_IsSerializable":
                return I("il2cpp::il2cpp_typeinfo_is_serializable", 0, true, false, true);
            case "get_IsSpecialName":
                return I("il2cpp::il2cpp_typeinfo_is_special_name", 0, true, false, true);
            case "get_IsUnicodeClass":
                return I("il2cpp::il2cpp_typeinfo_is_unicode_class", 0, true, false, true);
            // refl2 (A): Type.GetArrayRank -- net48 throws ArgumentException on a
            // non-array receiver (the runtime icall enforces it).
            case "GetArrayRank":
                if (ps.Length == 0)
                    return I("il2cpp::il2cpp_typeinfo_get_array_rank", 0, true, false, true);
                throw new NotSupportedException(
                    $"Type.GetArrayRank with {ps.Length} parameter(s) not wired in refl2 -- only the net48 () overload exists -- LOUD whitelist (net48 has no such member/arity) [Reference Source mscorlib/system/type.cs:386]");
            // refl2 (A): Type.IsConstructedGenericType. The FOLDED typeof chain
            // decides it from the TypeSpec blob (a closed GENERICINST -> 1); a
            // RUNTIME receiver is the definition name and can never be a closed
            // instance -> constant 0 (net48 False).
            case "get_IsConstructedGenericType":
                return I("il2cpp::il2cpp_typeinfo_is_constructed_generic", 0, true, false, true);
            // refl2 (A): Type.MakeArrayType([int rank]) / MakeByRefType /
            // MakePointerType. These FABRICATE a type VALUE -- in this AOT model
            // that is the net48 DISPLAY identity string ("System.Int32[]" /
            // "System.Int32&" / "System.Int32*"), which the Type domain then
            // answers .Name/.FullName from. net48's MakeArrayType is reachable
            // without any runtime type loading, so it is implemented rather than
            // rejected.
            case "MakeArrayType":
                if (ps.Length == 0)
                    return I("il2cpp::il2cpp_typeinfo_make_array_type", 0, true, true, true,
                        new[] { "", "1" }, returnTypeName: "System.Type");
                if (ps.Length == 1 && ps[0] == 0x08)
                    return I("il2cpp::il2cpp_typeinfo_make_array_type", 1, true, true, true,
                        new[] { "", "i" }, returnTypeName: "System.Type");
                throw new NotSupportedException(
                    $"Type.MakeArrayType with {ps.Length} parameter(s) not wired in refl2 -- the () and (int rank) overloads map to il2cpp_typeinfo_make_array_type -- LOUD whitelist (net48 has no such member/arity) [Reference Source mscorlib/system/type.cs:153,154]");
            case "MakeByRefType":
                if (ps.Length == 0)
                    return I("il2cpp::il2cpp_typeinfo_make_byref_type", 0, true, true, true,
                        new[] { "" }, returnTypeName: "System.Type");
                throw new NotSupportedException(
                    $"Type.MakeByRefType with {ps.Length} parameter(s) not wired in refl2 -- only the () overload maps to il2cpp_typeinfo_make_byref_type -- LOUD whitelist (net48 has no such member/arity) [Reference Source mscorlib/system/type.cs:152]");
            case "MakePointerType":
                if (ps.Length == 0)
                    return I("il2cpp::il2cpp_typeinfo_make_pointer_type", 0, true, true, true,
                        new[] { "" }, returnTypeName: "System.Type");
                throw new NotSupportedException(
                    $"Type.MakePointerType with {ps.Length} parameter(s) not wired in refl2 -- only the () overload maps to il2cpp_typeinfo_make_pointer_type -- LOUD whitelist (net48 has no such member/arity) [Reference Source mscorlib/system/type.cs:150]");
            case "get_IsEnum":
                return I("il2cpp::il2cpp_typeinfo_is_enum", 0, true, false, true);
            // refl6a (item A, probe p-refl6-enum): the System.Type enum surface
            // -- GetEnumNames / GetEnumValues / GetEnumName / GetEnumUnderlying-
            // Type. All four are INSTANCE methods on the Type VALUE (the
            // full-name string -- the receiver flows to the icall's typeName
            // slot). Each reuses an EXISTING enumext name-string query icall
            // (documented enumext.h contract) through a zero-new-ABI typeinfo
            // wrapper that enforces net48's non-enum-receiver ArgumentException
            // BEFORE delegating (probe-pinned: typeof(int).GetEnum* throws
            // ArgumentException; the shared enum API keeps its unknown-name
            // fallback). GetEnumName(object value) additionally passes the
            // boxed value slot through unchanged.
            case "GetEnumNames":
                if (ps.Length == 0)
                    return I("il2cpp::il2cpp_typeinfo_get_enum_names", 0, true, true, true,
                        returnTypeName: "System.String[]");
                throw new NotSupportedException($"Type.GetEnumNames with {ps.Length} parameter(s) not wired in refl6a -- only the () overload maps to il2cpp_typeinfo_get_enum_names -- LOUD whitelist (net48 has no such member/arity) [Reference Source mscorlib/system/type.cs:1386]");
            case "GetEnumValues":
                // ReturnTypeName "System.Array" keeps the returned value
                // array in the Array domain (.Length / GetValue(int) -- the
                // probe's `(int)(object)GetValue(i)` unbox shape). The
                // runtime array is int32[] (int-backed) / boxed-enum object[]
                // (wide), both Il2CppArray*.
                if (ps.Length == 0)
                    return I("il2cpp::il2cpp_typeinfo_get_enum_values", 0, true, true, true,
                        returnTypeName: "System.Array");
                throw new NotSupportedException($"Type.GetEnumValues with {ps.Length} parameter(s) not wired in refl6a -- only the () overload maps to il2cpp_typeinfo_get_enum_values -- LOUD whitelist (net48 has no such member/arity) [Reference Source mscorlib/system/type.cs:1400]");
            case "GetEnumName":
                // string GetEnumName(object value) -- the boxed value rides
                // as the second managed-ref slot (the enumext name-string
                // ABI).
                if (ps.Length == 1 && ps[0] == 0x1C)
                    return I("il2cpp::il2cpp_typeinfo_get_enum_name", 1, true, true, true,
                        new[] { "", "" }, returnTypeName: "System.String");
                throw new NotSupportedException($"Type.GetEnumName with {ps.Length} parameter(s) not wired in refl6a -- only the (object value) overload maps to il2cpp_typeinfo_get_enum_name -- LOUD whitelist (net48 has no such member/arity) [Reference Source mscorlib/system/type.cs:1535]");
            case "GetEnumUnderlyingType":
                // Type GetEnumUnderlyingType() -- returns a Type VALUE
                // (full-name string, e.g. "System.Int32" / "System.Int64").
                // ReturnTypeName "System.Type" keeps the Type domain (the
                // probe prints .FullName -- the identity fold).
                if (ps.Length == 0)
                    return I("il2cpp::il2cpp_typeinfo_get_enum_underlying_type", 0, true, true, true,
                        returnTypeName: "System.Type");
                throw new NotSupportedException($"Type.GetEnumUnderlyingType with {ps.Length} parameter(s) not wired in refl6a -- only the () overload maps to il2cpp_typeinfo_get_enum_underlying_type -- LOUD whitelist (net48 has no such member/arity) [Reference Source mscorlib/system/type.cs:1468]");
            case "get_IsValueType":
                return I("il2cpp::il2cpp_typeinfo_is_value_type", 0, true, false, true);
            case "get_IsInterface":
                return I("il2cpp::il2cpp_typeinfo_is_interface", 0, true, false, true);
            case "get_IsClass":
                return I("il2cpp::il2cpp_typeinfo_is_class", 0, true, false, true);
            case "get_IsPrimitive":
                return I("il2cpp::il2cpp_typeinfo_is_primitive", 0, true, false, true);
            case "get_HasElementType":
                return I("il2cpp::il2cpp_typeinfo_has_element_type", 0, true, false, true);
            case "get_BaseType":
                return I("il2cpp::il2cpp_typeinfo_get_base_type", 0, true, true, true, returnTypeName: "System.Type");
            // RF-N4 -- generic-type identification (NEXT2-DECISION section 2
            // RF-N4, ruling 1: the three-way split lands on the transpiler side):
            //   * get_IsGenericType -- the RUNTIME predicate, judged by the
            //     typeinfo's emitted genericArity (il2cpp_typeinfo_is_generic_type).
            //     Both the generic DEFINITION and its closed CLONES register
            //     under the SAME name key (ReflectionFullName), and the folded
            //     name of a closed instantiation IS the definition's name, so
            //     the arity check answers True for typeof(Box<>) and
            //     typeof(Box<int>) alike -- the runtime cannot (and need not)
            //     tell them apart (net48 IsGenericType is True for both).
            //   * get_IsGenericTypeDefinition -- NOT wired here: StackFold
            //     intercepts the folded typeof chain (definition -> 1, closed
            //     instance -> 0). A RUNTIME receiver (obj.GetType()) reaches
            //     this mapping -- the registry cannot distinguish a definition
            //     from its clones (same name key), so it must fail LOUD below.
            case "get_IsGenericType":
                return I("il2cpp::il2cpp_typeinfo_is_generic_type", 0, true, false, true);
            case "get_IsGenericTypeDefinition":
                throw new NotSupportedException(
                    "Type.get_IsGenericTypeDefinition on a runtime (GetType-derived) Type is not decidable: the typeinfo registry cannot distinguish a generic definition from its closed clones (both register the definition's name -- RF-N4), so StackFold must fold this on a typeof chain and this runtime path cannot be wired");
            // refl6b (item B5): Type.get_ContainsGenericParameters -- the
            // FOLDED typeof chains are decided at transpile time (StackFold:
            // open def / nested-in-open -> 1, closed -> 0). A RUNTIME receiver
            // (a GetType() result) can never denote an open generic in the
            // simplified model (MakeGenericType is LOUD), so the runtime path
            // is the constant-0 icall (net48 False for every runtime type).
            case "get_ContainsGenericParameters":
                return I("il2cpp::il2cpp_typeinfo_is_contains_generic_params", 0, true, false, true);
            //   * GetGenericArguments() -- the THREE-WAY runtime split
            //     (il2cpp_typeinfo_get_generic_arguments): non-generic ->
            //     EMPTY array; genericArity > 0 -> LOUD (no fabrication -- the
            //     genericArgNames Plan B is deferred). ReturnTypeName
            //     "System.Type[]" keeps the Array-domain folds (.Length /
            //     element read) resolved.
            //   * GetGenericTypeDefinition() -- returns the DEFINITION's own
            //     name (identity -- the simplified Type model); a non-generic
            //     receiver throws InvalidOperationException (net48).
            case "GetGenericArguments":
                if (ps.Length == 0)
                    return I("il2cpp::il2cpp_typeinfo_get_generic_arguments", 0, true, true, true,
                        returnTypeName: "System.Type[]");
                throw new NotSupportedException($"Type.GetGenericArguments with {ps.Length} parameter(s) not wired in RF-N4 -- only the () overload maps to il2cpp_typeinfo_get_generic_arguments -- LOUD whitelist (net48 has no such member/arity) [Reference Source mscorlib/system/type.cs:1344]");
            case "GetGenericTypeDefinition":
                if (ps.Length == 0)
                    return I("il2cpp::il2cpp_typeinfo_get_generic_type_definition", 0, true, true, true,
                        returnTypeName: "System.Type");
                throw new NotSupportedException($"Type.GetGenericTypeDefinition with {ps.Length} parameter(s) not wired in RF-N4 -- only the () overload maps to il2cpp_typeinfo_get_generic_type_definition -- LOUD whitelist (net48 has no such member/arity) [Reference Source mscorlib/system/type.cs:1362]");
            // C1 (A1): Type-COM creation. Type.GetTypeFromProgID(string) /
            // Type.GetTypeFromCLSID(Guid) produce the COM Type VALUE string
            // "COMCLSID:<32hex>" (il2cpp_com.h -- the simplified Type model's
            // sentinel for a COM type). ReturnTypeName "System.Type" keeps the
            // Type-domain linkage (get_Name / IsComObject / op_Equality) on
            // the result.
            case "GetTypeFromProgID":
                if (ps.Length == 1 && ps[0] == 0x0E)
                    return I("il2cpp::runtime::il2cpp_com_type_from_progid", 1, true, true, false,
                        new[] { "s" }, returnTypeName: "System.Type");
                throw new NotSupportedException($"Type.GetTypeFromProgID with {ps.Length} parameter(s) not wired in C1 -- only the (string) overload maps to il2cpp_com_type_from_progid; the remaining net48 overloads ((string, bool throwOnError) / (string, string server) / (string, string, bool)) depend on the COM registry (machine state -- whitelist category 1)");
            case "GetTypeFromCLSID":
                if (ps.Length == 1 && ps[0] == 0x11)
                    return I("il2cpp::runtime::il2cpp_com_type_from_clsid", 1, true, true, false,
                        new[] { "g" }, returnTypeName: "System.Type");
                throw new NotSupportedException($"Type.GetTypeFromCLSID with {ps.Length} parameter(s) not wired in C1 -- only the (Guid) overload maps to il2cpp_com_type_from_clsid; the remaining net48 overloads ((Guid, bool throwOnError) / (Guid, string server) / (Guid, string, bool)) depend on the COM registry (machine state -- whitelist category 1)");
            // C2 (A2): Type.InvokeMember(string, BindingFlags, Binder, object,
            // object[]) on a COM Type -- the ONE-CALL late-bound IDispatch
            // invocation. ParamCount IS THE IL ARITY (5, the fold's stack pop
            // count); the argOrder maps the icall slots to the IR arg list
            // [receiver, name, invokeAttr, binder, target, args]: slot0 (rcw)
            // = index 4 (target), slot1 (name) = index 1, slot2 (args) = index
            // 5; the receiver and the invokeAttr/binder slots are not
            // referenced (dropped). property-put is LOUD by design (only
            // DISPATCH_METHOD + DISPATCH_PROPERTYGET). ReturnTypeName
            // "System.Object" keeps the null/IsComObject/Concat linkage.
            case "InvokeMember":
                if (ps.Length == 5 && ps[0] == 0x0E && ps[1] == 0x11 && ps[4] == 0x1D)
                    return I("il2cpp::runtime::icall_com_invoke_member", 5, true, true, true,
                        new[] { "", "s", "a" },
                        returnTypeName: "System.Object", argOrder: new[] { 4, 1, 5 });
                // REFL-ARITY: the 6-param (with CultureInfo) and 7-param (with
                // CultureInfo + object[] activationAttributes) forms net48 HAS
                // remain LOUD -- the COM RCW/IDispatch invocation is the
                // task's "真不可支持" COM domain (no RCW model).
                throw new NotSupportedException($"Type.InvokeMember with {ps.Length} parameter(s) not wired in C2 -- only the (string, BindingFlags, Binder, object, object[]) overload maps to icall_com_invoke_member; the CultureInfo/activationAttributes forms are the COM RCW/IDispatch domain -- LOUD whitelist (3: the runtime has no COM RCW/IDispatch object model; audit-correction: these are statically-known net48 members, the blocker is the missing object model, not machine state) [Reference Source mscorlib/system/type.cs:299-311]");
            default:
                // System.Type's remaining unmapped members (FindInterfaces,
                // FindMembers, GetDefaultMembers, GetGenericParameterConstraints,
                // GetInterfaceMap, GetTypeArray, IsEnumDefined, IsEquivalentTo,
                // ReflectionOnlyGetType, get_DeclaringMethod, get_DefaultBinder,
                // get_GUID, get_GenericParameterAttributes,
                // get_GenericParameterPosition, get_GenericTypeArguments,
                // get_StructLayoutAttribute, get_TypeInitializer): the runtime
                // has no object model / no per-member primitive for them
                // (only il2cpp_typeinfo_get_type_handle exists -- see the
                // GetTypeHandle arm). LOUD whitelist per the
                // FileStream.GetAccessControl / System.Activator precedent.
                if (owner == "System.Type")
                    throw new NotSupportedException(
                        $"LOUD whitelist (no runtime object model / primitive): System.Type::{name} -- " +
                        "the runtime has no per-member primitive for this member " +
                        "[Reference Source mscorlib/system/type.cs]");
                // Activator has no remoting/COM model (CreateComInstanceFrom,
                // CreateInstanceFrom, GetObject); LOUD whitelist per the
                // FileStream.GetAccessControl precedent.
                if (owner == "System.Activator")
                    throw new NotSupportedException(
                        $"LOUD whitelist (no remoting/COM model): System.Activator::{name} -- " +
                        "the runtime has no ObjectHandle/activation/remoting surface " +
                        "[Reference Source mscorlib/system/runtime/remoting/activator.cs]");
                return null;
        }
    }

    //--------------------------------------------------------------------------
    // REFL4 (item 3) -- the System.Type assembly surface (needs the input
    // assembly's simple name, read from the AssemblyDef header):
    //   * get_AssemblyQualifiedName -- the net48 AQN string
    //     "<FullName>, <asm>, Version=1.0.0.0, Culture=neutral,
    //      PublicKeyToken=null". The receiver is the Type VALUE full-name
    //     string; the runtime icall formats it + the transpiler-baked
    //     simple-name literal (appendLiterals -- the CustomAttributeExtensions
    //     intern-literal precedent). ReturnTypeName "System.String".
    //   * get_Assembly -- the assembly SIMPLE-NAME string as the Assembly
    //     VALUE (the simplified Assembly model: like the Type VALUE is the
    //     full name, an Assembly VALUE is its simple name). Folds to the
    //     literal marker -- the value depends only on the single input
    //     assembly (net48: the same assembly object for every type), so the
    //     property is receiver-independent. This replaces the old NullMarker
    //     fold (MethodMap.Resource.cs) -- `asm == null` must be False (C7); a
    //     folded non-null simple-name string answers False.
    //--------------------------------------------------------------------------
    private static ResolvedMethod? TryMapTypeAssembly(MetadataReader md, string owner, string name, byte[] ps, int count,
        byte[]? genArgs, string? receiverType, bool receiverIsAddress, string? arg0Type, string? arg1Type)
    {
        if (owner != "System.Type") return null;
        string asmName;
        try
        {
            asmName = md.GetString(md.GetAssemblyDefinition().Name);
        }
        catch
        {
            asmName = "";
        }
        if (!string.IsNullOrEmpty(asmName))
        {
            switch (name)
            {
                case "get_AssemblyQualifiedName":
                    if (count == 0)
                    {
                        var asmLit = $"il2cpp::il2cpp_string_intern_literal(\"{asmName}\")";
                        return I("il2cpp::il2cpp_typeinfo_get_assembly_qualified_name", 0, true, true, true,
                            new[] { "" }, returnTypeName: "System.String",
                            appendLiterals: new[] { asmLit });
                    }
                    throw new NotSupportedException(
                        $"Type::get_AssemblyQualifiedName with {count} parameter(s) not wired in REFL4 -- the () property maps to il2cpp_typeinfo_get_assembly_qualified_name with the AssemblyDef simple-name literal -- LOUD whitelist (net48 has no such member/arity) [Reference Source mscorlib/system/reflection/assembly.cs:725]");
                case "get_Assembly":
                    if (count == 0)
                        return new ResolvedMethod(ResolvedMethod.LiteralMarker + asmName, 0, false, true, true,
                            Array.Empty<bool>(), true, ReturnTypeName: "System.Reflection.Assembly");
                    throw new NotSupportedException(
                        $"Type::get_Assembly with {count} parameter(s) not wired in REFL4 -- the () property folds to the assembly simple-name literal -- LOUD whitelist (net48 has no such member/arity) [Reference Source mscorlib/system/reflection/assembly.cs:725]");
            }
        }
        return null;
    }

    //--------------------------------------------------------------------------
    // p-refl2-gapmatrix (C04/C05/C06/C07/C08/C09): the System.Reflection.
    // Assembly VALUE surface. The Assembly VALUE is the assembly's SIMPLE-NAME
    // managed string (the simplified model, like the Type VALUE); an
    // AssemblyName VALUE is the same simple-name string, so GetName() is
    // identity and AssemblyName.get_Name is identity downstream. GetType /
    // GetTypes are scoped to the INPUT assembly -- the runtime compares the
    // receiver against the baked input-assembly-name literal (a BCL assembly
    // such as mscorlib has no reflected types: GetType answers null, GetTypes
    // enumerates the class registry). GetExecutingAssembly / GetEntryAssembly
    // fold to the input assembly's simple name (the AOT process IS the entry
    // assembly). get_FullName answers a non-null net48-shaped display name.
    //--------------------------------------------------------------------------
    private static ResolvedMethod? TryMapAssembly(MetadataReader md, string owner, string name, byte[] ps, int count)
    {
        if (owner != "System.Reflection.Assembly") return null;
        string asmName;
        try
        {
            asmName = md.GetString(md.GetAssemblyDefinition().Name);
        }
        catch
        {
            asmName = "";
        }
        if (string.IsNullOrEmpty(asmName)) return null;
        switch (name)
        {
            case "GetName":
                if (count == 0)
                    return new ResolvedMethod(ResolvedMethod.IdentityMarker, 0, false, true, true,
                        Array.Empty<bool>(), true, ReturnTypeName: "System.Reflection.AssemblyName");
                // REFL-ARITY: Assembly.GetName(bool copiedName) -- net48's
                // arity-1 form (reflection_assembly.cs:720). The copiedName flag
                // only selects a defensive copy of the returned AssemblyName;
                // the simplified model's AssemblyName VALUE is the assembly
                // simple-name string, so both overloads are the identity.
                if (count == 1)
                    return new ResolvedMethod(ResolvedMethod.IdentityMarker, 1, false, true, true,
                        new[] { false }, true, ReturnTypeName: "System.Reflection.AssemblyName");
                throw new NotSupportedException(
                    $"Assembly::GetName with {count} parameter(s) not wired in p-refl2-gapmatrix/refl-arity -- the () overload and the (bool copiedName) overload are identity (the AssemblyName VALUE is the assembly simple-name string) -- LOUD whitelist (net48 has no such member/arity) [Reference Source mscorlib/system/reflection/assembly.cs:712,720]");
            case "GetType":
                if (count == 1 && ps[0] == 0x0E)
                    // pc = the EXPLICIT arg count (the receiver is popped
                    // separately); the input-assembly-name literal is appended
                    // by the emitter (the icall's 3rd parameter).
                    return I("il2cpp::il2cpp_assemblyinfo_get_type", 1, true, true, true,
                        new[] { "", "" }, returnTypeName: "System.Type",
                        appendLiterals: new[] { $"il2cpp::il2cpp_string_intern_literal(\"{asmName}\")" });
                // REFL-ARITY: Assembly.GetType(string, bool throwOnError) --
                // net48's 2-param form. The bool rides the int32 slot ("i"); the
                // input-assembly-name literal stays the appended last argument.
                if (count == 2 && ps[0] == 0x0E && ps[1] == 0x02)
                    return I("il2cpp::il2cpp_assemblyinfo_get_type_ex", 2, true, true, true,
                        new[] { "", "", "i" }, returnTypeName: "System.Type",
                        appendLiterals: new[] { $"il2cpp::il2cpp_string_intern_literal(\"{asmName}\")" });
                // REFL-ARITY: Assembly.GetType(string, bool throwOnError, bool
                // ignoreCase) -- net48's 3-param form (reflection_assembly.cs:
                // 758). Both bools ride int32 slots; the runtime folds ASCII
                // case when ignoreCase != 0 (il2cpp_assemblyinfo_get_type_ex2).
                if (count == 3 && ps[0] == 0x0E && ps[1] == 0x02 && ps[2] == 0x02)
                    return I("il2cpp::il2cpp_assemblyinfo_get_type_ex2", 3, true, true, true,
                        new[] { "", "", "i", "i" }, returnTypeName: "System.Type",
                        appendLiterals: new[] { $"il2cpp::il2cpp_string_intern_literal(\"{asmName}\")" });
                throw new NotSupportedException(
                    $"Assembly::GetType with {count} parameter(s) not wired in p-refl2-gapmatrix/refl-arity -- the (string) overload maps to il2cpp_assemblyinfo_get_type; the (string, bool throwOnError) overload to il2cpp_assemblyinfo_get_type_ex; the (string, bool throwOnError, bool ignoreCase) overload to il2cpp_assemblyinfo_get_type_ex2 -- LOUD whitelist (net48 has no such member/arity) [Reference Source mscorlib/system/reflection/assembly.cs:748,753,758]");
            case "GetTypes":
                if (count == 0)
                    return I("il2cpp::il2cpp_assemblyinfo_get_types", 0, true, true, true,
                        new[] { "" }, returnTypeName: "System.Type[]",
                        appendLiterals: new[] { $"il2cpp::il2cpp_string_intern_literal(\"{asmName}\")" });
                throw new NotSupportedException(
                    $"Assembly::GetTypes with {count} parameter(s) not wired in p-refl2-gapmatrix -- only the () overload maps to il2cpp_assemblyinfo_get_types -- LOUD whitelist (net48 has no such member/arity) [Reference Source mscorlib/system/reflection/assembly.cs:800]");
            case "get_FullName":
                if (count == 0)
                    return I("il2cpp::il2cpp_assemblyname_get_full_name", 0, true, true, true,
                        new[] { "" }, returnTypeName: "System.String");
                throw new NotSupportedException(
                    $"Assembly::get_FullName with {count} parameter(s) not wired in p-refl2-gapmatrix -- the () property maps to il2cpp_assemblyname_get_full_name -- LOUD whitelist (net48 has no such member/arity) [Reference Source mscorlib/system/reflection/assembly.cs:725]");
            case "GetExecutingAssembly":
                if (count == 0)
                    return new ResolvedMethod(ResolvedMethod.LiteralMarker + asmName, 0, false, true, false,
                        Array.Empty<bool>(), false, ReturnTypeName: "System.Reflection.Assembly");
                throw new NotSupportedException(
                    $"Assembly::GetExecutingAssembly with {count} parameter(s) not wired in p-refl2-gapmatrix -- the () overload folds to the input assembly simple-name literal -- LOUD whitelist (net48 has no such member/arity) [Reference Source mscorlib/system/reflection/assembly.cs:643]");
            case "GetEntryAssembly":
                if (count == 0)
                    return new ResolvedMethod(ResolvedMethod.LiteralMarker + asmName, 0, false, true, false,
                        Array.Empty<bool>(), false, ReturnTypeName: "System.Reflection.Assembly");
                throw new NotSupportedException(
                    $"Assembly::GetEntryAssembly with {count} parameter(s) not wired in p-refl2-gapmatrix -- the () overload folds to the input assembly simple-name literal -- LOUD whitelist (net48 has no such member/arity) [Reference Source mscorlib/system/reflection/assembly.cs:661]");
            default:
                // LOUD whitelist: every Assembly member not explicitly wired
                // above (loader/reflection ops needing a load context, file-system
                // probing, custom-attribute materialization, satellite resolution,
                // etc.) cannot be represented in the AOT synchronous-completion
                // model. A phantom generated-name call would never link.
                throw new NotSupportedException(
                    $"LOUD whitelist (no assembly load context / no file-system probing / " +
                    $"no custom-attribute materialization): {owner}::{name} -- " +
                    "the AOT synchronous-completion model cannot represent assembly loader/reflection ops " +
                    "[Reference Source mscorlib/system/reflection/assembly.cs]");
        }
    }

    //--------------------------------------------------------------------------
    // p-refl2-gapmatrix (C04/C07/C08): the AssemblyName VALUE (the assembly's
    // simple-name string). get_Name is identity (the VALUE IS the name); the
    // remaining AssemblyName members that have a runtime primitive map here.
    //--------------------------------------------------------------------------
    private static ResolvedMethod? TryMapAssemblyName(string owner, string name, byte[] ps, int count)
    {
        if (owner != "System.Reflection.AssemblyName") return null;
        switch (name)
        {
            case "get_Name":
                if (count == 0)
                    return new ResolvedMethod(ResolvedMethod.IdentityMarker, 0, false, true, true,
                        Array.Empty<bool>(), true, ReturnTypeName: "System.String");
                throw new NotSupportedException(
                    $"AssemblyName::get_Name with {count} parameter(s) not wired in p-refl2-gapmatrix -- the () property is identity (the AssemblyName VALUE is the assembly simple-name string) -- LOUD whitelist (net48 has no such member/arity) [Reference Source mscorlib/system/reflection/assemblyname.cs:71]");
            case "get_FullName":
                if (count == 0)
                    return I("il2cpp::il2cpp_assemblyname_get_full_name", 0, true, true, true,
                        new[] { "" }, returnTypeName: "System.String");
                throw new NotSupportedException(
                    $"AssemblyName::get_FullName with {count} parameter(s) not wired in p-refl2-gapmatrix -- the () property maps to il2cpp_assemblyname_get_full_name -- LOUD whitelist (net48 has no such member/arity) [Reference Source mscorlib/system/reflection/assemblyname.cs:295]");
            default:
                throw new NotSupportedException(
                    $"LOUD whitelist (batch 167 sync-completion model has no AssemblyName surface): " +
                    $"System.Reflection.AssemblyName.{name} -- " +
                    "non-model-expressable owner, reject at transpile time [Reference Source mscorlib/system/reflection/assemblyname.cs]");
        }
    }
}
