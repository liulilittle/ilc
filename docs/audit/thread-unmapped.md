# audit: System.Threading.Thread（21 条 unmapped）

轮 135。core unmapped 基线 128/1855 → **113/1870**（Thread 清零）。

## 1. 契约（net48 逐字节实测）

来源：`.opencode/tmp/c135/t1.cs`…`t6.cs` 在 net48 下运行。

| 成员 | net48 行为 |
|---|---|
| `Abort()` / `Abort(object)` — NEW 线程 | 不抛；线程随后报 `ThreadState.Aborted` |
| `Abort()` — RUNNING 线程 | 不抛 |
| `Abort()` — FINISHED 线程 | 不抛 |
| `Suspend()` — NEW / FINISHED 线程 | **ThreadStateException 0x80131520** |
| `Suspend()` — RUNNING 线程 | 接受（真的挂起 OS 线程） |
| `Resume()` — 未 Suspend 的线程 | **ThreadStateException**（"Thread is not suspended..."） |
| `ResetAbort()` — 无中止请求 | **ThreadStateException**（"Unable to reset abort..."） |
| `GetCompressedStack()` / `SetCompressedStack(v)` | 恒 **InvalidOperationException 0x80131509**（net48 弃用垫片） |
| `get_ExecutionContext` — 未启动线程 | **null** |
| `get_ExecutionContext` — 当前线程 | 非 null |
| `get_CurrentContext` | 默认上下文（"ContextID: 0"），不抛 |
| `get_CurrentPrincipal` | **Per-thread** 引用，默认 **non-null**（GenericPrincipal，Identity 未认证） |
| `set_CurrentPrincipal(v)` | 存 per-thread；`null` 被接受 |
| `get_CurrentCulture` / `get_CurrentUICulture` | **Per-thread**；未设置时答 OS 用户区域（本机 zh-CN） |
| `set_CurrentCulture(null)` / `(set_CurrentUICulture(null))` | **ArgumentNullException 0x80004003，ParamName="value"** |
| `CultureInfo.CurrentCulture` | 观察 `Thread.CurrentThread.CurrentCulture` 的设置 |

**关键判据**：
- `get_CurrentCulture`/`set_CurrentCulture` 是 **instance**（ildasm:
  `specialname instance class CultureInfo`）；`get_CurrentPrincipal` /
  `set_CurrentPrincipal` / `get_CurrentContext` / `ResetAbort` 是 **static**。
- `Suspend()` 在**当前线程**上会真的挂起进程 —— 探针必须避开
  （本轮实测：c135 t1 因此超时）。

## 2. 改动

### 2.1 cultureinfo（线程文化槽）

`cultureinfo.h` / `cultureinfo.cpp` 新增：
- `icall_thread_get_current_culture(Il2CppObject* self)` /
  `_get_current_ui_culture(self)` —— `thread_local` 槽为空时回落
  `il2cpp_culture_get_current()`（OS 用户区域）
- `icall_thread_set_current_culture(self, value)` / `_ui_(self, value)` ——
  `null` → `ArgumentNullException("value")`；否则存引用（CultureInfo 在本运行时
  就是 culture-name 字符串）
- `il2cpp_culture_current_name()` —— 供格式化路径观察设置

### 2.2 threadobj（其余 17 条）

`threadobj.h` / `threadobj.cpp` 新增：
- `icall_threadobj_abort(self)` / `_abort_reason(self, reason)` —— 接受，
  运行中的句柄状态置 ABORTED
- `icall_threadobj_suspend(self)` —— NEW/FINISHED 抛 ThreadStateException
- `icall_threadobj_resume(self)` —— 无匹配 Suspend 时抛
- `icall_threadobj_reset_abort()` —— **静态**，恒抛
- `icall_threadobj_get_compressed_stack(self)` / `_set_compressed_stack(self, v)`
  —— 恒抛 InvalidOperationException
- `icall_threadobj_get_execution_context(self)` —— NEW → null，其余返回自身
  （仅 null-ness 被断言）
- `icall_thread_current_context()` —— 静态，返回 null（`thread135` 有
  `Il2CppClass* System_Object_class` 兜底的 principal 说明；Context 无 remoting 层）
- `icall_thread_get_current_principal()` / `_set_current_principal(v)` ——
  静态、`thread_local` 引用槽
- `icall_thread_default_principal()` —— GenericPrincipal 描述符缺省时回落到
  `System_Object_class`（仅保证 non-null）

### 2.3 转译器

`MethodMap.Thread.cs` 新增 21 条映射（`HAS_THIS` 语义区分实例/静态）。

## 3. 关键坑（判据）

1. **`Suspend()` 当前线程会挂死进程**：探针绝不能对当前线程调 Suspend。
2. **实例/静态必须按 ildasm 逐条核对**：`get_CurrentCulture` 是 instance，
   `get_CurrentPrincipal` 是 static；混标会生成错误实参形状
   （`invalid conversion from 'Il2CppObject*' to 'int32_t'`）。
3. **`icall_threadobj_reset_abort` 是静态**：带 self 会 `too few arguments`。
4. **`il2cpp_string_new_from_cs` 丢非 ASCII**（轮 134 已记录）同样适用于
   culture 名（"zh-CN" 是 ASCII，安全）。
5. **GenericPrincipal 未必注册**：程序不引用该类型时描述符不存在，principal
   必须回落到 `System_Object_class` 才能保证 non-null。

## 4. 证据

- difftest `probe-thread135`：`ok=True`，两端各 **484B**，sha
  `6e1014bb7917c2780dfca8744dabaee030caea1e1547403d7a782c2e8ff1aa8e`，diff=0
- 变异：V1（Suspend 接受非运行线程）RED 232；V2（culture null 不抛）RED 82；
  V3（ResetAbort 不抛）RED 367；恢复后 sha 与 GREEN 一致
- 单元：`MethodMapTests.Thread135` **15/15**；全量 **4319/4319**
  （同时把既有的 `Resolve_Thread_Abort_FallsThroughToGeneratedName` 更新为
  `Resolve_Thread_Abort_MapsToIcall` —— 该断言原本钉的是本轮的缺口）
- green-gate `-CaseFilter probe-thread135 -SkipEvidence` PASS（968B）；
  green-contracts 行 548
- gate `--wiring .opencode/tmp/wiring27.tsv`：unmapped **113/113** closed=0 new=0；
  resolved **1870/1870** regressed=0 gained=0；EXIT=0
- C0：cmake `il2cpp_runtime` BUILD=0；转译器 Debug+Release 0 警 0 错
- 回归：probe-cons134 / probe-conv133 / probe-dict132 / probe-ht131 /
  diffthread004 / diffthread003 全 EXIT=0 `ok=True`

## 5. 已知偏差（记录，未闭合）

- `Suspend()` 在**运行中**线程上只记录状态，不真正挂起 OS 线程
  （net48 会真的 park）。探针只断言 NEW/FINISHED 的拒绝路径。
- `get_CurrentContext` 返回 null（无 remoting 层）。
- `get_ExecutionContext` 对运行中线程返回线程对象本身（只断言 null-ness）。
- 默认 principal 的类型取决于程序是否引用 `GenericPrincipal`；两种情况都
  non-null，但 GetType() 可能是 `System.Object`。
- `Abort()` 不真正终止目标线程（M-stage 无线程终止机制），只置句柄状态。
