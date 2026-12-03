//------------------------------------------------------------------------------
// reflect_base.cpp -- Activator.CreateInstance + Type.GetType icalls
// (see reflect_base.h for the contract; reflection-status-v2 R-REFL-07/08).
//
// Both icalls share one primitive: resolve the type NAME string through the
// typeinfo registry (il2cpp_typeinfo_lookup -- the same registry the
// Type.GetProperty/GetMethod/GetField queries use, typeinfo.cpp). The
// lookup key is the same ASCII-managed-string transcoding typeinfo.cpp
// uses for its string-ABI queries.
//
//   * create_instance: the hit's Il2CppTypeInfo::klass is the runtime
//     descriptor the transpiler emits per translated type -- the SAME
//     descriptor the generated code allocates through, so instantiation is
//     just il2cpp_object_new(klass) (zero-init + klass-stamp). A miss (or a
//     null klass) means no descriptor exists for the name in this build ->
//     MissingMethodException (.NET "cannot create this type" family).
//   * get_type: query-only -- the hit returns the INPUT string itself (the
//     simplified Type model: a Type VALUE is its full name string, no
//     allocation); a null name throws ArgumentNullException (net48
//     Type.GetType(null) contract, verified against v4.0.30319); every other
//     miss (malformed name, unregistered type) returns nullptr (Type.GetType's
//     "not found -> null" contract, no throw).
//
// ASSEMBLY-QUALIFIED NAME RESOLUTION (reflection mode C, plan section 3.4 / C3):
// the input name is NORMALIZED before the registry lookup -- net48 semantics
// (probe-verified against v4.0.30319):
//   * A top-level comma (depth 0, not inside '[' ']' generic brackets) splits
//     the string: the type name is everything BEFORE the comma; the assembly
//     qualifier -- which may itself contain further commas and be quoted,
//     e.g. "Ns.Type, Asm, Version=..., Culture=..., PublicKeyToken=..." -- is
//     DISCARDED. "Ns.Type, Assembly" -> "Ns.Type"; "System.Int32, mscorlib"
//     -> "System.Int32".
//   * Nested types keep their '+' separator (net48: "Outer+Inner" resolves,
//     "Outer.Inner" does NOT -- the dot form is a miss, not a conversion).
//   * Leading spaces before the type name are skipped (" System.Int32"
//     resolves); trailing whitespace is NOT trimmed ("System.Int32 " and
//     "System.Int32 , mscorlib" both miss) -- matching net48's strictness.
//   * Generic arity ("List`1") is preserved verbatim.
// After normalization the lookup checks the typeinfo registry FIRST (user-
// assembly types), then falls back to the builtin class registry
// (il2cpp_class_by_name) so BCL types resolve exactly like net48's mscorlib
// lookup (gettype_bcl: Type.GetType("System.Int32") is non-null).
//------------------------------------------------------------------------------

#include "reflect_base.h"

#include "typeinfo.h"          // il2cpp_typeinfo_lookup / Il2CppTypeInfo
#include "il2cpp_com.h"        // C1: the COMCLSID: Type sentinel + RCW creation
#include "il2cpp_runtime.h"    // il2cpp_object_new
#include "il2cpp_exception_ext.h" // il2cpp_throw_argument_null_exception / _new
#include "il2cpp_string.h"        // il2cpp_string_new_from_cs (canonical Type name)

#include <cstring>

