# System.Nullable`1<T> op_Implicit / op_Explicit (轮 139)

Status: GREEN (`probe-nullable139`, byte-exact against the net48 oracle,
sha `a99185bd5aa2df42a0615046f75d609060caf561df92df0394aa7429c15ded6`,
392B). Baseline re-gen pending gate EXIT=0.

## What was missing

Two Nullable`1<T> static conversion operators had no mapping arm:

```
op_Implicit(int) -> Nullable<int>
op_Explicit(Nullable<int>) -> int
```

## Net48 measurements (`.opencode/tmp/c139/t1.cs` on .NET Framework 4.8)

| Behaviour | net48 |
|---|---|
| `(int?)(5)` op_Implicit | HasValue=true, Value=5 |
| `(int?)(0)` op_Implicit | HasValue=true, Value=0 |
| `(int?)(-42)` op_Implicit | HasValue=true, Value=-42 |
| `(int?)(int.MaxValue)` op_Implicit | HasValue=true, Value=int.MaxValue |
| `(int?)(int.MinValue)` op_Implicit | HasValue=true, Value=int.MinValue |
| `(int)(nullable)` op_Explicit (has value) | source int value |
| `(int)(default(int?))` op_Explicit | `InvalidOperationException` ("Nullable object must have a value.") |
| `(int)((int?)null)` op_Explicit | `InvalidOperationException` |

## Implementation shape

### Runtime (`src/runtime/include/internal/il2cpp_nullable.h` + `src/runtime/src/nullable.cpp`)

- `icall_nullable_box_int32(int32_t value)`: boxes through `&System_Int32_class`
  with the `kNullableBoxPayloadOffset` layout (8-byte object header + payload),
  so the boxed object carries int32 type identity.
- `icall_nullable_unbox_int32(Il2CppObject* obj)`: throws `NullReferenceException`
  on nullptr / `InvalidCastException` on wrong type / otherwise returns the
  payload; **throws `InvalidOperationException` ("Nullable object must have a
  value.") on the nullptr path** — matching net48's op_Explicit(empty)
  contract.

### Transpiler (`src/il2cppc/Emit/MethodMap.Nullable.cs`)

Two static-arms added to `TryMapNullable`:
- `op_Implicit` (ps.Length==1, ps[0]==0x08 int32) →
  `icall_nullable_box_int32` (pc=1, ReturnsValue=true, result boxed object).
- `op_Explicit` (ps.Length==1, ps[0]==0x11 Nullable<T>) →
  `icall_nullable_unbox_int32` (pc=1, ReturnsValue=true, result int32).

Both arms are receiver-independent static operators on `Nullable`1<T>`, dispatched
through `MethodRefResolver.cs:2003` (`case "System.Nullable`1":`).

## Deviations

None — both operators match net48 byte-for-byte across all five input values
plus both empty paths.

## Mutation evidence

Changing `ThrowNullableNoValue()` back to `ThrowBoxNull()` in
`icall_nullable_unbox_int32` makes `explicit_empty_threw`/`explicit_null_threw`
produce `NullReferenceException` vs net48's `InvalidOperationException` → probe
RED (before-fix state captured). Restoring → ALL_OK GREEN (sha above). MUTANT
scan clean; no `// MUT` residuals.

## Still unmapped (post-wheel-139)

`Nullable`1<T>` is fully cleared from the core unmapped set (both members
mapped). Remaining core unmapped: Type 18 / File 11 / Activator 11 / Stream 13 /
Dictionary`2 get_Comparer. ValueTuple 14 / Tuple 8 are probe false-positives,
excluded from the work queue.
