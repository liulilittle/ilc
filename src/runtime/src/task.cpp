//------------------------------------------------------------------------------
// task.cpp -- System.Threading.Tasks minimal synchronous surface (batch
// 155d + 156c): completed Task<T> (Task.FromResult) + the async state-machine
// surface. The async builder rides as a Task: Create() makes an incomplete
// task, SetResult completes it with the boxed value, get_Task() returns it.
// The transpiler lowers Start<T>(ref sm) to a DIRECT call of the generated
// MoveNext (synchronous completion -- every awaited task is completed, so
// the state machine runs to completion inside Start); the runtime never
// invokes generated code. AwaitUnsafeOnCompleted / OnCompleted /
// UnsafeOnCompleted are unreachable at runtime and throw loudly.
//------------------------------------------------------------------------------
#include "il2cpp_task.h"
#include "il2cpp_boxing_ext.h" // icall_box_double / icall_unbox_double (batch 163)
#include "il2cpp_boxing_ext2.h" // icall_box_long / icall_unbox_long (batch 160)
#include "il2cpp_exception_ext.h"
#include "il2cpp_gc.h"
#include "il2cpp_gcroot.h"
#include "il2cpp_pinvoke.h"
#include "il2cpp_runtime.h"
#include "il2cpp_delegate_ext.h" // icall_multicast_invoke_r_void / _r (Run(Func<Task>))
#include "threadpool.h" // il2cpp_threadpool_queue_work_item_delegate (Run(Action))

#include <mutex> // std::mutex (the RunJobPack job table, cross-platform)
#include <condition_variable> // std::condition_variable (Task.Wait completion signal)

using il2cpp::Il2CppObject;

namespace {

il2cpp::Il2CppClass System_Threading_Tasks_Task_1_class = {
    "System.Threading.Tasks.Task`1",        // name
    static_cast<int32_t>(sizeof(il2cpp::Il2CppTask)), // instanceSize
    // batch 156d: bit 1 = result, bit 3 = exception (the faulted-task
    // type-name string).
    0b01010u,                               // refFieldBitmap
    2,                                      // refFieldCount
    nullptr, nullptr, 0, nullptr, 0,
};

bool g_taskRegistered = false;

void EnsureTaskRegistered()
{
    if (g_taskRegistered) return;
    il2cpp_class_register(&System_Threading_Tasks_Task_1_class);
    g_taskRegistered = true;
}

} // namespace

