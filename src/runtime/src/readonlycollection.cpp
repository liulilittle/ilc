//------------------------------------------------------------------------------
// readonlycollection.cpp -- System.Collections.ObjectModel.ReadOnlyCollection<T>.
//
// See readonlycollection.h for the layout and the GC contract. Every member
// delegates to the wrapped array, so the wrapper is a VIEW: a write through the
// original array is visible through it (net48 contract), and no element is
// copied.
//------------------------------------------------------------------------------

#include "readonlycollection.h"

#include "arrayextra.h"      // il2cpp_array_get_value_at_offset (boxed element read)
#include "il2cpp_array.h"
#include "il2cpp_boxing_ext.h" // runtime::icall_unbox_int32
#include "il2cpp_runtime.h"   // il2cpp_box_int32 / il2cpp_unbox_int32
#include "il2cpp_exception_ext.h"
#include "il2cpp_gc.h"
#include "il2cpp_gcroot.h"
#include "il2cpp_runtime.h"
#include "listi4.h"          // the int32 List domain (a wrapped-list member)
#include "listobj.h"         // il2cpp_is_list_obj + the reference List domain
#include "sortedlist.h"      // Il2CppArrayEnumerator + its class descriptor

#include <cstdint>
#include <cstring>

namespace il2cpp {

namespace {

Il2CppClass g_readOnlyCollectionClass = {
    "System.Collections.ObjectModel.ReadOnlyCollection`1",
    static_cast<int32_t>(sizeof(Il2CppReadOnlyCollection)),
    0b00010u,   // refFieldBitmap: bit 1 = the wrapped array
    1,          // refFieldCount
    nullptr,    // baseClass
    nullptr,    // vtable
    0,          // vtableSize
    nullptr,    // interfaces
    0,          // interfaceCount
};

bool g_readOnlyCollectionRegistered = false;

void EnsureRegistered()
{
    if (g_readOnlyCollectionRegistered) return;
    il2cpp_class_register(&g_readOnlyCollectionClass);
    g_readOnlyCollectionRegistered = true;
}

Il2CppReadOnlyCollection* AsRoc(Il2CppObject* self)
{
    return reinterpret_cast<Il2CppReadOnlyCollection*>(self);
}

void ThrowIfNull(Il2CppObject* self)
{
    if (self == nullptr)
    {
        il2cpp_throw_null_reference_exception(nullptr);
    }
}

} // namespace

// The wrapped object, validated: a null receiver is a NullReferenceException
// and a wrapper whose container was never set is a caller bug (the only
// producers are il2cpp_readonlycollection_create / _create_list).
Il2CppObject* RequireContainerImpl(Il2CppObject* self)
{
    ThrowIfNull(self);
    Il2CppObject* c = AsRoc(self)->list;
    if (c == nullptr)
    {
        il2cpp_throw_null_reference_exception(nullptr);
    }
    return c;
}

Il2CppClass* il2cpp_readonlycollection_class()
{
    EnsureRegistered();
    return &g_readOnlyCollectionClass;
}

Il2CppObject* il2cpp_readonlycollection_create(Il2CppObject* array)
{
    if (array == nullptr)
    {
        il2cpp_throw_argument_null_exception("array");
    }
    EnsureRegistered();
    // il2cpp_object_new may compact and MOVE the array, so root it and re-read
    // the (possibly moved) address before storing it into the GC-scanned field.
    GcRoot<Il2CppObject*> root(array, "il2cpp_readonlycollection_create");
    Il2CppReadOnlyCollection* roc = reinterpret_cast<Il2CppReadOnlyCollection*>(
        il2cpp_object_new(&g_readOnlyCollectionClass));
    array = root.Get();
    roc->list = array;
    il2cpp_write_barrier(reinterpret_cast<void**>(&roc->list), roc->list);
    return reinterpret_cast<Il2CppObject*>(roc);
}

// List<T>.AsReadOnly() -- the carrier wraps the LIST OBJECT. The list-domain
// dispatch (RequireListObject) recognizes a List by its runtime klass; every
// member below routes through it so the wrapper is a live view.
Il2CppObject* il2cpp_readonlycollection_create_list(Il2CppObject* list)
{
    if (list == nullptr)
    {
        il2cpp_throw_argument_null_exception("list");
    }
    EnsureRegistered();
    GcRoot<Il2CppObject*> root(list, "il2cpp_readonlycollection_create_list");
    Il2CppReadOnlyCollection* roc = reinterpret_cast<Il2CppReadOnlyCollection*>(
        il2cpp_object_new(&g_readOnlyCollectionClass));
    list = root.Get();
    roc->list = list;
    il2cpp_write_barrier(reinterpret_cast<void**>(&roc->list), roc->list);
    return reinterpret_cast<Il2CppObject*>(roc);
}

// The wrapped object, validated: a null receiver is a NullReferenceException
// and a wrapper whose container was never set is a caller bug (the only
// producers are the two create icalls above).
Il2CppObject* RequireContainer(Il2CppObject* self)
{
    return RequireContainerImpl(self);
}

// The wrapped LIST when the carrier holds one; nullptr for an array carrier.
// The list domains register their descriptors lazily, so the klass comparison
// must not force registration of an unused domain.
Il2CppObject* AsWrappedList(Il2CppObject* self)
{
    Il2CppObject* c = RequireContainer(self);
    if (c->klass != nullptr && c->klass == il2cpp_list_obj_class())
    {
        return c;
    }
    if (c->klass != nullptr && c->klass == il2cpp_list_i4_class())
    {
        return c;
    }
    return nullptr;
}

// Bounds check against the wrapped array's length (net48 indexer semantics:
// ArgumentOutOfRangeException, not IndexOutOfRangeException).
void RequireIndex(Il2CppArray* a, int32_t index)
{
    if (index < 0 || index >= a->length)
    {
        il2cpp_throw_argument_out_of_range_exception(
            "index", "Index was out of range. Must be non-negative and less "
                     "than the size of the collection.");
    }
}

Il2CppArray* RequireList(Il2CppObject* self)
{
    Il2CppObject* c = RequireContainer(self);
    if (AsWrappedList(self) != nullptr)
    {
        il2cpp_throw_invalid_operation_exception(
            "The wrapped container is a List; use the List-domain member.");
    }
    return reinterpret_cast<Il2CppArray*>(c);
}

int32_t il2cpp_readonlycollection_get_count(Il2CppObject* self)
{
    Il2CppObject* list = AsWrappedList(self);
    if (list != nullptr)
    {
        return il2cpp_is_list_obj(list)
            ? il2cpp_list_obj_get_count(list)
            : il2cpp_list_i4_get_count(list);
    }
    return reinterpret_cast<Il2CppArray*>(RequireContainer(self))->length;
}

int32_t il2cpp_readonlycollection_get_item_i4(Il2CppObject* self, int32_t index)
{
    Il2CppObject* list = AsWrappedList(self);
    if (list != nullptr)
    {
        if (il2cpp_is_list_obj(list))
        {
            Il2CppObject* box = il2cpp_list_obj_get_item(list, index);
            return box != nullptr ? runtime::icall_unbox_int32(box) : 0;
        }
        return il2cpp_list_i4_get_item(list, index);
    }
    Il2CppArray* a = reinterpret_cast<Il2CppArray*>(RequireContainer(self));
    RequireIndex(a, index);
    return *reinterpret_cast<const int32_t*>(
        il2cpp_array_get_elem_ptr(a, index));
}

Il2CppObject* il2cpp_readonlycollection_get_item_obj(Il2CppObject* self, int32_t index)
{
    Il2CppObject* list = AsWrappedList(self);
    if (list != nullptr)
    {
        return il2cpp_list_obj_get_item(list, index);
    }
    Il2CppArray* a = reinterpret_cast<Il2CppArray*>(RequireContainer(self));
    RequireIndex(a, index);
    return il2cpp_array_get_value_at_offset(a, index);
}

// The ARRAY carrier path of IndexOf (a list carrier routes to the List
// domains in the public entries below).
int32_t IndexOfI4Array(Il2CppObject* self, int32_t value);

bool il2cpp_readonlycollection_contains_i4(Il2CppObject* self, int32_t value)
{
    Il2CppObject* list = AsWrappedList(self);
    if (list != nullptr)
    {
        return il2cpp_is_list_obj(list)
            ? il2cpp_list_obj_contains(list, il2cpp_box_int32(&System_Int32_class, value))
            : il2cpp_list_i4_contains(list, value);
    }
    return IndexOfI4Array(self, value) >= 0;
}

int32_t IndexOfI4Array(Il2CppObject* self, int32_t value)
{
    Il2CppArray* a = reinterpret_cast<Il2CppArray*>(RequireContainer(self));
    for (int32_t i = 0; i < a->length; ++i)
    {
        const int32_t cur = *reinterpret_cast<const int32_t*>(
            il2cpp_array_get_elem_ptr(a, i));
        if (cur == value) return i;
    }
    return -1;
}

int32_t il2cpp_readonlycollection_index_of_i4(Il2CppObject* self, int32_t value)
{
    Il2CppObject* list = AsWrappedList(self);
    if (list != nullptr)
    {
        return il2cpp_is_list_obj(list)
            ? il2cpp_list_obj_index_of(list, il2cpp_box_int32(&System_Int32_class, value))
            : il2cpp_list_i4_index_of(list, value);
    }
    return IndexOfI4Array(self, value);
}

bool il2cpp_readonlycollection_contains_obj(Il2CppObject* self, Il2CppObject* value)
{
    return il2cpp_readonlycollection_index_of_obj(self, value) >= 0;
}

int32_t il2cpp_readonlycollection_index_of_obj(Il2CppObject* self, Il2CppObject* value)
{
    Il2CppObject* list = AsWrappedList(self);
    if (list != nullptr)
    {
        return il2cpp_is_list_obj(list)
            ? il2cpp_list_obj_index_of(list, value)
            : il2cpp_list_i4_index_of(list, runtime::icall_unbox_int32(value));
    }
    Il2CppArray* a = reinterpret_cast<Il2CppArray*>(RequireContainer(self));
    for (int32_t i = 0; i < a->length; ++i)
    {
        Il2CppObject* cur = il2cpp_array_get_value_at_offset(a, i);
        if (cur == value) return i;
    }
    return -1;
}

void il2cpp_readonlycollection_copy_to(Il2CppObject* self, Il2CppObject* array, int32_t index)
{
    if (array == nullptr)
    {
        il2cpp_throw_argument_null_exception("array");
    }
    Il2CppObject* list = AsWrappedList(self);
    if (list != nullptr)
    {
        // The List domains own their CopyTo validation; route by container
        // kind so the wrapper stays a view.
        if (il2cpp_is_list_obj(list))
            il2cpp_list_obj_copy_to(list, array, index);
        else
            il2cpp_list_i4_copy_to(list, array, index);
        return;
    }
    Il2CppArray* src = reinterpret_cast<Il2CppArray*>(RequireContainer(self));
    Il2CppArray* dst = reinterpret_cast<Il2CppArray*>(array);
    if (index < 0 || index > dst->length - src->length)
    {
        il2cpp_throw_argument_out_of_range_exception(
            "index", "Index was out of range. Must be non-negative and less "
                     "than or equal to the size of the collection minus the "
                     "number of elements to copy.");
    }
    // Element-wise copy through the raw payload: the wrapper and the array
    // share the element stride, so a byte copy of the payload range is exact
    // for both value and reference elements (a reference copy moves the slot,
    // which is what net48 CopyTo does).
    const size_t bytes = static_cast<size_t>(src->length) *
                         static_cast<size_t>(src->elemSize);
    std::memcpy(dst->data + static_cast<size_t>(index) * static_cast<size_t>(dst->elemSize),
                src->data, bytes);
    if (dst->isRefElem)
    {
        for (int32_t i = 0; i < src->length; ++i)
        {
            Il2CppObject** slot = reinterpret_cast<Il2CppObject**>(
                dst->data + static_cast<size_t>(index + i) * sizeof(void*));
            il2cpp_write_barrier(reinterpret_cast<void**>(slot), *slot);
        }
    }
}

Il2CppObject* il2cpp_readonlycollection_get_enumerator(Il2CppObject* self)
{
    Il2CppObject* list = AsWrappedList(self);
    if (list != nullptr)
    {
        return il2cpp_is_list_obj(list)
            ? il2cpp_list_obj_get_enumerator(list)
            : il2cpp_list_i4_get_enumerator(list);
    }
    Il2CppArray* a = reinterpret_cast<Il2CppArray*>(RequireContainer(self));
    // GcRoot binds an lvalue, so the array is held in a named slot.
    Il2CppObject* rooted = reinterpret_cast<Il2CppObject*>(a);
    GcRoot<Il2CppObject*> root(rooted, "il2cpp_readonlycollection_get_enumerator");
    Il2CppArrayEnumerator* en = reinterpret_cast<Il2CppArrayEnumerator*>(
        il2cpp_object_new(&System_Collections_SortedList_Enumerator_class));
    a = reinterpret_cast<Il2CppArray*>(root.Get());
    en->array = a;
    il2cpp_write_barrier(reinterpret_cast<void**>(&en->array),
                         reinterpret_cast<Il2CppObject*>(en->array));
    en->index = -1;
    return reinterpret_cast<Il2CppObject*>(en);
}

} // namespace il2cpp
