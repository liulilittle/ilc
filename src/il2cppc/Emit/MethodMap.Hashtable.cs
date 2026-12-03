namespace Il2Cpp.Transpiler.Emit;

//------------------------------------------------------------------------------
// MethodMap.Hashtable -- System.Collections.Hashtable icall mappings
// (il2cpp_hashtable.h).
// Owners: System.Collections.Hashtable
//------------------------------------------------------------------------------
public static partial class MethodRefResolver
{
    private static ResolvedMethod? TryMapHashtable(string owner, string name, byte[] ps, int count, byte[]? genArgs,
        string? receiverType, bool receiverIsAddress, string? arg0Type, string? arg1Type)
    {
        switch (name)
        {
            case ".ctor":
                // M7R3 (hashtable2/hashtablecase): the 0-arg ctor's runtime
                // signature is icall_hashtable_ctor(Il2CppObject* self, int32_t
                // capacity) -- the receiver (args[0], the newobj temp) must be
                // FIRST, the injected capacity 0 AFTER it. AppendZeroArg (NOT
                // PrependZeroArg, which would emit `(0, t0)` -- the 0 in the
                // self slot and the object in the capacity slot, a C++ type
                // error).
                if (count == 0)
                    return I("il2cpp::runtime::icall_hashtable_ctor", 0, false, false, true, null, null, appendZero: true);
                return I("il2cpp::runtime::icall_hashtable_ctor", 1, false, false, true, new[] { "", "i" });
            case "Add": return I("il2cpp::runtime::icall_hashtable_add", 2, false, false, true);
            case "set_Item": return I("il2cpp::runtime::icall_hashtable_set", 2, false, false, true);
            case "get_Item": return I("il2cpp::runtime::icall_hashtable_get", 1, true, true, true);
            case "ContainsKey": return I("il2cpp::runtime::icall_hashtable_contains_key", 1, true, false, true);
            // ContainsValue(value): the O(n) linear scan (hashtable.cpp).
            case "ContainsValue": return I("il2cpp::runtime::icall_hashtable_contains_value", 1, true, false, true);
            case "Remove": return I("il2cpp::runtime::icall_hashtable_remove", 1, false, false, true);
            case "get_Count": return I("il2cpp::runtime::icall_hashtable_get_count", 0, true, false, true);
            case "Clear": return I("il2cpp::runtime::icall_hashtable_clear", 0, false, false, true);
            // M7 hash2 (2026-08-08): Hashtable.Keys / Hashtable.Values -- the
            // runtime icall_hashtable_get_keys / icall_hashtable_get_values
            // (il2cpp_hashtable.h:163/167) return SNAPSHOT arrays (the
            // table's stable enumeration order; Keys[i] and Values[i] always
            // describe the same entry -- net48 alignment invariant). Results
            // are reference arrays.
            case "get_Keys": return I("il2cpp::runtime::icall_hashtable_get_keys", 0, true, true, true);
            case "get_Values": return I("il2cpp::runtime::icall_hashtable_get_values", 0, true, true, true);
            // nb115: the remaining public Hashtable surface (runtime icalls
            // icall_hashtable_clone / _contains / _copy_to / _get_is_* /
            // _get_sync_root / _synchronized -- all added in hashtable.cpp).
            //
            //   Clone()              -- a SHALLOW copy (fresh table, shared
            //                          key/value references). ReturnsRef.
            //   Contains(key)        -- EXACTLY ContainsKey (same walk; a null
            //                          key throws ArgumentNullException).
            //   CopyTo(Array, int)   -- copies the entry KEYS into the target
            //                          array (see the runtime's documented
            //                          DictionaryEntry-box gap).
            //   IsFixedSize/IsReadOnly -- always False on net48.
            //   IsSynchronized       -- True only on a Synchronized wrapper.
            //   SyncRoot             -- the table's STABLE private object.
            //   Synchronized(table)  -- a live-view wrapper sharing the
            //                          bucket array; STATIC (the IL passes the
            //                          table as arg0).
            case "Clone":
                if (count == 0)
                    return I("il2cpp::runtime::icall_hashtable_clone", 0, true, true, true);
                return null;
            case "Contains":
                if (count == 1 && ps[0] == 0x1C)
                    return I("il2cpp::runtime::icall_hashtable_contains", 1, true, false, true);
                return null;
            case "CopyTo":
                if (count == 2 && ps[1] == 0x08)
                    return I("il2cpp::runtime::icall_hashtable_copy_to", 2, false, false, true,
                        new[] { "", "", "i" });
                return null;
            case "get_IsFixedSize": return I("il2cpp::runtime::icall_hashtable_get_is_fixed_size", 0, true, false, true);
            case "get_IsReadOnly": return I("il2cpp::runtime::icall_hashtable_get_is_read_only", 0, true, false, true);
            case "get_IsSynchronized": return I("il2cpp::runtime::icall_hashtable_get_is_synchronized", 0, true, false, true);
            case "get_SyncRoot": return I("il2cpp::runtime::icall_hashtable_get_sync_root", 0, true, true, true,
                returnTypeName: "System.Object");
            case "Synchronized":
                if (count == 1 && ps[0] == 0x12)
                    return I("il2cpp::runtime::icall_hashtable_synchronized", 1, true, true, false,
                        new[] { "", "" }, returnTypeName: "System.Collections.Hashtable");
                return null;
            // 轮 131: GetEnumerator() -> the IDictionaryEnumerator. The
            // ReturnTypeName tracks the enumerator object under the runtime's
            // pseudo-type "System.Collections.Hashtable+Enumerator" so the
            // receiver-hinted re-resolve selects the enumerator icalls
            // (IDictionaryEnumerator.get_Key/get_Value + IEnumerator.MoveNext).
            case "GetEnumerator":
                return I("il2cpp::runtime::icall_hashtable_get_enumerator", 0, true, true, true, new[] { "" },
                    returnTypeName: "System.Collections.Hashtable+Enumerator");
            // 轮 131: GetObjectData / OnDeserialization -- no-ops with a
            // documented deviation (the runtime has no serialization stack; the
            // null-receiver contract is retained).
            case "GetObjectData":
                return I("il2cpp::runtime::icall_hashtable_get_object_data", 2, false, false, true,
                    new[] { "", "", "" });
            case "OnDeserialization":
                return I("il2cpp::runtime::icall_hashtable_on_deserialization", 1, false, false, true,
                    new[] { "", "" });
            default: return null;
        }
    }

