# Hashtable 公共面闭合（轮 115）

## 范围

8 条 `System.Collections.Hashtable` publicapi 行闭合：

- `Clone()`
- `Contains(Object)`
- `CopyTo(Array, Int32)`
- `get_IsFixedSize` / `get_IsReadOnly` / `get_IsSynchronized`
- `get_SyncRoot`
- `Synchronized(Hashtable)`

基线：unmapped 206→198 / resolved 1778→1786（closed=8 new=0 regressed=0 gained=8）。

## 剩余 3 条（未闭合，需新运行时）

- `GetEnumerator()` → 需 `IDictionaryEnumerator` + `DictionaryEntry` 运行时对象（当前无 `DictionaryEntry` descriptor）。
- `GetObjectData` / `OnDeserialization` → 需 `SerializationInfo` 运行时（当前完全无 `SerializationInfo` 支持）。

## net48 语义（本机 v4.0.30319 实测）

### SyncRoot

```
ReferenceEquals(h.SyncRoot, h.SyncRoot) == True   (stable)
ReferenceEquals(h.SyncRoot, h) == False            (非 self)
ReferenceEquals(h.SyncRoot, h2.SyncRoot) == False  (表间不共享)
ReferenceEquals(wrapper.SyncRoot, h.SyncRoot) == True  (包装器共享源表 root)
```

`Hashtable.SyncRoot` 是**表自己的稳定私有对象**，不是每次 new（与 ArrayList 包装器的“每次 fresh Object”契约不同）。

### Synchronized 包装器是活视图

```
var h = new Hashtable(); h["a"]=1;
var s = Hashtable.Synchronized(h);
s["d"] = 4;   ->  s.Count==4 && h.Count==4 && h["d"]==4   (net48 ht115u)
s.IsSynchronized == True, s.IsFixedSize == False, s.IsReadOnly == False
s == h -> False（包装器是不同对象）
```

包装器**共享源表的桶数组与 count**，不是副本。

### Clone 是浅拷贝

```
var c = (Hashtable)h.Clone();
c["a"] = 99;   ->  c["a"]==99 && h["a"]==1     (值写穿透共享 entry 节点)
c["z"] = 1;    ->  c.Count==5 && h.Count==4    (插入互不可见)
```

`Clone` 复制桶数组与 entry 节点引用；已存在键的值 SET 会穿透到源表，
新增键互不影响（net48 ht115v/ht115x 实测）。

### Contains

`Contains(key)` 与 `ContainsKey(key)` 完全等价（同一哈希/相等遍历）；
`Contains(null)` 抛 `ArgumentNullException`（非 false）。

### CopyTo

`CopyTo(Array, int)` 按表枚举顺序把 entry 复制进目标数组；
`null` 数组 → `ArgumentNullException`；越界 → `ArgumentException`。
**已记录缺口**：运行时当前写入的是 entry 的 KEY 对象（无 `DictionaryEntry`
box descriptor），且未校验目标元素类型（net48 对 `int[]` 抛
`InvalidCastException`，本运行时按引用写入不抛）。

## 实现

### 运行时（`src/runtime/src/hashtable.cpp` + `il2cpp_hashtable.h`）

`Il2CppHashtable` 布局扩到 5 槽：

| 槽 | 字段 | GC | 说明 |
|---|---|---|---|
| 1 | `buckets` | 是 | 桶数组 |
| 2 | `syncRoot` | 是 | 稳定 SyncRoot 对象（ctor 创建一次） |
| 3 | `count` | 否 | 键值对数 |
| 4 | `source` | 是 | 包装器指向的源表（活视图） |
| 5 | `wrapperKind` | 否 | 0=普通，1=Synchronized 包装器 |

- `refFieldBitmap = 0b10110`，`refFieldCount = 3`。
- `CountRef(ht)`：包装器的 count 读写**重定向到源表**（`ht->source->count`），
  实现活视图。
- 新增 8 个 icall：`icall_hashtable_clone` / `_contains` / `_copy_to` /
  `_get_is_fixed_size` / `_get_is_read_only` / `_get_is_synchronized` /
  `_get_sync_root` / `_synchronized`。

### 转译器（`MethodMap.Hashtable.cs`）

8 条映射臂 + `CodeGenerator.BoxClassDescriptorCpp` 增加
`"System.Collections.Hashtable" => "il2cpp::il2cpp_hashtable_class()"`
（否则 `(Hashtable)h.Clone()` 的 castclass 会引用不存在的
`&System_Collections_Hashtable_class`）。

## 验证

| 项 | 结果 |
|---|---|
| `probe-ht115` difftest | `ok=True`，双 219B，sha `8e8900e9c15c5e1805d565745765b31f58594b4c0fb94fd6c13d644d98df60f8` |
| 变异 V1（`CountRef` 不重定向包装器） | RED `firstDiff=116` |
| 变异 V2（`get_is_synchronized` 判定反转） | RED `firstDiff=76` |
| 变异恢复 | GREEN、`MUTANT` 全局扫描 0 |
| 回归 18 用例 | 全 `ok=True`（hashtablecase/hashtable2/hashtabledeep/hashcase/hashchain/hashdeep/hashsetdeep/probe-tohashset/hash-obj-surface/hash-state/g4hashint/g4hashval/decimalhash1/collections2/icollectiondeep/probe-vt115/probe-narrowtc114/probe-strcmp113） |
| green-gate `probe-ht115` | PASS（438B） |
| `publicapi_unmapped_gate` | 198/1786 closed=0 new=0 regressed=0 gained=0，EXIT=0 |
| C0 | 转译器 Debug+Release 0 警 0 错；g++ hashtable.cpp `-Wall -Wextra` 0 错 |

## 教训

1. **探测构建必须与转译器同配置同时间**：本轮 wiring5 首次生成仍报
   unmapped=206，原因是 probe 目录的 `il2cppc.dll` 时间戳（11:53）早于
   转译器 Release 产物（13:55）——ProjectReference 未复制新产物。
   判据：probe 目录 dll 时间戳 ≥ 转译器源产物，否则基线判读无效。
2. **值类型/包装器的“活视图”需要共享存储**：包装器若只复制 `count`，
   通过包装器的写不会反映到源表（net48 会）。用 `source` 指针 + count
   重定向实现，而不是复制字段。
3. **浅拷贝的语义边界**：net48 `Hashtable.Clone` 复制 entry 数组但
   **值写穿透共享节点**（`c["a"]=99` 不改源表值，因为源表把该 entry
   的 value 替换成新对象；而源表若之后 rehash 会重建链）。本轮实现新建
   节点（源表 rehash 后 clone 的链不跟随），已登记为文档化分歧。
4. **BCL 类型 castclass 需要 descriptor 表达式**：`BoxClassDescriptorCpp`
   的 default 是 `&Sanitize(type)_class`；运行时用 `il2cpp_hashtable_class()`
   懒注册的类型必须显式加条目，否则 cmake 阶段报未声明标识符。
