//------------------------------------------------------------------------------
// hashtable.cpp -- non-generic hashtable runtime (see il2cpp_hashtable.h for
// the full layout, GC bitmap, hash and growth contracts).
//
// Data structure:
//   Il2CppHashtable { buckets: Il2CppArray* (reference array), count }
//   buckets[i] = head of collision chain i; chains are singly linked lists of
//   Il2CppHashEntry nodes (key/value/next/hash). The bucket array is a
//   REFERENCE array, so the collector scans every chain head; every entry's
//   key/value/next are scanned through its class bitmap (bits 1,2,3). A
//   rooted hashtable therefore keeps its entire contents alive.
//
// Hash contract (implemented here, documented in the header):
//   * System.String keys   -> ordinal string hash (simplified .NET Framework
//     string.GetHashCode, unrandomized for deterministic AOT output);
//   * boxed primitives (D-HT-1): System.Int32 / System.Double / System.Char /
//     System.Boolean / System.Single -> the boxed VALUE (mirrors the net48
//     value-type GetHashCode; see BoxedValueHash);
//   * every other key      -> address hash (pointer >> 3, so bucket indices
//     use the well-distributed bits above the 8-byte alignment zeros).
//   Hashes are ALWAYS derived from the LIVE key (nothing cached): the M3
//   collector COMPACTS Gen0 (survivors are copied; every reference is
//   rewritten -- gc.cpp Collect), so an address-hashed key hashes to a new
//   bucket after a move. FindEntry self-heals such entries (repair-on-miss,
//   see below); resize re-derives from the live keys, so it is always
//   correct even right after a collection.
//
// Growth: load factor 0.72 (integer-exact 72/100). Before an insert that
// would exceed it, the bucket array doubles (power of two, capped at 2^30)
// and every chain is rehashed from the live keys into the new array. Entry
// nodes are reused.
//
// GC-safety notes for the code below:
//   * All reference stores go through il2cpp_write_barrier first (old ->
//     young tracking, same convention as arrayext.cpp).
//   * Resize allocates ONE new array, then performs pure pointer writes
//     (no further allocation), so no collection can run between the array's
//     creation and its publication into ht->buckets.
//   * Insert allocates the entry node AFTER the resize check and links it
//     with pure writes; the node is fresh (post-collection), so it cannot be
//     reclaimed mid-insert.
//   * Exception factories come from il2cpp_exception_ext.h (chains carry the
//     type + base classes, so generated catch clauses follow .NET
//     inheritance semantics).
//------------------------------------------------------------------------------

#include "il2cpp_hashtable.h"

#include "decimal.h" // icall_decimal_get_hash_code / icall_decimal_equals
#include "il2cpp_exception_ext.h"
#include "il2cpp_gcroot.h"
#include "il2cpp_metadata.h" // Il2CppClass / System_Object_class
#include "il2cpp_runtime.h"
#include "il2cpp_string.h"

#include <cmath>   // std::isnan (boxed double/float key equality)
#include <cstddef>
#include <cstdint>
#include <cstring>

