//------------------------------------------------------------------------------
// cwt.cpp -- System.Runtime.CompilerServices.ConditionalWeakTable degraded N:M
// weak table.
//
// Degraded semantics mirror dependhandle.cpp:
//   * key   : weak slot (il2cpp_gc_add_weak_ref) -- the GC clears it when the
//     key dies; the table does NOT keep the key alive (.NET behavior).
//   * value : strong root range over the whole value array -- every live
//     entry's value is a strong root while allocated; on key death the value
//     slot is cleared at the next entry operation (deviation: release is one
//     collection later than .NET).
//
// Storage: flat bounded static tables (constraint #12). A table maps an
// instance object pointer to a slice of the shared entry array. Entries are
// allocated per-instance on demand:
//   g_table_instance[] / g_table_base[] / g_table_count[] / g_table_capacity[]
//   g_entries_key[] / g_entries_value[] / g_entries_allocated[]
//
// Lookup: scan tables by instance pointer (object pointers stable --
// non-moving collector). Then scan that table's entries by key pointer.
//------------------------------------------------------------------------------

#include "il2cpp_cwt.h"

#include "il2cpp_gc.h"

#include <cstdio>
#include <cstdlib>
#include <cstring>

namespace il2cpp { namespace runtime {

namespace {

constexpr int32_t kMaxTables = 64;
constexpr int32_t kMaxEntriesPerTable = 256;

Il2CppObject* g_table_instance[kMaxTables] = {};
int32_t       g_table_base[kMaxTables]     = {};
int32_t       g_table_count[kMaxTables]    = {};
int32_t       g_table_capacity[kMaxTables] = {};
bool          g_table_allocated[kMaxTables] = {};

Il2CppObject* g_entry_key[kMaxEntriesPerTable]   = {};
Il2CppObject* g_entry_value[kMaxEntriesPerTable] = {};
bool          g_entry_allocated[kMaxEntriesPerTable] = {};

int32_t g_tableCount = 0;
int32_t g_entryCount = 0;
bool    g_rootRangeArmed = false;

void ArmRootRange()
{
    if (g_rootRangeArmed)
        return;
    il2cpp::il2cpp_gc_add_root_range(
        reinterpret_cast<void**>(&g_entry_value[0]), kMaxEntriesPerTable);
    g_rootRangeArmed = true;
}

// Find the table slot associated with 'instance'. Returns -1 if none.
int32_t FindTable(Il2CppObject* instance)
{
    for (int32_t i = 0; i < g_tableCount; ++i)
    {
        if (g_table_allocated[i] && g_table_instance[i] == instance)
            return i;
    }
    return -1;
}

// Allocate a new table for 'instance'. Returns its index, or -1 if full.
int32_t AllocTable(Il2CppObject* instance)
{
    if (FindTable(instance) >= 0)
        return -1; // already present
    ArmRootRange();
    for (int32_t i = 0; i < kMaxTables; ++i)
    {
        if (!g_table_allocated[i])
        {
            g_table_instance[i] = instance;
            g_table_base[i]     = g_entryCount; // entries start at g_entryCount
            g_table_count[i]    = 0;
            g_table_capacity[i] = kMaxEntriesPerTable;
            g_table_allocated[i] = true;
            if (i + 1 > g_tableCount) g_tableCount = i + 1;
            return i;
        }
    }
    std::fprintf(stderr, "icall_cwt_alloc: table overflow\n");
    std::abort();
}

// Clear the value of an entry whose key slot was cleared (lazy dependent
// release).
void ReleaseValueIfKeyDead(int32_t idx)
{
    if (g_entry_key[idx] == nullptr && g_entry_value[idx] != nullptr)
        g_entry_value[idx] = nullptr;
}

int32_t FindEntry(int32_t tableIdx, Il2CppObject* key)
{
    const int32_t base = g_table_base[tableIdx];
    const int32_t count = g_table_count[tableIdx];
    for (int32_t j = 0; j < count; ++j)
    {
        const int32_t idx = base + j;
        ReleaseValueIfKeyDead(idx);
        if (g_entry_allocated[idx] && g_entry_key[idx] == key)
            return idx;
    }
    return -1;
}

int32_t AllocEntry(int32_t tableIdx)
{
    const int32_t base = g_table_base[tableIdx];
    const int32_t count = g_table_count[tableIdx];
    // Reuse any freed slot first.
    for (int32_t j = 0; j < count; ++j)
    {
        const int32_t idx = base + j;
        if (!g_entry_allocated[idx])
        {
            g_entry_allocated[idx] = true;
            return idx;
        }
    }
    // Append at the end.
    if (count >= kMaxEntriesPerTable)
    {
        std::fprintf(stderr, "icall_cwt_add: entry table overflow\n");
        std::abort();
    }
    const int32_t idx = base + count;
    g_entry_allocated[idx] = true;
    g_table_count[tableIdx] = count + 1;
    return idx;
}

} // namespace

void icall_cwt_alloc(Il2CppObject* instance)
{
    AllocTable(instance);
}

bool icall_cwt_add(Il2CppObject* instance, Il2CppObject* key, Il2CppObject* value)
{
    const int32_t t = FindTable(instance);
    if (t < 0) return false; // no table (bug: .ctor not called)
    // .NET throws ArgumentException when the key already exists. Degraded:
    // reject silently (return false) rather than raise managed exception here;
    // the managed wrapper guards Add with ContainsKey where needed.
    if (FindEntry(t, key) >= 0) return false;
    const int32_t idx = AllocEntry(t);
    g_entry_key[idx]   = key;
    g_entry_value[idx] = value;
    il2cpp::il2cpp_gc_add_weak_ref(reinterpret_cast<void**>(&g_entry_key[idx]));
    return true;
}

bool icall_cwt_try_get_value(Il2CppObject* instance, Il2CppObject* key,
    Il2CppObject** outValue)
{
    if (outValue == nullptr) return false;
    const int32_t t = FindTable(instance);
    if (t < 0) { *outValue = nullptr; return false; }
    const int32_t idx = FindEntry(t, key);
    if (idx < 0) { *outValue = nullptr; return false; }
    // .NET: the value is tracked only while the key is non-null.
    if (g_entry_key[idx] == nullptr) { *outValue = nullptr; return false; }
    *outValue = g_entry_value[idx];
    return true;
}

bool icall_cwt_remove(Il2CppObject* instance, Il2CppObject* key)
{
    const int32_t t = FindTable(instance);
    if (t < 0) return false;
    const int32_t idx = FindEntry(t, key);
    if (idx < 0) return false;
    g_entry_key[idx]   = nullptr;
    g_entry_value[idx] = nullptr;
    return true;
}

}} // namespace il2cpp::runtime