    //--------------------------------------------------------------------------
    // 轮 131: the Hashtable enumerator's IDictionaryEnumerator surface
    // (get_Key / get_Value / get_Current / get_Entry / Reset). The receiver is
    // the enumerator object tracked under "System.Collections.Hashtable+
    // Enumerator"; the members are called DIRECTLY on the interface owner
    // (callvirt IDictionaryEnumerator::get_Key).
    //
    // Entry is NOT wired yet: the runtime has no DictionaryEntry value carrier
    // (get_Current's box placeholder returns the key -- a documented gap). A
    // get_Entry call would resolve to the generated-name path and abort the
    // transpile; the probe therefore avoids Entry.
    //--------------------------------------------------------------------------
    private static ResolvedMethod? TryMapHashtableEnumerator(string owner, string name, byte[] ps, int count, byte[]? genArgs,
        string? receiverType, bool receiverIsAddress, string? arg0Type, string? arg1Type)
    {
        if (receiverType != "System.Collections.Hashtable+Enumerator")
        {
            return null;
        }
        switch (name)
        {
            case "get_Key":
                return count == 0
                    ? I("il2cpp::runtime::icall_hashtable_enumerator_get_key", 0, true, true, true, new[] { "" })
                    : null;
            case "get_Value":
                return count == 0
                    ? I("il2cpp::runtime::icall_hashtable_enumerator_get_value", 0, true, true, true, new[] { "" })
                    : null;
            case "get_Current":
                return count == 0
                    ? I("il2cpp::runtime::icall_hashtable_enumerator_get_current", 0, true, true, true, new[] { "" })
                    : null;
            case "MoveNext":
                return count == 0
                    ? I("il2cpp::runtime::icall_hashtable_enumerator_move_next", 0, true, false, true, new[] { "" })
                    : null;
            case "Reset":
                return count == 0
                    ? I("il2cpp::runtime::icall_hashtable_enumerator_reset", 0, false, false, true, new[] { "" })
                    : null;
            default:
                return null;
        }
    }
}
