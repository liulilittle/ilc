namespace Il2Cpp.Transpiler.Emit;

//------------------------------------------------------------------------------
// MethodMap.CWT -- System.Runtime.CompilerServices.ConditionalWeakTable icall
// mappings (src/runtime/include/internal/il2cpp_cwt.h -- the degraded N:M weak
// table: key weak slot + value strong root range).
//
// SURFACE:
//   .ctor()                    -> icall_cwt_alloc(instance)   (register instance->table)
//   Add(key, value)            -> icall_cwt_add(instance, key, value)
//   TryGetValue(key, out value)-> icall_cwt_try_get_value(instance, key, &value)
//   Remove(key)                -> icall_cwt_remove(instance, key)
//   GetValue(key)              -> LOUD (throw-if-absent not modeled by TryGetValue)
//   GetKeys() / GetValues()    -> LOUD (would require array allocation)
//------------------------------------------------------------------------------
public static partial class MethodRefResolver
{
    private static ResolvedMethod? TryMapCWT(string owner, string name, byte[] ps, int count, byte[]? genArgs,
        string? receiverType, bool receiverIsAddress, string? arg0Type, string? arg1Type)
    {
        switch (name)
        {
            case ".ctor":
                // instance void .ctor(): register the new CWT instance in the
                // instance->table map. The receiver (newobj-allocated object)
                // is args[0].
                if (count != 0) return null;
                return I("il2cpp::runtime::icall_cwt_alloc", 0, false, false, true,
                    new[] { "" });
            case "Add":
                // instance void Add(TKey key, TValue value): add entry to the
                // instance's table. .NET throws ArgumentException on duplicate
                // key; degraded returns false (managed wrapper guards).
                if (count != 2) return null;
                return I("il2cpp::runtime::icall_cwt_add", 2, false, false, true,
                    new[] { "", "", "" });
            case "TryGetValue":
                // instance bool TryGetValue(TKey key, out TValue value): look
                // up key in the instance's table, write value through the
                // "addr:o" out slot.
                if (count != 2) return null;
                return I("il2cpp::runtime::icall_cwt_try_get_value", 2, true, false, true,
                    new[] { "", "", "addr:o" });
            case "Remove":
                // instance bool Remove(TKey key): remove entry from the
                // instance's table.
                if (count != 1) return null;
                return I("il2cpp::runtime::icall_cwt_remove", 1, true, false, true,
                    new[] { "", "" });
            case "GetValue":
            case "GetKeys":
            case "GetValues":
                // Not needed by the probe; LOUD (GetKeys/GetValues would
                // require array allocation; GetValue's throw-if-absent is not
                // modeled by TryGetValue).
                throw new NotSupportedException(
                    $"LOUD whitelist (no degraded array model): {owner}::{name} -- " +
                    "ConditionalWeakTable GetValue/GetKeys/GetValues are not implemented " +
                    "in the AOT synchronous-completion model [Reference Source mscorlib]");
            default:
                throw new NotSupportedException(
                    $"LOUD whitelist (net48 has no such member): ConditionalWeakTable::{name} -- " +
                    "the runtime surface covers .ctor / Add / TryGetValue / Remove " +
                    "(il2cpp_cwt.h); GetValue / GetKeys / GetValues are LOUD " +
                    "[Reference Source: net48 mscorlib System.Runtime.CompilerServices.ConditionalWeakTable]");
        }
    }
}