namespace il2cpp {

namespace {

//------------------------------------------------------------------------------
// AsciiFromManagedString -- UTF-16 managed string -> ASCII C-string buffer.
//
// DUPLICATE NOTE: typeinfo.cpp:199 carries the identical helper for its
// string-ABI queries. Both translation units need it TU-locally; promoting
// it to a shared header is out of this task's scope (typeinfo.h is the
// ownership boundary), so the copy is kept byte-identical on purpose.
//
// Type names are ASCII by project convention (generated code is pure
// ASCII); a null / over-long / non-ASCII input returns false ("not found"
// semantics -- never a mis-compared name).
//------------------------------------------------------------------------------
constexpr int kNameBufferSize = 256;

bool AsciiFromManagedString(Il2CppObject* name, char (&buf)[kNameBufferSize])
{
    if (name == nullptr)
    {
        return false;
    }
    auto s = reinterpret_cast<Il2CppString*>(name);
    if (s->length < 0 || s->length >= kNameBufferSize)
    {
        return false;
    }
    for (int32_t i = 0; i < s->length; ++i)
    {
        if (s->chars[i] > 0x7F)
        {
            return false; // non-ASCII: out of the project convention
        }
        buf[i] = static_cast<char>(s->chars[i]);
    }
    buf[s->length] = '\0';
    return true;
}

// MissingMethodException type-name chain (il2cpp_exception.h carrier
// format): the type repeats as the first walk segment (the catch matcher
// walks the chain AFTER the first comma), followed by the .NET base chain
// (MissingMethodException : MissingMemberException : MemberAccessException
// : SystemException : Exception).
constexpr const char* kMissingMethodChain =
    "System.MissingMethodException,System.MissingMethodException,"
    "System.MissingMemberException,System.MemberAccessException,"
    "System.SystemException,System.Exception";

// TypeLoadException type-name chain (il2cpp_exception.h carrier format): the
// type repeats as the first walk segment, followed by the .NET base chain
// (TypeLoadException : SystemException : Exception). Thrown by
// Type.GetType(string, throwOnError: true) on a well-formed but unregistered
// type name.
constexpr const char* kTypeLoadChain =
    "System.TypeLoadException,System.TypeLoadException,"
    "System.SystemException,System.Exception";

} // namespace

//------------------------------------------------------------------------------
// NormalizeTypeName -- map a Type.GetType / Activator.CreateInstance input
// string to the typeinfo registry key, following net48 assembly-qualified-
// name semantics (probe-verified against v4.0.30319):
//   1. Strip the assembly qualifier: everything from the FIRST top-level
//      comma (bracket depth 0 -- commas inside '[' ']' generic-argument
//      brackets are ignored) onward is the assembly name and is dropped.
//      "Ns.Type, Assembly" -> "Ns.Type";
//      "System.Int32, mscorlib, Version=4.0.0.0, Culture=neutral, ..." ->
//      "System.Int32". The ASSEMBLY part (after skipping leading whitespace)
//      must be non-empty, else the whole name is invalid (net48:
//      "System.Int32," / "System.Int32,,," -> null).
//   2. Skip leading spaces of the type name (net48: " System.Int32"
//      resolves); trailing whitespace is PRESERVED ("System.Int32 " does
//      NOT resolve) -- the desktop parser drops whitespace preceding an
//      identifier but keeps whitespace ending one.
//   3. Nested types keep their '+' separator (net48: "Outer+Inner"
//      resolves; "Outer.Inner" does NOT -- the dot form is never a
//      translation of '+').
//   4. Quoted assembly names ("Ns.Type, \"Asm, v1\"") are accepted: the
//      quotes live in the dropped assembly part, so the type-name part is
//      unaffected.
//   5. Generic arity ("List`1") is preserved verbatim (the registry key
//      carries the arity suffix exactly as emitted).
// Returns the length of the normalized key (written NUL-terminated into
// 'key'), or 0 when the input has no usable type-name part (-> "not
// found"). A key of length kNameBufferSize-1 or more is rejected (over-long
// normalized name escapes to "not found", matching the transcoding rule).
//------------------------------------------------------------------------------
int NormalizeTypeName(const char* name, char (&key)[kNameBufferSize])
{
    int depth = 0;
    int i = 0;
    // Skip leading spaces (net48 SkipWhiteSpace drops whitespace preceding
    // an identifier; tabs are NOT treated as whitespace by this parser --
    // "System.Int32\t,\tmscorlib" misses, probe-verified).
    while (name[i] == ' ')
    {
        ++i;
    }
    const int start = i;
    int end = -1; // index of the first top-level comma, or -1 if none
    for (; name[i] != '\0'; ++i)
    {
        const char c = name[i];
        if (c == '[')
        {
            ++depth;
        }
        else if (c == ']' && depth > 0)
        {
            --depth;
        }
        else if (c == ',' && depth == 0)
        {
            end = i;
            break;
        }
    }
    const int typeLen = (end < 0 ? i : end) - start;
    if (typeLen <= 0 || typeLen >= kNameBufferSize)
    {
        return 0; // empty or over-long type-name part
    }
    if (end >= 0)
    {
        // The assembly part must be non-empty after skipping leading spaces
        // (net48: "System.Int32," / "System.Int32,,," / "System.Int32, " ->
        // null, probe-verified).
        int a = end + 1;
        while (name[a] == ' ')
        {
            ++a;
        }
        if (name[a] == '\0' || name[a] == ',')
        {
            return 0;
        }
    }
    std::memcpy(key, name + start, static_cast<size_t>(typeLen));
    key[typeLen] = '\0';
    return typeLen;
}

//------------------------------------------------------------------------------
// il2cpp_activator_create_instance -- Activator.CreateInstance(string).
//
//   null typeName  -> ArgumentNullException (.NET: CreateInstance(null)
//                     throws ArgumentNullException "type").
//   not registered / klass == nullptr / non-ASCII or over-long name ->
//                     MissingMethodException (no descriptor for the name
//                     in this build -- nothing to instantiate; malformed
//                     names escape to "not found", per the transcoding
//                     convention in typeinfo.cpp).
//   registered     -> il2cpp_object_new(klass): a fresh zero-initialized
//                     instance stamped with the descriptor (the standard
//                     generated-code allocation path; the caller then runs
//                     the .ctor through normal generated-code dispatch).
//------------------------------------------------------------------------------
Il2CppObject* il2cpp_activator_create_instance(Il2CppObject* typeName)
{
    if (typeName == nullptr)
    {
        il2cpp_throw_argument_null_exception("type");
    }
    char nameBuf[kNameBufferSize];
    if (!AsciiFromManagedString(typeName, nameBuf))
    {
        il2cpp_throw_new(kMissingMethodChain,
            "Cannot create an instance of the specified type: the type is not "
            "part of this AOT build (not registered in the typeinfo registry).");
    }
    char keyBuf[kNameBufferSize];
    if (NormalizeTypeName(nameBuf, keyBuf) <= 0)
    {
        il2cpp_throw_new(kMissingMethodChain,
            "Cannot create an instance of the specified type: the type is not "
            "part of this AOT build (not registered in the typeinfo registry).");
    }
    const Il2CppTypeInfo* info = il2cpp_typeinfo_lookup(keyBuf);
    // net48: System.String has no parameterless constructor -- must THROW,
    // never fall through to the primitive-box fallback (which would box a
    // zero-length string and succeed).
    if (std::strcmp(keyBuf, "System.String") == 0)
    {
        il2cpp_throw_new(kMissingMethodChain,
            "Cannot create an instance of System.String: no parameterless "
            "constructor is defined (net48 raises MissingMethodException).");
    }
    if (info != nullptr && info->klass != nullptr)
    {
        Il2CppObject* obj = il2cpp_object_new(const_cast<Il2CppClass*>(info->klass));
        {
            for (int32_t i = 0; i < info->methodCount; ++i)
            {
                const Il2CppMethodInfo& mi = info->methods[i];
                if (mi.name != nullptr && std::strcmp(mi.name, ".ctor") == 0
                    && mi.paramCount == 0 && mi.fnPtr != nullptr)
                {
                    reinterpret_cast<void (*)(Il2CppObject*)>(mi.fnPtr)(obj);
                    return obj;
                }
            }
        }
        il2cpp_throw_new(kMissingMethodChain,
            "Cannot create an instance of the specified type: no parameterless "
            "constructor is defined (net48 raises MissingMethodException).");
    }
    // raudit2: BCL primitive fallback -- net48 CreateInstance(typeof(int)) is
    // the BOXED default (0), not an exception. The primitive box classes are
    // registered in the builtin class registry (il2cpp_class_by_name), and a
    // zero-initialized box instance is exactly the default value.
    // C1 (A1): a COM Type VALUE ("COMCLSID:" + 32 hex CLSID) has no translated
    // descriptor -- net48 Activator.CreateInstance on a COM Type CoCreateInstance's
    // it into an RCW. The sentinel branch MUST be before the primitive-box
    // fallback (a sentinel name is never a box class; the runtime icall
    // validates the prefix/length again and throws ArgumentException on a
    // malformed sentinel -- LOUD, never a silent miss).
    if (std::strncmp(keyBuf, il2cpp::runtime::kComClsidPrefix, 9) == 0)
    {
        return il2cpp::runtime::icall_com_create_instance_from_com_type(typeName);
    }
    static const char* const kPrimitiveBoxNames[] = {
        "System.Boolean", "System.Byte", "System.SByte", "System.Char",
        "System.Int16", "System.UInt16", "System.Int32", "System.UInt32",
        "System.Int64", "System.UInt64", "System.Single", "System.Double",
        "System.Decimal",
        // NOTE: System.String is NOT here -- net48 throws MissingMethodException
        // because string has no parameterless constructor. It must fall
        // through to the final throw below.
    };
    for (size_t bi = 0; bi < sizeof(kPrimitiveBoxNames) / sizeof(kPrimitiveBoxNames[0]); ++bi)
    {
        if (std::strcmp(keyBuf, kPrimitiveBoxNames[bi]) == 0)
        {
            Il2CppClass* boxClass = il2cpp_class_by_name(keyBuf);
            if (boxClass != nullptr)
            {
                return il2cpp_object_new(boxClass);
            }
        }
    }
    il2cpp_throw_new(kMissingMethodChain,
        "Cannot create an instance of the specified type: the type is not "
        "part of this AOT build (not registered in the typeinfo registry).");
}

//------------------------------------------------------------------------------
// il2cpp_activator_create_instance_args -- Activator.CreateInstance(Type,
// object[] args) (p-refl2-gapmatrix C02).
//
//   null typeName  -> ArgumentNullException (.NET: CreateInstance(null)
//                     throws ArgumentNullException "type").
//   not registered / klass == nullptr / non-ASCII or over-long name ->
//                     MissingMethodException (no descriptor for the name in
//                     this build -- nothing to instantiate).
//   registered     -> resolve the ctor by the ARGS LENGTH (net48's overload
//                     runs the matching ctor with the supplied args), allocate
//                     the instance and dispatch the ctor through
//                     il2cpp_methodinfo_invoke (the instance-'this' path).
//                     No ctor of that arity -> MissingMethodException.
//------------------------------------------------------------------------------
Il2CppObject* il2cpp_activator_create_instance_args(Il2CppObject* typeName, Il2CppArray* args)
{
    if (typeName == nullptr)
    {
        il2cpp_throw_argument_null_exception("type");
    }
    char nameBuf[kNameBufferSize];
    if (!AsciiFromManagedString(typeName, nameBuf))
    {
        il2cpp_throw_new(kMissingMethodChain,
            "Cannot create an instance of the specified type: the type is not "
            "part of this AOT build (not registered in the typeinfo registry).");
    }
    char keyBuf[kNameBufferSize];
    if (NormalizeTypeName(nameBuf, keyBuf) <= 0)
    {
        il2cpp_throw_new(kMissingMethodChain,
            "Cannot create an instance of the specified type: the type is not "
            "part of this AOT build (not registered in the typeinfo registry).");
    }
    const Il2CppTypeInfo* info = il2cpp_typeinfo_lookup(keyBuf);
    if (info == nullptr || info->klass == nullptr)
    {
        il2cpp_throw_new(kMissingMethodChain,
            "Cannot create an instance of the specified type: the type is not "
            "part of this AOT build (not registered in the typeinfo registry).");
    }
    const int32_t wantArity = args != nullptr ? args->length : 0;
    const Il2CppMethodInfo* ctor = nullptr;
    // Own table first (the most-derived ctor wins, net48's member lookup).
    for (const Il2CppTypeInfo* scan = info; scan != nullptr; scan = scan->baseType)
    {
        if (scan->methods == nullptr) continue;
        bool foundHere = false;
        for (int32_t i = 0; i < scan->methodCount; ++i)
        {
            const Il2CppMethodInfo& m = scan->methods[i];
            if (m.name != nullptr && std::strcmp(m.name, ".ctor") == 0
                && (m.flags & 4) != 0 && (m.flags & 1) != 0
                && m.paramCount == wantArity && m.fnPtr != nullptr)
            {
                ctor = &m;
                foundHere = true;
                break;
            }
        }
        if (foundHere) break;
    }
    if (ctor == nullptr)
    {
        il2cpp_throw_new(kMissingMethodChain,
            "Cannot create an instance of the specified type: no constructor "
            "matches the argument count (net48 raises MissingMethodException).");
    }
    Il2CppObject* instance = il2cpp_object_new(const_cast<Il2CppClass*>(info->klass));
    // Dispatch through il2cpp_methodinfo_invoke's instance-'this' path: the
    // ctor entry's fnPtr is the generated void(C* this, args...) ABI, identical
    // to a void instance method.
    Il2CppObject* ctorValue = reinterpret_cast<Il2CppObject*>(il2cpp_string_new_from_cs(".ctor"));
    (void)il2cpp_methodinfo_invoke(ctorValue, instance, args);
    return instance;
}

//------------------------------------------------------------------------------
// il2cpp_activator_create_instance_args_attrs -- Activator.CreateInstance(Type,
// object[] args, object[] activationAttributes) (REFL-ARITY). net48 ignores a
// null/EMPTY activationAttributes and throws NotSupportedException for a
// NON-EMPTY one (on a non-MBR type); the args path is identical to
// il2cpp_activator_create_instance_args.
//------------------------------------------------------------------------------
Il2CppObject* il2cpp_activator_create_instance_args_attrs(Il2CppObject* typeName, Il2CppArray* args,
                                                          Il2CppArray* activationAttributes)
{
    if (activationAttributes != nullptr && activationAttributes->length > 0)
    {
        il2cpp_throw_new("System.NotSupportedException,System.NotSupportedException,"
                         "System.SystemException,System.Exception",
                         "CreateInstance with activation attributes is not supported "
                         "(net48 throws NotSupportedException for a non-empty activationAttributes "
                         "on a non-MBR type).");
    }
    return il2cpp_activator_create_instance_args(typeName, args);
}

//------------------------------------------------------------------------------
// il2cpp_type_get_type -- Type.GetType(string).
//
//   null   -> ArgumentNullException (paramName "typeName"; net48
//             Type.GetType(null) verified against v4.0.30319). This is the
//             ONE throwing case of the query -- the project's defensive
//             query icalls return null for null inputs, but get_type mirrors
//             a PUBLIC .NET API whose null contract throws, so it aligns
//             with .NET instead (the same choice create_instance already
//             makes).
//   malformed / not registered -> nullptr (.NET "not found -> null", no
//   throw -- including "" (net48: null, verified), over-long and non-ASCII
//   names escaping to "not found" per the transcoding convention).
//   Registered -> the INPUT name string itself (identity, no allocation --
//   the simplified Type model's Type VALUE representation). Resolution order:
//   the normalized type name is looked up in the typeinfo registry FIRST
//   (user-assembly types); a miss falls back to the builtin class registry
//   (il2cpp_class_by_name) so BCL types resolve exactly like net48's mscorlib
//   lookup (gettype_bcl: Type.GetType("System.Int32") is non-null). The hit
//   still returns the INPUT string (identity -- the normalized key is only
//   the lookup key, the Type VALUE is the caller's name).
//------------------------------------------------------------------------------
Il2CppObject* il2cpp_type_get_type(Il2CppObject* typeName)
{
    if (typeName == nullptr)
    {
        il2cpp_throw_argument_null_exception("typeName");
    }
    char nameBuf[kNameBufferSize];
    if (!AsciiFromManagedString(typeName, nameBuf))
    {
        return nullptr;
    }
    // raudit3/reflect2: net48 parses "Name, Assembly[, ...]" -- the assembly
    // qualifier is stripped and FullName reports the canonical name.
    // NormalizeTypeName is the ONE parser shared with Activator.CreateInstance:
    // it skips leading spaces, rejects an EMPTY assembly part
    // ("System.Int32," -> null, net48 probe-pinned), and returns the canonical
    // type-name key. The previous detached-canonical extraction skipped that
    // assembly validation (reflect2 gt_emptyasm: type wrongly resolved).
    char keyBuf[kNameBufferSize];
    if (NormalizeTypeName(nameBuf, keyBuf) <= 0)
    {
        return nullptr;
    }
    if (il2cpp_typeinfo_lookup(keyBuf) != nullptr)
    {
        // user-assembly type: registry hit; the Type VALUE is the CANONICAL
        // name string (allocate when the qualifier was stripped).
        return std::strcmp(keyBuf, nameBuf) == 0
            ? typeName
            : reinterpret_cast<Il2CppObject*>(il2cpp_string_new_from_cs(keyBuf));
    }
    // BCL fallback: the builtin descriptor registry (il2cpp_class_by_name)
    // resolves System.Int32 / System.String / ... even though those types
    // have no typeinfo table in this build (gettype_bcl contract).
    il2cpp_ensure_builtin_system_classes();
    if (il2cpp_class_by_name(keyBuf) != nullptr)
    {
        return std::strcmp(keyBuf, nameBuf) == 0
            ? typeName
            : reinterpret_cast<Il2CppObject*>(il2cpp_string_new_from_cs(keyBuf));
    }
    return nullptr;
}

//------------------------------------------------------------------------------
// il2cpp_type_get_type_ex -- Type.GetType(string, bool throwOnError[, bool
// ignoreCase]) (RF-REFL).
//
//   The 2/3-argument overloads share the 1-argument query's normalization +
//   registry resolution (user-assembly typeinfo first, builtin class registry
//   fallback). Two extensions:
//     * throwOnError != 0 -- a WELL-FORMED but unregistered name throws
//       TypeLoadException instead of returning nullptr (net48 contract).
//     * ignoreCase != 0 -- the registry key comparison folds ASCII case
//       (net48's ignoreCase semantics; type names are ASCII by convention).
//   Exception contract: a null typeName throws ArgumentNullException
//   regardless of throwOnError (net48); a malformed name (no usable type-name
//   part after normalization) stays the "not found" nullptr contract.
//   ReturnTypeName "System.Type" keeps the Type-domain folds (.Name/.Equals/
//   GetTypeCode/...) resolving on the result.
//------------------------------------------------------------------------------
Il2CppObject* il2cpp_type_get_type_ex(Il2CppObject* typeName, int32_t throwOnError,
                                      int32_t ignoreCase)
{
    if (typeName == nullptr)
    {
        il2cpp_throw_argument_null_exception("typeName");
    }
    char nameBuf[kNameBufferSize];
    if (!AsciiFromManagedString(typeName, nameBuf))
    {
        return nullptr;
    }
    char keyBuf[kNameBufferSize];
    if (NormalizeTypeName(nameBuf, keyBuf) <= 0)
    {
        return nullptr;
    }
    const Il2CppTypeInfo* info = ignoreCase != 0
        ? il2cpp_typeinfo_lookup_ignore_case(keyBuf)
        : il2cpp_typeinfo_lookup(keyBuf);
    if (info != nullptr)
    {
        return std::strcmp(keyBuf, nameBuf) == 0
            ? typeName
            : reinterpret_cast<Il2CppObject*>(il2cpp_string_new_from_cs(keyBuf));
    }
    il2cpp_ensure_builtin_system_classes();
    Il2CppClass* klass = ignoreCase != 0
        ? il2cpp_class_by_name_ignore_case(keyBuf)
        : il2cpp_class_by_name(keyBuf);
    if (klass != nullptr)
    {
        return std::strcmp(keyBuf, nameBuf) == 0
            ? typeName
            : reinterpret_cast<Il2CppObject*>(il2cpp_string_new_from_cs(keyBuf));
    }
    if (throwOnError != 0)
    {
        il2cpp_throw_new(kTypeLoadChain,
            "Could not load type from the given type name (the type is not "
            "part of this AOT build).");
    }
    return nullptr;
}

} // namespace il2cpp
