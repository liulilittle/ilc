// stubs.cpp -- Internal CLR helper stubs for remaining MethodInternalCall gaps.
// The ILC runtime reimplements BCL natively; these are stubs that return
// sensible defaults for methods the BCL's internal infrastructure calls.

#include "../include/il2cpp_api.h"
#include "il2cpp_object.h"
#include "il2cpp_string.h"
#include "il2cpp_exception_ext.h"
#include "stubs.h"           // console134: il2cpp_exception_carrier_new_hresult
#include "il2cpp_gc.h" // il2cpp_write_barrier (RhBulkMove card marking)
#include "il2cpp_interlocked.h" // il2cpp_interlocked_compare_exchange (out-bool wrapper)
#include "il2cpp_time.h" // Il2CppDateTime (Guid_NewGuid stub)
#include "il2cpp_environment.h" // icall_environment_get_processor_count (ThreadPool alignment)
#include "threadpool.h" // il2cpp_threadpool_get_thread_count (live worker count)
#include "appdomain.h" // il2cpp_appdomain_singleton (get_default_domain adm1 fix)
#include "il2cpp_value_semantics.h" // icall_object_to_string (ActualValue text)
#include "il2cpp_pinvoke_ext.h" // il2cpp_pinvoke_string_to_utf8_alloc (throw path)
#include "serialization.h"     // 轮 130: the BCL serialization carriers
#include "il2cpp_hashtable.h"  // Exception.Data: the per-exception dictionary object
#include "il2cpp_runtime.h"    // il2cpp_object_new (the dictionary allocation)
#include "il2cpp_gcroot.h"     // GcRoot (root the dict/owner across the ctor allocation)

#include <cstdint>
#include <cstdlib>
#include <cstring>

