# Thread 的 5 条 core unmapped 面（轮 121）

## 范围

5 条 publicapi 行闭合：

- `System.Threading.Thread.get_ApartmentState()` → ApartmentState
- `System.Threading.Thread.set_ApartmentState(ApartmentState)` → void
- `System.Threading.Thread.GetDomain()` → AppDomain
- `System.Threading.Thread.GetDomainID()` → int32
- `System.Threading.Thread.GetHashCode()` → int32

基线：unmapped 187→182 / resolved 1797→1802（closed=5 new=0 regressed=0 gained=5）。

## net48 语义（本机 v4.0.30319 实测）

```
Thread.CurrentThread.GetHashCode() == ManagedThreadId   (main 1/1)
worker 线程同样 == 其 ManagedThreadId                     (3/3, 4/4, 5/5)
Thread.GetDomain() == AppDomain.CurrentDomain             (ReferenceEquals True)
Thread.GetDomain().Id == 1
Thread.GetDomainID() == 1
new Thread(delegate{}).ApartmentState == Unknown (2)
Thread.CurrentThread.ApartmentState == MTA (1)
```

`Thread.GetHashCode` 的 IL 形态（ildasm 实证）：
`callvirt instance int32 [mscorlib]System.Object::GetHashCode()` —— **parent 是
System.Object，不是 Thread**。csc 对继承自 Object 的成员一律发 Object 的
MemberRef，所以 Thread owner 臂在真实调用点不可达。

## 实现

### 转译器（无运行时改动）

- `MethodMap.Thread.cs`：
  - `get_ApartmentState` → `icall_threadobj_get_apartment_state_native`
    （与既有 `GetApartmentState` 同一 runtime 入口）；
  - `set_ApartmentState` → `icall_threadobj_set_apartment_state_public`
    （与既有 `SetApartmentState` 同一入口，含 started-thread 抛
    ThreadStateException / STA 抛 PlatformNotSupportedException 语义）；
  - `GetDomain` → `icall_appdomain_get_current_domain`（静态，
    `ReturnTypeName: System.AppDomain`）；
  - `GetDomainID` → `icall_appdomain_get_id`（静态，默认域 id 常量 1）；
  - `GetHashCode` → `icall_threadobj_get_managed_thread_id`。
- `MethodMap.Object.cs`：在**默认臂之前**加
  `name == "GetHashCode" && receiverType == "System.Threading.Thread"` 判定
  → 同一 managedId 读。必须前置：默认臂
  `icall_object_get_hash_code` 是无条件返回，放其后永远命中不到。

### 为何 Object 臂而非 Thread 臂

`BclResolve(owner=Thread, name=GetHashCode)` 的 owner 级查询已由 Thread 臂
回答（探测报 resolved）；但真实调用点的 parent 是 Object，StackFold 的
receiver-hinted re-resolve（`resolved.CppName.EndsWith("icall_object_get_hash_code")`
触发条件，StackFold.cs:4416）用 `objTypes[loc]` 的 tracked 类型再解析，
故 Object 臂的 receiverType 判定才是真实路径。

### managedId 分配一致性

`diffthread004` 已逐字节钉住 raw managedId（主 1、worker 3/4/5），
与 net48 一致，故 `GetHashCode == ManagedThreadId` 的映射在 e2e 上
byte-exact。

## 验证

| 项 | 结果 |
|---|---|
| `probe-thread121` difftest | `ok=True` 双 134B sha `39ac6f8232757614fa60ac92fc5cd14972c62f7a6c5af21c05abcdc2b6eefa81` |
| 变异 V1（Object 臂 Thread 判定指向不存在符号） | RED（cmake 未定义符号） |
| 变异 V2（GetDomainID 指向不存在符号） | RED（cmake） |
| 变异 V3（get_ApartmentState 指向不存在符号） | RED（cmake） |
| 变异 V4（GetDomain 指向不存在符号） | RED（cmake） |
| 变异 V5（set_ApartmentState 指向不存在符号） | difftest 假绿 ⇒ 改用单元测试 RED（断言失败） |
| 变异恢复 | GREEN、全局 `MUTANT`=0 |
| 单元 | 4240/4240（新增 7：`MethodMapTests.Thread121.cs`，含 1 条反证：Object receiver 仍走 object 哈希） |
| 回归 9 用例 | 全 `ok=True`（reflect2/threadops/threadcase/diffthread001/probe-threadjoin/probe-apartment-fail/probe-half-nonp0/p-adb/diffthread004） |
| green-gate | `probe-thread121` PASS |
| `publicapi_unmapped_gate` | 182/1802 closed=0 new=0 regressed=0 gained=0，EXIT=0 |
| C0 | 转译器 Debug+Release 0 警 0 错 |

## 教训

1. **继承成员的 IL parent 是基类**：`Thread.GetHashCode` 的真实调用点是
   `Object::GetHashCode`。owner 级探测（`BclResolve(owner=Thread,...)`）
   与真实调用点（`Resolve(token)`）是两条不同的路径，必须同时覆盖。
   判据：ildasm 看 MemberRef parent。
2. **Object 臂的判定必须放在默认臂之前**：默认臂无条件返回，
   放在其后的新判定永远不可达（首次实现即踩中，生成代码仍是
   `icall_object_get_hash_code`）。
3. **difftest 探针未覆盖的臂要靠单元测试**：`set_ApartmentState` 未被
   探针调用 ⇒ 符号变异假绿。补单元断言后才形成有效变异闭环。
4. **合成 PE 的 VALUETYPE/CLASS 签名需带 TypeDefOrRef coded index**：
   `0x11`/`0x12` 后必须跟 coded index（TypeRef row 1 ⇒ 0x05），
   裸字节会抛 `ModuleDefinition not supported`。
