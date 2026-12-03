#pragma once
//------------------------------------------------------------------------------
// safehandle.h -- System.Runtime.InteropServices.SafeHandle minimal reference
// counting (src/runtime/src/safehandle.cpp).
//
// The runtime has NO SafeHandle object model (no class descriptor, no
// allocation path -- a SafeHandle cannot be constructed end-to-end in ILC), so
// these icalls implement the MINIMAL .NET Framework 4.8 reference-counting
// semantics in a flat side table keyed by the receiver object address:
//
//   state entry : { object address, refCount, closed }
//   implicit construction reference: the FIRST touch of an object creates the
//     entry with refCount = 1 (net48's SafeHandle ctor starts at RefCountOne).
//
//   icall_safehandle_dangerous_add_ref(self, success):
//     * closed handle -> ObjectDisposedException BEFORE success is written
//                        (the caller's `success` slot stays false)
//     * else          -> refCount++, *success = true
//   icall_safehandle_dangerous_release(self):
//     * refCount == 0 -> ObjectDisposedException (unbalanced release)
//     * refCount--; zero -> handle released: entry marked closed and kept as a
//                           tombstone (a further release throws)
//   icall_safehandle_set_handle_as_invalid(self):
//     * marks the entry closed (idempotent); the ref count is NOT changed
//       (net48: SetHandleAsInvalid only sets the closed bit)
//
// DOCUMENTED DEVIATION: net48's zero-refcount "release" calls the subclass's
// ReleaseHandle() override to close the OS handle. ILC has no SafeHandle
// subclass model, so the release only transitions the state to closed -- the
// actual handle-close is outside the model (loud in MethodMap.SafeHandle.cs).
//
// THREAD MODEL: the table is unsynchronized, matching the other flat runtime
// side tables (pinvokeext callbacks) -- the generated-code model is
// single-threaded per process.
//------------------------------------------------------------------------------

#include "il2cpp_object.h"

#include <cstdint>

namespace il2cpp { namespace runtime {

// DangerousAddRef(ref bool success): increment the reference count; on a
// closed handle throw ObjectDisposedException. On success *success = true.
void icall_safehandle_dangerous_add_ref(Il2CppObject* self, int32_t* success);

// DangerousRelease(): decrement the reference count; an unbalanced release
// (ref count already zero) throws ObjectDisposedException. A zero ref count
// marks the handle released (closed).
void icall_safehandle_dangerous_release(Il2CppObject* self);

// SetHandleAsInvalid(): mark the handle closed without releasing (the ref
// count is unchanged); idempotent.
void icall_safehandle_set_handle_as_invalid(Il2CppObject* self);

// icall_safehandle_create(): allocate a fresh SafeHandle object (refCount=1,
// closed=false). Used by FileStream.get_SafeFileHandle -- the minimal model
// wraps the stream handle registry index in a SafeHandle side-table entry.
Il2CppObject* icall_safehandle_create();

// icall_safehandle_create_invalid(): allocate a SafeHandle already marked
// closed (for closed/null streams).
Il2CppObject* icall_safehandle_create_invalid();

// icall_safehandle_dangerous_is_closed(self): 1 if the handle entry is closed.
int32_t icall_safehandle_dangerous_is_closed(Il2CppObject* self);

// icall_safehandle_dangerous_is_invalid(self): 1 when the handle is closed AND
// its stored native handle value is the invalid sentinel (-1). The side table
// has no per-handle storage (the minimal model carries refCount + closed only),
// so this returns the CLOSED bit as the conservative net48 answer -- a closed
// handle reads IsInvalid = true; an open handle with no OS value read false.
int32_t icall_safehandle_dangerous_is_invalid(Il2CppObject* self);

// icall_safehandle_close(self): mark the handle closed (idempotent), the same
// state transition as DangerousRelease reaching zero refs / SetHandleAsInvalid.
void icall_safehandle_close(Il2CppObject* self);

}} // namespace il2cpp::runtime
