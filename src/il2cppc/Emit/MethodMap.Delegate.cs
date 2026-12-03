namespace Il2Cpp.Transpiler.Emit;

//------------------------------------------------------------------------------
// MethodMap.Delegate -- System.Delegate icall mappings (il2cpp_delegate.h).
// Owners: System.Delegate
//------------------------------------------------------------------------------
public static partial class MethodRefResolver
{
    private static ResolvedMethod? TryMapDelegate(string owner, string name, byte[] ps, int count, byte[]? genArgs,
        string? receiverType, bool receiverIsAddress, string? arg0Type, string? arg1Type)
    {
        switch (name)
        {
            case "Combine":
            case "op_Addition":
                // returnTypeName: the result is a delegate of the SAME type as
                // the operands -- tracked so receiver hints propagate through
                // combine chains (ab.Equals(ab3) must see ab3 as a delegate).
                // Static calls carry no receiver: the LAST-arg hint
                // (arg0Type) is the delegate type (IL is type-safe).
                //
                // BUG-2 (batch 177b): the runtime combine check lives INSIDE
                // icall_delegate_combine -- every delegate carries its
                // delegate-type ID from creation (il2cpp_delegate_new's
                // typeId arg, FNV-1a of the full type name; 0 = untracked), so
                // the runtime compares the OPERAND OBJECTS directly and raises
                // ArgumentException on differing non-zero ids (net48:
                // Func<int,int> + Action<int> throws -- probe-verified). No
                // call-site literals needed; the type identity rides with the
                // delegate through every flow (event backing fields, cached
                // lambda static fields, joins, method args).
                return I("il2cpp::runtime::icall_delegate_combine", 2, true, true, false, returnTypeName: arg0Type);
            case "Remove":
            case "op_Subtraction":
                return I("il2cpp::runtime::icall_delegate_remove", 2, true, true, false, returnTypeName: arg0Type);
            case "op_Equality":
            case "op_Inequality":
                // static bool op_Equality/op_Inequality(Delegate, Delegate): C#
                // == / != on ANY delegate type emits the base System.Delegate
                // operator (csc never emits the derived type's operator). Both
                // fold to the null-safe structural equals -- netcore
                // Delegate.cs op_Equality contract: a==b -> true, one-null ->
                // false, else pairwise invocation-list compare. The icall is
                // the SAME for both; the fold negates it for op_Inequality
                // (the "== 0" shape) -- negation is NOT a runtime concern.
                if (ps.Length != 2) return null;
                return I("il2cpp::runtime::icall_delegate_equals", 2, true, false, false);
            case "GetInvocationList": return I("il2cpp::runtime::icall_delegate_get_invocation_list", 0, true, true, true);
            case "get_Target": return I("il2cpp::runtime::icall_delegate_get_target", 0, true, true, true);
            case "Equals":
                // instance Delegate.Equals(object): receiver + argument.
                return ps.Length == 1 ? I("il2cpp::runtime::icall_delegate_equals", 1, true, false, true) : null;
            case "RemoveAll":
                // Delegate.RemoveAll(Delegate, Delegate): net48 removes EVERY
                // occurrence of the value's invocation list (the runtime's
                // Remove removes only the LAST). Same delegate-type result
                // tracking as Remove (the LAST-arg hint carries the type).
                return I("il2cpp::runtime::icall_delegate_remove_all", 2, true, true, false, returnTypeName: arg0Type);
            case "GetHashCode":
                // Delegate.GetHashCode(): runtime hashes the flattened methodPtr
                // (delegateext.cpp icall_delegate_get_hash_code).
                return count == 0
                    ? I("il2cpp::runtime::icall_delegate_get_hash_code", 0, true, false, true)
                    : null;
            case "Clone":
            case "GetObjectData":
                // No runtime object model / icall for these (no
                // il2cpp_delegate_clone / icall_delegate_get_object_data) --
                // LOUD so the cmake build fails early rather than emitting a
                // phantom generated-name symbol.
                throw new NotSupportedException(
                    $"LOUD whitelist (no runtime descriptor/model): System.Delegate::{name} -- " +
                    "no runtime object model / icall exists for this member; net48 clones " +
                    "and serialization via GetObjectData require delegate object-model support " +
                    "not present in this runtime [Reference Source: net48 mscorlib System.Delegate]");
            // M7 delegate2 (2026-08-08): Delegate.get_Method -- the runtime
            // delegate (il2cpp_delegate.h) stores only a raw methodPtr, and
            // the name registry (delegateext.cpp icall_delegate_get_method_name,
            // added by the deleg2 runtime audit) flattens the multicast chain
            // to the LAST leaf and looks up its SHORT method name -- returning
            // a managed System.String (NOT a MethodInfo). `f.Method` therefore
            // yields the name string directly, and the follow-up `.Name`
            // (callvirt MemberInfo::get_Name on a System.String receiver)
            // folds to the IdentityMarker (MethodMap.Object.cs / CultureInfo.cs
            // precedent) -- the string IS the name, no object model needed.
            // The ReturnTypeName hint propagates the "System.String" receiver
            // type so StackFold's receiver-aware re-resolve can select that
            // fold.
            case "get_Method":
                return I("il2cpp::runtime::icall_delegate_get_method_name", 0, true, true, true, returnTypeName: "System.String");
            // P19 exprtree: Delegate.DynamicInvoke(params object[] args) -- the
            // compiled expression lambda (tracked as "System.Delegate" by the
            // Compile mapping) evaluates its body and returns the BOXED int32
            // result (ReturnsRef=true -- the result is a managed reference).
            // The params array (ps.Length == 1) is dropped (the runtime
            // evaluates the parameterless lambda).
            case "DynamicInvoke":
                if (ps.Length == 1)
                    return I("il2cpp::runtime::icall_expr_dynamic_invoke", 1, true, true, true, new[] { "", "drop" });
                return null;
            // RF-N7 (NEXT2-DECISION section ② RF-N7): Delegate.CreateDelegate
            // -- explicit LOUD. Binding a delegate to a runtime MethodInfo has
            // no AOT support (the member VALUE is a name string; there is no
            // runtime method binding table), so the net48 (Type, MethodInfo)
            // overload maps to a runtime stub that ALWAYS throws
            // NotSupportedException (il2cpp_createdelegate_loud) -- never a
            // silent spelling generated-member name. STATIC (Delegate.*) --
            // no receiver slot; both IL args ride as ref slots.
            case "CreateDelegate":
                if (ps.Length == 2 && ps[0] == 0x12 && ps[1] == 0x12)
                    return I("il2cpp::il2cpp_createdelegate_loud", 2, true, true, false,
                        new[] { "", "" }, returnTypeName: "System.Delegate");
                throw new NotSupportedException(
                    $"LOUD whitelist (no runtime descriptor/model): Delegate.CreateDelegate arity {ps.Length} -- binding a delegate to " +
                    "a runtime MethodInfo has no AOT support (no runtime method-binding table); only the (Type, MethodInfo) form maps " +
                    "to the LOUD stub il2cpp_createdelegate_loud " +
                    "[Reference Source: net48 mscorlib System.Delegate.CreateDelegate]");
            // 轮 225 续：Delegate.BindToMethodInfo / BindToMethodName 是 CLR 委托
            // 绑定的内部分发入口（net48 Delegate.cs 用于动态委托创建）。本运行时
            // AOT 镜像不承载运行时委托绑定（CreateDelegate 已整 owner LOUD），
            // 两者均无对应运行时 icall，LOUD 而不落到生成名路径。
            case "BindToMethodInfo":
            case "BindToMethodName":
                throw new NotSupportedException(
                    $"LOUD whitelist (no runtime descriptor/model): System.Delegate::{name} -- " +
                    "运行时委托绑定分发，本运行时不承载运行时委托构建，无对应运行时 icall " +
                    "[Reference Source: net48 mscorlib System.Delegate]");
            // 轮 225 续：Delegate.DelegateConstruct 是 CLR 内部委托构造入口，
            // 无运行时 icall，LOUD。
            case "DelegateConstruct":
                throw new NotSupportedException(
                    $"LOUD whitelist (no runtime descriptor/model): System.Delegate::{name} -- " +
                    "CLR 内部委托构造，本运行时不承载运行时委托构建，无对应运行时 icall " +
                    "[Reference Source: net48 mscorlib System.Delegate]");
            // P6: Delegate internal helpers -- the BCL calls these for delegate
            // infrastructure but the ILC runtime reimplements delegates natively.
            // Stubs return sensible defaults.
            case "InternalAllocLike": return I("il2cpp::runtime::icall_delegate_internal_alloc_like", 1, true, true, false);
            case "GetMulticastInvoke": return I("il2cpp::runtime::icall_delegate_get_multicast_invoke", 0, true, false, false);
            case "GetInvokeMethod": return I("il2cpp::runtime::icall_delegate_get_invoke_method", 0, true, false, false);
            case "FindMethodHandle": return I("il2cpp::runtime::icall_delegate_find_method_handle", 0, true, true, false);
            case "InternalEqualMethodHandles": return I("il2cpp::runtime::icall_delegate_internal_equal_method_handles", 2, true, false, false);
            case "AdjustTarget": return I("il2cpp::runtime::icall_delegate_adjust_target", 2, true, true, false);
            case "GetCallStub": return I("il2cpp::runtime::icall_delegate_get_call_stub", 0, true, false, false);
            // P6: Delegate internal methods (stubs).
            case "InternalEqualTypes": return I("il2cpp::runtime::icall_delegate_internal_equal_types", 2, true, false, false);
            case "CompareUnmanagedFunctionPtrs": return I("il2cpp::runtime::icall_delegate_compare_unmanaged_function_ptrs", 2, true, false, false);
            default: return null;
        }
    }

