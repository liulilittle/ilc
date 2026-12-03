# File time surface + DateTime Kind stamping (轮 105)

## 范围

`System.IO.File` 的 filetime 面 12 条（6 getter + 6 setter，Local/Utc 两族），
外加修复过程中暴露的一处**既有**缺陷：`DateTime.ToLocalTime` / `ToUniversalTime`
的 Kind 位丢失。

| 面 | 成员 |
|---|---|
| getter | `GetLastWriteTime`（既有）/ `GetLastWriteTimeUtc` / `GetCreationTime` / `GetCreationTimeUtc` / `GetLastAccessTime` / `GetLastAccessTimeUtc` |
| setter | `SetLastWriteTime` / `SetLastWriteTimeUtc` / `SetCreationTime` / `SetCreationTimeUtc` / `SetLastAccessTime` / `SetLastAccessTimeUtc` |

基线：unmapped 262→251（closed=11 new=0）/ resolved 1709→1720（gained=11 regressed=0）。

## 契约（net48 实测，本机 UTC+8）

1. **两个 flavour 报同一时刻**，只是 Kind 与显示面不同：
   `write.local = 2020-01-02 03:04:05/Local`，`write.utc = 2020-01-01 19:04:05/Utc`。
2. **缺失路径不抛异常**，返回 1601-01-01 00:00 UTC 按请求 flavour 表达：
   `miss.write = 1601-01-01 08:00:00/Local`（Local 族）、Utc 族为 `1601-01-01 00:00:00/Utc`。
3. **null 路径**返回 `DateTime.MinValue`（M3 null 约定，io.cpp 既有）。
4. setter 的 Local 族把传入的 Local 墙钟**换算到 UTC 时刻**再落盘；Utc 族直接使用。
5. 状态码：0 成功 / 1 失败（含文件缺失）/ -1 null 路径（io.cpp 既有约定）。

## 根因（Kind 位丢失，两处独立判定）

首轮 difftest `firstDiff=90`：**ticks 全部正确，只有 9 行的 `/Kind` 后缀全为
`Unspecified`**（oracle 为 Local/Utc 交替）。两个独立判定各自丢失 kind：

- **A（`timezone.cpp:126/141`）**：`il2cpp_datetime_to_local` / `_from_local`
  只写 `Il2CppDateTime(ticks)`（kind 默认 0）。所有经此转换的返回面都读
  Unspecified。
- **B（`io.cpp:1082/1100`）**：`FileTimeField` 的 Utc 分支返回
  `Il2CppDateTime(ticks)`，同样 kind=0。

### A 的影响面远超本轮

`il2cpp_datetime_to_local/from_local` 有 4 类消费者，全部读到 Unspecified：

| 消费者 | 证据 |
|---|---|
| `DateTime.ToLocalTime/ToUniversalTime` | `MethodMap.DateTimeExtra.cs:66-75` → `_to_local_kind/_from_local_kind` → 转发给 to_local/from_local |
| `TimeZone.CurrentTimeZone.ToLocalTime/ToUniversalTime` | `MethodMap.TimeZone.cs:157-174` → 直接调 to_local/from_local |
| `File.GetLastWriteTime` 等 local 族 | `io.cpp:1253-1276` |
| `DateTime.ToString("U")` 的 UTC 换算 | `timeext.cpp:640` |

新建 `probe-dtkindconv` 一次覆盖 6 个组合（Utc/Local/Unspecified × 两个转换器），
修复前 **3 行错**（`u.local` 0 vs 2、`l.utc` 0 vs 1、`n.local` 0 vs 2、`n.utc` 0 vs 1 中
实测 4 行不符），修复后 6/6 与 oracle 逐字节一致。

> 注：`timeformat.cs` 的注释原写「the runtime tracks no DateTime Kind」——
> 该声称与 `dtkind1`/`dtaudit1` 早已矛盾的实测（ctor/SpecifyKind 的 kind 一直
> 保存正确）不符，属**文档侧的过时声称**，已就地订正为「Unspecified 值的 net48
> Kind 规则」这一准确表述。

## 实现

- `src/runtime/src/timezone.cpp`：`to_local` 三处返回补 `2 /* Local */`，
  `from_local` 三处补 `1 /* Utc */`（含两个 clamp 分支，避免极端值丢 kind）。
  `_kind` 两个包装器语义不变（它们只做「已是指定 kind 则恒等」的门）。
- `src/runtime/src/io.cpp`：`FileTimeField` 的 4 处 epoch 常量与 2 处 instant
  补 `1 /* Utc */`；新增 6 getter + 6 setter（`SetFileTimeField` 核心）。
- `src/runtime/include/internal/il2cpp_io.h`：12 条 icall 声明（green-gate
  的 LATENT 门要求同批声明）。
- `src/il2cppc/Emit/MethodMap.IO.cs`：12 个映射臂。getter 用 `"dt"` result
  kind；setter 为 `ReturnsValue=false` + argKinds `{ "", "dt" }`。

## 验证

| 项 | 结果 |
|---|---|
| `probe-filetime` difftest | `ok=True`，双 509B，sha `e0895e3d15b0f9e1fab71a465e9d7bfde7eb1d56c313d2e9c7a96ba54ee805e4` |
| `probe-dtkindconv` difftest | `ok=True`，双 316B，sha `0339ef580df5dbbd781fc4e6ac7557bf738ff9f5a1d0ed4b45e0215bb85a5d71` |
| 变异 A（`to_local` kind 2→0） | RED `firstDiff=90` |
| 变异 B（`FileTimeField` utc kind 1→0） | RED `firstDiff=140` |
| 变异恢复 | 双探针回 `ok=True`，全局 `MUTANT` 扫描 0 |
| 回归 difftest 13 用例 | 全 `ok=True`（timeformat/timezonecase/dateops/miscloud/dtaudit1/dtkind1/arraydtkind/diffdt001d/ioext/diffio001/diffio002/bcldeep/dtprov1） |
| green-gate 42 契约（分批 `-CaseFilter`） | 42/42 PASS；ABI `checked=5884 match=5884 mismatch=0`，REAL GAP none |
| `publicapi_unmapped_gate` | 262→251 closed=11 new=0 / 1709→1720 regressed=0 gained=11，EXIT=0 |
| 基线重生后复跑 gate | 251/1720 closed=0 new=0 regressed=0，EXIT=0 |
| C0 转译器 Debug | 0 警 0 错 |
| C0 运行时 g++（io.cpp / timezone.cpp，`-Wall -Wextra`） | 0 错 |
| C0 运行时单测 | `test_timezone` / `test_timeext` / `test_object` 全 passed |

## 教训

1. **ticks 正确 ≠ DateTime 正确**。本运行时把 kind 存在独立成员里，任何
   「算出 ticks 就返回」的路径都会静默丢 kind；difftest 的字节差是唯一判据。
2. **共用转换函数是缺陷放大器**。修 `to_local` 的 kind 同时修好了
   `DateTime.ToLocalTime`、`TimeZone.ToLocalTime`、`File.Get*Time` local 族、
   `ToString("U")` 四处——它们此前都没被任何用例覆盖到 kind 面。
3. **既有注释可能声称一个不存在的限制**。`timeformat.cs` 的「runtime tracks no
   DateTime Kind」与 `dtkind1` 实测矛盾，属过时声称而非契约，已订正。
