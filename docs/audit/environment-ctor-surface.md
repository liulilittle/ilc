# Environment 属性面 + 无参 ctor（轮 120）

## 范围

4 条 publicapi 行闭合：

- `System.Environment.set_CurrentDirectory(string)` → status
- `System.Environment.get_SystemPageSize()` → int32
- `System.Exception..ctor()` → void
- `System.Object..ctor()` → void

基线：unmapped 191→187 / resolved 1793→1797（closed=4 new=0 regressed=0 gained=4）。

## net48 语义（本机 v4.0.30319 实测）

```
Environment.SystemPageSize = 4096
Environment.CurrentDirectory = @"C:\WINDOWS\Temp"  -> 生效（属性 setter）
Environment.CurrentDirectory 读回 == 目标
new Exception().Message 非空（运行时默认消息）但 InnerException == null
new object().ToString() == "System.Object"
```

注意 `new Exception().Message` 在 net48 **非空**（默认消息文本）；本运行时
的 no-op ctor 不捕获消息 ⇒ 探针用 `InnerException == null` 与
`new object().ToString()` 作为判据（字节一致）。

## 实现

### 运行时（`environment.cpp` + `il2cpp_environment.h`）

新增 `icall_environment_get_system_page_size()`：Windows 复用
`GetSystemInfo().dwPageSize`（与 `get_processor_count` 同一调用），POSIX
`sysconf(_SC_PAGESIZE)`，两者均带 4096 兜底。

`set_CurrentDirectory` 复用既有 `icall_environment_set_current_directory`
（原本只有方法名 `SetCurrentDirectory` 的映射；属性 setter 名
`set_CurrentDirectory` 是 net48 成员真名）。

### 转译器

- `MethodMap.Environment.cs`：加 `set_CurrentDirectory`（属性 setter）与
  `get_SystemPageSize` 两臂。
- `MethodRefResolver.cs` 的 **共用 body**（Object/IConvertible/IFormattable/
  MemberInfo）前部加 `owner == "System.Object" && name == ".ctor"` 判定：
  指向 `il2cpp_object_ctor_nop`（M2/M3 + audit H8 的载体 no-op）。
  放在共用体而非独立 case，避免截断 IConvertible/IFormattable/MemberInfo。
- `MethodMap.Exception.cs` 的 `.ctor` 臂尾部加无参判定（`count == 0 &&
  ps.Length == 0`）→ 同一 nop；带参形态（string / string+inner / Arg*）
  保持既有捕获语义。

**为何需要 owner 级臂**：publicapi 探测直调 `BclResolve(owner, ...)`，
而 `.ctor` 的 no-op 处理原在 `ResolveMemberReference`（调用点路径）⇒
探测的 owner 级查询报 unmapped。

## 验证

| 项 | 结果 |
|---|---|
| `probe-env120` difftest | `ok=True`，双 36B，sha `d5bd605df860e566e70cb9a4b5aab266cf0bbc4af5c39f4f84b0f079c24a60a2` |
| `probe-ctor120` difftest | `ok=True`，双 64B，sha `fb8934e789c9fece76d5411d72518d7aa0832dc4e8adce9e1a4f2e59e094e7ce` |
| 变异 V1（page size 常量化 4096） | 首次假绿 ⇒ 重建 Debug 后仍绿；改 `dwPageSize ^ 1` 后 RED `firstDiff=6` |
| 变异 V2（Exception 无参 ctor 指向不存在符号） | RED（cmake 未定义符号） |
| 变异 V3（Object::.ctor 指向不存在符号） | RED（cmake 未定义符号） |
| 变异恢复 | GREEN、全局 `MUTANT`=0 |
| 单元 | 4233/4233（新增 6：`MethodMapTests.EnvCtor120.cs`，含 2 条防截断回归） |
| 回归 9 用例 | 全 `ok=True`（probe-env120/probe-ctor120/probe-tc119/probe-s118/excapi1/exceptions/environment2/diffenv001/enumbox） |
| green-gate | `probe-env120` PASS、`probe-ctor120` PASS |
| `publicapi_unmapped_gate` | 187/1797 closed=0 new=0 regressed=0 gained=0，EXIT=0 |
| C0 | 转译器 Debug+Release 0 警 0 错；g++ environment.cpp `-Wall -Wextra` 0 错 |

## 教训

1. **case 共用 body 不可轻拆**：`System.Object` / `IConvertible` /
   `IFormattable` / `MemberInfo` 共用一个 body；把 Object 写成独立
   `return TryMapObject(...)` 会截断其余三个（本轮首次尝试即致 5 条
   resolved 回归）。修法=保留共用 case，把 `.ctor` 判定放进 body 前部。
2. **变异前先重建 Debug**（同轮 119 教训）：V1 首次假绿。
3. **`new Exception().Message` 在 net48 非空** —— 探针不能用它做 no-op
   判据；改用 `InnerException == null` + `new object().ToString()`。