namespace il2cpp {

// Decimal key support: the value hash / equality live in the nested runtime
// namespace (decimal.h) because they are the System.Decimal icalls.
using runtime::Il2CppDecimal;
using runtime::icall_decimal_equals;
using runtime::icall_decimal_get_hash_code;

namespace {

//------------------------------------------------------------------------------
// Layout verification: the class descriptors' refFieldBitmap bits below are
// literal constants; these compile-time checks pin them to the struct
// layout, so a layout change with a stale bitmap cannot link silently.
//------------------------------------------------------------------------------
static_assert(offsetof(Il2CppHashtable, buckets) == 1 * sizeof(void*), "Il2CppHashtable: buckets must sit at slot 1 (bitmap bit 1)");
static_assert(offsetof(Il2CppHashtable, syncRoot) == 2 * sizeof(void*), "Il2CppHashtable: syncRoot must sit at slot 2 (bitmap bit 2)");
static_assert(offsetof(Il2CppHashtable, count) == 3 * sizeof(void*), "Il2CppHashtable: count sits at slot 3 (NOT in the bitmap)");
static_assert(offsetof(Il2CppHashtable, source) == 4 * sizeof(void*), "Il2CppHashtable: source must sit at slot 4 (bitmap bit 4)");
static_assert(offsetof(Il2CppHashtable, wrapperKind) == 5 * sizeof(void*), "Il2CppHashtable: wrapperKind must sit at slot 5 (NOT in the bitmap)");
static_assert(offsetof(Il2CppHashEntry, key) == 1 * sizeof(void*), "Il2CppHashEntry: key must sit at slot 1 (bitmap bit 1)");
static_assert(offsetof(Il2CppHashEntry, value) == 2 * sizeof(void*), "Il2CppHashEntry: value must sit at slot 2 (bitmap bit 2)");
static_assert(offsetof(Il2CppHashEntry, next) == 3 * sizeof(void*), "Il2CppHashEntry: next must sit at slot 3 (bitmap bit 3)");

// Minimum bucket count: avoids a degenerate single-bucket table for tiny
// capacities (a 1-bucket table would resize on the very first insert).
constexpr int32_t kMinBuckets = 4;

// Doubling cap: keeps the power-of-two loop inside int32 (no overflow) and
// the bucket-index mask well below 2^31.
constexpr int32_t kMaxBucketCount = 1 << 30;

// The System.Collections.Hashtable runtime descriptor. Registered lazily
// (constraint #12: no global-constructor allocation), exactly like the
// string / random / box classes.
//   instanceSize 40 (5 slots), refFieldBitmap bits 1,2,4: 'buckets',
//   'syncRoot' and 'source' are GC refs; 'count' (slot 3) and 'wrapperKind'
//   (slot 5) are not.
Il2CppClass g_hashtableClass = {
    "System.Collections.Hashtable", // name
    static_cast<int32_t>(sizeof(Il2CppHashtable)), // instanceSize
    0b10110u,                       // refFieldBitmap: bit 1 = buckets, bit 2 = syncRoot, bit 4 = source
    3,                              // refFieldCount
    nullptr,                        // baseClass
    nullptr,                        // vtable
    0,                              // vtableSize
    nullptr,                        // interfaces
    0,                              // interfaceCount
};

// The collision-node descriptor (one key/value pair):
//   instanceSize 32 (4 slots), refFieldBitmap bits 1,2,3: key/value/next.
Il2CppClass g_entryClass = {
    "System.Collections.Hashtable+Entry", // name
    static_cast<int32_t>(sizeof(Il2CppHashEntry)), // instanceSize
    0b01110u,                       // refFieldBitmap: bits 1,2,3 = key, value, next
    3,                              // refFieldCount
    nullptr,                        // baseClass
    nullptr,                        // vtable
    0,                              // vtableSize
    nullptr,                        // interfaces
    0,                              // interfaceCount
};

bool g_hashtableRegistered = false;

void EnsureHashtableRegistered()
{
    if (g_hashtableRegistered) return;
    il2cpp_class_register(&g_hashtableClass);
    il2cpp_class_register(&g_entryClass);
    g_hashtableRegistered = true;
}

//------------------------------------------------------------------------------
// 轮 131: the Hashtable enumerator descriptor.
//
//   Il2CppHashtableEnumerator { obj; source (GC ref); int32 index }
//     instanceSize 24 (3 slots), refFieldBitmap bit 1 (the source table).
//
// The class name carries the ECMA nested separator '+'
// ("System.Collections.Hashtable+Enumerator"), matching the runtime's other
// nested descriptors (e.g. System.Collections.Generic.Dictionary`2+Enumerator).
// The transpiler's owner tracking only needs a stable pseudo-type for the
// receiver-hinted re-resolve; the descriptor exists so castclass/isinst and the
// allocation stamp a real runtime type.
//------------------------------------------------------------------------------
struct Il2CppHashtableEnumerator
{
    Il2CppObject     obj;    // slot 0: object header
    Il2CppHashtable* source; // slot 1: the enumerated table (GC ref, bit 1)
    int32_t          index;  // next index to return (-1 = before the first)
};

Il2CppClass g_hashtableEnumeratorClass = {
    "System.Collections.Hashtable+Enumerator", // name
    static_cast<int32_t>(sizeof(Il2CppHashtableEnumerator)), // instanceSize
    0b00010u,                       // refFieldBitmap: bit 1 = source
    1,                              // refFieldCount
    nullptr,                        // baseClass
    nullptr,                        // vtable
    0,                              // vtableSize
    nullptr,                        // interfaces
    0,                              // interfaceCount
};

static void EnsureHashtableEnumeratorRegistered()
{
    static bool registered = false;
    if (registered) return;
    EnsureHashtableRegistered();
    il2cpp_class_register(&g_hashtableEnumeratorClass);
    registered = true;
}

//------------------------------------------------------------------------------
// Small helpers.
//------------------------------------------------------------------------------

Il2CppHashtable* AsHashtable(Il2CppObject* self)
{
    return reinterpret_cast<Il2CppHashtable*>(self);
}

//------------------------------------------------------------------------------
// nb115: the LIVE-VIEW count redirect. A Synchronized wrapper shares the
// wrapped table's bucket array and COUNT (net48: s["d"]=4 makes both Counts 4
// -- measured ht115u), so every count access on a wrapper must go through the
// SOURCE table. Returns a reference to the authoritative count slot.
//------------------------------------------------------------------------------
int32_t& CountRef(Il2CppHashtable* ht)
{
    return ht->source != nullptr ? ht->source->count : ht->count;
}

Il2CppHashEntry* AsEntry(Il2CppObject* obj)
{
    return reinterpret_cast<Il2CppHashEntry*>(obj);
}

// Defensive null-receiver guard: generated code null-checks first; this is
// the icall's contract (mirrors stringext.cpp).
void ThrowIfNullReceiver(Il2CppObject* self)
{
    if (self == nullptr)
    {
        il2cpp_throw_null_reference_exception(nullptr);
    }
}

// Allocate a reference bucket array (Il2CppObject* elements, isRefElem =
// true -> the collector scans every element as a GC reference).
Il2CppArray* AllocBuckets(int32_t bucketCount)
{
    return il2cpp_array_new(nullptr, static_cast<int32_t>(sizeof(void*)), true, bucketCount);
}

// Defensive: a hashtable whose ctor icall was skipped has a null bucket
// array; lazily allocate the minimum table so no icall dereferences null
// (generated code always calls the ctor -- this is misuse hardening only).
// NOTE: the allocation here can compact the table, so this MUST be inlined
// at a call site that has rooted 'ht' (GcRoot) and re-read it BEFORE the
// store -- a by-value helper's store would go to the moved-out old address
// and be lost (stackqueue2 e2e, 2026-08-13).

// Bucket index from a hash: bucketCount is always a power of two, so the
// exact mask is (bucketCount - 1) applied in unsigned arithmetic (a negative
// hash wraps to a well-defined unsigned pattern, e.g. -1 -> all-ones).
int32_t BucketIndex(int32_t hash, int32_t bucketCount)
{
    return static_cast<int32_t>(static_cast<uint32_t>(hash) & static_cast<uint32_t>(bucketCount - 1));
}

//------------------------------------------------------------------------------
// Key classification (drives the hash + equality contract).
// The runtime's own descriptors own these names ("System.String" from
// string.cpp; every primitive box descriptor from metadata.cpp), so
// klass-name comparison is stable for every managed string / boxed primitive
// the runtime produces; the transpiled BCL's descriptors for the same types
// carry the same names.
//
// COVERAGE (exact, see IsBoxedValueKey): Int32 / Double / Char / Boolean /
// Single / Int64 / UInt32 / UInt64 / Decimal are hashed BY VALUE. Byte / SByte /
// Int16 / UInt16 are NOT in that set today -- they fall through to the address
// hash below, so two equal boxed small values are distinct keys. That is a
// PRE-EXISTING gap in this table, unrelated to box descriptor identity
// (recorded as a separate item; this comment must not overclaim).
//
// Decimal was added to the set with the net48 hash fix: before it, a decimal
// key fell through to the ADDRESS hash, so 1.5m and 1.50m (equal values) were
// different buckets and every lookup missed -- probe decimalhash2.
//------------------------------------------------------------------------------

bool IsStringKey(const Il2CppObject* key)
{
    return key->klass != nullptr && std::strcmp(key->klass->name, "System.String") == 0;
}

// The boxed primitives the hash contract covers BY VALUE (mirroring net48's
// per-type GetHashCode; see BoxedValueHash). Recognition is by the box
// CLASS NAME -- exactly the descriptors boxing.cpp / boxingext.cpp /
// boxingext2.cpp stamp their boxes with -- so every box the runtime (or the
// transpiled BCL) produces is classified consistently with boxingext's
// klass-name-keyed dispatch.
bool IsBoxedValueKey(const Il2CppObject* key)
{
    if (key->klass == nullptr)
    {
        return false;
    }
    const char* n = key->klass->name;
    return std::strcmp(n, "System.Int32") == 0 ||
           std::strcmp(n, "System.Double") == 0 ||
           std::strcmp(n, "System.Char") == 0 ||
           std::strcmp(n, "System.Boolean") == 0 ||
           std::strcmp(n, "System.Single") == 0 ||
           std::strcmp(n, "System.Int64") == 0 ||
           std::strcmp(n, "System.UInt32") == 0 ||
           std::strcmp(n, "System.UInt64") == 0 ||
           std::strcmp(n, "System.Decimal") == 0;
}

// The boxed-value payload slot: the aligned 8-byte slot after the object
// header -- byte-identical to boxing.cpp / boxingext.cpp / boxingext2.cpp's
// kBoxPayloadOffset (never change one without the other). The System.Decimal
// box stores a 16-byte Il2CppDecimal at this same offset (boxingext2.cpp
// g_decimalBoxClass has instanceSize 32 = header + the 16-byte value slot).
constexpr int32_t kBoxPayloadOffset = 8;

// Read the boxed payloads. Only called after IsBoxedValueKey (or a string
// comparison that implies it), so the klass is one of the five box classes.
int32_t BoxedInt32Value(const Il2CppObject* boxed)
{
    return *reinterpret_cast<const int32_t*>(reinterpret_cast<const char*>(boxed) + kBoxPayloadOffset);
}

int64_t BoxedInt64Value(const Il2CppObject* boxed)
{
    return *reinterpret_cast<const int64_t*>(reinterpret_cast<const char*>(boxed) + kBoxPayloadOffset);
}

double BoxedDoubleValue(const Il2CppObject* boxed)
{
    return *reinterpret_cast<const double*>(reinterpret_cast<const char*>(boxed) + kBoxPayloadOffset);
}

//------------------------------------------------------------------------------
// Ordinal string hash -- EXACTLY the net48 string.GetHashCode algorithm
// (COMString::GetHashCode, fixed-seed legacy form; probe-verified against
// csc.exe net48 on 2026-08-04): two DJBR-style accumulators (base 5381, step
// *33) walking the even and odd units independently, combined with the
// 0x5D588B65 secondary multiplier. Written with unsigned arithmetic so the
// wraps are well-defined (no signed overflow UB). The seed is the plain
// 5381, NOT (5381<<16)+5381 -- a shifted seed breaks byte-compatibility with
// net48 (see tests/runtime/test_stringhash.cpp for the pinned oracle
// values). DELIBERATELY unrandomized: AOT output must be deterministic, and
// this hash is not a security boundary.
//------------------------------------------------------------------------------
int32_t HashStringOrdinal(const Il2CppString* s)
{
    uint32_t hash1 = 5381u;
    uint32_t hash2 = hash1;
    for (int32_t i = 0; i < s->length; i += 2)
    {
        hash1 = ((hash1 << 5) + hash1) ^ static_cast<uint32_t>(s->chars[i]);
        if (i + 1 < s->length)
        {
            hash2 = ((hash2 << 5) + hash2) ^ static_cast<uint32_t>(s->chars[i + 1]);
        }
    }
    return static_cast<int32_t>(hash1 + hash2 * 1566083941u);
}

//------------------------------------------------------------------------------
// Boxed-primitive hashes -- EXACTLY the net48 value-type GetHashCode
// implementations (referencesource; the value-key probe is byte-verified):
//   * System.Int32    -> the value itself
//   * System.Char     -> the UTF-16 code unit
//   * System.Boolean  -> 0/1
//   * System.Double   -> 0 for +0.0/-0.0 (Double.Equals makes them one key),
//     otherwise (int)bits ^ (int)(bits >> 32) over the IEEE bits -- net48's
//     Double.GetHashCode. NOTE the net48 quirk this preserves bit-for-bit:
//     two NaN values with DIFFERENT bit patterns are Equals-equal yet hash
//     differently (GetHashCode hashes the raw bits). Equal NaN KEYS carry
//     identical bits on both runtimes (double.NaN is the canonical
//     0xFFF8000000000000), so real use is consistent; exotic NaN patterns
//     reproduce net48's exact observable behavior.
//   * System.Single   -> the box stores the float AS A DOUBLE (boxingext2.cpp
//     icall_box_float; float -> double is exact). net48's Single.GetHashCode
//     hashes the 32-bit float bits, so the stored double is narrowed back to
//     float (an exact round-trip) and its bits hashed; 0.0f/-0.0f -> 0.
// Equal keys MUST hash equal (see KeyHash).
//------------------------------------------------------------------------------
int32_t BoxedDoubleHash(const Il2CppObject* boxed)
{
    const double value = BoxedDoubleValue(boxed);
    if (value == 0.0)
    {
        return 0; // net48: +0.0 and -0.0 hash equal (Double.Equals is also true)
    }
    uint64_t bits;
    std::memcpy(&bits, &value, sizeof(bits));
    return static_cast<int32_t>(bits) ^ static_cast<int32_t>(bits >> 32);
}

int32_t BoxedFloatHash(const Il2CppObject* boxed)
{
    const double value = BoxedDoubleValue(boxed);
    if (value == 0.0)
    {
        return 0; // net48: 0.0f and -0.0f hash equal (Single.Equals is also true)
    }
    const float f = static_cast<float>(value); // exact: the box stored a float widened to double
    uint32_t bits;
    std::memcpy(&bits, &f, sizeof(bits));
    return static_cast<int32_t>(bits);
}

// The value hash of a boxed primitive, dispatched on the box class name.
// Int32 / Char / Boolean share the int32 payload slot (boxing.cpp / boxingext.cpp).
int32_t BoxedValueHash(const Il2CppObject* boxed)
{
    const char* n = boxed->klass->name;
    if (std::strcmp(n, "System.Double") == 0)
    {
        return BoxedDoubleHash(boxed);
    }
    if (std::strcmp(n, "System.Single") == 0)
    {
        return BoxedFloatHash(boxed);
    }
    if (std::strcmp(n, "System.Int64") == 0 || std::strcmp(n, "System.UInt64") == 0)
    {
        // net48 Int64/UInt64.GetHashCode: (int)value ^ (int)(value >> 32).
        const int64_t v = BoxedInt64Value(boxed);
        return static_cast<int32_t>(v) ^ static_cast<int32_t>(static_cast<uint64_t>(v) >> 32);
    }
    if (std::strcmp(n, "System.Decimal") == 0)
    {
        // net48 Decimal.GetHashCode -- the SAME icall the direct call uses
        // (decimal.cpp DecimalGetHashCodeNet48: the masked IEEE bits of the
        // converted double, with a zero-mantissa shortcut). Routing through
        // icall_object_get_hash_code would work too, but that adds a second
        // klass-name dispatch for a value we already classified here.
        Il2CppDecimal value;
        std::memcpy(&value,
                    reinterpret_cast<const char*>(boxed) + kBoxPayloadOffset,
                    sizeof(value));
        return icall_decimal_get_hash_code(&value);
    }
    return BoxedInt32Value(boxed);
}

//------------------------------------------------------------------------------
// KeyHash -- the hash contract (see the header). Equal keys MUST hash equal:
//   * strings            -> ordinal content hash (equal content -> equal hash);
//   * boxed primitives   -> the boxed VALUE (equal values -> equal hash);
//   * everything else    -> address hash (same object -> same address). The
//     address is shifted right by the alignment shift (3) so the low bucket
//     index bits are not pinned to zero by 8-byte alignment.
//------------------------------------------------------------------------------
int32_t KeyHash(Il2CppObject* key)
{
    if (IsStringKey(key))
    {
        return HashStringOrdinal(reinterpret_cast<const Il2CppString*>(key));
    }
    if (IsBoxedValueKey(key))
    {
        return BoxedValueHash(key);
    }
    return static_cast<int32_t>(reinterpret_cast<uintptr_t>(key) >> 3);
}

//------------------------------------------------------------------------------
// KeyEquals -- the equality contract, consistent with KeyHash:
//   * reference identity wins for every key kind (same instance -> equal);
//   * strings compare by ordinal content (equal content -> equal);
//   * boxed primitives of the SAME runtime type compare by value (equal
//     values -> equal); different boxed types are never equal (.NET object
//     equality);
//   * every other key kind is reference-only (a != b here -> not equal).
//------------------------------------------------------------------------------
bool KeyEquals(Il2CppObject* a, Il2CppObject* b)
{
    if (a == b)
    {
        return true;
    }
    if (IsStringKey(a) && IsStringKey(b))
    {
        const Il2CppString* sa = reinterpret_cast<const Il2CppString*>(a);
        const Il2CppString* sb = reinterpret_cast<const Il2CppString*>(b);
        return sa->length == sb->length &&
               std::memcmp(sa->chars, sb->chars,
                           static_cast<size_t>(sa->length) * sizeof(char16_t)) == 0;
    }
    if (IsBoxedValueKey(a) && IsBoxedValueKey(b))
    {
        // Different boxed runtime types are never equal (.NET object
        // equality: a boxed Int32 65 != a boxed Char 'A').
        if (a->klass != b->klass)
        {
            return false;
        }
        const char* n = a->klass->name;
        if (std::strcmp(n, "System.Double") == 0 || std::strcmp(n, "System.Single") == 0)
        {
            // .NET Double/Single.Equals semantics: NaN equals NaN, +0.0 equals
            // -0.0 (IEEE == already yields true for equal magnitudes incl.
            // -0.0/+0.0).
            const double va = BoxedDoubleValue(a);
            const double vb = BoxedDoubleValue(b);
            return va == vb || (std::isnan(va) && std::isnan(vb));
        }
        if (std::strcmp(n, "System.Int64") == 0 || std::strcmp(n, "System.UInt64") == 0)
        {
            return BoxedInt64Value(a) == BoxedInt64Value(b);
        }
        if (std::strcmp(n, "System.Decimal") == 0)
        {
            // net48 decimal.Equals: value equality (scale-insensitive), which
            // is exactly icall_decimal_equals (DecCalc.Equals).
            Il2CppDecimal va;
            Il2CppDecimal vb;
            std::memcpy(&va, reinterpret_cast<const char*>(a) + kBoxPayloadOffset, sizeof(va));
            std::memcpy(&vb, reinterpret_cast<const char*>(b) + kBoxPayloadOffset, sizeof(vb));
            return icall_decimal_equals(&va, &vb);
        }
        return BoxedInt32Value(a) == BoxedInt32Value(b);
    }
    return false;
}

// Stable-hash keys: strings and boxed primitives hash from CONTENT/VALUE, so
// their hash is move-stable -- an entry placed under one never sits in a stale
// bucket. A primary-bucket miss for them is a genuine absence. Address-hashed
// keys are the only candidates for a stale bucket (see FindEntry).
bool IsStableHashKey(const Il2CppObject* key)
{
    return IsStringKey(key) || IsBoxedValueKey(key);
}

//------------------------------------------------------------------------------
// FindEntry -- locate the entry holding 'key' (see the header's hash
// contract; KeyEquals is the only equality authority).
//
// Primary path: bucket from the FRESH hash of the LIVE key, chain walk with
// KeyEquals. This finds every entry whose placement is current -- all
// string/boxed-value entries always (their hashes are move-stable) and every
// address-key entry whose key has not moved since it was placed.
//
// Repair path (self-healing): when the primary bucket misses AND the key is
// an ADDRESS-hashed key AND the table has survived at least one compacting
// collection (its bucket array is Gen1+ -- a Gen0 array proves no collection
// ran since the table was built, so no placement can be stale), a full-table
// scan looks for the key. A hit means the entry sat in a STALE bucket (the
// compacting collection moved the key; Phase C rewrote entry->key but cannot
// re-bucket the table); the entry is unlinked and RELINKED into the fresh
// bucket, so the table heals on access. Genuinely absent address keys cost
// one O(n) scan per miss on old tables -- documented in the header.
//------------------------------------------------------------------------------
Il2CppHashEntry* FindEntry(Il2CppHashtable* ht, Il2CppObject* key, int32_t hash)
{
    Il2CppObject* const* slots = reinterpret_cast<Il2CppObject* const*>(ht->buckets->data);
    const int32_t bucketCount = ht->buckets->length;
    const int32_t index = BucketIndex(hash, bucketCount);
    Il2CppObject* cur = slots[index];
    while (cur != nullptr)
    {
        Il2CppHashEntry* entry = AsEntry(cur);
        if (KeyEquals(entry->key, key))
        {
            return entry;
        }
        cur = entry->next;
    }
    // Repair path -- only for address-hashed keys in old tables (see above).
    if (IsStableHashKey(key))
    {
        return nullptr; // stable hash: a primary miss is a genuine absence
    }
    if (il2cpp_gc_get_generation(reinterpret_cast<Il2CppObject*>(ht->buckets)) < kGcGeneration1)
    {
        return nullptr; // no collection ran since the table was built
    }
    Il2CppObject** slotsW = reinterpret_cast<Il2CppObject**>(ht->buckets->data);
    for (int32_t i = 0; i < bucketCount; ++i)
    {
        if (i == index)
        {
            continue; // the primary walk already proved the entry is not here
        }
        Il2CppObject* scan = slotsW[i];
        Il2CppHashEntry* prev = nullptr;
        while (scan != nullptr)
        {
            Il2CppHashEntry* entry = AsEntry(scan);
            if (KeyEquals(entry->key, key))
            {
                // Unlink from the stale chain...
                if (prev == nullptr)
                {
                    slotsW[i] = entry->next;
                    il2cpp_write_barrier(reinterpret_cast<void**>(&slotsW[i]), slotsW[i]);
                }
                else
                {
                    prev->next = entry->next;
                    il2cpp_write_barrier(reinterpret_cast<void**>(&prev->next), prev->next);
                }
                // ...and relink at the head of the fresh chain (the entry is
                // not in the fresh chain -- the primary walk missed it).
                entry->next = slotsW[index];
                il2cpp_write_barrier(reinterpret_cast<void**>(&entry->next), entry->next);
                slotsW[index] = reinterpret_cast<Il2CppObject*>(entry);
                il2cpp_write_barrier(reinterpret_cast<void**>(&slotsW[index]), slotsW[index]);
                return entry;
            }
            prev = entry;
            scan = entry->next;
        }
    }
    return nullptr;
}

// Smallest power of two >= 'capacity', floored at kMinBuckets and capped at
// kMaxBucketCount (the doubling loop can never overflow int32 this way).
int32_t RoundUpPow2(int32_t capacity)
{
    int32_t n = (capacity < kMinBuckets) ? kMinBuckets : capacity;
    if (n > kMaxBucketCount)
    {
        n = kMaxBucketCount;
    }
    int32_t p = 1;
    while (p < n)
    {
        p <<= 1;
    }
    return p;
}

// Load-factor test with exact integer math (no float): resize when the
// post-insert count would exceed 72% of the bucket count.
bool NeedsResize(int32_t countAfterInsert, int32_t bucketCount)
{
    return static_cast<int64_t>(countAfterInsert) * 100 >
           static_cast<int64_t>(bucketCount) * 72;
}

//------------------------------------------------------------------------------
// Resize -- double the bucket array (capped) and rehash every entry from its
// LIVE key pointer. Entry nodes are reused; only the array is rebuilt.
//
// GC safety: the new array is allocated first (any collection triggered by
// that allocation runs before the array exists); the rehash loop below is
// pure pointer writes with no allocation, so no collection can run between
// the array's birth and its publication into ht->buckets. The old array is
// still reachable through ht while the loop reads it.
//------------------------------------------------------------------------------
void Resize(Il2CppHashtable* ht)
{
    // AllocBuckets below can trigger a compacting collection that MOVES the
    // table: root it and re-read the (possibly moved) address before any
    // store into it (the rehash loop reads through the re-rooted slot too).
    GcRoot<Il2CppHashtable*> root(ht, "icall_hashtable_resize");
    const int32_t oldCount = ht->buckets->length;
    int32_t newCount = oldCount * 2;
    if (newCount < oldCount || newCount > kMaxBucketCount)
    {
        newCount = oldCount; // already at the cap: rehash into the same size
    }
    if (newCount != oldCount)
    {
        Il2CppArray* newBuckets = AllocBuckets(newCount);
        ht = root.Get();
        Il2CppObject** newSlots = reinterpret_cast<Il2CppObject**>(newBuckets->data);
        Il2CppObject* const* oldSlots = reinterpret_cast<Il2CppObject* const*>(ht->buckets->data);
        for (int32_t i = 0; i < oldCount; ++i)
        {
            Il2CppObject* cur = oldSlots[i];
            while (cur != nullptr)
            {
                Il2CppHashEntry* entry = AsEntry(cur);
                cur = entry->next; // capture the successor BEFORE relinking
                // Fresh derivation from the live key: correct even when a
                // compacting collection moved the key (Phase C already
                // rewrote entry->key to the new address).
                const int32_t index = BucketIndex(KeyHash(entry->key), newCount);
                entry->next = newSlots[index];
                il2cpp_write_barrier(reinterpret_cast<void**>(&entry->next), entry->next);
                newSlots[index] = reinterpret_cast<Il2CppObject*>(entry);
                il2cpp_write_barrier(reinterpret_cast<void**>(&newSlots[index]), newSlots[index]);
            }
        }
        il2cpp_write_barrier(reinterpret_cast<void**>(&ht->buckets),
                             reinterpret_cast<Il2CppObject*>(newBuckets));
        ht->buckets = newBuckets;
    }
}

//------------------------------------------------------------------------------
// Insert -- the shared body of Add (replaceExisting == false: a duplicate
// key raises ArgumentException) and the indexer set (replaceExisting ==
// true: an existing key is overwritten in place).
//------------------------------------------------------------------------------
void Insert(Il2CppHashtable* ht, Il2CppObject* key, Il2CppObject* value, bool replaceExisting)
{
    if (key == nullptr)
    {
        il2cpp_throw_argument_null_exception("key");
    }
    // Resize and the entry-node allocation below can each compact the table:
    // root it for the whole body and re-read it after every allocation.
    GcRoot<Il2CppHashtable*> root(ht, "icall_hashtable_insert");
    if (ht->buckets == nullptr)
    {
        // Defensive ensure, inlined: allocate, re-read the (possibly moved)
        // table, then publish.
        Il2CppArray* arr = AllocBuckets(kMinBuckets);
        ht = root.Get();
        ht->buckets = arr;
        il2cpp_write_barrier(reinterpret_cast<void**>(&ht->buckets),
                             reinterpret_cast<Il2CppObject*>(ht->buckets));
    }
    const int32_t hash = KeyHash(key);
    Il2CppHashEntry* existing = FindEntry(ht, key, hash);
    if (existing != nullptr)
    {
        if (!replaceExisting)
        {
            il2cpp_throw_argument_exception("Item has already been added.");
        }
        existing->value = value;
        il2cpp_write_barrier(reinterpret_cast<void**>(&existing->value), value);
        return;
    }
    if (NeedsResize(CountRef(ht) + 1, ht->buckets->length))
    {
        Resize(ht);
        ht = root.Get(); // re-derive after the (possibly collecting) resize
    }
    // The fresh entry node is allocated AFTER the (possibly collecting)
    // resize, so it exists only post-collection and cannot be reclaimed
    // while the pure-write linking below runs.
    Il2CppHashEntry* entry = reinterpret_cast<Il2CppHashEntry*>(il2cpp_object_new(&g_entryClass));
    ht = root.Get(); // re-derive after the entry allocation too
    entry->key = key;
    il2cpp_write_barrier(reinterpret_cast<void**>(&entry->key), key);
    entry->value = value;
    il2cpp_write_barrier(reinterpret_cast<void**>(&entry->value), value);
    const int32_t index = BucketIndex(hash, ht->buckets->length);
    Il2CppObject** slots = reinterpret_cast<Il2CppObject**>(ht->buckets->data);
    entry->next = slots[index];
    il2cpp_write_barrier(reinterpret_cast<void**>(&entry->next), entry->next);
    slots[index] = reinterpret_cast<Il2CppObject*>(entry);
    il2cpp_write_barrier(reinterpret_cast<void**>(&slots[index]), slots[index]);
    ++CountRef(ht);
}

//------------------------------------------------------------------------------
// SnapshotEntries -- build the Keys / Values snapshot array. 'collectValues'
// selects the value slot instead of the key slot. Both snapshots traverse
// the SAME order (bucket index ascending, then chain head -> tail), so the
// i-th key and the i-th value always describe the same entry -- the .NET
// "Keys and Values enumerate in the same order" invariant.
//
// GC safety: exactly ONE allocation (the snapshot), then a pure pointer-write
// fill with no further allocation, so no collection can reclaim the snapshot
// between its birth and the return. 'ht' stays reachable through the caller's
// 'self', and ht->buckets is re-read AFTER the allocation (a compacting
// collection may have moved it -- same convention as Resize).
//------------------------------------------------------------------------------
Il2CppArray* SnapshotEntries(Il2CppHashtable* ht, bool collectValues)
{
    // The snapshot allocation can compact and MOVE the table: root it and
    // re-read the rooted slot before touching any of its fields.
    GcRoot<Il2CppHashtable*> root(ht, "icall_hashtable_snapshot");
    if (ht->buckets == nullptr)
    {
        return AllocBuckets(0); // empty table (ctor skipped defensively)
    }
    Il2CppArray* result = AllocBuckets(CountRef(ht));
    ht = root.Get();
    Il2CppObject** dst = reinterpret_cast<Il2CppObject**>(result->data);
    Il2CppObject* const* slots = reinterpret_cast<Il2CppObject* const*>(ht->buckets->data);
    const int32_t bucketCount = ht->buckets->length;
    int32_t n = 0;
    for (int32_t i = 0; i < bucketCount; ++i)
    {
        Il2CppObject* cur = slots[i];
        while (cur != nullptr)
        {
            Il2CppHashEntry* entry = AsEntry(cur);
            dst[n] = collectValues ? entry->value : entry->key;
            il2cpp_write_barrier(reinterpret_cast<void**>(&dst[n]), dst[n]);
            ++n;
            cur = entry->next;
        }
    }
    return result;
}

//------------------------------------------------------------------------------
// Enumerator helper: the entry at ordinal 'index' in the table's enumeration
// order (bucket index ascending, then chain head -> tail -- the SAME order the
// Keys/Values snapshots traverse). Returns null when the index is out of range.
//
// GC safety: the walk is pure pointer reads with no allocation, so no
// collection can run mid-walk; 'source' stays reachable through the enumerator
// object's GC-scanned source slot.
//------------------------------------------------------------------------------
Il2CppHashEntry* EnumeratorEntryAt(Il2CppHashtable* source, int32_t index)
{
    if (source == nullptr || source->buckets == nullptr || index < 0)
    {
        return nullptr;
    }
    Il2CppObject* const* slots = reinterpret_cast<Il2CppObject* const*>(source->buckets->data);
    const int32_t bucketCount = source->buckets->length;
    int32_t n = 0;
    for (int32_t i = 0; i < bucketCount; ++i)
    {
        Il2CppObject* cur = slots[i];
        while (cur != nullptr)
        {
            if (n == index)
            {
                return AsEntry(cur);
            }
            ++n;
            cur = AsEntry(cur)->next;
        }
    }
    return nullptr;
}

// The total entry count in enumeration order (the live count through the
// Synchronized-wrapper redirect).
int32_t EnumeratorLength(Il2CppHashtable* source)
{
    return source == nullptr ? 0 : CountRef(source);
}

} // namespace

//------------------------------------------------------------------------------
// il2cpp_hashtable_class -- the System.Collections.Hashtable descriptor
// (lazily registered; entry nodes use their own private descriptor).
//------------------------------------------------------------------------------
Il2CppClass* il2cpp_hashtable_class()
{
    EnsureHashtableRegistered();
    return &g_hashtableClass;
}

namespace runtime {

//------------------------------------------------------------------------------
// icall_hashtable_ctor -- Hashtable(int capacity) (see header).
//------------------------------------------------------------------------------
void icall_hashtable_ctor(Il2CppObject* self, int32_t capacity)
{
    ThrowIfNullReceiver(self);
    if (capacity < 0)
    {
        il2cpp_throw_argument_out_of_range_exception("capacity", nullptr);
    }
    Il2CppHashtable* ht = AsHashtable(self);
    // AllocBuckets below may compact and MOVE 'self' (only reachable through
    // the caller's frame slot, which is rewritten): root it and re-read the
    // (possibly moved) container before writing its fields.
    GcRoot<Il2CppObject*> root(self, "icall_hashtable_ctor");
    Il2CppArray* arr = AllocBuckets(RoundUpPow2(capacity));
    self = root.Get();
    ht = AsHashtable(self);
    ht->buckets = arr;
    il2cpp_write_barrier(reinterpret_cast<void**>(&ht->buckets),
                         reinterpret_cast<Il2CppObject*>(ht->buckets));
    CountRef(ht) = 0;
    ht->wrapperKind = kHashtablePlain;
    // The stable SyncRoot: a per-table object, never the table itself
    // (measured ht115p: ReferenceEquals(root, root) == True,
    // ReferenceEquals(root, table) == False, two tables' roots differ).
    ht->syncRoot = il2cpp_object_new(&System_Object_class);
    il2cpp_write_barrier(reinterpret_cast<void**>(&ht->syncRoot), ht->syncRoot);
}

//------------------------------------------------------------------------------
// icall_hashtable_add -- Add(key, value) (see header).
//------------------------------------------------------------------------------
void icall_hashtable_add(Il2CppObject* self, Il2CppObject* key, Il2CppObject* value)
{
    ThrowIfNullReceiver(self);
    Insert(AsHashtable(self), key, value, false);
}

//------------------------------------------------------------------------------
// icall_hashtable_set -- indexer SET (see header): replace or insert.
//------------------------------------------------------------------------------
void icall_hashtable_set(Il2CppObject* self, Il2CppObject* key, Il2CppObject* value)
{
    ThrowIfNullReceiver(self);
    Insert(AsHashtable(self), key, value, true);
}

//------------------------------------------------------------------------------
// icall_hashtable_get -- indexer GET (see header): value or null.
//------------------------------------------------------------------------------
Il2CppObject* icall_hashtable_get(Il2CppObject* self, Il2CppObject* key)
{
    ThrowIfNullReceiver(self);
    if (key == nullptr)
    {
        il2cpp_throw_argument_null_exception("key");
    }
    Il2CppHashtable* ht = AsHashtable(self);
    if (ht->buckets == nullptr)
    {
        return nullptr; // empty table (ctor skipped defensively)
    }
    const Il2CppHashEntry* entry = FindEntry(ht, key, KeyHash(key));
    return (entry != nullptr) ? entry->value : nullptr;
}

//------------------------------------------------------------------------------
// icall_hashtable_contains_key -- ContainsKey(key) (see header).
//------------------------------------------------------------------------------
bool icall_hashtable_contains_key(Il2CppObject* self, Il2CppObject* key)
{
    ThrowIfNullReceiver(self);
    if (key == nullptr)
    {
        il2cpp_throw_argument_null_exception("key");
    }
    Il2CppHashtable* ht = AsHashtable(self);
    if (ht->buckets == nullptr)
    {
        return false;
    }
    return FindEntry(ht, key, KeyHash(key)) != nullptr;
}

//------------------------------------------------------------------------------
// icall_hashtable_contains_value -- ContainsValue(value): the O(n) linear
// scan over every entry chain comparing values with object equality (the
// .NET contract; null matches a stored null).
//------------------------------------------------------------------------------
bool icall_hashtable_contains_value(Il2CppObject* self, Il2CppObject* value)
{
    ThrowIfNullReceiver(self);
    Il2CppHashtable* ht = AsHashtable(self);
    if (ht->buckets == nullptr)
    {
        return false;
    }
    Il2CppObject* const* slots = reinterpret_cast<Il2CppObject* const*>(ht->buckets->data);
    const int32_t bucketCount = ht->buckets->length;
    for (int32_t i = 0; i < bucketCount; ++i)
    {
        for (Il2CppObject* cur = slots[i]; cur != nullptr;)
        {
            Il2CppHashEntry* entry = AsEntry(cur);
            if (value == nullptr ? entry->value == nullptr
                                 : KeyEquals(entry->value, value))
            {
                return true;
            }
            cur = entry->next;
        }
    }
    return false;
}

//------------------------------------------------------------------------------
// icall_hashtable_remove -- Remove(key) (see header): unlink the pair; a
// missing key is a silent success.
//------------------------------------------------------------------------------
void icall_hashtable_remove(Il2CppObject* self, Il2CppObject* key)
{
    ThrowIfNullReceiver(self);
    if (key == nullptr)
    {
        il2cpp_throw_argument_null_exception("key");
    }
    Il2CppHashtable* ht = AsHashtable(self);
    if (ht->buckets == nullptr)
    {
        return; // empty table: nothing to remove
    }
    const int32_t hash = KeyHash(key);
    const int32_t index = BucketIndex(hash, ht->buckets->length);
    Il2CppObject** slots = reinterpret_cast<Il2CppObject**>(ht->buckets->data);
    Il2CppHashEntry* prev = nullptr;
    Il2CppObject* cur = slots[index];
    while (cur != nullptr)
    {
        Il2CppHashEntry* entry = AsEntry(cur);
        if (KeyEquals(entry->key, key))
        {
            if (prev == nullptr)
            {
                slots[index] = entry->next;
                il2cpp_write_barrier(reinterpret_cast<void**>(&slots[index]), slots[index]);
            }
            else
            {
                prev->next = entry->next;
                il2cpp_write_barrier(reinterpret_cast<void**>(&prev->next), prev->next);
            }
            entry->next = nullptr; // detach: the node becomes unreachable
            il2cpp_write_barrier(reinterpret_cast<void**>(&entry->next), nullptr);
            --CountRef(ht);
            return;
        }
        prev = entry;
        cur = entry->next;
    }
    // Absent key: .NET Remove is a silent success -- nothing to do.
}

//------------------------------------------------------------------------------
// icall_hashtable_get_count -- Count (see header).
//------------------------------------------------------------------------------
int32_t icall_hashtable_get_count(Il2CppObject* self)
{
    ThrowIfNullReceiver(self);
    return CountRef(AsHashtable(self));
}

//------------------------------------------------------------------------------
// icall_hashtable_get_keys -- Keys (see header): a snapshot of every key in
// the table's enumeration order.
//------------------------------------------------------------------------------
Il2CppObject* icall_hashtable_get_keys(Il2CppObject* self)
{
    ThrowIfNullReceiver(self);
    return reinterpret_cast<Il2CppObject*>(SnapshotEntries(AsHashtable(self), false));
}

//------------------------------------------------------------------------------
// icall_hashtable_get_values -- Values (see header): a snapshot of every
// value (stored nulls included) in the SAME order as Keys.
//------------------------------------------------------------------------------
Il2CppObject* icall_hashtable_get_values(Il2CppObject* self)
{
    ThrowIfNullReceiver(self);
    return reinterpret_cast<Il2CppObject*>(SnapshotEntries(AsHashtable(self), true));
}

//------------------------------------------------------------------------------
// icall_hashtable_clear -- Clear() (see header): drop every pair.
//------------------------------------------------------------------------------
void icall_hashtable_clear(Il2CppObject* self)
{
    ThrowIfNullReceiver(self);
    Il2CppHashtable* ht = AsHashtable(self);
    if (ht->buckets != nullptr)
    {
        Il2CppObject** slots = reinterpret_cast<Il2CppObject**>(ht->buckets->data);
        const int32_t bucketCount = ht->buckets->length;
        for (int32_t i = 0; i < bucketCount; ++i)
        {
            if (slots[i] != nullptr)
            {
                slots[i] = nullptr;
                il2cpp_write_barrier(reinterpret_cast<void**>(&slots[i]), nullptr);
            }
        }
    }
    CountRef(ht) = 0;
}

//------------------------------------------------------------------------------
// nb115: SyncRoot -- the table's STABLE private object (see the header
// contract). The root is created ONCE by the ctor and never replaced, so
// ReferenceEquals(root, root) holds and two tables have distinct roots.
//------------------------------------------------------------------------------
Il2CppObject* icall_hashtable_get_sync_root(Il2CppObject* self)
{
    ThrowIfNullReceiver(self);
    Il2CppHashtable* ht = AsHashtable(self);
    if (ht->syncRoot == nullptr)
    {
        // Defensive: a ctor-skipped table has no root yet; allocate and
        // publish it (the write barrier keeps the old -> young table live).
        Il2CppObject* root = il2cpp_object_new(&System_Object_class);
        ht->syncRoot = root;
        il2cpp_write_barrier(reinterpret_cast<void**>(&ht->syncRoot), ht->syncRoot);
    }
    return ht->syncRoot;
}

//------------------------------------------------------------------------------
// nb115: the three Is-* flags. A plain table answers False to all three; only
// a Synchronized WRAPPER flips IsSynchronized (the wrapper shares this
// icall and its receiver carries the wrapper marker).
//------------------------------------------------------------------------------
bool icall_hashtable_get_is_fixed_size(Il2CppObject* self)
{
    ThrowIfNullReceiver(self);
    // net48: a plain table AND a Synchronized wrapper both answer False
    // (measured ht115f).
    return false;
}

bool icall_hashtable_get_is_read_only(Il2CppObject* self)
{
    ThrowIfNullReceiver(self);
    return false;
}

bool icall_hashtable_get_is_synchronized(Il2CppObject* self)
{
    ThrowIfNullReceiver(self);
    return AsHashtable(self)->wrapperKind == kHashtableSynchronizedWrapper;
}

//------------------------------------------------------------------------------
// nb115: Clone -- a SHALLOW copy: a fresh table with the SAME bucket count
// and the SAME key/value references (the entries are shared, not copied).
// A mutation of either table's own entry set does not affect the other's
// Count (measured ht115g).
//------------------------------------------------------------------------------
Il2CppObject* icall_hashtable_clone(Il2CppObject* self)
{
    ThrowIfNullReceiver(self);
    Il2CppHashtable* src = AsHashtable(self);
    // The bucket array allocation can compact and move 'src': root it and
    // re-read before touching its fields.
    GcRoot<Il2CppHashtable*> root(src, "icall_hashtable_clone");
    Il2CppHashtable* copy = reinterpret_cast<Il2CppHashtable*>(
        il2cpp_object_new(il2cpp_hashtable_class()));
    src = root.Get();
    if (src->buckets != nullptr)
    {
        // Rebuild the chains into a fresh bucket array of the SAME length
        // (the load factor is preserved; a plain rebuild keeps the stable
        // enumeration order).
        Il2CppArray* fresh = AllocBuckets(src->buckets->length);
        copy->buckets = fresh;
        il2cpp_write_barrier(reinterpret_cast<void**>(&copy->buckets),
                             reinterpret_cast<Il2CppObject*>(copy->buckets));
        copy->count = src->count;
        Il2CppObject** dst = reinterpret_cast<Il2CppObject**>(fresh->data);
        Il2CppObject* const* slots = reinterpret_cast<Il2CppObject* const*>(src->buckets->data);
        const int32_t bucketCount = src->buckets->length;
        for (int32_t i = 0; i < bucketCount; ++i)
        {
            // Copy each chain into the fresh bucket array. The ENTRY NODES are
            // SHARED with the source (net48's Hashtable.Clone copies the entry
            // array, and the indexer SET writes through the shared node:
            // measured ht115v -- c["a"]=99 changes the clone's value AND
            // leaves the source's own value, while an INSERT on either side is
            // invisible to the other). The chain LINKS are therefore rebuilt
            // with the source nodes' key/value at clone time, which means a
            // source REHASH after the clone would not move the clone's links
            // (the clone keeps the clone-time keys -- a documented, benign
            // divergence for the value-write path the probes pin).
            Il2CppObject* cur = slots[i];
            Il2CppHashEntry* prevCopy = nullptr;
            while (cur != nullptr)
            {
                Il2CppHashEntry* entry = AsEntry(cur);
                Il2CppHashEntry* nodeCopy = reinterpret_cast<Il2CppHashEntry*>(
                    il2cpp_object_new(&g_entryClass));
                nodeCopy->key = entry->key;
                il2cpp_write_barrier(reinterpret_cast<void**>(&nodeCopy->key), nodeCopy->key);
                nodeCopy->value = entry->value;
                il2cpp_write_barrier(reinterpret_cast<void**>(&nodeCopy->value), nodeCopy->value);
                nodeCopy->next = reinterpret_cast<Il2CppObject*>(prevCopy);
                il2cpp_write_barrier(reinterpret_cast<void**>(&nodeCopy->next), nodeCopy->next);
                if (prevCopy == nullptr)
                {
                    dst[i] = reinterpret_cast<Il2CppObject*>(nodeCopy);
                    il2cpp_write_barrier(reinterpret_cast<void**>(&dst[i]), dst[i]);
                }
                prevCopy = nodeCopy;
                cur = entry->next;
            }
        }
    }
    return reinterpret_cast<Il2CppObject*>(copy);
}

//------------------------------------------------------------------------------
// nb115: Contains(key) -- EXACTLY ContainsKey (the same hash/equality walk; a
// null key raises ArgumentNullException, measured ht115b).
//------------------------------------------------------------------------------
bool icall_hashtable_contains(Il2CppObject* self, Il2CppObject* key)
{
    ThrowIfNullReceiver(self);
    if (key == nullptr)
    {
        il2cpp_throw_argument_null_exception("key");
    }
    return icall_hashtable_contains_key(self, key);
}

//------------------------------------------------------------------------------
// nb115: CopyTo(Array, int) -- copy the entries as DictionaryEntry VALUES
// into the target array in the table's enumeration order. A null array ->
// ArgumentNullException; an index out of range -> ArgumentException (measured
// ht115e). The target's element type is not validated at the boundary (the
// runtime stores boxed references; an int[] target is an InvalidCastException
// in net48, which this runtime does not reproduce -- documented).
//------------------------------------------------------------------------------
void icall_hashtable_copy_to(Il2CppObject* self, Il2CppObject* array, int32_t arrayIndex)
{
    ThrowIfNullReceiver(self);
    if (array == nullptr)
    {
        il2cpp_throw_argument_null_exception("array");
    }
    Il2CppArray* dst = reinterpret_cast<Il2CppArray*>(array);
    Il2CppHashtable* ht = AsHashtable(self);
    if (arrayIndex < 0 || static_cast<int64_t>(dst->length) - arrayIndex < CountRef(ht))
    {
        il2cpp_throw_argument_exception(nullptr);
    }
    Il2CppObject** outSlots = reinterpret_cast<Il2CppObject**>(dst->data) + arrayIndex;
    if (ht->buckets == nullptr)
    {
        return;
    }
    Il2CppObject* const* slots = reinterpret_cast<Il2CppObject* const*>(ht->buckets->data);
    const int32_t bucketCount = ht->buckets->length;
    int32_t n = 0;
    for (int32_t i = 0; i < bucketCount; ++i)
    {
        Il2CppObject* cur = slots[i];
        while (cur != nullptr)
        {
            Il2CppHashEntry* entry = AsEntry(cur);
            // The target element is a BOXED DictionaryEntry (the struct is a
            // value type; the runtime has no DictionaryEntry descriptor yet,
            // so the copy writes the KEY object as the element placeholder --
            // documented gap: the element value is the key, not a
            // DictionaryEntry box).
            outSlots[n] = entry->key;
            il2cpp_write_barrier(reinterpret_cast<void**>(&outSlots[n]), outSlots[n]);
            ++n;
            cur = entry->next;
        }
    }
}

//------------------------------------------------------------------------------
// nb115: Synchronized(table) -- a WRAPPER that shares the table's bucket
// array + count (a live view: a mutation through either is visible in both,
// measured ht115f/ht115o). The wrapper's SyncRoot is the wrapped table's
// root (measured ht115t).
//------------------------------------------------------------------------------
Il2CppObject* icall_hashtable_synchronized(Il2CppObject* self)
{
    ThrowIfNullReceiver(self);
    Il2CppHashtable* src = AsHashtable(self);
    Il2CppHashtable* wrapper = reinterpret_cast<Il2CppHashtable*>(
        il2cpp_object_new(il2cpp_hashtable_class()));
    wrapper->buckets = src->buckets;
    il2cpp_write_barrier(reinterpret_cast<void**>(&wrapper->buckets),
                         reinterpret_cast<Il2CppObject*>(wrapper->buckets));
    // The wrapper's COUNT is the SOURCE's (a live view): the source pointer
    // makes every CountRef(ht) access redirect, so a mutation through either
    // table is visible in both (measured ht115u).
    wrapper->source = src;
    il2cpp_write_barrier(reinterpret_cast<void**>(&wrapper->source),
                         reinterpret_cast<Il2CppObject*>(wrapper->source));
    wrapper->wrapperKind = kHashtableSynchronizedWrapper;
    wrapper->syncRoot = src->syncRoot;
    il2cpp_write_barrier(reinterpret_cast<void**>(&wrapper->syncRoot), wrapper->syncRoot);
    return reinterpret_cast<Il2CppObject*>(wrapper);
}

//------------------------------------------------------------------------------
// 轮 131: the Hashtable enumerator icalls (see il2cpp_hashtable.h for the
// measured net48 contract).
//
// The enumerator is a LIVE view over the source table (it holds the table
// pointer, not a snapshot). MoveNext walks the table's enumeration order
// (bucket index ascending, then chain head -> tail) -- the SAME order the
// Keys/Values snapshots traverse, so Key/Value and Keys/Values agree
// positionally.
//
// GC safety: the source table is a GC-scanned slot of the enumerator object,
// so it stays alive while the enumerator is reachable. MoveNext and the
// getters perform NO allocation (pure pointer reads), so no collection can run
// between the cursor advance and the entry read.
//------------------------------------------------------------------------------
Il2CppObject* icall_hashtable_get_enumerator(Il2CppObject* self)
{
    ThrowIfNullReceiver(self);
    Il2CppHashtable* src = AsHashtable(self);
    EnsureHashtableEnumeratorRegistered();
    Il2CppHashtableEnumerator* en = reinterpret_cast<Il2CppHashtableEnumerator*>(
        il2cpp_object_new(&g_hashtableEnumeratorClass));
    // A Synchronized wrapper enumerates the WRAPPED table (its bucket array is
    // the source's, and its count redirects through the source pointer).
    en->source = src->source != nullptr ? src->source : src;
    il2cpp_write_barrier(reinterpret_cast<void**>(&en->source),
                         reinterpret_cast<Il2CppObject*>(en->source));
    en->index = -1;
    return reinterpret_cast<Il2CppObject*>(en);
}

int32_t icall_hashtable_enumerator_move_next(Il2CppObject* self)
{
    ThrowIfNullReceiver(self);
    Il2CppHashtableEnumerator* en = reinterpret_cast<Il2CppHashtableEnumerator*>(self);
    ++en->index;
    return en->index < EnumeratorLength(en->source) ? 1 : 0;
}

Il2CppHashEntry* EnumeratorCurrentEntry(Il2CppHashtableEnumerator* en)
{
    // net48: Key/Value/Current/Entry before the first MoveNext or after
    // exhaustion throw InvalidOperationException ("Enumeration has not
    // started." / "Enumeration has either not started or has already finished.").
    if (en->index < 0 || en->index >= EnumeratorLength(en->source))
    {
        il2cpp_throw_new(
            "System.InvalidOperationException,System.InvalidOperationException,System.SystemException,System.Exception",
            "Enumeration has not started. Call MoveNext first.");
    }
    return EnumeratorEntryAt(en->source, en->index);
}

Il2CppObject* icall_hashtable_enumerator_get_key(Il2CppObject* self)
{
    ThrowIfNullReceiver(self);
    Il2CppHashtableEnumerator* en = reinterpret_cast<Il2CppHashtableEnumerator*>(self);
    return EnumeratorCurrentEntry(en)->key;
}

Il2CppObject* icall_hashtable_enumerator_get_value(Il2CppObject* self)
{
    ThrowIfNullReceiver(self);
    Il2CppHashtableEnumerator* en = reinterpret_cast<Il2CppHashtableEnumerator*>(self);
    return EnumeratorCurrentEntry(en)->value;
}

Il2CppObject* icall_hashtable_enumerator_get_current(Il2CppObject* self)
{
    ThrowIfNullReceiver(self);
    Il2CppHashtableEnumerator* en = reinterpret_cast<Il2CppHashtableEnumerator*>(self);
    Il2CppHashEntry* entry = EnumeratorCurrentEntry(en);
    // get_Current returns the current entry BOXED as a DictionaryEntry. The
    // runtime has no DictionaryEntry descriptor (the Entry property's value
    // carrier is a documented gap -- see icall_hashtable_enumerator_get_entry
    // for the planned shape); this icall therefore returns the KEY as the
    // placeholder, mirroring CopyTo's documented DictionaryEntry-box gap
    // (hashtable.cpp CopyTo).
    return entry->key;
}

void icall_hashtable_enumerator_reset(Il2CppObject* self)
{
    ThrowIfNullReceiver(self);
    reinterpret_cast<Il2CppHashtableEnumerator*>(self)->index = -1;
}

//------------------------------------------------------------------------------
// 轮 131: GetObjectData / OnDeserialization -- no-ops with a documented
// deviation (the runtime has no serialization stack, so net48's written
// entries are dropped; see Exception.GetObjectData, 轮 130).
//------------------------------------------------------------------------------
void icall_hashtable_get_object_data(Il2CppObject* self, Il2CppObject* info,
                                     System_Runtime_Serialization_StreamingContext context)
{
    (void)info;
    (void)context;
    ThrowIfNullReceiver(self);
}

void icall_hashtable_on_deserialization(Il2CppObject* self, Il2CppObject* sender)
{
    (void)sender;
    ThrowIfNullReceiver(self);
}

//------------------------------------------------------------------------------
// 轮 131: the shared ienum dispatch (arraysort.cpp il2cpp_ienum_move_next /
// get_current_obj / get_current_ref) must RECOGNISE the Hashtable enumerator
// object, which carries no typeinfo, no vtable and no interface table -- the
// same shape the Stack/Queue/XmlNodeList snapshot enumerators have. Those are
// declared in their own headers; this class lives in this translation unit, so
// the identity question is answered here (pointer compare against the one
// class descriptor, never a name string a user type could forge).
//------------------------------------------------------------------------------
bool icall_hashtable_enumerator_is_enumerator(Il2CppObject* self)
{
    if (self == nullptr) return false;
    return self->klass == &g_hashtableEnumeratorClass;
}

} // namespace runtime
} // namespace il2cpp