    // Batch 167b: delegate APM (BeginInvoke/EndInvoke) stub dispatch on
    // System.MulticastDelegate. These LOUD at runtime -- the minimal
    // synchronous-completion model has no ThreadPool / completion port.
    private static ResolvedMethod? TryMapDelegateMulticast(string owner, string name, byte[] ps, int count,
        byte[]? genArgs, string? receiverType, bool receiverIsAddress,
        string? arg0Type, string? arg1Type, byte ret = 0x01)
    {
        // end_invoke: EndInvoke(IAsyncResult) -- void reads no result,
        // any other return reads the boxed result (i4, bool, char, VAR,
        // MVAR... all unbox through the same gen path).
        if (name == "EndInvoke" && count == 1)
        {
            if (ret == 0x01)
                return I("il2cpp::runtime::icall_delegate_end_invoke_void", 1, false, false, true,
                    new[] { "", "" });
            return I("il2cpp::runtime::icall_delegate_end_invoke_gen", 1, true, false, true,
                new[] { "", "" });
        }
        // 轮 225 续：MulticastDelegate 实例成员（探针未命中 6 行）。
        // Equals(object) -> icall_delegate_equals；GetHashCode -> icall_delegate_get_hash_code；
        // GetInvocationList -> icall_delegate_get_invocation_list；
        // op_Equality/op_Inequality (静态，2 参 Delegate,Delegate) -> icall_delegate_equals；
        // GetObjectData -> LOUD（无序列化载体/运行时对象模型）。
        if (name == "Equals" && count == 1)
            return I("il2cpp::runtime::icall_delegate_equals", 1, true, false, true);
        if (name == "GetHashCode" && count == 0)
            return I("il2cpp::runtime::icall_delegate_get_hash_code", 0, true, false, true);
        if (name == "GetInvocationList" && count == 0)
            return I("il2cpp::runtime::icall_delegate_get_invocation_list", 0, true, true, true);
        if ((name == "op_Equality" || name == "op_Inequality") && count == 2)
            return I("il2cpp::runtime::icall_delegate_equals", 2, true, false, false);
        if (name == "GetObjectData")
            throw new NotSupportedException(
                $"LOUD whitelist (no runtime descriptor/model): System.MulticastDelegate::{name} -- " +
                "无运行时序列化载体/对象模型，无对应 icall " +
                "[Reference Source: net48 mscorlib System.MulticastDelegate]");
        // begin_invoke: IAsyncResult BeginInvoke(..., AsyncCallback, object)
        if (name == "BeginInvoke")
            return I("il2cpp::runtime::icall_delegate_begin_invoke", count, true, true, true,
                new[] { "", "", "" }, returnTypeName: "System.IAsyncResult");
        return null;
    }
}