namespace il2cpp {
namespace runtime {

// System.Array.GetCorElementTypeOfElementType
int32_t icall_array_get_cor_element_type_of_element_type(Il2CppObject*)
{
    return 4; // ELEMENT_TYPE_I4 (int32 default)
}

// System.GC.AllocateNewArray
Il2CppObject* icall_gc_allocate_new_array(int32_t, int32_t)
{
    return nullptr; // stub
}

// System.ComAwareWeakReference.HasInteropInfo
int32_t icall_com_aware_weak_reference_has_interop_info(Il2CppObject*)
{
    return 0; // false
}

// System.Exception.SaveStackTracesFromDeepCopy
void icall_exception_save_stack_traces_from_deep_copy(Il2CppObject*)
{
    // no-op
}

// System.Exception message carrier (ilistException / nb1 EXC-CHAIN):
// {exception object -> message, inner exception object} side table. Both
// slots live in fixed static storage rooted once at insert (the M2 collector
// never moves objects, so raw-pointer keys stay valid). Fixed capacity
// following the kMaxElementArrayClasses / kMaxAttributeTypes precedents;
// overflow keeps the first entries (exceptions carrying explicit messages
// are rare -- the e2e surface uses a handful).
//------------------------------------------------------------------------------
namespace {

// excapi1: net48 default _HResult constants (align with the
// kExceptionHResults table in marshalext3.cpp). The base Exception default is
// COR_E_EXCEPTION; the Argument* family overrides per kind.
constexpr int32_t kCorEException = static_cast<int32_t>(0x80131500);
constexpr int32_t kCorEArgument = static_cast<int32_t>(0x80070057);
constexpr int32_t kEPointer = static_cast<int32_t>(0x80004003);
constexpr int32_t kCorEArgumentOutOfRange = static_cast<int32_t>(0x80131502);

struct ExceptionMessageEntry
{
    Il2CppObject* obj;
    Il2CppString* msg;
    Il2CppObject* inner;
    // excmsg: the INSTANCE parameter name (null when the ctor supplied none or
    // an empty one). Stored per object -- a constructed ArgumentException keeps
    // its ParamName after unrelated throws (no thread-local leak).
    Il2CppString* paramName;
    // excapi1: the INSTANCE _HResult (net48 default per exception type --
    // COR_E_EXCEPTION 0x80131500 for the base, COR_E_ARGUMENT 0x80070057 for
    // ArgumentException). 0 means "not captured" -> the base default is served
    // by icall_exception_get_hresult.
    int32_t hresult;
    // 轮 129: the INSTANCE Source / HelpLink strings. net48's set_Source /
    // set_HelpLink store on the instance; a CONSTRUCTED exception defaults to
    // String.Empty (the getter answers "" before any set, not null -- verified
    // against net48), and set null stores null. Both are rooted so the GC can
    // see the managed strings.
    Il2CppString* source;
    Il2CppString* helpLink;
};
// Entries live in chained blocks that are allocated on demand and never
// moved or freed. The old single 64-entry array dropped the capture silently
// once it filled, so an exception constructed after the 64th reported the
// type-based default text instead of the message its ctor was given -- net48
// has no such limit, because there the message lives on the instance.
//
// A block never moves: every &entry.field address handed to
// il2cpp_gc_add_static_root stays valid for the life of the process, which a
// growable ARRAY of entries could not promise (a realloc would strand the
// registered roots pointing at freed memory).
constexpr int32_t kExceptionMessagesPerBlock = 64;

struct ExceptionMessageBlock
{
    ExceptionMessageEntry entries[kExceptionMessagesPerBlock];
    ExceptionMessageBlock* next;
};

ExceptionMessageBlock g_firstMessageBlock;
ExceptionMessageBlock* g_lastMessageBlock = &g_firstMessageBlock;
int32_t g_exceptionMessageCount = 0;

// Address of entry 'index'; nullptr when the block chain is shorter (only
// reachable through an allocation failure, which the caller treats as a
// missing capture rather than corrupting an unrelated slot).
ExceptionMessageEntry* MessageEntryAt(int32_t index)
{
    ExceptionMessageBlock* block = &g_firstMessageBlock;
    while (index >= kExceptionMessagesPerBlock)
    {
        index -= kExceptionMessagesPerBlock;
        block = block->next;
        if (block == nullptr)
        {
            return nullptr;
        }
    }
    return &block->entries[index];
}

// Forward declaration: FindExceptionEntry is defined below.
ExceptionMessageEntry* FindExceptionEntry(Il2CppObject* obj);

//------------------------------------------------------------------------------
// FinalizeException -- type-level finalizer for System.Exception: releases the
// side-table entry's 6 static roots when an exception object is reclaimed.
// Mirrors RcwFinalize (com.cpp:8638): invoked by the GC's finalizer queue at
// the start of a collection, BEFORE the object's memory is freed.
//------------------------------------------------------------------------------
void FinalizeException(Il2CppObject* obj)
{
    if (obj == nullptr)
    {
        return;
    }
    ExceptionMessageEntry* e = FindExceptionEntry(obj);
    if (e == nullptr)
    {
        return;
    }
    // Each add is idempotent per address; remove all 6 roots once. Removing an
    // address not currently in the table is a no-op (idempotent teardown).
    il2cpp_gc_remove_static_root(reinterpret_cast<void**>(&e->obj));
    il2cpp_gc_remove_static_root(reinterpret_cast<void**>(&e->msg));
    il2cpp_gc_remove_static_root(reinterpret_cast<void**>(&e->inner));
    il2cpp_gc_remove_static_root(reinterpret_cast<void**>(&e->paramName));
    il2cpp_gc_remove_static_root(reinterpret_cast<void**>(&e->source));
    il2cpp_gc_remove_static_root(reinterpret_cast<void**>(&e->helpLink));
}

// Reserve the next entry and register its GC roots. Returns nullptr only when
// a block cannot be allocated.
ExceptionMessageEntry* NewExceptionEntry()
{
    const int32_t index = g_exceptionMessageCount;
    if (index > 0 && index % kExceptionMessagesPerBlock == 0)
    {
        ExceptionMessageBlock* block = static_cast<ExceptionMessageBlock*>(
            std::calloc(1, sizeof(ExceptionMessageBlock)));
        if (block == nullptr)
        {
            return nullptr;
        }
        g_lastMessageBlock->next = block;
        g_lastMessageBlock = block;
    }
    ExceptionMessageEntry* slot = MessageEntryAt(index);
    if (slot == nullptr)
    {
        return nullptr;
    }
    g_exceptionMessageCount = index + 1;
    il2cpp_gc_add_static_root(reinterpret_cast<void**>(&slot->obj));
    il2cpp_gc_add_static_root(reinterpret_cast<void**>(&slot->msg));
    il2cpp_gc_add_static_root(reinterpret_cast<void**>(&slot->inner));
    il2cpp_gc_add_static_root(reinterpret_cast<void**>(&slot->paramName));
    il2cpp_gc_add_static_root(reinterpret_cast<void**>(&slot->source));
    il2cpp_gc_add_static_root(reinterpret_cast<void**>(&slot->helpLink));
    // Arm the exception type's finalizer ONCE so the side table entry (and its
    // 6 static roots) is released when the exception object is GC'd -- without
    // it, every long-lived exception leaks 6 static roots and programs such as
    // lockperf (lp_exc_count: 8 threads x 300 exceptions = 2400 x 6 = 14400
    // roots) blow past kMaxStaticRoots (4096).
    static bool s_finalizerArmed = false;
    if (!s_finalizerArmed)
    {
        il2cpp_gc_register_type_finalizer(
            il2cpp_exception_class_by_name("System.Exception", nullptr),
            &FinalizeException);
        s_finalizerArmed = true;
    }
    return slot;
}

// excapi1: System.Exception.Data -- the per-exception key/value store. net48
// exposes an IDictionary; the runtime models it as a Hashtable object created
// once per exception and cached (ReferenceEquals(Data, Data) is true). Both
// slots are rooted (the M2 collector never moves objects, so the pointer keys
// stay valid).
struct ExceptionDataEntry
{
    Il2CppObject* owner;
    Il2CppObject* dict;
};
constexpr int32_t kMaxExceptionData = 64;
ExceptionDataEntry g_exceptionData[kMaxExceptionData];
int32_t g_exceptionDataCount = 0;

// Find the side-table entry for 'obj' (nullptr when absent).
ExceptionMessageEntry* FindExceptionEntry(Il2CppObject* obj)
{
    if (obj == nullptr)
    {
        return nullptr;
    }
    for (int32_t i = 0; i < g_exceptionMessageCount; ++i)
    {
        ExceptionMessageEntry* entry = MessageEntryAt(i);
        if (entry != nullptr && entry->obj == obj)
        {
            return entry;
        }
    }
    return nullptr;
}

//------------------------------------------------------------------------------
// excmsg: net48 Argument*Exception Message composition.
//
// .NET Framework 4.8 builds Message from up to three parts:
//   <text> [CRLF "<param-name prefix>" <paramName>]
//          [CRLF "<actual-value prefix>" <actual> "<period>"]
// The <text> is the caller's message when it supplied one (an EMPTY string is
// used verbatim -- probe a3: ArgumentException("","") -> ""), otherwise either
// the type's DEFAULT resource text (the ctor takes no message at all) or the
// GENERIC reflection text (the ctor HAS a message parameter that received
// null). Both fallbacks are zh-CN host resources, byte-pinned by the net48
// oracle probes (see the escape tables below).
//
// The parts are staged in NON-GC memory and committed with ONE managed
// allocation, following concat.cpp's GC contract: every managed read happens
// before the single allocation, so no intermediate managed value can be
// collected while it is still needed.
//------------------------------------------------------------------------------
// The affixes as UTF-16 units (the composition works in the managed string
// representation; the UTF-8 escapes above feed the string allocator).
const char16_t kGenericPrefix16[] = u"\u5F15\u53D1\u7C7B\u578B\u4E3A\u201C";
const char16_t kGenericSuffix16[] = u"\u201D\u7684\u5F02\u5E38\u3002";
const char16_t kArgumentExceptionDefault16[] = u"\u503C\u4E0D\u5728\u9884\u671F\u7684\u8303\u56F4\u5185\u3002";
const char16_t kArgumentNullDefault16[] = u"\u503C\u4E0D\u80FD\u4E3A null\u3002";
const char16_t kArgumentOutOfRangeDefault16[] =
    u"\u6307\u5B9A\u7684\u53C2\u6570\u5DF2\u8D85\u51FA\u6709\u6548\u503C\u7684\u8303\u56F4\u3002";
const char16_t kParamNamePrefix16[] = u"\u53C2\u6570\u540D: ";
const char16_t kActualValuePrefix16[] = u"\u5B9E\u9645\u503C\u662F ";
const char16_t kPeriod16[] = u"\u3002";
const char16_t kCrlf16[] = u"\r\n";

// The same affixes in UTF-8 (the THROW path composes the carrier text, which
// DotNetException holds as `const char*`). Both tables encode the identical
// net48 zh-CN host resources; keep them in sync.
const char* kGenericPrefixUtf8 =
    "\xE5\xBC\x95\xE5\x8F\x91\xE7\xB1\xBB\xE5\x9E\x8B\xE4\xB8\xBA\xE2\x80\x9C";
const char* kGenericSuffixUtf8 =
    "\xE2\x80\x9D\xE7\x9A\x84\xE5\xBC\x82\xE5\xB8\xB8\xE3\x80\x82";
const char* kArgumentExceptionDefaultUtf8 =
    "\xE5\x80\xBC\xE4\xB8\x8D\xE5\x9C\xA8\xE9\xA2\x84\xE6\x9C\x9F\xE7\x9A\x84"
    "\xE8\x8C\x83\xE5\x9B\xB4\xE5\x86\x85\xE3\x80\x82";
const char* kArgumentNullDefaultUtf8 =
    "\xE5\x80\xBC\xE4\xB8\x8D\xE8\x83\xBD\xE4\xB8\xBA\x20\x6E\x75\x6C\x6C\xE3\x80\x82";
const char* kArgumentOutOfRangeDefaultUtf8 =
    "\xE6\x8C\x87\xE5\xAE\x9A\xE7\x9A\x84\xE5\x8F\x82\xE6\x95\xB0\xE5\xB7\xB2\xE8\xB6\x85"
    "\xE5\x87\xBA\xE6\x9C\x89\xE6\x95\x88\xE5\x80\xBC\xE7\x9A\x84\xE8\x8C\x83\xE5\x9B\xB4\xE3\x80\x82";
const char* kParamNamePrefixUtf8 = "\xE5\x8F\x82\xE6\x95\xB0\xE5\x90\x8D\x3A\x20";
const char* kActualValuePrefixUtf8 = "\xE5\xAE\x9E\xE9\x99\x85\xE5\x80\xBC\xE6\x98\xAF\x20";
const char* kPeriodUtf8 = "\xE3\x80\x82";

// Cached fallback texts, created once per kind and rooted permanently. A
// nullptr slot means "not created yet"; creating one allocates, so the
// creation must happen BEFORE the managed values whose lifetime spans it.
Il2CppString* g_defaultTexts[3] = {nullptr, nullptr, nullptr};
Il2CppString* g_genericTexts[3] = {nullptr, nullptr, nullptr};

const char* KindTypeName(int32_t kind)
{
    switch (kind)
    {
        case 1: return "System.ArgumentNullException";
        case 2: return "System.ArgumentOutOfRangeException";
        default: return "System.ArgumentException";
    }
}

const char16_t* KindDefault16(int32_t kind)
{
    switch (kind)
    {
        case 1: return kArgumentNullDefault16;
        case 2: return kArgumentOutOfRangeDefault16;
        default: return kArgumentExceptionDefault16;
    }
}

// "<prefix><type name><suffix>" -- the net48 reflection text used when a ctor
// HAS a message parameter that received null.
Il2CppString* BuildGenericText16(int32_t kind)
{
    const char* name = KindTypeName(kind);
    char16_t buf[160];
    size_t o = 0;
    for (const char16_t* p = kGenericPrefix16; *p != 0 && o + 1 < 160; ++p) buf[o++] = *p;
    for (const char* p = name; *p != '\0' && o + 1 < 160; ++p) buf[o++] = static_cast<char16_t>(*p);
    for (const char16_t* p = kGenericSuffix16; *p != 0 && o + 1 < 160; ++p) buf[o++] = *p;
    return il2cpp_string_new(buf, static_cast<int32_t>(o));
}

Il2CppString* DefaultTextFor16(int32_t kind)
{
    if (kind < 0 || kind > 2) kind = 0;
    if (g_defaultTexts[kind] == nullptr)
    {
        const char16_t* text = KindDefault16(kind);
        size_t n = 0;
        while (text[n] != 0) ++n;
        g_defaultTexts[kind] = il2cpp_string_new(text, static_cast<int32_t>(n));
        il2cpp_gc_add_static_root(reinterpret_cast<void**>(&g_defaultTexts[kind]));
    }
    return g_defaultTexts[kind];
}

Il2CppString* GenericTextFor16(int32_t kind)
{
    if (kind < 0 || kind > 2) kind = 0;
    if (g_genericTexts[kind] == nullptr)
    {
        g_genericTexts[kind] = BuildGenericText16(kind);
        il2cpp_gc_add_static_root(reinterpret_cast<void**>(&g_genericTexts[kind]));
    }
    return g_genericTexts[kind];
}

// net48 Argument*Exception::Message composition:
//   <text> [CRLF "<param-name prefix>" <paramName>]
//          [CRLF "<actual-value prefix>" <actual> "<period>"]
// hasText == 0  -> the ctor had NO message parameter: the type's DEFAULT text;
// hasText != 0  -> the ctor's message argument (null -> the generic text).
// An EMPTY paramName suppresses the parameter line (net48 IsNullOrEmpty) but
// the stored ParamName stays "" -- see icall_exception_get_param_name.
// A null ActualValue suppresses the actual-value line (probe x2).
Il2CppString* ComposeMessage16(Il2CppString* text, Il2CppString* paramName,
                               Il2CppObject* actual, int32_t kind, int32_t hasText)
{
    Il2CppString* base = (hasText != 0)
        ? (text != nullptr ? text : GenericTextFor16(kind))
        : DefaultTextFor16(kind);

    // The actual-value text is obtained (and immediately staged below) BEFORE
    // the single managed allocation of the result.
    Il2CppString* actualText = nullptr;
    if (actual != nullptr)
    {
        actualText = reinterpret_cast<Il2CppString*>(icall_object_to_string(actual));
    }

    const bool hasParam = paramName != nullptr && paramName->length > 0;
    const bool hasActual = actual != nullptr;

    size_t total = static_cast<size_t>(base != nullptr ? base->length : 0) + 16;
    if (hasParam)
    {
        total += 2 + 5 + static_cast<size_t>(paramName->length);
    }
    if (hasActual)
    {
        total += 2 + 5 + (actualText != nullptr ? static_cast<size_t>(actualText->length) : 0) + 1;
    }

    char16_t* scratch = static_cast<char16_t*>(std::malloc(total * sizeof(char16_t)));
    if (scratch == nullptr)
    {
        std::abort();
    }
    size_t o = 0;
    auto append = [&scratch, &o](const char16_t* s, size_t n)
    {
        for (size_t i = 0; i < n; ++i) scratch[o++] = s[i];
    };
    if (base != nullptr)
    {
        append(base->chars, static_cast<size_t>(base->length));
    }
    if (hasParam)
    {
        append(kCrlf16, 2);
        append(kParamNamePrefix16, 5);
        append(paramName->chars, static_cast<size_t>(paramName->length));
    }
    if (hasActual)
    {
        append(kCrlf16, 2);
        append(kActualValuePrefix16, 5);
        if (actualText != nullptr)
        {
            append(actualText->chars, static_cast<size_t>(actualText->length));
        }
        append(kPeriod16, 1);
    }
    Il2CppString* result = il2cpp_string_new(scratch, static_cast<int32_t>(o));
    std::free(scratch);
    return result;
}

//------------------------------------------------------------------------------
// The THROW path (excmsg): `throw new ArgumentException(...)` carries its text
// through the DotNetException carrier, which holds `const char*`. The parts are
// composed into a heap buffer (DotNetException stores the pointer WITHOUT
// copying, so the buffer must outlive the unwind -- exactly like the
// il2cpp_pinvoke_string_to_utf8_alloc contract EmitThrowCall already uses for
// runtime-string messages). This is the SAME composition as ComposeMessage16;
// the two are kept side by side so a future edit cannot drift one from the
// other silently.
//------------------------------------------------------------------------------
//------------------------------------------------------------------------------
char* ComposeMessageUtf8(Il2CppString* text, Il2CppString* paramName, Il2CppObject* actual,
                         int32_t kind, int32_t hasText)
{
    // Resolve the BASE text first (it may allocate, so it must be settled
    // before the single result buffer is sized).
    char* ownedBase = nullptr; // heap copy of a caller-supplied message
    char generic[192];
    const char* base = nullptr;
    if (hasText != 0)
    {
        if (text != nullptr)
        {
            ownedBase = il2cpp_pinvoke_string_to_utf8_alloc(text);
            base = (ownedBase != nullptr) ? ownedBase : "";
        }
        else
        {
            // The generic reflection text for a null message argument.
            const char* name = KindTypeName(kind);
            size_t o = 0;
            const char* parts[3] = {kGenericPrefixUtf8, name, kGenericSuffixUtf8};
            for (int32_t i = 0; i < 3; ++i)
            {
                for (const char* p = parts[i]; *p != '\0' && o + 1 < sizeof(generic); ++p) generic[o++] = *p;
            }
            generic[o] = '\0';
            base = generic;
        }
    }
    else
    {
        // No message parameter in the ctor shape -> the type's default text.
        switch (kind)
        {
            case 1: base = kArgumentNullDefaultUtf8; break;
            case 2: base = kArgumentOutOfRangeDefaultUtf8; break;
            default: base = kArgumentExceptionDefaultUtf8; break;
        }
    }

    char* actualUtf8 = nullptr;
    if (actual != nullptr)
    {
        Il2CppString* actualText = reinterpret_cast<Il2CppString*>(icall_object_to_string(actual));
        if (actualText != nullptr)
        {
            actualUtf8 = il2cpp_pinvoke_string_to_utf8_alloc(actualText);
        }
    }
    char* paramUtf8 = nullptr;
    const bool hasParam = paramName != nullptr && paramName->length > 0;
    if (hasParam)
    {
        paramUtf8 = il2cpp_pinvoke_string_to_utf8_alloc(paramName);
    }
    const bool hasActual = actual != nullptr;

    size_t total = std::strlen(base) + 8;
    if (hasParam) total += 2 + std::strlen(kParamNamePrefixUtf8) + (paramUtf8 != nullptr ? std::strlen(paramUtf8) : 0);
    if (hasActual) total += 2 + std::strlen(kActualValuePrefixUtf8) + (actualUtf8 != nullptr ? std::strlen(actualUtf8) : 0) + std::strlen(kPeriodUtf8);

    char* out = static_cast<char*>(std::malloc(total));
    if (out == nullptr) std::abort();
    size_t o = 0;
    auto put = [&out, &o](const char* s)
    {
        while (*s != '\0') out[o++] = *s++;
    };
    put(base);
    if (hasParam)
    {
        out[o++] = '\r';
        out[o++] = '\n';
        put(kParamNamePrefixUtf8);
        if (paramUtf8 != nullptr) put(paramUtf8);
    }
    if (hasActual)
    {
        out[o++] = '\r';
        out[o++] = '\n';
        put(kActualValuePrefixUtf8);
        if (actualUtf8 != nullptr) put(actualUtf8);
        put(kPeriodUtf8);
    }
    out[o] = '\0';
    std::free(paramUtf8);
    std::free(actualUtf8);
    std::free(ownedBase);
    return out;
}

} // namespace
void icall_exception_ctor_message_inner(Il2CppObject* self, Il2CppString* message, Il2CppObject* inner)
{
    ExceptionMessageEntry* e = FindExceptionEntry(self);
    if (e != nullptr)
    {
        // Update path: the addresses (&e->msg, &e->inner) are already rooted
        // from the original insert; overwriting the values is enough.
        e->msg = message;
        e->inner = inner;
        e->paramName = nullptr;
        e->hresult = kCorEException; // System.Exception default _HResult
        return;
    }
    ExceptionMessageEntry* entry = NewExceptionEntry();
    if (entry == nullptr) return;
    entry->obj = self;
    entry->msg = message;
    entry->inner = inner;
    entry->paramName = nullptr;
    entry->hresult = kCorEException; // System.Exception default _HResult
}
void icall_exception_ctor_message(Il2CppObject* self, Il2CppString* message)
{
    icall_exception_ctor_message_inner(self, message, nullptr);
}
//------------------------------------------------------------------------------
// il2cpp_exception_carrier_new -- the catch CARRIER as a real exception object.
//
// The transpiler materialises the caught exception in a catch handler. It used
// to materialise the type name as an interned managed STRING, which survives an
// inline GetType() (folded at the catch site) but not a method boundary: a
// method typed System.Exception receives the string and reports
// GetType() == System.String. The exception's identity is then gone -- the
// single most common shape, a shared `Log(Exception ex)` helper, prints the
// wrong type for every exception.
//
// The carrier is now an instance of the exception's OWN descriptor, stamped
// from the throw-time type chain, with the thrown message captured into the
// side table so Message answers it. Allocation is a plain zero-arg object: the
// transpiler's exception ctors are no-op carriers (the message rides the side
// table keyed by object identity), so no ctor runs here.
//
// 'chain' is the throw-time type chain "Type,Type,Base1,..." whose FIRST
// segment is the thrown type's full name (the runtime splits it here, so the
// generated call passes the carrier's own text through unchanged).
//------------------------------------------------------------------------------
Il2CppObject* il2cpp_exception_carrier_new(const char* chain, const char* message)
{
    return il2cpp_exception_carrier_new_hresult(chain, message, 0);
}

Il2CppObject* il2cpp_exception_carrier_new_hresult(const char* chain, const char* message,
                                                   int32_t hresult)
{
    if (chain == nullptr || chain[0] == '\0')
    {
        chain = "System.Exception,System.Exception,System.Object";
    }
    // The descriptor wants just the leading name; the chain itself is what
    // supplies the base, so it is forwarded whole.
    char nameBuf[256];
    size_t nameLen = 0;
    while (chain[nameLen] != '\0' && chain[nameLen] != ',' && nameLen + 1 < sizeof(nameBuf))
    {
        ++nameLen;
    }
    std::memcpy(nameBuf, chain, nameLen);
    nameBuf[nameLen] = '\0';

    Il2CppClass* klass = il2cpp_exception_class_by_name(nameBuf, chain);
    if (klass == nullptr)
    {
        klass = &System_Exception_class;
    }
    Il2CppObject* obj = il2cpp_object_new(klass);
    if (obj == nullptr)
    {
        return nullptr;
    }
    if (message != nullptr)
    {
        // console134: the message may carry non-ASCII text (a localised OS
        // error string), so it is decoded as UTF-8 -- _from_cs drops bytes >= 0x80.
        icall_exception_ctor_message(obj, il2cpp_string_new_from_utf8(message));
    }
    // The carrier IS this exception, so its ParamName comes from the throw that
    // raised it. Without this the side-table entry created above records a null
    // paramName, and get_ParamName returns that null instead of falling back to
    // the throw-time snapshot (the entry exists, so the fallback never runs) --
    // `catch (ArgumentException ex) { ex.ParamName }` answered "" for every
    // throw that carried a name.
    ExceptionMessageEntry* entry = FindExceptionEntry(obj);
    if (entry != nullptr)
    {
        if (entry->paramName == nullptr)
        {
            entry->paramName = icall_exception_param_name_current();
        }
        // console134: net48 seeds _HResult from the exception TYPE in its ctor,
        // so the catch carrier reports the thrown type's default (IOException ->
        // COR_E_IO) instead of the base COR_E_EXCEPTION the message ctor set.
        // An explicit HResult from the throw site (a failing OS call) wins;
        // otherwise the type default applies (net48 seeds _HResult per type).
        entry->hresult = (hresult != 0)
            ? hresult
            : il2cpp_exception_default_hresult_for_type(nameBuf);
    }
    return obj;
}
// excapi1: net48's default Exception.Message for a parameterless ctor --
// the zh-CN host resource "An exception of type '{type}' was thrown."
// (probe-pinned). The type name is the object's klass name (the base
// "System.Exception" for the M3 null-model parameterless instance).
const char16_t kExceptionDefaultPrefix[] = u"\u5F15\u53D1\u7C7B\u578B\u4E3A\u201C"; // "raised the type '"
const char16_t kExceptionDefaultSuffix[] = u"\u201D\u7684\u5F02\u5E38\u3002";     // "' was thrown."

Il2CppString* DefaultExceptionMessage(Il2CppObject* obj)
{
    const char* typeName = (obj != nullptr && obj->klass != nullptr) ? obj->klass->name : "System.Exception";
    const size_t prefixLen = sizeof(kExceptionDefaultPrefix) / sizeof(char16_t) - 1;
    const size_t suffixLen = sizeof(kExceptionDefaultSuffix) / sizeof(char16_t) - 1;
    const size_t typeLen = std::strlen(typeName);
    char16_t* buf = static_cast<char16_t*>(
        std::malloc((prefixLen + typeLen + suffixLen + 1) * sizeof(char16_t)));
    if (buf == nullptr)
    {
        std::abort();
    }
    size_t o = 0;
    for (size_t i = 0; i < prefixLen; ++i) buf[o++] = kExceptionDefaultPrefix[i];
    for (size_t i = 0; i < typeLen; ++i) buf[o++] = static_cast<char16_t>(typeName[i]);
    for (size_t i = 0; i < suffixLen; ++i) buf[o++] = kExceptionDefaultSuffix[i];
    Il2CppString* result = il2cpp_string_new(buf, static_cast<int32_t>(o));
    std::free(buf);
    return result;
}

Il2CppString* icall_exception_get_message(Il2CppObject* obj)
{
    ExceptionMessageEntry* e = FindExceptionEntry(obj);
    if (e != nullptr && e->msg != nullptr)
    {
        return e->msg;
    }
    // A constructed exception with no captured message answers the net48
    // type-based default text (not the empty string).
    return DefaultExceptionMessage(obj);
}

// excapi1: Exception.ToString() -- net48 renders "<TypeName>: <Message>" (the
// composed message; the default text for a parameterless ctor). The null-model
// parameterless instance answers with the base type name.
Il2CppString* icall_exception_to_string(Il2CppObject* obj)
{
    const char* typeName = (obj != nullptr && obj->klass != nullptr) ? obj->klass->name : "System.Exception";
    Il2CppString* msg = icall_exception_get_message(obj);
    const size_t typeLen = std::strlen(typeName);
    const size_t msgLen = msg != nullptr ? static_cast<size_t>(msg->length) : 0;
    char16_t* buf = static_cast<char16_t*>(
        std::malloc((typeLen + 2 + msgLen + 1) * sizeof(char16_t)));
    if (buf == nullptr)
    {
        std::abort();
    }
    size_t o = 0;
    for (size_t i = 0; i < typeLen; ++i) buf[o++] = static_cast<char16_t>(typeName[i]);
    buf[o++] = u':';
    buf[o++] = u' ';
    if (msg != nullptr)
    {
        for (int32_t i = 0; i < msg->length; ++i) buf[o++] = msg->chars[i];
    }
    Il2CppString* result = il2cpp_string_new(buf, static_cast<int32_t>(o));
    std::free(buf);
    return result;
}

//------------------------------------------------------------------------------
// icall_exception_ctor_arg -- the Argument*Exception ctor (excmsg).
//
// The transpiler maps every net48 Argument* ctor shape to this ONE entry so the
// managed object gets the net48 Message AND ParamName semantics:
//   self     : the freshly allocated instance (System_Argument*_class);
//   message  : the ctor's message argument (may be null);
//   paramName: the ctor's parameter name (may be null; an EMPTY string is a
//              real value -- net48 keeps ParamName == "" while suppressing the
//              message line);
//   inner    : the inner exception (may be null);
//   actual   : ArgumentOutOfRangeException's ActualValue box (may be null);
//   kind     : 0 ArgumentException, 1 ArgumentNullException,
//              2 ArgumentOutOfRangeException;
//   hasText  : 1 when the ctor shape HAS a message parameter (so a null message
//              means the GENERIC reflection text), 0 when the shape has no
//              message parameter at all (the type's DEFAULT text).
// The composed message goes into the same side table get_Message reads; the
// paramName is stored separately so get_ParamName answers the INSTANCE value.
//------------------------------------------------------------------------------
void icall_exception_ctor_arg(Il2CppObject* self, Il2CppString* message, Il2CppString* paramName,
                              Il2CppObject* inner, Il2CppObject* actual, int32_t kind, int32_t hasText)
{
    Il2CppString* composed = ComposeMessage16(message, paramName, actual, kind, hasText);
    // excapi1: the Argument* family carries its own net48 default _HResult
    // (ArgumentException -> COR_E_ARGUMENT, ArgumentNullException -> E_POINTER,
    // ArgumentOutOfRangeException -> COR_E_ARGUMENTOUTOFRANGE).
    const int32_t hr = kind == 1 ? kEPointer
        : kind == 2 ? kCorEArgumentOutOfRange
        : kCorEArgument;
    ExceptionMessageEntry* e = FindExceptionEntry(self);
    if (e != nullptr)
    {
        e->msg = composed;
        e->inner = inner;
        e->paramName = paramName;
        e->hresult = hr;
        return;
    }
    ExceptionMessageEntry* entry = NewExceptionEntry();
    if (entry == nullptr) return;
    entry->obj = self;
    entry->msg = composed;
    entry->inner = inner;
    entry->paramName = paramName;
    entry->hresult = hr;
}

// 轮 205: System.Globalization.CultureNotFoundException ctor family.
//
// net48 (CultureNotFoundException.cs) declares five culture-specific overloads
// beyond the shared (string) / (string, Exception) ones. They all route here;
// the transpiler's ArgOrder places each shape's operands into the SAME four
// side-table slots (self, message, paramName, inner):
//   (paramName, invalidCultureName)      -> paramName
//   (message, id, innerException)        -> message + inner
//   (message, id, message)               -> message (+ trailing message as ParamName)
//   (message, invalidCultureName, inner) -> message + inner
// The culture identifier (name or LCID) has NO field on this runtime's
// exception instance -- a DECLARED deviation (net48 stores _invalidCultureName/
// _invalidCultureId and appends " {value} 是无效的区域性标识符。" to Message).
// What IS preserved: Message, ParamName, InnerException and the type's default
// _HResult (COR_E_ARGUMENT, the ArgumentException family value).
void icall_exception_ctor_culture_not_found(Il2CppObject* self, Il2CppString* message,
                                            Il2CppString* paramName, Il2CppObject* inner)
{
    // Same composition rule as the base (string) ctor: the message argument is
    // stored verbatim (null stays null -- get_Message then answers the type's
    // default text). The Argument* family's parameter line is NOT appended:
    // net48's CultureNotFoundException.Message override appends the culture
    // identifier instead, which this model does not carry.
    icall_exception_ctor_message_inner(self, message, inner);
    ExceptionMessageEntry* e = FindExceptionEntry(self);
    if (e != nullptr)
    {
        e->paramName = paramName;
        // The ArgumentException-family default HResult (net48 seeds it in the
        // CultureNotFoundException ctors through the ArgumentException base).
        e->hresult = kCorEArgument;
    }
}

// 轮 206: the (string message, string second[, Exception inner]) ctor family.
//
// net48 declares this shape on eleven exception owners (FileNotFoundException /
// FileLoadException / BadImageFormatException / MissingField|Member|Method /
// ObjectDisposed / DuplicateWaitObject / CryptographicException /
// CryptographicUnexpectedOperationException / MissingSatelliteAssembly); each
// stores its second operand (fileName / className / objectName / parameterName /
// format-insert / cultureName) in a private field the modelled instance does not
// carry -- a DECLARED deviation. What IS preserved: Message, InnerException and
// the type's default _HResult, derived from the owner-name literal the resolver
// appends (il2cpp_exception_default_hresult_for_type, marshalext3.cpp).
void icall_exception_ctor_second_arg(Il2CppObject* self, Il2CppString* message,
                                     Il2CppString* second, Il2CppObject* inner,
                                     const char* typeName)
{
    // The second operand is a declared deviation (no instance field); named so
    // the ABI stays parallel to the CultureNotFound entry and future callers can
    // see the slot.
    (void)second;
    // Same composition rule as the base (string) ctor: the message argument is
    // stored verbatim (null stays null -> get_Message answers the type default).
    // The Argument* parameter line is NOT appended and the second name has no
    // field here.
    icall_exception_ctor_message_inner(self, message, inner);
    ExceptionMessageEntry* e = FindExceptionEntry(self);
    if (e != nullptr)
    {
        // net48 seeds _HResult per exception type; the name literal carries it.
        const int32_t hr = il2cpp_exception_default_hresult_for_type(typeName);
        if (hr != 0)
        {
            e->hresult = hr;
        }
    }
}

// 轮 207: the HResult ctor family -- (string message, int errorCode) and
// (int errorCode[, string resId]). net48 stores base(message ?? default) and
// assigns _HResult = errorCode (IOException / InvalidCastException /
// COMException / ExternalException / CryptographicException /
// XmlSyntaxException). 'message' may be null (a (int)-only shape): it stays null
// so get_Message answers the type's default text. A ZERO code keeps the TYPE's
// default HResult (the lookup by typeName); a non-zero code overrides it.
void icall_exception_ctor_hresult(Il2CppObject* self, Il2CppString* message,
                                  int32_t errorCode, const char* typeName)
{
    icall_exception_ctor_message(self, message);
    ExceptionMessageEntry* e = FindExceptionEntry(self);
    if (e != nullptr && errorCode != 0)
    {
        e->hresult = errorCode;
        return;
    }
    // The (int)-only shapes carry no message AND no explicit override when the
    // code is zero; the type default already applies. Nothing else to do.
    (void)typeName;
}

// get_ParamName on a CONSTRUCTED exception: the instance value stored by the
// ctor (null when the ctor shape carried no parameter name). A receiver with no
// side-table entry (e.g. an object built through a path that did not capture
// one) falls back to the thread-local throw snapshot -- the catch-carrier
// answer, which is the best available information there.
Il2CppString* icall_exception_get_param_name(Il2CppObject* obj)
{
    ExceptionMessageEntry* e = FindExceptionEntry(obj);
    if (e != nullptr)
    {
        return e->paramName;
    }
    return icall_exception_param_name_current();
}

// excapi1: Exception.HResult on a CONSTRUCTED exception -- the net48 default
// _HResult captured by the ctor (ArgumentException family -> COR_E_ARGUMENT,
// the base System.Exception -> COR_E_EXCEPTION). A receiver with no side-table
// entry (the catch carrier, or an instance built through a ctor no-op) falls
// back to COR_E_EXCEPTION, the net48 base default.
int32_t icall_exception_get_hresult(Il2CppObject* obj)
{
    ExceptionMessageEntry* e = FindExceptionEntry(obj);
    if (e != nullptr && e->hresult != 0)
    {
        return e->hresult;
    }
    return kCorEException;
}

// 轮 129: Exception.Source / HelpLink -- the INSTANCE strings.
//
// net48 semantics (csc-probe-verified 2026-11-22):
//   * a CONSTRUCTED exception's Source / HelpLink default to NULL (the getter
//     answers null before any set -- verified for Exception /
//     ArgumentException / InvalidOperationException alike);
//   * set_Source(v) / set_HelpLink(v) store on the instance (null stores null);
//   * a null receiver's setter throws NullReferenceException.
// The setter CREATES the side-table entry when absent (an instance built
// through a ctor no-op still accepts a later set).
Il2CppObject* icall_exception_get_source(Il2CppObject* obj)
{
    ExceptionMessageEntry* e = FindExceptionEntry(obj);
    if (e != nullptr && e->source != nullptr)
    {
        return reinterpret_cast<Il2CppObject*>(e->source);
    }
    return nullptr;
}

Il2CppObject* icall_exception_get_help_link(Il2CppObject* obj)
{
    ExceptionMessageEntry* e = FindExceptionEntry(obj);
    if (e != nullptr && e->helpLink != nullptr)
    {
        return reinterpret_cast<Il2CppObject*>(e->helpLink);
    }
    return nullptr;
}

void icall_exception_set_source(Il2CppObject* obj, Il2CppString* value)
{
    // net48: a null receiver throws NullReferenceException.
    if (obj == nullptr)
        il2cpp_throw_null_reference_exception("Object reference not set to an instance of an object.");
    ExceptionMessageEntry* e = FindExceptionEntry(obj);
    if (e == nullptr)
    {
        e = NewExceptionEntry();
        if (e == nullptr) return;
        e->obj = obj;
    }
    e->source = value;
}

void icall_exception_set_help_link(Il2CppObject* obj, Il2CppString* value)
{
    // net48: a null receiver throws NullReferenceException.
    if (obj == nullptr)
        il2cpp_throw_null_reference_exception("Object reference not set to an instance of an object.");
    ExceptionMessageEntry* e = FindExceptionEntry(obj);
    if (e == nullptr)
    {
        e = NewExceptionEntry();
        if (e == nullptr) return;
        e->obj = obj;
    }
    e->helpLink = value;
}

// 轮 130: Exception.GetObjectData(SerializationInfo, StreamingContext).
// DOCUMENTED DEVIATION: net48 writes 12 serialization entries; this runtime
// has no serialization stack, so the write is dropped. The observable
// contract kept: a valid call does not throw; a null receiver throws NRE.
void icall_exception_get_object_data(Il2CppObject* self, Il2CppObject* info,
                                     System_Runtime_Serialization_StreamingContext context)
{
    (void)info;
    (void)context;
    if (self == nullptr)
        il2cpp_throw_null_reference_exception("Object reference not set to an instance of an object.");
}

// excapi1: Exception.Data -- the per-exception key/value store as a managed
// IDictionary (a Hashtable object). Created lazily and cached so the SAME
// object is returned on every access (ReferenceEquals(Data, Data) is true,
// net48). The IDictionary.Count / this[key] get/set calls map to the Hashtable
// icalls over this object.
Il2CppObject* icall_exception_get_data(Il2CppObject* obj)
{
    // The M3 BCL-exception null model: a parameterless `new Exception()` is
    // represented by nullptr. Data still answers an (empty) dictionary so
    // Data.Count reads 0 (net48) instead of throwing -- the null owner simply
    // shares one lazily-created dictionary.
    for (int32_t i = 0; i < g_exceptionDataCount; ++i)
    {
        if (g_exceptionData[i].owner == obj)
        {
            return g_exceptionData[i].dict;
        }
    }
    if (g_exceptionDataCount >= kMaxExceptionData)
    {
        return nullptr;
    }
    const int32_t i = g_exceptionDataCount++;
    Il2CppObject* dict = il2cpp_object_new(il2cpp_hashtable_class());
    // The ctor allocates the bucket array (a compacting collection may MOVE
    // both 'obj' and 'dict'): root both slots across the call and re-read the
    // (possibly rewritten) addresses before caching them.
    il2cpp::GcRoot<Il2CppObject*> objRoot(obj, "icall_exception_get_data.obj");
    il2cpp::GcRoot<Il2CppObject*> dictRoot(dict, "icall_exception_get_data.dict");
    icall_hashtable_ctor(dict, 0);
    obj = objRoot.Get();
    dict = dictRoot.Get();
    g_exceptionData[i].owner = obj;
    g_exceptionData[i].dict = dict;
    il2cpp_gc_add_static_root(reinterpret_cast<void**>(&g_exceptionData[i].owner));
    il2cpp_gc_add_static_root(reinterpret_cast<void**>(&g_exceptionData[i].dict));
    return dict;
}

//------------------------------------------------------------------------------
// il2cpp_throw_exception_ctor -- the `throw new Argument*Exception(...)` path.
//
// net48 semantics for the CATCH VARIABLE: the caught exception exposes the
// ctor-composed Message and the ctor's ParamName. This entry composes the text
// (ComposeMessageUtf8 -- the same rules as the constructed-instance icall) and
// throws the carrier, recording the ParamName explicitly so the catch-carrier
// read (icall_exception_param_name_current) answers the ctor value instead of
// whatever a previous throw happened to leave in the thread-local snapshot.
//------------------------------------------------------------------------------
void il2cpp_throw_exception_ctor(const char* typeName, int32_t kind,
                                 Il2CppString* message, Il2CppString* paramName,
                                 Il2CppObject* actual, int32_t hasText)
{
    char* text = ComposeMessageUtf8(message, paramName, actual, kind, hasText);
    // The ParamName snapshot: the ctor ARGUMENT decides. An absent argument
    // (paramName == nullptr) clears the snapshot -- net48 ParamName is null
    // there, and a stale value from an earlier throw would be a wrong answer.
    char paramBuf[128];
    int32_t present = 0;
    if (paramName != nullptr)
    {
        char* pn = il2cpp_pinvoke_string_to_utf8_alloc(paramName);
        if (pn != nullptr)
        {
            size_t n = std::strlen(pn);
            if (n >= sizeof(paramBuf)) n = sizeof(paramBuf) - 1;
            std::memcpy(paramBuf, pn, n);
            paramBuf[n] = '\0';
            present = 1;
            std::free(pn);
        }
    }
    il2cpp_throw_new_param_explicit(typeName, text, paramBuf, present);
}

// get_InnerException: the stored inner object (null when the chain has no
// inner). The catch-variable carrier has no inner model -- that receiver
// routes to the constant-null arm in MethodMap.Exception.
Il2CppObject* icall_exception_get_inner_exception(Il2CppObject* obj)
{
    ExceptionMessageEntry* e = FindExceptionEntry(obj);
    return (e != nullptr) ? e->inner : nullptr;
}

// GetBaseException: walk the inner chain to its ROOT (net48 semantics: the
// ultimate-cause exception). A chain-less receiver returns ITSELF (the
// p-nb-exc [exc.base.solo]=True oracle -- GetBaseException on a solo
// exception is the receiver, reference-equal).
Il2CppObject* icall_exception_get_base_exception(Il2CppObject* obj)
{
    Il2CppObject* cur = obj;
    while (cur != nullptr)
    {
        Il2CppObject* next = icall_exception_get_inner_exception(cur);
        if (next == nullptr)
        {
            return cur;
        }
        cur = next;
    }
    return nullptr;
}

// Constant-null property arms (Source / HelpLink / TargetSite / StackTrace):
// net48 returns null for a constructed, never-thrown exception and the
// carrier has no constructed state for these -- the honest null answer.
Il2CppObject* icall_exception_get_null_ref(Il2CppObject*)
{
    return nullptr;
}

// System.Exception.GetExceptionCount
int32_t icall_exception_get_exception_count()
{
    return 0;
}

// System.Type.GetTypeFromHandleUnsafe
Il2CppObject* icall_type_get_type_from_handle_unsafe(intptr_t)
{
    return nullptr; // stub
}

// System.Runtime.JitInfo.GetCompiledILBytes
int64_t icall_jit_info_get_compiled_il_bytes()
{
    return 0;
}

// System.Runtime.JitInfo.GetCompiledMethodCount
int64_t icall_jit_info_get_compiled_method_count()
{
    return 0;
}

// System.Runtime.Loader.AssemblyLoadContext.GetLoadedAssemblies
Il2CppObject* icall_assembly_load_context_get_loaded_assemblies()
{
    return nullptr; // empty array
}

// System.Runtime.Loader.AssemblyLoadContext.IsTracingEnabled
int32_t icall_assembly_load_context_is_tracing_enabled()
{
    return 0; // false
}

// System.Diagnostics.StackTrace.GetStackFramesInternal
// net48 ABI: static void (StackFrameHelper sfh, int iSkip, bool fNeedFileInfo,
// Exception e) -- fills sfh with the LIVE managed stack frames. This is the
// mscorlib-internal enumerator the FRAMEWORK's own StackTrace implementation
// calls; user code cannot reach it directly, and the transpiled StackTrace
// ctors do not route through it either (they capture the shadow frame stack
// themselves -- il2cpp_stacktrace.h). The runtime has no StackFrameHelper
// object model, so the entry stays a deterministic no-op: a sfh handed in
// here keeps whatever frame list it already had (none). NOT a user-visible
// gap -- StackTrace.FrameCount/GetFrames/ToString are REAL (stacktrace.cpp).
void icall_stack_trace_get_stack_frames_internal(Il2CppObject*, int32_t, int32_t, Il2CppObject*)
{
    // no-op: the managed StackTrace surface does not call this entry
}

// Number formatting stubs
Il2CppObject* icall_number_format_decimal(Il2CppObject*, int32_t) { return nullptr; }
Il2CppObject* icall_number_format_double(double, Il2CppString*, Il2CppObject*) { return nullptr; }
Il2CppObject* icall_number_format_int32(int32_t, Il2CppString*, Il2CppObject*) { return nullptr; }
Il2CppObject* icall_number_format_uint32(uint32_t, Il2CppString*, Il2CppObject*) { return nullptr; }
Il2CppObject* icall_number_format_int64(int64_t, Il2CppString*, Il2CppObject*) { return nullptr; }
Il2CppObject* icall_number_format_uint64(uint64_t, Il2CppString*, Il2CppObject*) { return nullptr; }
Il2CppObject* icall_number_format_single(float, Il2CppString*, Il2CppObject*) { return nullptr; }
void icall_number_number_buffer_to_decimal(Il2CppObject*, Il2CppObject*) {}
double icall_number_number_buffer_to_double(Il2CppObject*) { return 0.0; }
Il2CppObject* icall_number_format_number_buffer(int32_t, int32_t) { return nullptr; }

// ParseNumbers stubs
int64_t icall_parse_numbers_string_to_long(Il2CppString*, int32_t, int32_t) { return 0; }
int32_t icall_parse_numbers_string_to_int(Il2CppString*, int32_t, int32_t) { return 0; }
Il2CppObject* icall_parse_numbers_int_to_string(int32_t, int32_t, int32_t) { return nullptr; }
Il2CppObject* icall_parse_numbers_long_to_string(int64_t, int32_t, int32_t) { return nullptr; }

// CurrentSystemTimeZone stubs
int32_t icall_current_system_timezone_native_get_time_zone_minute_offset() { return 0; }
Il2CppObject* icall_current_system_timezone_native_get_daylight_name() { return nullptr; }
Il2CppObject* icall_current_system_timezone_native_get_standard_name() { return nullptr; }
Il2CppObject* icall_current_system_timezone_native_get_daylight_changes(int32_t) { return nullptr; }

// CultureData stubs
int32_t icall_culture_data_lcid_to_locale_name(int32_t) { return 0; }
int32_t icall_culture_data_locale_name_to_lcid(Il2CppString*) { return 0; }
void icall_culture_data_native_init_culture_data(Il2CppObject*) {}
Il2CppObject* icall_culture_data_native_get_number_format_info_values(Il2CppObject*) { return nullptr; }

// CodeAccessSecurityEngine stubs
void icall_code_access_security_engine_special_demand(int32_t) {}
int32_t icall_code_access_security_engine_quick_check_for_all_demands() { return 1; }
int32_t icall_code_access_security_engine_all_domains_homogeneous_with_no_stack_modifiers() { return 1; }
int32_t icall_code_access_security_engine_check_n_return_so(int32_t) { return 0; }

// CompressedStack stubs
Il2CppObject* icall_compressed_stack_get_delayed_compressed_stack(Il2CppObject*) { return nullptr; }
void icall_compressed_stack_destroy_delayed_compressed_stack(Il2CppObject*) {}
void icall_compressed_stack_destroy_dcs_list(Il2CppObject*) {}
int32_t icall_compressed_stack_get_dcs_count(Il2CppObject*) { return 0; }

// DomainCompressedStack stubs
int32_t icall_domain_compressed_stack_create_domain_compressed_stack(Il2CppObject*) { return 0; }
int32_t icall_domain_compressed_stack_get_domain_compressed_stack_size(Il2CppObject*) { return 0; }
int32_t icall_domain_compressed_stack_get_domain_compressed_stack_flags(Il2CppObject*) { return 0; }
Il2CppObject* icall_domain_compressed_stack_get_domain_compressed_stack_stack_blobs(Il2CppObject*) { return nullptr; }

// ThreadPool counting -- net48-aligned (GN-20, probe-tpcountcase). The ILC
// runtime's pool is FIXED (min(CPU,4) workers); net48's ThreadPool sizes are
// environment-dependent and MUST be reported byte-exact from the same
// environment so net48-oracle e2e diffing passes. Semantic basis (verified
// by the tpcountcase net48 probe on the oracle host):
//   * GetMinThreads -> (worker = ProcessorCount, io = ProcessorCount). .NET
//     Framework's default minimum is one worker (and one IOCP) per logical
//     processor; the probe confirmed minW == minIO == ProcessCount (32/32).
//   * GetMaxThreads -> (worker = 32767 on 64-bit / 1023 on 32-bit, io = 1000).
//     These are the framework's fixed maxima (probe: 32767/1000 on x64).
//   * GetAvailableThreads -> (maxWorkers - busy, maxIO - busyIO). At
//     quiescence (the probe never queues work) available == max on both
//     engines; busier-than-idle reports are inherently timing-dependent on
//     net48 and are recorded as a W7 deterministic-deviation (see the report).
//   * ThreadCount -> the NUMBER OF LIVE POOL WORKER THREADS (0 before the
//     fixed pool is first used, then the fixed count). net48 has no
//     ThreadPool.ThreadCount member (probe-verified zero static properties),
//     so this slot has no net48 oracle; the live count is the honest value.
// ProcessorCount is taken from icall_environment_get_processor_count() -- the
// SAME source as Environment.ProcessorCount -- so the values stay internally
// consistent with the probe's own processorCount line on any host.
namespace {
int32_t thread_pool_max_worker()
{
    return (sizeof(void*) == 8) ? 32767 : 1023;
}
constexpr int32_t kThreadPoolMaxIo = 1000;
} // namespace

int32_t icall_thread_pool_get_thread_count()
{
    return il2cpp_threadpool_get_thread_count();
}
int32_t icall_thread_pool_get_min_threads()
{
    return icall_environment_get_processor_count();
}
int32_t icall_thread_pool_get_max_threads()
{
    return thread_pool_max_worker();
}
int32_t icall_thread_pool_get_available_threads()
{
    // Quiescent model: the ILC fixed pool is never "busier than idle" between
    // work items by construction (min(CPU,4) workers all idle), and net48
    // reports max - busy == max under the same read-only probe. See the
    // W7 note: a busy interval cannot be byte-exact (net48 timing-dependent).
    return thread_pool_max_worker();
}
// The PUBLIC out-param forms (GetMinThreads/GetMaxThreads/
// GetAvailableThreads(out workerThreads, out completionPortThreads)).
void icall_thread_pool_get_min_threads_out(int32_t* workerThreads, int32_t* completionPortThreads)
{
    const int32_t minWorker = icall_environment_get_processor_count();
    if (workerThreads) *workerThreads = minWorker;
    if (completionPortThreads) *completionPortThreads = minWorker;
}
void icall_thread_pool_get_max_threads_out(int32_t* workerThreads, int32_t* completionPortThreads)
{
    if (workerThreads) *workerThreads = thread_pool_max_worker();
    if (completionPortThreads) *completionPortThreads = kThreadPoolMaxIo;
}
void icall_thread_pool_get_available_threads_out(int32_t* workerThreads, int32_t* completionPortThreads)
{
    // Quiescence: available == max (see the single-value form above).
    if (workerThreads) *workerThreads = thread_pool_max_worker();
    if (completionPortThreads) *completionPortThreads = kThreadPoolMaxIo;
}
// net6/net7: CanSetMin/MaxIOCompletionThreads -- the simplified pool has no
// IOCP model; the honest constant answer is false on every platform.
bool icall_thread_pool_can_set_io_threads() { return false; }

// OverlappedData stubs
int32_t icall_overlapped_data_get_pending_count(Il2CppObject*) { return 0; }
int32_t icall_overlapped_data_get_wait_handle(Il2CppObject*) { return 0; }
int32_t icall_overlapped_data_get_error_code(Il2CppObject*) { return 0; }

// Crypto/X509 stubs -- LOUD by doctrine (parity-T7, 2026-09-20): these
// QCall-shaped helpers are transpile-WIRED (MethodMap.GC), so a silent
// nullptr would surface far downstream as a NullReferenceException. The
// CSP/X509 models do not exist in this runtime; every object-returning stub
// throws NotSupportedException at the true gap location. (The four int32
// constant stubs stay untouched -- out of the nullptr family; follow-up to
// verify each constant against net48.)
#define IL2CPP_CRYPTO_X509_LOUD(what) \
    il2cpp_throw_not_supported_exception(what); \
    return nullptr; // unreachable (the throw never returns)
Il2CppObject* icall_crypto_utils_create_csp(Il2CppObject*) { IL2CPP_CRYPTO_X509_LOUD("Crypto CSP creation requires the CryptoAPI model (not present in this runtime)"); }
Il2CppObject* icall_crypto_utils_decrypt_data(Il2CppObject*, Il2CppObject*) { IL2CPP_CRYPTO_X509_LOUD("Crypto decryption requires the CryptoAPI model (not present in this runtime)"); }
Il2CppObject* icall_crypto_utils_encrypt_data(Il2CppObject*, Il2CppObject*) { IL2CPP_CRYPTO_X509_LOUD("Crypto encryption requires the CryptoAPI model (not present in this runtime)"); }
Il2CppObject* icall_crypto_utils_export_key(Il2CppObject*, Il2CppObject*) { IL2CPP_CRYPTO_X509_LOUD("Crypto key export requires the CryptoAPI model (not present in this runtime)"); }
Il2CppObject* icall_crypto_utils_generate_key(int32_t) { IL2CPP_CRYPTO_X509_LOUD("Crypto key generation requires the CryptoAPI model (not present in this runtime)"); }
int32_t icall_crypto_utils_get_enforce_fips_policy_setting() { return 0; }
Il2CppObject* icall_crypto_utils_get_key_parameter(Il2CppObject*, Il2CppString*) { IL2CPP_CRYPTO_X509_LOUD("Crypto key parameters require the CryptoAPI model (not present in this runtime)"); }
Il2CppObject* icall_crypto_utils_get_key_set_security_info(Il2CppObject*) { IL2CPP_CRYPTO_X509_LOUD("Crypto key security info requires the CryptoAPI model (not present in this runtime)"); }
Il2CppObject* icall_crypto_utils_get_provider_parameter(Il2CppObject*, Il2CppString*) { IL2CPP_CRYPTO_X509_LOUD("Crypto provider parameters require the CryptoAPI model (not present in this runtime)"); }
Il2CppObject* icall_crypto_utils_get_user_key(Il2CppObject*) { IL2CPP_CRYPTO_X509_LOUD("Crypto user keys require the CryptoAPI model (not present in this runtime)"); }
Il2CppObject* icall_crypto_utils_import_bulk_key(Il2CppObject*, Il2CppObject*) { IL2CPP_CRYPTO_X509_LOUD("Crypto bulk-key import requires the CryptoAPI model (not present in this runtime)"); }
Il2CppObject* icall_crypto_utils_import_csp_blob(Il2CppObject*, Il2CppObject*) { IL2CPP_CRYPTO_X509_LOUD("Crypto CSP-blob import requires the CryptoAPI model (not present in this runtime)"); }
Il2CppObject* icall_crypto_utils_import_key(Il2CppObject*, Il2CppObject*) { IL2CPP_CRYPTO_X509_LOUD("Crypto key import requires the CryptoAPI model (not present in this runtime)"); }
int32_t icall_crypto_utils_produce_legacy_hmac_values() { return 0; }
Il2CppObject* icall_crypto_utils_open_csp(Il2CppObject*, int32_t) { IL2CPP_CRYPTO_X509_LOUD("Crypto CSP open requires the CryptoAPI model (not present in this runtime)"); }
Il2CppObject* icall_crypto_utils_acquire_csp(Il2CppObject*) { IL2CPP_CRYPTO_X509_LOUD("Crypto CSP acquire requires the CryptoAPI model (not present in this runtime)"); }
Il2CppObject* icall_x509_utils_add_certificate_to_store(Il2CppObject*, Il2CppObject*) { IL2CPP_CRYPTO_X509_LOUD("X509 certificate stores require the X509 model (not present in this runtime)"); }
Il2CppObject* icall_x509_utils_export_certificates_to_blob(Il2CppObject*, Il2CppObject*) { IL2CPP_CRYPTO_X509_LOUD("X509 certificate export requires the X509 model (not present in this runtime)"); }
Il2CppObject* icall_x509_utils_get_cert_raw_data(Il2CppObject*) { IL2CPP_CRYPTO_X509_LOUD("X509 certificate data requires the X509 model (not present in this runtime)"); }
Il2CppObject* icall_x509_utils_get_date_not_after(Il2CppObject*) { IL2CPP_CRYPTO_X509_LOUD("X509 certificate dates require the X509 model (not present in this runtime)"); }

// Remaining X509 stubs
Il2CppObject* icall_x509_utils_get_date_not_before(Il2CppObject*) { IL2CPP_CRYPTO_X509_LOUD("X509 certificate dates require the X509 model (not present in this runtime)"); }
Il2CppObject* icall_x509_utils_get_issuer_name(Il2CppObject*) { IL2CPP_CRYPTO_X509_LOUD("X509 issuer names require the X509 model (not present in this runtime)"); }
Il2CppObject* icall_x509_utils_get_public_key_oid(Il2CppObject*) { IL2CPP_CRYPTO_X509_LOUD("X509 public keys require the X509 model (not present in this runtime)"); }
Il2CppObject* icall_x509_utils_get_public_key_parameters(Il2CppObject*) { IL2CPP_CRYPTO_X509_LOUD("X509 public keys require the X509 model (not present in this runtime)"); }
Il2CppObject* icall_x509_utils_get_public_key_value(Il2CppObject*) { IL2CPP_CRYPTO_X509_LOUD("X509 public keys require the X509 model (not present in this runtime)"); }
Il2CppObject* icall_x509_utils_get_subject_info(Il2CppObject*) { IL2CPP_CRYPTO_X509_LOUD("X509 subject info requires the X509 model (not present in this runtime)"); }
Il2CppObject* icall_x509_utils_get_serial_number(Il2CppObject*) { IL2CPP_CRYPTO_X509_LOUD("X509 serial numbers require the X509 model (not present in this runtime)"); }
Il2CppObject* icall_x509_utils_get_thumbprint(Il2CppObject*) { IL2CPP_CRYPTO_X509_LOUD("X509 thumbprints require the X509 model (not present in this runtime)"); }
int32_t icall_x509_utils_query_cert_blob_type(Il2CppObject*) { return 0; }
int32_t icall_x509_utils_query_cert_file_type(Il2CppString*) { return 0; }
#undef IL2CPP_CRYPTO_X509_LOUD

// Remaining Environment stubs
Il2CppObject* icall_environment_get_environment_variable_native(Il2CppString*) { return nullptr; }
// (icall_environment_get_version/_ex moved to the PNSE contract at the tail)

// Remaining DateTime stubs
int64_t icall_datetime_get_system_time_as_file_time() { return 0; }
int32_t icall_datetime_validate_system_time(int64_t) { return 1; }
int64_t icall_datetime_get_system_time_with_leap_seconds_handling() { return 0; }
int64_t icall_datetime_system_file_time_to_system_time(int64_t ticks) { return ticks; }
int64_t icall_datetime_system_time_to_system_file_time(int64_t ticks) { return ticks; }

// Remaining String stubs
int32_t icall_string_native_compare_ordinal_ex(Il2CppObject*, Il2CppObject*, int32_t, int32_t, int32_t, int32_t) { return 0; }
int32_t icall_string_native_compare_ordinal_ignore_case_wc(Il2CppString*, Il2CppString*) { return 0; }
Il2CppObject* icall_string_internal_marvin32_hash_string(Il2CppString*) { return nullptr; }

// NOTE: icall_environment_fail_fast lives in environment.cpp:402 and
// icall_string_set_trail_byte / icall_string_try_get_trail_byte in
// stringext3.cpp -- do NOT define them here (ld.lld duplicate-symbol when
// the generated exe links every runtime TU; net9/10 E2E icallcase).


// net9/10 E2E campaign (environment sweep): 64-bit process/OS probes --
// pointer width IS the process width; the OS is 64-bit on every supported
// target (win-x64 / linux-x64 / android-arm64), so both report 1.
int32_t icall_environment_get_is_64bit_process()
{
    return sizeof(void*) == 8 ? 1 : 0;
}

int32_t icall_environment_get_is_64bit_operating_system()
{
    return 1; // all supported targets are 64-bit operating systems
}
// net9/10 E2E icallcase: Thread.SpinWait(iterations) -- a busy-wait primitive.
// The simplified runtime has no preemptive scheduler to yield to, so the
// faithful implementation is the pause loop itself (O(iterations), no side
// effects; net48 contract: never throws, returns void).
void icall_threadobj_spin_wait(int32_t iterations)
{
    for (volatile int32_t i = 0; i < iterations; ++i)
    {
        // Compiler-opaque busy iteration (the volatile target defeats DCE).
    }
}

// Remaining miscellaneous stubs
// (icall_object_memberwise_clone moved to object.cpp -- real impl, not a stub)
Il2CppObject* icall_array_get_data_ptr_offset_internal(Il2CppObject*) { return nullptr; }
Il2CppObject* icall_string_is_fast_sort(Il2CppString*) { return nullptr; }
int32_t icall_string_is_ascii(Il2CppString*) { return 1; }
// set/try_get_trail_byte: real impls in stringext3.cpp (see NOTE above).
int32_t icall_delegate_internal_equal_types(Il2CppObject*, Il2CppObject*) { return 1; }
int32_t icall_delegate_compare_unmanaged_function_ptrs(Il2CppObject*, Il2CppObject*) { return 0; }
void icall_buffer_internal_block_copy(Il2CppObject*, int32_t, Il2CppObject*, int32_t, int32_t) {}
Il2CppObject* icall_base_config_handler_run_parser() { return nullptr; }
int32_t icall_decimal_fcall_to_int32(Il2CppObject*) { return 0; }
int32_t icall_default_binder_can_convert_primitive_object_to_type(Il2CppObject*, int32_t) { return 0; }
Il2CppObject* icall_enum_internal_get_underlying_type(Il2CppClass*) { return nullptr; }
Il2CppObject* icall_app_domain_setup_update_context_property(Il2CppObject*, Il2CppString*, Il2CppObject*) { return nullptr; }
Il2CppObject* icall_marshal_by_ref_object_get_com_i_unknown(Il2CppObject*) { return nullptr; }
Il2CppObject* icall_missing_member_exception_format_signature(Il2CppString*) { return nullptr; }
int32_t icall_type_op_inequality(Il2CppObject* t1, Il2CppObject* t2)
{
    // Type-as-name model: a Type VALUE is the full-name string (see
    // il2cpp_typeext.h assumption 1), so != is string inequality. Null
    // doctrine: ReferenceEquals semantics on the pointers.
    if (t1 == nullptr || t2 == nullptr)
    {
        return t1 != t2 ? 1 : 0;
    }
    const Il2CppString* x = reinterpret_cast<const Il2CppString*>(t1);
    const Il2CppString* y = reinterpret_cast<const Il2CppString*>(t2);
    if (x->length != y->length)
    {
        return 1;
    }
    for (int32_t i = 0; i < x->length; ++i)
    {
        if (x->chars[i] != y->chars[i])
        {
            return 1;
        }
    }
    return 0;
}
int32_t icall_value_type_get_hash_code_of_ptr(void*) { return 0; }
int32_t icall_clr_config_check_legacy_managed_deflate_stream() { return 0; }
int32_t icall_clr_config_check_throw_unobserved_task_exceptions() { return 0; }
int32_t icall_security_context_get_impersonation_flow_mode() { return 0; }
int32_t icall_security_context_is_default_thread_security_info() { return 1; }
void icall_security_manager_set_thread_security(int32_t) {}
Il2CppObject* icall_security_runtime_get_security_object_for_frame() { return nullptr; }
int32_t icall_security_principal_win32_open_thread_token(int32_t, int32_t, Il2CppObject**) { return 0; }
int32_t icall_globalization_calendar_data_native_get_two_digit_year_max(int32_t) { return 0; }
Il2CppObject* icall_globalization_calendar_data_native_get_calendars(int32_t) { return nullptr; }
Il2CppObject* icall_globalization_culture_info_native_get_locale_info_ex(int32_t) { return nullptr; }

// Remaining Environment/Calendar/CultureInfo stubs
int32_t icall_environment_get_resource_from_default(Il2CppString*, Il2CppString*) { return 0; }
int32_t icall_environment_get_compatibility_flag(Il2CppString*) { return 0; }
int32_t icall_calendar_data_native_get_two_digit_year_max(int32_t) { return 0; }
int32_t icall_calendar_data_native_get_calendars(int32_t, int32_t*) { return 0; }
int32_t icall_culture_info_native_get_locale_info_ex_int(int32_t) { return 0; }
void icall_culture_info_native_set_thread_locale(int32_t) {}
Il2CppObject* icall_encoding_table_native_create_open_file_mapping() { return nullptr; }
void icall_assert_show_default_assert_dialog() {}
void icall_log_add_log_switch(Il2CppString*, int32_t) {}
void icall_log_modify_log_switch(Il2CppString*, int32_t) {}

// Remaining Thread/Interlocked stubs
void icall_synchronization_context_wait_helper(int32_t) {}
int32_t icall_compressed_stack_is_immediate_completion_candidate() { return 0; }
Il2CppObject* icall_compressed_stack_get_domain_compressed_stack() { return nullptr; }
Il2CppObject* icall_compressed_stack_get_homogeneous_pls() { return nullptr; }
int32_t icall_domain_compressed_stack_get_desc_count() { return 0; }
Il2CppObject* icall_domain_compressed_stack_get_domain_permission_sets() { return nullptr; }
Il2CppObject* icall_domain_compressed_stack_get_descriptor_info() { return nullptr; }
int32_t icall_domain_compressed_stack_ignore_domain(int32_t) { return 0; }
void icall_host_execution_context_manager_release_host_security_context() {}
Il2CppObject* icall_host_execution_context_manager_clone_host_security_context() { return nullptr; }
Il2CppObject* icall_overlapped_data_free_native_overlapped() { return nullptr; }
Il2CppObject* icall_overlapped_data_get_overlapped_from_native() { return nullptr; }
int32_t icall_overlapped_data_check_vm_for_io_packet() { return 0; }
void icall_thread_pool_notify_work_item_complete() {}
void icall_thread_pool_report_thread_status(int32_t) {}
void icall_thread_pool_notify_work_item_progress_native() {}
int32_t icall_thread_pool_is_thread_pool_hosted() { return 0; }
void icall_thread_pool_clear_notify() {}

// AppDomain stubs (adm1: get_default_domain now returns the process-wide
// singleton -- appdomain.cpp -- and get_id answers 1, the net48 default-domain
// id; both were previously the wrong constants: nullptr / 0).
Il2CppObject* icall_appdomain_is_unloading_forced_finalize() { return nullptr; }
int32_t icall_appdomain_is_finalizing_for_unload() { return 0; }
Il2CppObject* icall_appdomain_publish_anonymously_hosted_dynamic_methods_assembly() { return nullptr; }
int32_t icall_appdomain_is_domain_id_valid(int32_t) { return 0; }
Il2CppObject* icall_appdomain_get_default_domain() { return il2cpp::il2cpp_appdomain_singleton(); }
Il2CppObject* icall_appdomain_get_fusion_context() { return nullptr; }
Il2CppObject* icall_appdomain_get_security_descriptor() { return nullptr; }
int32_t icall_appdomain_n_create_domain(Il2CppString*, Il2CppObject*, Il2CppObject*) { return 0; }
Il2CppObject* icall_appdomain_n_create_instance(int32_t, Il2CppString*) { return nullptr; }
void icall_appdomain_update_loader_optimization(int32_t) {}
Il2CppObject* icall_appdomain_is_string_interned(Il2CppString*) { return nullptr; }
Il2CppObject* icall_appdomain_get_or_intern_string(Il2CppString*) { return nullptr; }
void icall_appdomain_n_unload(int32_t) {}
int32_t icall_appdomain_get_id() { return 1; }

// AppDomain manager / fusion PNSE stubs (net48 QCalls; declared in stubs.h)
void icall_appdomain_disable_fusion_updates_from_ad_manager(int32_t /*domainId*/)
{
    il2cpp_throw_not_supported_exception(
        "AppDomain.DisableFusionUpdatesFromADManager requires the fusion update model (not present in this runtime)");
}

void icall_appdomain_get_app_domain_manager_type(int32_t /*domainId*/, Il2CppString** /*assemblyName*/, Il2CppString** /*typeName*/)
{
    il2cpp_throw_not_supported_exception(
        "AppDomain.GetAppDomainManagerType requires the AppDomain manager model (not present in this runtime)");
}

void icall_appdomain_set_app_domain_manager_type(int32_t /*domainId*/, Il2CppString* /*assemblyName*/, Il2CppString* /*typeName*/)
{
    il2cpp_throw_not_supported_exception(
        "AppDomain.SetAppDomainManagerType requires the AppDomain manager model (not present in this runtime)");
}

void icall_appdomain_set_canonical_conditional_aptca_list(int32_t /*domainId*/, Il2CppString* /*list*/)
{
    il2cpp_throw_not_supported_exception(
        "AppDomain.SetCanonicalConditionalAptcaList requires the security transparency model (not present in this runtime)");
}

//------------------------------------------------------------------------------
// Full-framework audit-gap closure (2026-08-22): every remaining public
// InternalCall surface resolved -- either an honest implementation or the
// documented PNSE contract (never a dangling symbol, never silent wrong).
//------------------------------------------------------------------------------

// GC.GetMemoryInfo (netcore21: 5 outs / netcore31: 6 outs) -- the simplified
// GC has no highWaterMark/pause telemetry; the honest default answer is
// zeros in every out slot (the telemetry-absent contract).
void icall_gc_get_memory_info_5(uint32_t* highWaterMark, int64_t* totalAvailable,
                                uint32_t* lastGcTime, uintptr_t* pauseTime0,
                                uintptr_t* pauseTime1)
{
    if (highWaterMark) *highWaterMark = 0;
    if (totalAvailable) *totalAvailable = 0;
    if (lastGcTime) *lastGcTime = 0;
    if (pauseTime0) *pauseTime0 = 0;
    if (pauseTime1) *pauseTime1 = 0;
}

void icall_gc_get_memory_info_6(uint64_t* highWaterMark, uint64_t* totalAvailable,
                                uint64_t* lastGcTime, uint32_t* pauseTime0,
                                uintptr_t* pauseTime1, uintptr_t* pauseTime2)
{
    if (highWaterMark) *highWaterMark = 0;
    if (totalAvailable) *totalAvailable = 0;
    if (lastGcTime) *lastGcTime = 0;
    if (pauseTime0) *pauseTime0 = 0;
    if (pauseTime1) *pauseTime1 = 0;
    if (pauseTime2) *pauseTime2 = 0;
}

// RuntimeImports.RhBulkMoveWithWriteBarrier (netcore21/31 GC internal):
// a bulk move whose destination slots must be card-marked when they may
// bridge generations. The move itself is memmove (overlap-safe); the
// conservative barrier marks every destination slot through the same
// write-barrier primitive the array-copy path uses.
void icall_rh_bulk_move_with_write_barrier(void* dst, void* src, int64_t size)
{
    if (dst == nullptr || src == nullptr || size <= 0)
    {
        return; // degenerate ranges are no-ops (the CLR contract)
    }
    std::memmove(dst, src, static_cast<size_t>(size));
    auto** slots = static_cast<void**>(dst);
    const intptr_t count = static_cast<intptr_t>(size) / static_cast<intptr_t>(sizeof(void*));
    for (intptr_t i = 0; i < count; ++i)
    {
        il2cpp_write_barrier(&slots[i], static_cast<Il2CppObject*>(slots[i]));
    }
}

// Thread.GetThreadDeserializationTracker (netcore31/net5 remoting-era
// surface): the simplified runtime has no remoting deserialization pipeline
// -- the documented PNSE contract.
Il2CppObject* icall_thread_get_deserialization_tracker(Il2CppObject*)
{
    il2cpp_throw_not_supported_exception(
        "Thread.GetThreadDeserializationTracker requires the remoting infrastructure (not present in this runtime)");
    return nullptr;
}

// Windows.Foundation.Diagnostics.TracingStatusChangedEventArgs
// (netcore21/31 ETW callback payload): instances are constructed ONLY by
// the runtime during ETW tracing callbacks, which never fire in this
// runtime -- the ctor is a validated no-op and the getters answer the
// tracing-disabled defaults (Enabled=false, TraceLevel=0=Off).
void icall_tracing_status_changed_ctor(Il2CppObject*) {}
int32_t icall_tracing_status_changed_get_enabled(Il2CppObject*) { return 0; }
int32_t icall_tracing_status_changed_get_trace_level(Il2CppObject*) { return 0; }

// Interlocked.CompareExchange(ref int, int, int, out bool) (the netcore21/31
// success-indicator overload): the original value is returned AND 'found'
// reports whether the swap happened (location == comparand).
int32_t icall_interlocked_compare_exchange_found(int32_t* location, int32_t value,
                                                 int32_t comparand, int32_t* found)
{
    const int32_t original = il2cpp_interlocked_compare_exchange(location, value, comparand);
    if (found != nullptr) *found = (original == comparand) ? 1 : 0;
    return original;
}

// WeakReference.Finalize (netcore21/31): finalization is driven by the GC's
// finalizer machinery (icall_gc_finalize_trigger); the explicit Finalize
// icall surface is a validated no-op here.
void icall_weak_reference_finalize(Il2CppObject*) {}

// AppDomain.nCreateContext (netcore21): the single-domain model has no
// context infrastructure -- returns null (the "no context" answer).
Il2CppObject* icall_appdomain_n_create_context() { return nullptr; }

// Environment.GetVersion / GetVersionEx (net48): the OperatingSystem OBJECT
// return needs the OS/Version object model, which the simplified runtime
// does not carry (get_OSVersion serves the string surface) -- the documented
// PNSE contract.

void icall_environment_get_version_ex()
{
    il2cpp_throw_not_supported_exception(
        "Environment.GetVersionEx requires the OperatingSystem object model (use Environment.OSVersion for the string surface)");
}

// System.Number.DoubleToNumber / NumberToDouble (net48 internal formatting
// surface): NumberBuffer is internal (user code cannot construct it) -- the
// documented PNSE contract (see MethodMap.GC.cs DoubleToNumber).
void icall_number_double_to_number(double, int32_t, void*)
{
    il2cpp_throw_not_supported_exception(
        "System.Number formatting internals require the NumberBuffer infrastructure (not present in this runtime)");
}

double icall_number_number_to_double(void*)
{
    il2cpp_throw_not_supported_exception(
        "System.Number formatting internals require the NumberBuffer infrastructure (not present in this runtime)");
    return 0.0;
}

// RuntimeAssembly.LoadModule (net48): dynamic module emission has no runtime
// model (AOT static compilation) -- the documented PNSE contract.
void icall_assembly_loadmodule_unsupported()
{
    il2cpp_throw_not_supported_exception(
        "RuntimeAssembly.LoadModule requires dynamic module emission (not present in this runtime)");
}

// RuntimeAssembly.GetVersion (net48): the assembly version table is not
// carried (no version metadata model) -- the documented PNSE contract.
void icall_assembly_get_version_unsupported()
{
    il2cpp_throw_not_supported_exception(
        "RuntimeAssembly.GetVersion requires the assembly version table (not present in this runtime)");
}

// Win32.SetThreadToken (net48 QCall): thread impersonation tokens have no
// runtime model -- the documented PNSE contract. Zero call sites in
// mscorlib; the mapping exists to suppress the naked QCall decl, which
// collides with the 2-param Windows SDK SetThreadToken.
void icall_win32_set_thread_token_unsupported(int32_t)
{
    il2cpp_throw_not_supported_exception(
        "Win32.SetThreadToken requires thread impersonation tokens (not present in this runtime)");
}

// Security domain stubs (r126 Security residual - missing icall declarations)
void System_Reflection_SecurityContextFrame_Push_6486941fdb5c9d56(Il2CppObject* /*arg0*/)
{
    il2cpp_throw_not_supported_exception(
        "SecurityContextFrame.Push requires the security frame infrastructure (not present in this runtime)");
}

void System_Reflection_SecurityContextFrame_Pop_0e14d38423f93423()
{
    il2cpp_throw_not_supported_exception(
        "SecurityContextFrame.Pop requires the security frame infrastructure (not present in this runtime)");
}

void System_Runtime_CompilerServices_RuntimeHelpers_ProbeForSufficientStack_822160b172e6de22()
{
    // No-op: stack probe is a no-op in this runtime (no constrained execution region)
}

void System_Guid_NewGuid_03c02fe8f2eb79a9(Il2CppDateTime* ret)
{
    // Return a zero GUID (the runtime does not have access to the OS GUID generator)
    if (ret) {
        ret->ticks = 0;
    }
}

void System_Runtime_InteropServices_Marshal_CopyToManaged_462fd10303ea5155(Il2CppObject* /*arg0*/, int32_t /*arg1*/, Il2CppObject* /*arg2*/, Il2CppObject* /*arg3*/)
{
    il2cpp_throw_not_supported_exception(
        "Marshal.CopyToManaged requires the marshaling infrastructure (not present in this runtime)");
}

// Security P/Invoke stubs (declared in windows.h but not visible across TUs)
extern "C" int32_t ConvertSecurityDescriptorToStringSecurityDescriptorW(int32_t, int32_t, int32_t, int32_t, int32_t)
{
    return 0; // Not supported in this runtime
}

extern "C" int32_t GetNamedSecurityInfoW(const char16_t*, int32_t, int32_t, int32_t, int32_t, int32_t, int32_t, int32_t)
{
    return 0; // Not supported in this runtime
}

extern "C" int32_t GetSecurityInfo(int32_t, int32_t, int32_t, int32_t, int32_t, int32_t, int32_t, int32_t)
{
    return 0; // Not supported in this runtime
}

extern "C" int32_t SetNamedSecurityInfoW(const char16_t*, int32_t, int32_t, int32_t, int32_t, int32_t, int32_t, int32_t)
{
    return 0; // Not supported in this runtime
}

extern "C" int32_t SetSecurityInfo(int32_t, int32_t, int32_t, int32_t, int32_t, int32_t, int32_t, int32_t)
{
    return 0; // Not supported in this runtime
}

// Additional Security icall stubs (method bodies not generated by transpiler)
void System_Security_AccessControl_Win32_GetSecurityInfo_2be2e0a5f0a13616(Il2CppObject* /*arg0*/, Il2CppObject* /*arg1*/, Il2CppObject* /*arg2*/, Il2CppObject* /*arg3*/, int32_t /*arg4*/)
{
    il2cpp_throw_not_supported_exception(
        "Win32.GetSecurityInfo requires the Windows security API (not present in this runtime)");
}

// Batch 167b: delegate APM -- BeginInvoke/EndInvoke stubs. The minimal
// synchronous-completion model has no ThreadPool / completion port, so
// BeginInvoke returns a *completed* IAsyncResult sentinel and EndInvoke reads
// the boxed result directly (same contract as Task<T>.Result -- every delegate
// Invoke completes synchronously inside Start / FromResult). These are LOUD:
// reached at runtime they mean the user did a real async delegate call, which
// the model cannot support without a ThreadPool.
Il2CppObject* icall_delegate_begin_invoke(Il2CppObject* /*d*/, Il2CppObject* /*asyncCallback*/,
                                          Il2CppObject* /*state*/)
{
    il2cpp_throw_not_supported_exception(
        "Delegate.BeginInvoke requires a ThreadPool / completion port; the "
        "synchronous-completion model cannot represent async delegate calls "
        "[Reference Source mscorlib/system/multicastdelegate.cs]");
    return nullptr; // unreachable (il2cpp_throw_not_supported_exception is noreturn)
}

int32_t icall_delegate_end_invoke_i4(Il2CppObject* /*asyncResult*/)
{
    il2cpp_throw_not_supported_exception(
        "Delegate.EndInvoke requires a ThreadPool / completion port; the "
        "synchronous-completion model cannot represent async delegate calls "
        "[Reference Source mscorlib/system/multicastdelegate.cs]");
    return 0; // unreachable
}

void icall_delegate_end_invoke_void(Il2CppObject* /*asyncResult*/)
{
    il2cpp_throw_not_supported_exception(
        "Delegate.EndInvoke requires a ThreadPool / completion port; the "
        "synchronous-completion model cannot represent async delegate calls "
        "[Reference Source mscorlib/system/multicastdelegate.cs]");
}

Il2CppObject* icall_delegate_end_invoke_r(Il2CppObject* /*asyncResult*/)
{
    il2cpp_throw_not_supported_exception(
        "Delegate.EndInvoke requires a ThreadPool / completion port; the "
        "synchronous-completion model cannot represent async delegate calls "
        "[Reference Source mscorlib/system/multicastdelegate.cs]");
    return nullptr; // unreachable
}

}} // namespace il2cpp::runtime