namespace il2cpp::runtime {

// Task.FromResult<T>(T): a completed task carrying the boxed value.
Il2CppObject* icall_task_from_result(int32_t value)
{
    EnsureTaskRegistered();
    // The fresh task is the only allocation in this icall; the boxed value
    // is a frame-rooted parameter, so no collection can invalidate it
    // between the allocation and the result write.
    auto* task = reinterpret_cast<il2cpp::Il2CppTask*>(
        il2cpp_object_new(&System_Threading_Tasks_Task_1_class));
    task->result = reinterpret_cast<Il2CppObject*>(il2cpp::il2cpp_box_int32(nullptr, value));
    il2cpp_write_barrier(reinterpret_cast<void**>(&task->result),
                         reinterpret_cast<Il2CppObject*>(task->result));
    task->isCompleted = 1;
    return reinterpret_cast<Il2CppObject*>(task);
}

// batch 160: Task<long>.FromResult<int64> -- the int64 carrier (Int64 box,
// full 64-bit payload). The int32 variant above stays for Task<int>.
Il2CppObject* icall_task_from_result_l(int64_t value)
{
    EnsureTaskRegistered();
    auto* task = reinterpret_cast<il2cpp::Il2CppTask*>(
        il2cpp_object_new(&System_Threading_Tasks_Task_1_class));
    task->result = icall_box_long(value);
    il2cpp_write_barrier(reinterpret_cast<void**>(&task->result), task->result);
    task->isCompleted = 1;
    return reinterpret_cast<Il2CppObject*>(task);
}

// batch 163: Task<double>.FromResult<double> -- boxed double carrier.
Il2CppObject* icall_task_from_result_d(double value)
{
    EnsureTaskRegistered();
    auto* task = reinterpret_cast<il2cpp::Il2CppTask*>(
        il2cpp_object_new(&System_Threading_Tasks_Task_1_class));
    task->result = icall_box_double(value);
    il2cpp_write_barrier(reinterpret_cast<void**>(&task->result), task->result);
    task->isCompleted = 1;
    return reinterpret_cast<Il2CppObject*>(task);
}

// batch 163: Task<string>.FromResult<string> -- the string object directly
// (strings ARE managed objects; no box).
Il2CppObject* icall_task_from_result_s(Il2CppObject* value)
{
    EnsureTaskRegistered();
    auto* task = reinterpret_cast<il2cpp::Il2CppTask*>(
        il2cpp_object_new(&System_Threading_Tasks_Task_1_class));
    task->result = value;
    il2cpp_write_barrier(reinterpret_cast<void**>(&task->result), value);
    task->isCompleted = 1;
    return reinterpret_cast<Il2CppObject*>(task);
}

// batch 165: Task<float>.FromResult<float> -- Single box carrier (the M4 ABI
// carries float as double; icall_box_float stores the double at the aligned slot).
Il2CppObject* icall_task_from_result_f(double value)
{
    EnsureTaskRegistered();
    auto* task = reinterpret_cast<il2cpp::Il2CppTask*>(
        il2cpp_object_new(&System_Threading_Tasks_Task_1_class));
    auto* boxed = icall_box_float(value);
    task->result = boxed;
    il2cpp_write_barrier(reinterpret_cast<void**>(&task->result), boxed);
    task->isCompleted = 1;
    return reinterpret_cast<Il2CppObject*>(task);
}

// batch 165: Task<ulong>.FromResult<ulong> -- UInt64 box carrier (the int64_t
// param is the bit-preserving slot read; icall_box_ulong takes uint64_t).
Il2CppObject* icall_task_from_result_u(int64_t value)
{
    EnsureTaskRegistered();
    auto* task = reinterpret_cast<il2cpp::Il2CppTask*>(
        il2cpp_object_new(&System_Threading_Tasks_Task_1_class));
    auto* boxed = icall_box_ulong(static_cast<uint64_t>(value));
    task->result = boxed;
    il2cpp_write_barrier(reinterpret_cast<void**>(&task->result), boxed);
    task->isCompleted = 1;
    return reinterpret_cast<Il2CppObject*>(task);
}

// batch VT (ValueType carrier): Task<decimal>.FromResult -- the 16-byte
// decimal box carrier (the value arrives pointer-shaped, the icall_box_decimal
// convention).
Il2CppObject* icall_task_from_result_dec(const Il2CppDecimal* value)
{
    EnsureTaskRegistered();
    auto* task = reinterpret_cast<il2cpp::Il2CppTask*>(
        il2cpp_object_new(&System_Threading_Tasks_Task_1_class));
    auto* boxed = icall_box_decimal(value);
    task->result = boxed;
    il2cpp_write_barrier(reinterpret_cast<void**>(&task->result), boxed);
    task->isCompleted = 1;
    return reinterpret_cast<Il2CppObject*>(task);
}

// batch 166: Task.Delay(int). The synchronous-completion model cannot
// represent a REAL delay (every awaited task completes synchronously inside
// Start -- there is no suspension, so a pending timer could never wake the
// state machine). net48 semantics: Task.Delay(0) returns an ALREADY-
// COMPLETED task (IsCompleted == True -- the zero-dueTime fast path); any
// ms > 0 throws NotSupportedException LOUDLY at runtime (the value is only
// known there; a transpile-time gate cannot see non-constant arguments).
// This keeps Task.Delay(0) -- the common test/synchronization idiom --
// byte-exact against net48 while every real delay stays a loud error.
Il2CppObject* icall_task_delay(int32_t milliseconds)
{
    if (milliseconds == 0)
    {
        EnsureTaskRegistered();
        auto* task = reinterpret_cast<il2cpp::Il2CppTask*>(
            il2cpp_object_new(&System_Threading_Tasks_Task_1_class));
        task->result = nullptr;
        task->isCompleted = 1;
        return reinterpret_cast<Il2CppObject*>(task);
    }
    il2cpp::il2cpp_throw_new("System.NotSupportedException,System.Exception",
        "Task.Delay(n>0) is not representable in the synchronous-completion model "
        "(no suspension: every awaited task completes inside Start).");
}

// Task<T>.Result -- boxed result (completed-task contract). batch 156d:
// a FAULTED task throws. batch 162: Task.Result wraps in AggregateException
// (net48 semantics -- the pinned zh-CN message); the AWAITER path
// (icall_task_get_result_original) rethrows the ORIGINAL stored type (net48
// GetAwaiter().GetResult() unwraps AggregateException).
namespace {
void ThrowFaultedAggregate()
{
    il2cpp::il2cpp_throw_new("System.AggregateException,System.Exception",
        "\xE5\x8F\x91\xE7\x94\x9F\xE4\xB8\x80\xE4\xB8\xAA\xE6\x88\x96\xE5\xA4\x9A\xE4\xB8\xAA\xE9\x94\x99\xE8\xAF\xAF\xE3\x80\x82");
}
void ThrowFaultedOriginal(il2cpp::Il2CppTask* task)
{
    auto* carrier = task->exception;
    if (carrier == nullptr)
    {
        il2cpp::il2cpp_throw_new("System.Exception,System.Exception",
            "The task faulted (async state machine exception).");
    }
    // batch 162/156d: the stored value is the CATCH CARRIER -- an instance of
    // the exception's OWN class (il2cpp_exception_carrier_new_hresult at the
    // async builder SetException site), NOT a managed string. Its klass name
    // IS the type name that the catch side needs to match; il2cpp_throw_new
    // takes the base-chain whose first segment is the thrown type, and
    // il2cpp_exception_matches handles a single full-name segment (the
    // whole-string exact arm) and a dotless short arm, so the klass name
    // alone rethrows a catch-compatible chain. Treating the carrier as an
    // Il2CppString* here read the object header as string length/chars and
    // produced a garbage type name (the crash this arm fixes).
    const char* shortName = carrier->klass->name;
    il2cpp::il2cpp_throw_new(shortName != nullptr ? shortName : "System.Exception,System.Exception",
        "The task faulted (async state machine exception).");
}
} // namespace
int32_t icall_task_get_result(Il2CppObject* self)
{
    if (self == nullptr)
    {
        il2cpp::il2cpp_throw_null_reference_exception(nullptr);
    }
    auto* task = reinterpret_cast<il2cpp::Il2CppTask*>(self);
    if (task->exception != nullptr)
    {
        ThrowFaultedAggregate();
    }
    if (task->isCompleted != 1)
    {
        il2cpp::il2cpp_throw_invalid_operation_exception("The task is not completed.");
    }
    return il2cpp::il2cpp_unbox_int32(task->result);
}

// TaskAwaiter<T>.GetResult() -- batch 162: rethrows the ORIGINAL stored
// exception type (net48 GetAwaiter().GetResult() unwraps AggregateException
// wrapped by Task.Result). The stored value is the M-model catch variable:
// the exception's SHORT type name (managed string).
int32_t icall_task_get_result_original(Il2CppObject* self)
{
    if (self == nullptr)
    {
        il2cpp::il2cpp_throw_null_reference_exception(nullptr);
    }
    auto* task = reinterpret_cast<il2cpp::Il2CppTask*>(self);
    if (task->exception != nullptr)
    {
        ThrowFaultedOriginal(task);
    }
    if (task->isCompleted != 1)
    {
        il2cpp::il2cpp_throw_invalid_operation_exception("The task is not completed.");
    }
    return il2cpp::il2cpp_unbox_int32(task->result);
}

// Task<long>.Result -- int64 carrier (batch 160). The stored box is the
// Int64 box (icall_box_long) carrying the full 8-byte payload. batch 162:
// faulted -> wrapped in AggregateException (net48 Task.Result semantics).
int64_t icall_task_get_result_l(Il2CppObject* self)
{
    if (self == nullptr)
    {
        il2cpp::il2cpp_throw_null_reference_exception(nullptr);
    }
    auto* task = reinterpret_cast<il2cpp::Il2CppTask*>(self);
    if (task->exception != nullptr)
    {
        ThrowFaultedAggregate();
    }
    if (task->isCompleted != 1)
    {
        il2cpp::il2cpp_throw_invalid_operation_exception("The task is not completed.");
    }
    return icall_unbox_long(task->result);
}

// TaskAwaiter<long>.GetResult() -- batch 162: rethrows the ORIGINAL stored
// exception type (net48 GetAwaiter().GetResult() unwraps).
int64_t icall_task_get_result_original_l(Il2CppObject* self)
{
    if (self == nullptr)
    {
        il2cpp::il2cpp_throw_null_reference_exception(nullptr);
    }
    auto* task = reinterpret_cast<il2cpp::Il2CppTask*>(self);
    if (task->exception != nullptr)
    {
        ThrowFaultedOriginal(task);
    }
    if (task->isCompleted != 1)
    {
        il2cpp::il2cpp_throw_invalid_operation_exception("The task is not completed.");
    }
    return icall_unbox_long(task->result);
}

// batch 163: Task<double>.Result -- boxed double carrier.
double icall_task_get_result_d(Il2CppObject* self)
{
    if (self == nullptr)
    {
        il2cpp::il2cpp_throw_null_reference_exception(nullptr);
    }
    auto* task = reinterpret_cast<il2cpp::Il2CppTask*>(self);
    if (task->exception != nullptr)
    {
        ThrowFaultedAggregate();
    }
    if (task->isCompleted != 1)
    {
        il2cpp::il2cpp_throw_invalid_operation_exception("The task is not completed.");
    }
    return icall_unbox_double(task->result);
}

// TaskAwaiter<double>.GetResult() -- original-rethrow variant.
double icall_task_get_result_original_d(Il2CppObject* self)
{
    if (self == nullptr)
    {
        il2cpp::il2cpp_throw_null_reference_exception(nullptr);
    }
    auto* task = reinterpret_cast<il2cpp::Il2CppTask*>(self);
    if (task->exception != nullptr)
    {
        ThrowFaultedOriginal(task);
    }
    if (task->isCompleted != 1)
    {
        il2cpp::il2cpp_throw_invalid_operation_exception("The task is not completed.");
    }
    return icall_unbox_double(task->result);
}

// batch 163: Task<string>.Result -- the result slot IS the string object.
Il2CppObject* icall_task_get_result_s(Il2CppObject* self)
{
    if (self == nullptr)
    {
        il2cpp::il2cpp_throw_null_reference_exception(nullptr);
    }
    auto* task = reinterpret_cast<il2cpp::Il2CppTask*>(self);
    if (task->exception != nullptr)
    {
        ThrowFaultedAggregate();
    }
    if (task->isCompleted != 1)
    {
        il2cpp::il2cpp_throw_invalid_operation_exception("The task is not completed.");
    }
    return task->result;
}

// TaskAwaiter<string>.GetResult() -- original-rethrow variant.
Il2CppObject* icall_task_get_result_original_s(Il2CppObject* self)
{
    if (self == nullptr)
    {
        il2cpp::il2cpp_throw_null_reference_exception(nullptr);
    }
    auto* task = reinterpret_cast<il2cpp::Il2CppTask*>(self);
    if (task->exception != nullptr)
    {
        ThrowFaultedOriginal(task);
    }
    if (task->isCompleted != 1)
    {
        il2cpp::il2cpp_throw_invalid_operation_exception("The task is not completed.");
    }
    return task->result;
}

// batch 165: Task<float>.Result -- Single box carrier, read back as the
// double slot (unbox_float returns the stored double; float values ride
// double slots in the M4 ABI).
double icall_task_get_result_f(Il2CppObject* self)
{
    if (self == nullptr)
    {
        il2cpp::il2cpp_throw_null_reference_exception(nullptr);
    }
    auto* task = reinterpret_cast<il2cpp::Il2CppTask*>(self);
    if (task->exception != nullptr)
    {
        ThrowFaultedAggregate();
    }
    if (task->isCompleted != 1)
    {
        il2cpp::il2cpp_throw_invalid_operation_exception("The task is not completed.");
    }
    return icall_unbox_float(task->result);
}

// TaskAwaiter<float>.GetResult() -- original-rethrow variant.
double icall_task_get_result_original_f(Il2CppObject* self)
{
    if (self == nullptr)
    {
        il2cpp::il2cpp_throw_null_reference_exception(nullptr);
    }
    auto* task = reinterpret_cast<il2cpp::Il2CppTask*>(self);
    if (task->exception != nullptr)
    {
        ThrowFaultedOriginal(task);
    }
    if (task->isCompleted != 1)
    {
        il2cpp::il2cpp_throw_invalid_operation_exception("The task is not completed.");
    }
    return icall_unbox_float(task->result);
}

// batch 165: Task<ulong>.Result -- UInt64 box carrier, read back as the
// bit-preserving int64_t slot (the model's ulong slot convention; the "q"
// cast at the consumer reinterprets unsigned).
int64_t icall_task_get_result_u(Il2CppObject* self)
{
    if (self == nullptr)
    {
        il2cpp::il2cpp_throw_null_reference_exception(nullptr);
    }
    auto* task = reinterpret_cast<il2cpp::Il2CppTask*>(self);
    if (task->exception != nullptr)
    {
        ThrowFaultedAggregate();
    }
    if (task->isCompleted != 1)
    {
        il2cpp::il2cpp_throw_invalid_operation_exception("The task is not completed.");
    }
    return static_cast<int64_t>(icall_unbox_ulong(task->result));
}

// TaskAwaiter<ulong>.GetResult() -- original-rethrow variant.
int64_t icall_task_get_result_original_u(Il2CppObject* self)
{
    if (self == nullptr)
    {
        il2cpp::il2cpp_throw_null_reference_exception(nullptr);
    }
    auto* task = reinterpret_cast<il2cpp::Il2CppTask*>(self);
    if (task->exception != nullptr)
    {
        ThrowFaultedOriginal(task);
    }
    if (task->isCompleted != 1)
    {
        il2cpp::il2cpp_throw_invalid_operation_exception("The task is not completed.");
    }
    return static_cast<int64_t>(icall_unbox_ulong(task->result));
}

// batch VT: Task<decimal>.Result -- decimal T3 contract (the result slot
// is the FIRST parameter; boxed decimal payload copied into it).
void icall_task_get_result_dec(Il2CppDecimal* out, Il2CppObject* self)
{
    if (self == nullptr)
    {
        il2cpp::il2cpp_throw_null_reference_exception(nullptr);
    }
    auto* task = reinterpret_cast<il2cpp::Il2CppTask*>(self);
    if (task->exception != nullptr)
    {
        ThrowFaultedAggregate();
    }
    if (task->isCompleted != 1)
    {
        il2cpp::il2cpp_throw_invalid_operation_exception("The task is not completed.");
    }
    *out = icall_unbox_decimal(task->result);
}

// TaskAwaiter<decimal>.GetResult() -- original-rethrow variant.
void icall_task_get_result_original_dec(Il2CppDecimal* out, Il2CppObject* self)
{
    if (self == nullptr)
    {
        il2cpp::il2cpp_throw_null_reference_exception(nullptr);
    }
    auto* task = reinterpret_cast<il2cpp::Il2CppTask*>(self);
    if (task->exception != nullptr)
    {
        ThrowFaultedOriginal(task);
    }
    if (task->isCompleted != 1)
    {
        il2cpp::il2cpp_throw_invalid_operation_exception("The task is not completed.");
    }
    *out = icall_unbox_decimal(task->result);
}

// Task<T>.IsCompleted.
int32_t icall_task_get_is_completed(Il2CppObject* self)
{
    if (self == nullptr)
    {
        il2cpp::il2cpp_throw_null_reference_exception(nullptr);
    }
    return reinterpret_cast<il2cpp::Il2CppTask*>(self)->isCompleted;
}

// Task<T>.GetAwaiter() -- batch 156c: the awaiter IS the task itself (the
// minimal synchronous awaiter contract). The state machine stores this ref
// in its TaskAwaiter slot and get_IsCompleted/GetResult deref it.
Il2CppObject* icall_task_get_awaiter(Il2CppObject* self)
{
    if (self == nullptr)
    {
        il2cpp::il2cpp_throw_null_reference_exception(nullptr);
    }
    return self;
}

//------------------------------------------------------------------------------
// batch 156c: async state-machine builder surface (builder-as-task model).
//------------------------------------------------------------------------------

// AsyncTaskMethodBuilder<T>.Create(): a fresh INCOMPLETE task -- the
// builder object the state machine's <>t__builder field holds. The result
// is boxed at SetResult and the task completes then.
Il2CppObject* icall_async_builder_create()
{
    EnsureTaskRegistered();
    auto* task = reinterpret_cast<il2cpp::Il2CppTask*>(
        il2cpp_object_new(&System_Threading_Tasks_Task_1_class));
    task->result = nullptr;
    task->isCompleted = 0;
    return reinterpret_cast<Il2CppObject*>(task);
}

// AsyncTaskMethodBuilder<T>.SetResult(T): complete the builder task with
// the boxed value. The builder is a frame-rooted parameter (the state
// machine's <>t__builder slot is a registered GC root), so the box
// allocation cannot invalidate it.
void icall_async_builder_set_result(Il2CppObject* self, int32_t value)
{
    if (self == nullptr)
    {
        il2cpp::il2cpp_throw_null_reference_exception(nullptr);
    }
    auto* task = reinterpret_cast<il2cpp::Il2CppTask*>(self);
    if (task->isCompleted == 1) return; // idempotent: already completed
    auto* boxed = reinterpret_cast<Il2CppObject*>(il2cpp::il2cpp_box_int32(nullptr, value));
    task->result = boxed;
    il2cpp_write_barrier(reinterpret_cast<void**>(&task->result), boxed);
    task->isCompleted = 1;
}

// AsyncTaskMethodBuilder<T>.SetResult(T) for Task<long> (batch 160): the
// int64 carrier (Int64 box, full 8-byte payload).
void icall_async_builder_set_result_l(Il2CppObject* self, int64_t value)
{
    if (self == nullptr)
    {
        il2cpp::il2cpp_throw_null_reference_exception(nullptr);
    }
    auto* task = reinterpret_cast<il2cpp::Il2CppTask*>(self);
    if (task->isCompleted == 1) return;
    auto* boxed = icall_box_long(value);
    task->result = boxed;
    il2cpp_write_barrier(reinterpret_cast<void**>(&task->result), boxed);
    task->isCompleted = 1;
}

// AsyncTaskMethodBuilder<double>.SetResult (batch 163): boxed double carrier.
void icall_async_builder_set_result_d(Il2CppObject* self, double value)
{
    if (self == nullptr)
    {
        il2cpp::il2cpp_throw_null_reference_exception(nullptr);
    }
    auto* task = reinterpret_cast<il2cpp::Il2CppTask*>(self);
    if (task->isCompleted == 1) return;
    auto* boxed = icall_box_double(value);
    task->result = boxed;
    il2cpp_write_barrier(reinterpret_cast<void**>(&task->result), boxed);
    task->isCompleted = 1;
}

// AsyncTaskMethodBuilder<string>.SetResult (batch 163): the string object
// directly (no box).
void icall_async_builder_set_result_s(Il2CppObject* self, Il2CppObject* value)
{
    if (self == nullptr)
    {
        il2cpp::il2cpp_throw_null_reference_exception(nullptr);
    }
    auto* task = reinterpret_cast<il2cpp::Il2CppTask*>(self);
    if (task->isCompleted == 1) return;
    task->result = value;
    il2cpp_write_barrier(reinterpret_cast<void**>(&task->result), value);
    task->isCompleted = 1;
}

// AsyncTaskMethodBuilder<float>.SetResult (batch 165): Single box carrier.
void icall_async_builder_set_result_f(Il2CppObject* self, double value)
{
    if (self == nullptr)
    {
        il2cpp::il2cpp_throw_null_reference_exception(nullptr);
    }
    auto* task = reinterpret_cast<il2cpp::Il2CppTask*>(self);
    if (task->isCompleted == 1) return;
    auto* boxed = icall_box_float(value);
    task->result = boxed;
    il2cpp_write_barrier(reinterpret_cast<void**>(&task->result), boxed);
    task->isCompleted = 1;
}

// AsyncTaskMethodBuilder<ulong>.SetResult (batch 165): UInt64 box carrier.
void icall_async_builder_set_result_u(Il2CppObject* self, int64_t value)
{
    if (self == nullptr)
    {
        il2cpp::il2cpp_throw_null_reference_exception(nullptr);
    }
    auto* task = reinterpret_cast<il2cpp::Il2CppTask*>(self);
    if (task->isCompleted == 1) return;
    auto* boxed = icall_box_ulong(static_cast<uint64_t>(value));
    task->result = boxed;
    il2cpp_write_barrier(reinterpret_cast<void**>(&task->result), boxed);
    task->isCompleted = 1;
}

// AsyncTaskMethodBuilder<decimal>.SetResult (batch VT): the 16-byte decimal
// box carrier (the value arrives pointer-shaped).
void icall_async_builder_set_result_dec(Il2CppObject* self, const Il2CppDecimal* value)
{
    if (self == nullptr)
    {
        il2cpp::il2cpp_throw_null_reference_exception(nullptr);
    }
    auto* task = reinterpret_cast<il2cpp::Il2CppTask*>(self);
    if (task->isCompleted == 1) return;
    auto* boxed = icall_box_decimal(value);
    task->result = boxed;
    il2cpp_write_barrier(reinterpret_cast<void**>(&task->result), boxed);
    task->isCompleted = 1;
}

// AsyncTaskMethodBuilder<T>.SetException(Exception): batch 156d -- the
// faulted-task model. The M-model catch variable is the exception's SHORT
// type name (an interned managed string); store it on the task and mark it
// completed (a faulted task IS completed). get_Result rethrows it.
void icall_async_builder_set_exception(Il2CppObject* self, Il2CppObject* ex)
{
    if (self == nullptr)
    {
        il2cpp::il2cpp_throw_null_reference_exception(nullptr);
    }
    auto* task = reinterpret_cast<il2cpp::Il2CppTask*>(self);
    if (task->isCompleted == 1) return;
    if (ex == nullptr)
    {
        il2cpp::il2cpp_throw_argument_exception("SetException requires a non-null exception.");
    }
    task->exception = ex;
    il2cpp_write_barrier(reinterpret_cast<void**>(&task->exception), ex);
    task->isCompleted = 1;
}

// AsyncTaskMethodBuilder<T>.SetStateMachine: no-op in the synchronous model.
void icall_async_builder_set_state_machine(Il2CppObject* self)
{
    (void)self;
}

// AsyncTaskMethodBuilder<T>.get_Task(): the builder-as-task object.
Il2CppObject* icall_async_builder_get_task(Il2CppObject* self)
{
    if (self == nullptr)
    {
        il2cpp::il2cpp_throw_null_reference_exception(nullptr);
    }
    return self;
}

// AwaitUnsafeOnCompleted / TaskAwaiter.OnCompleted / UnsafeOnCompleted:
// UNREACHABLE in the synchronous-completion model -- every awaited task is
// completed, so the state machine's IsCompleted branch skips suspension.
// A real suspension (incomplete task) is unsupported in the minimal
// surface: loud NotSupportedException.
void icall_async_builder_await_unsupported(Il2CppObject* self)
{
    (void)self;
    il2cpp::il2cpp_throw_not_supported_exception(
        "LOUD whitelist (machine-state/thread-scheduling): the async continuation "
        "(AwaitUnsafeOnCompleted / OnCompleted / UnsafeOnCompleted) is unreachable in the minimal "
        "synchronous Task surface -- every awaited task must be completed (Task.FromResult), so the "
        "state machine never suspends [Reference Source: net48 mscorlib System.Threading.Tasks.Task]");
}

// batch 167: Task.Run(Action) is defined after the job-table helpers below
// (RunJobPack / RegisterRunJob / RunActionTrampoline live in the file's
// anonymous namespace and must precede every entry point that uses them).

// Task.Run(Func<Task>) -- net48 queues the delegate to the ThreadPool and
// returns an INCOMPLETE outer task (oracle-measured: IsCompleted is False
// immediately after the call, and the delegate's side effects are not yet
// visible). The worker later invokes the delegate, stores the returned inner
// task as the outer task's result and marks it completed. The outer task
// carries an Il2CppTask* though the pool's work-item state slot is an
// Il2CppObject*, so the original delegate travels through a small side table
// keyed by the outer task (the task register is rooted for as long as the
// table keeps it).
namespace {

// The pool's work-item state slot is an Il2CppObject*, so a queued Task.Run job
// travels as a PACK. Its first two slots are GC reference slots (the delegate /
// action and the outer task), registered as ONE root range so a compaction on
// a pool worker rewrites them in place. The remaining members are the
// completion signal Task.Wait() blocks on -- the runtime task object itself
// stays a plain Il2CppTask (no extra fields, so its managed layout is
// unchanged).
struct RunJobPack
{
    Il2CppObject* entry;   // Action / Func<Task> delegate (GC-rooted, rewritten)
    Il2CppObject* task;    // the outer Task`1 to complete (GC-rooted, rewritten)
    bool           hasResult; // Func<Task> stores the inner task; Action does not
    bool           done;   // set by the worker AFTER entry/task are final
    std::mutex     lock;
    std::condition_variable cv;
};

RunJobPack* g_runJobs[64];
int32_t     g_runJobCount = 0;
std::mutex  g_runJobTableLock; // table only (the per-pack lock guards completion)

void DeliverRunJob(RunJobPack* pack)
{
    // Called on the pool worker: publish the completion under the pack lock so
    // a racing Wait() observes a fully-written task, then wake waiters.
    std::lock_guard<std::mutex> guard(pack->lock);
    pack->done = true;
    pack->cv.notify_all();
}

void RetireRunJob(RunJobPack* pack)
{
    std::lock_guard<std::mutex> guard(g_runJobTableLock);
    for (int32_t i = 0; i < g_runJobCount; ++i)
    {
        if (g_runJobs[i] == pack)
        {
            il2cpp::il2cpp_gc_remove_root_range(reinterpret_cast<void**>(pack));
            g_runJobs[i] = g_runJobs[--g_runJobCount];
            g_runJobs[g_runJobCount] = nullptr;
            break;
        }
    }
}

// Register a pack in the table and root its two managed slots. Returns false
// when the table is full (the caller releases the pack).
bool RegisterRunJob(RunJobPack* pack)
{
    std::lock_guard<std::mutex> guard(g_runJobTableLock);
    if (g_runJobCount >= 64) return false;
    g_runJobs[g_runJobCount++] = pack;
    il2cpp::il2cpp_gc_add_root_range(reinterpret_cast<void**>(pack), 2);
    return true;
}

// Block until the job that owns `task` has finished. A task with no live job
// (already retired, or a FromResult task) is complete by definition.
void WaitForRunJob(Il2CppObject* task)
{
    RunJobPack* pack = nullptr;
    {
        std::lock_guard<std::mutex> guard(g_runJobTableLock);
        for (int32_t i = 0; i < g_runJobCount; ++i)
        {
            if (g_runJobs[i]->task == task) { pack = g_runJobs[i]; break; }
        }
    }
    if (pack == nullptr) return;
    std::unique_lock<std::mutex> lock(pack->lock);
    pack->cv.wait(lock, [pack] { return pack->done; });
}

void RunActionTrampoline(Il2CppObject* state)
{
    RunJobPack* pack = reinterpret_cast<RunJobPack*>(state);
    if (pack == nullptr) return;
    // The Action delegate's methodPtr is the generated void(*)(Il2CppObject*)
    // ABI (the same unwrap QueueUserWorkItem uses); it runs on this worker.
    Il2CppDelegate* leaf = reinterpret_cast<Il2CppDelegate*>(pack->entry);
    typedef void (*ActionFn)(Il2CppObject*);
    typedef void (*ActionThisFn)(Il2CppObject*, Il2CppObject*);
    if (leaf->target != nullptr)
        reinterpret_cast<ActionThisFn>(leaf->methodPtr)(leaf->target, nullptr);
    else
        reinterpret_cast<ActionFn>(leaf->methodPtr)(nullptr);
    auto* task = reinterpret_cast<il2cpp::Il2CppTask*>(pack->task);
    task->isCompleted = 1;
    DeliverRunJob(pack);
    RetireRunJob(pack);
    delete pack;
}

void RunFuncTaskTrampoline(Il2CppObject* state)
{
    RunJobPack* pack = reinterpret_cast<RunJobPack*>(state);
    if (pack == nullptr) return;
    Il2CppObject* inner = icall_multicast_invoke_r(pack->entry);
    auto* task = reinterpret_cast<il2cpp::Il2CppTask*>(pack->task);
    task->result = inner;
    il2cpp_write_barrier(reinterpret_cast<void**>(&task->result), inner);
    task->isCompleted = 1;
    DeliverRunJob(pack);
    RetireRunJob(pack);
    delete pack;
}

} // namespace

// batch 167: Task.Run(Action) -- net48 queues the delegate to the ThreadPool
// and returns an INCOMPLETE task (Task.IsCompleted == False until the queued
// item runs). The pool worker runs the delegate and marks the task completed
// (but never sets a result); a Task.Wait() on it blocks until that happens.
Il2CppObject* icall_task_run_action(Il2CppObject* action)
{
    if (action == nullptr)
        il2cpp::il2cpp_throw_null_reference_exception(nullptr);
    EnsureTaskRegistered();
    auto* task = reinterpret_cast<il2cpp::Il2CppTask*>(
        il2cpp_object_new(&System_Threading_Tasks_Task_1_class));
    task->result = nullptr;
    task->isCompleted = 0; // incomplete until a pool worker runs the delegate
    Il2CppObject* taskObj = reinterpret_cast<Il2CppObject*>(task);

    RunJobPack* pack = new RunJobPack();
    pack->entry = action;
    pack->task = taskObj;
    pack->hasResult = false;
    pack->done = false;
    if (!RegisterRunJob(pack))
    {
        delete pack;
        il2cpp::il2cpp_throw_new("System.InvalidOperationException,System.SystemException,"
                                 "System.Exception",
                                 "Task.Run(Action): too many in-flight jobs.");
        return taskObj;
    }

    // The Action delegate unwraps to the pool's void(*)(Il2CppObject*) callback
    // form (the same shape QueueUserWorkItem uses); run it through the shared
    // trampoline so Wait() can observe completion.
    il2cpp_threadpool_queue_work_item(&RunActionTrampoline,
                                      reinterpret_cast<Il2CppObject*>(pack));
    return taskObj;
}

Il2CppObject* icall_task_run_func_task(Il2CppObject* func)
{
    if (func == nullptr)
        il2cpp::il2cpp_throw_null_reference_exception(nullptr);
    EnsureTaskRegistered();
    auto* task = reinterpret_cast<il2cpp::Il2CppTask*>(
        il2cpp_object_new(&System_Threading_Tasks_Task_1_class));
    task->result = nullptr;
    task->isCompleted = 0; // incomplete until a pool worker runs the delegate
    Il2CppObject* taskObj = reinterpret_cast<Il2CppObject*>(task);

    RunJobPack* pack = new RunJobPack();
    pack->entry = func;
    pack->task = taskObj;
    pack->hasResult = true;
    pack->done = false;
    if (!RegisterRunJob(pack))
    {
        delete pack;
        il2cpp::il2cpp_throw_new("System.InvalidOperationException,System.SystemException,"
                                 "System.Exception",
                                 "Task.Run(Func<Task>): too many in-flight jobs.");
        return taskObj;
    }

    il2cpp_threadpool_queue_work_item(&RunFuncTaskTrampoline,
                                      reinterpret_cast<Il2CppObject*>(pack));
    return taskObj;
}

// batch 167: Task.Dispose() -- Task has no unmanaged resources; no-op.
void icall_task_noop()
{
    // Task.Dispose is a no-op in net48 (no unmanaged resources to release).
}

// batch 167: Task.get_CompletedTask() -- returns a cached completed task
// (singleton, net48: Task.CompletedTask). We materialize one completed task
// at first call and return it on every subsequent call.
static Il2CppObject* g_completed_task = nullptr;
Il2CppObject* icall_task_get_completed_task()
{
    if (g_completed_task == nullptr)
    {
        EnsureTaskRegistered();
        auto* task = reinterpret_cast<il2cpp::Il2CppTask*>(
            il2cpp_object_new(&System_Threading_Tasks_Task_1_class));
        task->result = nullptr;
        task->isCompleted = 1;
        g_completed_task = reinterpret_cast<Il2CppObject*>(task);
    }
    return g_completed_task;
}

// batch 167: Task instance property getters (synchronous-completion model).
// Async state / current ID / exception are all null in the minimal model;
// CreationOptions defaults to None (0); IsCanceled/IsFaulted default to false;
// Status defaults to RanToCompletion; Factory is a singleton; Id is a counter.
Il2CppObject* icall_task_get_async_state(Il2CppObject* self) { return nullptr; }
int32_t  icall_task_get_creation_options(Il2CppObject* self) { return 0; }  // None
Il2CppObject* icall_task_get_current_id(Il2CppObject* self) { return nullptr; }
Il2CppObject* icall_task_get_exception(Il2CppObject* self) { return nullptr; }
Il2CppObject* icall_task_get_factory(Il2CppObject* self) { return nullptr; }
int32_t  icall_task_get_id(Il2CppObject* self) { return 0; }
int32_t  icall_task_get_is_canceled(Il2CppObject* self) { return 0; }  // false
int32_t  icall_task_get_is_faulted(Il2CppObject* self) { return 0; }   // false
int32_t  icall_task_get_status(Il2CppObject* self) { return 5; }       // RanToCompletion

// batch 167: Task.Wait / WaitAll / WaitAny. A Task.Run job's task completes on
// a pool worker, so Wait() blocks until that completion signal fires (a task
// with no live job is already complete). WaitAll/WaitAny keep the
// synchronous model (from-result tasks are complete immediately).
int32_t icall_task_wait(Il2CppObject* self, int32_t millisecondsTimeout)
{
    if (self == nullptr)
        il2cpp::il2cpp_throw_null_reference_exception(nullptr);
    WaitForRunJob(self);
    return 1;  // true
}
int32_t icall_task_wait_all(Il2CppArray* tasks, int32_t millisecondsTimeout)
{
    if (tasks == nullptr)
        il2cpp::il2cpp_throw_null_reference_exception(nullptr);
    // All tasks complete synchronously in the minimal model.
    return 1;  // true
}
int32_t icall_task_wait_any(Il2CppArray* tasks, int32_t millisecondsTimeout)
{
    if (tasks == nullptr)
        il2cpp::il2cpp_throw_null_reference_exception(nullptr);
    // Any task completes synchronously; return index 0.
    return 0;
}

// batch 167: Task.WhenAll / WhenAny -- return a completed task (all tasks
// complete synchronously in the minimal model).
Il2CppObject* icall_task_when_all(Il2CppArray* tasks)
{
    return icall_task_get_completed_task();
}
Il2CppObject* icall_task_when_any(Il2CppArray* tasks)
{
    return icall_task_get_completed_task();
}

// batch 167: Task.FromCanceled / FromException -- completed-but-faulted /
// canceled tasks. These throw in the synchronous model (there is no
// scheduler to surface them asynchronously); LOUD.
void icall_task_from_canceled_loud(Il2CppObject* token)
{
    (void)token;
    il2cpp::il2cpp_throw_not_supported_exception(
        "LOUD whitelist (no scheduler / continuation capture): Task.FromCanceled -- "
        "the synchronous-completion model cannot represent a canceled task "
        "[Reference Source mscorlib/system/threading/tasks/task.cs]");
}
void icall_task_from_exception_loud(Il2CppObject* exception)
{
    (void)exception;
    il2cpp::il2cpp_throw_not_supported_exception(
        "LOUD whitelist (no scheduler / continuation capture): Task.FromException -- "
        "the synchronous-completion model cannot represent a faulted task "
        "[Reference Source mscorlib/system/threading/tasks/task.cs]");
}

} // namespace il2cpp::runtime

