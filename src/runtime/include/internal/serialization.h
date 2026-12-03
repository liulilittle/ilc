#pragma once
//------------------------------------------------------------------------------
// serialization.h -- the BCL serialization value/type carriers the transpiler
// must name when a signature mentions them (轮 130).
//
// WHY THIS EXISTS: `Exception.GetObjectData(SerializationInfo,
// StreamingContext)` lowers to an `initobj System.Runtime.Serialization.
// StreamingContext` for the `default(StreamingContext)` argument, and the
// emitter declares the local with `TypeCppName(fullName)` ->
// `System_Runtime_Serialization_StreamingContext`. Without a definition the
// generated C++ fails to compile ("not declared in this scope"). The runtime
// has NO serialization stack, so these are minimal carriers: the struct
// exists to satisfy the declaration, and the GetObjectData icall ignores both
// arguments (documented deviation -- net48 writes 12 entries).
//
// StreamingContext (net48 layout): a single int32 m_state plus an object
// m_additionalContext; the C++ carrier keeps the int32 and a reference slot so
// the size/shape is stable. SerializationInfo is a managed class (object
// header only) -- the probe never constructs it.
//------------------------------------------------------------------------------

#include "il2cpp_object.h"

#include <cstdint>

namespace il2cpp {

struct System_Runtime_Serialization_StreamingContext
{
    int32_t m_state;
    Il2CppObject* m_additionalContext;
};

struct System_Runtime_Serialization_SerializationInfo
{
    Il2CppObject obj;
};

} // namespace il2cpp
