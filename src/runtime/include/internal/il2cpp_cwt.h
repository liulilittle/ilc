#pragma once
//------------------------------------------------------------------------------
// il2cpp_cwt.h -- System.Runtime.CompilerServices.ConditionalWeakTable degraded
// N:M weak table (src/runtime/src/cwt.cpp).
//
// Real .NET CWT semantics:
//   * key   : weak  -- the table does NOT keep the key alive.
//   * value : strong WHILE the key is alive; collectible once the key dies.
//
// The ILC mark-sweep collector (il2cpp_gc.h) has NO dependent-handle table:
// its root set is static roots, root ranges, weak slots and finalizers only.
// Dependent rooting therefore uses the documented DEGRADED implementation:
//
//   * key   is stored in a registered WEAK slot  (il2cpp_gc_add_weak_ref).
//     When nothing else roots the key, the collector clears the slot at the
//     next collection -- the key dies exactly like .NET.
//   * value is stored in a STRONG slot whose whole array is registered ONCE
//     as a root range (il2cpp_gc_add_root_range). The root range keeps the
//     value alive while the entry is allocated.
//   * when an entry operation observes the key slot cleared (key died), the
//     value slot is cleared too -- the value becomes collectible at the
//     FOLLOWING collection.
//
// DOCUMENTED DEVIATION: in .NET the value is released by the SAME collection
// that reaps the key (the GC knows the dependency). Here the release happens
// on the next entry operation AFTER the key death, so a value whose key died
// but whose entry is never touched again stays alive until the table is
// dropped. Memory retention is the only cost; liveness is never under-reported
// (the value is never reclaimed early).
//
// Object pointers are stable (ILC mark-sweep is non-moving), so the CWT
// instance object pointer is used as the lookup key to associate a CWT
// instance with its table handle. Table and entry storage are flat bounded
// static arrays (constraint #12 -- no global-constructor allocation).
//
// Handle ABI: table handle = instance-index + 1 (non-zero). Invalid/zero
// handles are handled defensively (reads return false, writes are no-ops).
//------------------------------------------------------------------------------

#include "il2cpp_object.h"

#include <cstdint>

namespace il2cpp { namespace runtime {

// Allocate a new CWT table and associate it with 'instance' (the CWT object).
// The association is stored internally; later entry ops take 'instance' as the
// receiver to find its table. Returns void (the handle never escapes to
// managed code -- it lives in the internal instance->table map).
void icall_cwt_alloc(Il2CppObject* instance);

// Add key->value to 'instance''s table. Returns true on success, false when
// the key is already present (.NET throws ArgumentException in that case).
bool icall_cwt_add(Il2CppObject* instance, Il2CppObject* key, Il2CppObject* value);

// TryGetValue: returns true if 'key' is present in 'instance''s table and
// writes the value through *outValue; false otherwise.
bool icall_cwt_try_get_value(Il2CppObject* instance, Il2CppObject* key,
    Il2CppObject** outValue);

// Remove 'key' from 'instance''s table. Returns true if removed, false if
// absent.
bool icall_cwt_remove(Il2CppObject* instance, Il2CppObject* key);

}} // namespace il2cpp::runtime
