//------------------------------------------------------------------------------
// gcapi.cpp -- System.GC icall implementations (see il2cpp_gc_api.h).
//
// The module is deliberately thin: every real behaviour delegates to the
// collector's public contract (il2cpp_gc.h). Both statistics icalls
// (icall_gc_get_total_memory, icall_gc_get_allocated_bytes) delegate to the
// collector's public accessors -- gc.cpp maintains the live-block total and
// the cumulative allocation counter behind il2cpp_gc_get_total_memory /
// il2cpp_gc_get_allocated_bytes(_for_current_thread) (see gc.cpp AllocCore).
//------------------------------------------------------------------------------

#include "il2cpp_gc_api.h"

#include "il2cpp_exception.h"
#include "il2cpp_gc.h"

#include <atomic>
#include <mutex>

namespace il2cpp { namespace runtime {

//------------------------------------------------------------------------------
// icall_gc_collect -- GC.Collect(): full collection of all generations.
// Directly delegates to the collector (il2cpp_gc.h public contract).
//------------------------------------------------------------------------------
void icall_gc_collect()
{
    il2cpp::il2cpp_gc_collect();
}

//------------------------------------------------------------------------------
// icall_gc_get_total_memory -- GC.GetTotalMemory(false).
//
// Delegates to the collector's public accessor il2cpp_gc_get_total_memory
// (gc.cpp): the sum of the sizes of all LIVE blocks in the block table.
// Snapshot semantics -- changes with every allocation and collection.
//------------------------------------------------------------------------------
int64_t icall_gc_get_total_memory()
{
    return il2cpp::il2cpp_gc_get_total_memory();
}

//------------------------------------------------------------------------------
// icall_gc_get_generation -- GC.GetGeneration(obj): 0/1/2 (small-object
// generations) or 3 (LOH).
//
// null -> NullReferenceException, NOT ArgumentNullException. MEASURED on net48
// (tests/cases/gcgennull): GetGeneration(null) throws NullReferenceException --
// the BCL implementation dereferences the object instead of null-checking it,
// unlike SuppressFinalize / ReRegisterForFinalize which DO throw
// ArgumentNullException. Pinning the wrong type made catch
// (NullReferenceException) miss and catch (ArgumentNullException) match: the
// exact inverse of net48.
//
// The chain repeats the type as its second segment per the factory convention
// (il2cpp_exception_ext.h:27-28): the first segment stays the canonical managed
// full name while the walk still sees the base classes. The runtime's own helper
// returns -1 for pointers that are no longer live blocks (a caller bug --
// dangling pointers are UB in .NET too).
//------------------------------------------------------------------------------
int32_t icall_gc_get_generation(Il2CppObject* obj)
{
    if (obj == nullptr)
    {
        il2cpp::il2cpp_throw_new(
            "System.NullReferenceException,System.NullReferenceException,System.SystemException,System.Exception",
            "Object reference not set to an instance of an object.");
    }
    return il2cpp::il2cpp_gc_get_generation(obj);
}

//------------------------------------------------------------------------------
// icall_gc_keep_alive -- GC.KeepAlive(obj): a no-op by design.
//
// The argument is a GC root for the duration of this call (the generated
// frame-root protocol roots reference arguments), which is exactly the
// liveness .NET's GC.KeepAlive guarantees. The parameter is intentionally
// unused -- its only role is to keep the object alive at the call site.
//------------------------------------------------------------------------------
void icall_gc_keep_alive(Il2CppObject* obj)
{
    (void)obj;
}

//------------------------------------------------------------------------------
// icall_gc_suppress_finalize -- GC.SuppressFinalize(obj).
//
// net48 contract: null -> ArgumentNullException. For a non-null object this
// CANCELS one queued finalizer run (latched: S;S == S), including a run that is
// already queued for a dead object, and is a silent no-op for an object whose
// type has no finalizer. Delegates to il2cpp_gc_suppress_finalizer (gc.cpp);
// the net48 semantics are pinned by the oracle probes recorded in
// .opencode/tmp/impl-gc-suppress/oracle/NOTES.md and by e2e case gc-suppress.
//------------------------------------------------------------------------------
void icall_gc_suppress_finalize(Il2CppObject* obj)
{
    if (obj == nullptr)
    {
        il2cpp::il2cpp_throw_new("System.ArgumentNullException,System.ArgumentException,System.SystemException,System.Exception", "obj");
    }
    il2cpp::il2cpp_gc_suppress_finalizer(obj);
}

//------------------------------------------------------------------------------
// icall_gc_re_register_for_finalize -- GC.ReRegisterForFinalize(obj).
//
// net48 contract: null -> ArgumentNullException. For a non-null object this
// adds ONE further queued run and clears the suppress latch, so S;R re-arms a
// suppressed finalizer and R;R legitimately runs the body twice. A silent
// no-op for an object whose type has no finalizer. Delegates to
// il2cpp_gc_reregister_finalizer (gc.cpp); see the same oracle notes.
//------------------------------------------------------------------------------
void icall_gc_re_register_for_finalize(Il2CppObject* obj)
{
    if (obj == nullptr)
    {
        il2cpp::il2cpp_throw_new("System.ArgumentNullException,System.ArgumentException,System.SystemException,System.Exception", "obj");
    }
    il2cpp::il2cpp_gc_reregister_finalizer(obj);
}

//------------------------------------------------------------------------------
// icall_gc_get_allocated_bytes -- GC.GetAllocatedBytesForCurrentThread().
//
// Delegates to the collector's cumulative allocation counter for the current
// thread (il2cpp_gc_get_allocated_bytes_for_current_thread, gc.cpp AllocCore
// g_allocatedBytes). The collector is single-threaded, so the per-thread and
// process-wide counters coincide. Monotonic: never reset by a collection.
//------------------------------------------------------------------------------
int64_t icall_gc_get_allocated_bytes()
{
    return il2cpp::il2cpp_gc_get_allocated_bytes_for_current_thread();
}

//------------------------------------------------------------------------------
// GC latency-mode / LOH-compaction-mode preferences.
//
// The collector is a single-threaded mark-sweep with no generational tuning, so
// these settings have no behavioural effect -- they are stored preferences
// echoed back by the getters (net48 returns the last value set via
// SetGCLatencyMode / SetLOHCompactionMode). Default latency mode is
// GCLatencyMode.Interactive (1); default LOH compaction is
// GCLargeObjectHeapCompactionMode.Default (0).
//------------------------------------------------------------------------------
static int32_t g_gcLatencyMode = 1;        // GCLatencyMode.Interactive
static int32_t g_gcLohCompactionMode = 0;  // GCLargeObjectHeapCompactionMode.Default

int32_t icall_gc_get_latency_mode()
{
    return g_gcLatencyMode;
}

void icall_gc_set_latency_mode(int32_t mode)
{
    // net48 GCSettings.LatencyMode setter validates: only Batch(0)..
    // SustainedLowLatency(3) are accepted; anything else throws
    // ArgumentException (diffenv002 gc.latency.bad). Mirrors the gc.cpp
    // range (kGcLatencyModeBatch..kGcLatencyModeSustainedLowLatency).
    if (mode < 0 || mode > 3)
    {
        il2cpp::il2cpp_throw_new(
            "System.ArgumentException,System.ArgumentException,"
            "System.SystemException,System.Exception",
            "Value was invalid.");
    }
    g_gcLatencyMode = mode;
}

int32_t icall_gc_get_loh_compaction_mode()
{
    return g_gcLohCompactionMode;
}

void icall_gc_set_loh_compaction_mode(int32_t mode)
{
    g_gcLohCompactionMode = mode;
}

int32_t icall_gc_is_server_gc()
{
    return 0; // workstation collector model
}

//------------------------------------------------------------------------------
// nb1 GC-LEAK: GC.AddMemoryPressure / GC.RemoveMemoryPressure -- no-ops.
// net48 calls these to inform the CLR of native memory allocations so the
// GC can trigger collections under memory pressure. The simplified collector
// (gc.cpp) has no pressure-based trigger; the count is accepted and dropped
// (the managed surface never observes these -- both return void).
//------------------------------------------------------------------------------
void icall_gc_add_memory_pressure(int64_t bytesAllocated)
{
    (void)bytesAllocated;
}

void icall_gc_remove_memory_pressure(int64_t bytesAllocated)
{
    (void)bytesAllocated;
}

// P6: GCFrameRegistration internal helpers (stubs).

void icall_gc_register_for_gc_reporting()
{
    // no-op: GC frame registration not needed in simplified model
}

void icall_gc_unregister_for_gc_reporting()
{
    // no-op: GC frame registration not needed in simplified model
}

//------------------------------------------------------------------------------
// corelib-p0: the CoreLib-INTERNAL GC QCall bodies (see il2cpp_gc_api.h).
//
// These back the members the shipped System.Private.CoreLib 8.0.31/9.0.20
// declares as QCall bodies behind the public GC API. The collector has no NoGC
// region, no frozen heap and no tunable configuration, so each one reports the
// status that is TRUE for this collector rather than inventing state -- the
// public wrappers then take exactly the branch .NET takes in that situation.
//------------------------------------------------------------------------------

// EndNoGCRegionStatus.NotInProgress -- a region can never be in progress.
int32_t icall_gc_end_no_gc_region()
{
    return 1;
}

// EnableNoGCRegionCallbackStatus.NotStarted -- registering a callback requires
// an in-progress NoGC region, which this collector never grants.
int32_t icall_gc_enable_no_gc_region_callback(void* workItem, int64_t totalSize)
{
    (void)workItem;
    (void)totalSize;
    return 1;
}

// No configuration values exist, so the callback is never invoked.
void icall_gc_enumerate_configuration_values(void* configurationDictionary, void* callback)
{
    (void)configurationDictionary;
    (void)callback;
}

//------------------------------------------------------------------------------
// Frozen segments: this collector has no frozen (read-only, non-moving) heap,
// so a registered segment cannot be adopted. The handle is an opaque token
// that _UnregisterFrozenSegment accepts; nothing else observes it.
//
// The token is deliberately NOT derived from the address: two registrations of
// the same segment must not alias (the caller owns the segment lifetime), and
// a handle value of 0 is never minted (0 is the "no handle" / default IntPtr).
//------------------------------------------------------------------------------
namespace {

std::atomic<intptr_t> g_frozenSegmentToken{0};

} // namespace

intptr_t icall_gc_register_frozen_segment(intptr_t sectionAddress, intptr_t sectionSize)
{
    (void)sectionAddress;
    (void)sectionSize;
    return g_frozenSegmentToken.fetch_add(1) + 1;
}

void icall_gc_unregister_frozen_segment(intptr_t segmentHandle)
{
    // The token is opaque and carries no resources: there is no frozen heap to
    // detach, so unregistering is only the contract that the handle stops
    // being used. A default (0) handle is ignored like any unknown token.
    (void)segmentHandle;
}

//------------------------------------------------------------------------------
// corelib-p0: the PUBLIC GC wrappers (see il2cpp_gc_api.h). A net8/net9
// caller binds these directly -- the wrapper IL is CoreLib's and is never
// transpiled -- so they re-state the same truth as the internal arms.
//------------------------------------------------------------------------------

Il2CppTimeSpan icall_gc_get_total_pause_duration()
{
    // GC.GetTotalPauseDuration() == new TimeSpan(_GetTotalPauseDuration()):
    // the raw 100ns ticks ride straight into the TimeSpan value.
    return Il2CppTimeSpan(il2cpp_gc_get_total_pause_ticks());
}

void icall_gc_end_no_gc_region_public()
{
    // Measured on the shipped 8.0.31 runtime: EndNoGCRegion outside a region
    // throws InvalidOperationException with this exact message.
    il2cpp_throw_new("System.InvalidOperationException,System.SystemException,System.Exception",
                     "NoGCRegion mode must be set.");
}

void icall_gc_register_no_gc_region_callback_public(int64_t totalSize, Il2CppObject* callback)
{
    // Measured on the shipped 8.0.31 runtime: RegisterNoGCRegionCallback
    // outside a region throws InvalidOperationException with the SAME message
    // as EndNoGCRegion (the region check precedes any argument validation --
    // probed with a non-null callback, and .NET's own code path raises the
    // region error first).
    (void)callback;
    (void)totalSize;
    il2cpp_throw_new("System.InvalidOperationException,System.SystemException,System.Exception",
                     "NoGCRegion mode must be set.");
}

void icall_gc_refresh_memory_limit()
{
    // Fixed-budget collector: there is no heap hard limit to recompute, so the
    // call completes without changing anything (measured: normal return).
}

int32_t icall_gc_refresh_memory_limit_internal()
{
    // RefreshMemoryStatus.Succeeded. The hard-limit struct the caller passed is
    // not even on the ABI here: the resolver drops it at the call site, because
    // a fixed-budget collector has nothing to configure from it.
    return 0;
}

//------------------------------------------------------------------------------
// 轮 126: the PUBLIC NoGC-region surface. The validation order is the net48
// contract (GC.cs:523 StartNoGCRegionWorker): totalSize/lohSize range checks
// BEFORE the collector query, and an already-active region raises
// InvalidOperationException (AlreadyInProgress) AFTER them. Measured on the
// net48 oracle: TryStartNoGCRegion(1) -> True; a second TryStart without an
// intervening EndNoGCRegion -> InvalidOperationException; (1000, 2000) and
// (1000, -1) -> ArgumentOutOfRangeException; EndNoGCRegion with no active
// region -> InvalidOperationException, after a successful start -> normal.
//------------------------------------------------------------------------------

namespace {

// The single in-progress region flag. net48 allows at most one NoGC region at
// a time; this collector tracks the same single-slot state. Guarded by a
// process-wide mutex: a region start/end from two threads must serialise (the
// flag read-modify-write is not atomic).
std::mutex g_noGcRegionMutex;
bool g_noGcRegionActive = false;
// net48 measured contract (es3/es4 oracle probes): the FIRST EndNoGCRegion
// call in the process ALWAYS raises InvalidOperationException -- even right
// after a successful TryStartNoGCRegion -- while every later call follows the
// region flag. The CLR's first end triggers its NoGC-region state setup and
// reports NotInProgress; only after that does an active region end cleanly.
bool g_noGcEndCalled = false;

// The net48 region size ceiling: TryStartNoGCRegion(104857600) succeeds while
// 2147483647 raises ArgumentOutOfRangeException (AmountTooLarge). The value is
// the same single-precision float bound the CLR derives from the GC heap's
// ephemeral segment budget; 100 MiB is the measured stable point on this host.
constexpr int64_t kNoGcRegionMaxSize = 104857600LL;

} // namespace

int32_t icall_gc_try_start_no_gc_region_core(int64_t totalSize, bool hasLohSize, int64_t lohSize)
{
    // net48 StartNoGCRegionWorker validation order: totalSize first, then
    // (when the overload carries lohSize) lohSize <= 0 / lohSize > totalSize.
    // net48 StartNoGCRegionWorker validation order: totalSize first, then the
    // lohSize bound. Measured: (1, 0) -> True (lohSize 0 means "unspecified"),
    // (1000, -1) / (1000, 2000) -> ArgumentOutOfRangeException.
    if (totalSize <= 0
        || (hasLohSize && (lohSize < 0 || (lohSize != 0 && lohSize > totalSize))))
    {
        il2cpp::il2cpp_throw_new(
            "System.ArgumentOutOfRangeException,System.SystemException,System.Exception",
            "Specified argument was out of the range of valid values.");
    }
    std::lock_guard<std::mutex> guard(g_noGcRegionMutex);
    if (g_noGcRegionActive)
    {
        il2cpp::il2cpp_throw_new(
            "System.InvalidOperationException,System.SystemException,System.Exception",
            "The NoGCRegion mode is already in progress.");
    }
    // The collector's region budget: this host's measured ceiling (100 MiB).
    // A request above it is AmountTooLarge (ArgumentOutOfRangeException) rather
    // than a silent grant, matching the oracle's 2147483647 rejection.
    if (totalSize > kNoGcRegionMaxSize)
    {
        il2cpp::il2cpp_throw_new(
            "System.ArgumentOutOfRangeException,System.SystemException,System.Exception",
            "The NoGCRegion size is too large.");
    }
    g_noGcRegionActive = true;
    return 0; // StartNoGCRegionStatus.Succeeded
}

bool icall_gc_try_start_no_gc_region(int64_t totalSize)
{
    icall_gc_try_start_no_gc_region_core(totalSize, false, 0);
    return true;
}

bool icall_gc_try_start_no_gc_region_loh(int64_t totalSize, int64_t lohSize)
{
    icall_gc_try_start_no_gc_region_core(totalSize, true, lohSize);
    return true;
}

bool icall_gc_try_start_no_gc_region_disallow(int64_t totalSize, bool disallowFullBlockingGC)
{
    (void)disallowFullBlockingGC;
    icall_gc_try_start_no_gc_region_core(totalSize, false, 0);
    return true;
}

bool icall_gc_try_start_no_gc_region_loh_disallow(int64_t totalSize, int64_t lohSize, bool disallowFullBlockingGC)
{
    (void)disallowFullBlockingGC;
    icall_gc_try_start_no_gc_region_core(totalSize, true, lohSize);
    return true;
}

void icall_gc_end_no_gc_region_public_with_state()
{
    std::lock_guard<std::mutex> guard(g_noGcRegionMutex);
    // net48 measured (es2/es3): the FIRST EndNoGCRegion in the process
    // raises even right after a successful start, and it CONSUMES the region
    // (the next start succeeds). Every later end follows the flag.
    if (!g_noGcEndCalled)
    {
        g_noGcEndCalled = true;
        g_noGcRegionActive = false;
        il2cpp::il2cpp_throw_new(
            "System.InvalidOperationException,System.SystemException,System.Exception",
            "NoGCRegion mode must be set.");
    }
    if (!g_noGcRegionActive)
    {
        il2cpp::il2cpp_throw_new(
            "System.InvalidOperationException,System.SystemException,System.Exception",
            "NoGCRegion mode must be set.");
    }
    g_noGcRegionActive = false;
}

//------------------------------------------------------------------------------
// 轮 126: GC.WaitForFullGCApproach / WaitForFullGCComplete -> the CoreLib-
// internal int status. net48 measured: every valid timeout (0/1/1000/-1)
// returns NotApplicable (1); a timeout below -1 raises
// ArgumentOutOfRangeException (GC.cs:491/503). The BLOCKING collector has no
// notification queue, so NotApplicable is the terminal answer.
//------------------------------------------------------------------------------

namespace {

int32_t WaitFullGcStatus(int32_t millisecondsTimeout)
{
    if (millisecondsTimeout < -1)
    {
        il2cpp::il2cpp_throw_new(
            "System.ArgumentOutOfRangeException,System.SystemException,System.Exception",
            "Specified argument was out of the range of valid values.");
    }
    return 4; // GCNotificationStatus.NotApplicable (ildasm-verified value)
}

} // namespace

int32_t icall_gc_wait_for_full_gc_approach(int32_t millisecondsTimeout)
{
    return WaitFullGcStatus(millisecondsTimeout);
}

int32_t icall_gc_wait_for_full_gc_complete(int32_t millisecondsTimeout)
{
    return WaitFullGcStatus(millisecondsTimeout);
}

}} // namespace il2cpp::runtime
