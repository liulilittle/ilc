using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Il2Cpp.Transpiler.Emit;
using Il2Cpp.Transpiler.Model;
using Xunit;

// MethodMap.Task dotted user-class dispatch tests: a Task<T> instantiation
// whose suffix is a dotted full name with no arity marker (e.g.
// "Task`1_Cases.AsyncCase+Point") names a namespace-qualified reference
// type and rides the SHARED ref carrier (the "_s" icalls -- the Queue
// dotted-tag precedent). BCL struct full names stay LOUD.
public class MethodMapTestsTaskDotted
{
    [Fact]
    public void Resolve_Task_GetResult_DottedClassReceiver_MapsToRefCarrier()
    {
        // Task<Point>.Result (asynccase A1): instance T get_Result() --
        // real blob 20 00 13 00 (ret VAR 0).
        var resolved = ResolveMember(Synthesize("System.Threading.Tasks", "Task`1", "get_Result", Blob(0x20, 0x00, 0x13, 0x00)),
            "get_Result", receiverType: "System.Threading.Tasks.Task`1_Cases.AsyncCase+Point");

        Assert.Equal("il2cpp::runtime::icall_task_get_result_s", resolved.CppName);
        Assert.True(resolved.ReturnsRef);
    }

    [Fact]
    public void Resolve_Task_GetResult_DottedStructReceiver_StaysLoud()
    {
        // Task<System.DateTime> has no box helper -- LOUD, never silently
        // riding the reference carrier.
        Assert.Throws<NotSupportedException>(() =>
            ResolveMember(Synthesize("System.Threading.Tasks", "Task`1", "get_Result", Blob(0x20, 0x00, 0x13, 0x00)),
                "get_Result", receiverType: "System.Threading.Tasks.Task`1_System.DateTime"));
    }

    //--------------------------------------------------------------------------
    // batch VT: Task<decimal> rides the 16-byte decimal box carrier (the
    // dotted BCL struct suffix identifies it; the other value structs stay
    // LOUD above). The read path uses the decimal T3 contract (resultKind
    // "dec" -- the result slot is the icall's FIRST parameter).
    //--------------------------------------------------------------------------
    [Fact]
    public void Resolve_Task_GetResult_DottedDecimalReceiver_MapsToDecimalCarrier()
    {
        var resolved = ResolveMember(Synthesize("System.Threading.Tasks", "Task`1", "get_Result", Blob(0x20, 0x00, 0x13, 0x00)),
            "get_Result", receiverType: "System.Threading.Tasks.Task`1_System.Decimal");

        Assert.Equal("il2cpp::runtime::icall_task_get_result_dec", resolved.CppName);
        Assert.Equal("dec", resolved.ResultKind);
        Assert.False(resolved.ReturnsRef);
    }

    [Fact]
    public void Resolve_Task_SetResult_DottedDecimalReceiver_MapsToDecimalCarrier()
    {
        // AsyncTaskMethodBuilder<decimal>.SetResult(decimal): instance void,
        // the value rides the "dec" cast (address-of).
        var resolved = ResolveMember(Synthesize("System.Runtime.CompilerServices", "AsyncTaskMethodBuilder`1", "SetResult",
            Blob(0x20, 0x01, 0x01, 0x13, 0x00)),
            "SetResult", receiverType: "System.Runtime.CompilerServices.AsyncTaskMethodBuilder`1_System.Decimal");

        Assert.Equal("il2cpp::runtime::icall_async_builder_set_result_dec", resolved.CppName);
        Assert.Equal(new[] { "", "dec" }, resolved.ParamTypeNames);
    }

    private static ResolvedMethod ResolveMember(MemoryStream pe, string memberName, string? receiverType = null)
    {
        using var reader = new PEReader(pe);
        var md = reader.GetMetadataReader();
        var handle = md.MemberReferences.Single(h => md.GetString(md.GetMemberReference(h).Name) == memberName);
        return MethodRefResolver.Resolve(md, MetadataTokens.GetToken(handle), Array.Empty<TypeDef>(),
            receiverType, false, null, null);
    }

    private static byte[] Blob(params byte[] bytes) => bytes;

    private static MemoryStream Synthesize(string ns, string typeName, string memberName, byte[] signature)
    {
        var mdb = new MetadataBuilder();
        mdb.AddModule(0, mdb.GetOrAddString("synthetic.dll"), mdb.GetOrAddGuid(Guid.NewGuid()),
            default(GuidHandle), default(GuidHandle));
        var asmRef = mdb.AddAssemblyReference(mdb.GetOrAddString("mscorlib"),
            new Version(4, 0, 0, 0), default(StringHandle), default(BlobHandle), 0, default(BlobHandle));
        var typeRef = mdb.AddTypeReference(asmRef, mdb.GetOrAddString(ns), mdb.GetOrAddString(typeName));
        mdb.AddMemberReference(typeRef, mdb.GetOrAddString(memberName), mdb.GetOrAddBlob(signature));
        return Serialize(mdb);
    }

    private static MemoryStream Serialize(MetadataBuilder mdb)
    {
        var root = new MetadataRootBuilder(mdb, "v4.0.30319");
        var peBuilder = new ManagedPEBuilder(new PEHeaderBuilder(
                machine: Machine.I386,
                imageCharacteristics: Characteristics.ExecutableImage | Characteristics.Dll),
            root, new BlobBuilder());
        var blob = new BlobBuilder();
        peBuilder.Serialize(blob);
        return new MemoryStream(blob.ToArray());
    }
}

// MethodMap.Task Run dispatch tests (exc001): Task.Run<T>(Func<T>) in the
// synchronous-completion model resolves to the FromResult icall with the
// "run:i"/"run:r" value cast (Run(f) = FromResult(f.Invoke()) -- the
// synchronous invoke-then-wrap, no per-method emission). int-family rides
// the plain icall, ref carriers (string/object/class/array) the _s icall;
// long/double/float/ulong/valuetype/nested-generic T stay LOUD.
public class MethodMapTestsTaskRun
{
    [Fact]
    public void Resolve_Task_RunInt_MethodSpec_MapsToFromResult()
    {
        // Run<int>(Func<int>) -- MethodSpec carries int32 (0x08); the member
        // signature is the Roslyn shape (MVAR 0 return; GenericInst Func`1
        // of MVAR 0 param).
        var resolved = ResolveMethodSpec(SynthesizeRunGeneric(
            new byte[] { 0x00, 0x01, 0x1E, 0x00, 0x15, 0x12, 0x09, 0x01, 0x1E, 0x00 },
            new byte[] { 0x0A, 0x01, 0x08 }));

        Assert.Equal("il2cpp::runtime::icall_task_from_result", resolved.CppName);
        Assert.False(resolved.IsInstance);
        Assert.Equal(1, resolved.ParamCount);
        Assert.True(resolved.ReturnsRef);
        Assert.Equal("System.Threading.Tasks.Task`1", resolved.ReturnTypeName);
        Assert.Equal(new[] { "run:i", "" }, resolved.ParamTypeNames);
    }

    [Fact]
    public void Resolve_Task_RunString_MethodSpec_MapsToFromResultRef()
    {
        // Run<string>(Func<string>) -- the ref carrier rides _s with run:r.
        var resolved = ResolveMethodSpec(SynthesizeRunGeneric(
            new byte[] { 0x00, 0x01, 0x1E, 0x00, 0x15, 0x12, 0x09, 0x01, 0x1E, 0x00 },
            new byte[] { 0x0A, 0x01, 0x0E }));

        Assert.Equal("il2cpp::runtime::icall_task_from_result_s", resolved.CppName);
        Assert.False(resolved.IsInstance);
        Assert.Equal(1, resolved.ParamCount);
        Assert.True(resolved.ReturnsRef);
        Assert.Equal(new[] { "run:r", "" }, resolved.ParamTypeNames);
    }

    [Fact]
    public void Resolve_Task_RunLong_MethodSpec_ThrowsLoud_NoInvokeAbi()
    {
        // Run<long> -- no zero-arg int64 multicast ABI exists (raw methodPtr
        // would read a multicast container as code); LOUD, never a silent
        // int32 truncation.
        var ex = Assert.Throws<NotSupportedException>(() =>
            ResolveMethodSpec(SynthesizeRunGeneric(
                new byte[] { 0x00, 0x01, 0x1E, 0x00, 0x15, 0x12, 0x09, 0x01, 0x1E, 0x00 },
                new byte[] { 0x0A, 0x01, 0x0A })));

        Assert.Contains("Task.Run", ex.Message);
    }

    private static ResolvedMethod ResolveMethodSpec(MemoryStream pe)
    {
        using var reader = new PEReader(pe);
        var md = reader.GetMetadataReader();
        var token = MetadataTokens.GetToken(MetadataTokens.MethodSpecificationHandle(1));
        return MethodRefResolver.Resolve(md, token, Array.Empty<TypeDef>(), null, false, null, null);
    }

    // System.Threading.Tasks.Task::Run MemberReference (Task TypeRef row 1,
    // System.Func`1 TypeRef row 2 -- the 0x09 coded index is (2<<2)|1) + one
    // MethodSpecification with the GENERICINST blob (0x0A header, 1 generic
    // argument byte).
    private static MemoryStream SynthesizeRunGeneric(byte[] memberRefSignature, byte[] genericSignature)
    {
        var mdb = new MetadataBuilder();
        mdb.AddModule(0, mdb.GetOrAddString("synthetic.dll"), mdb.GetOrAddGuid(Guid.NewGuid()),
            default(GuidHandle), default(GuidHandle));
        var asmRef = mdb.AddAssemblyReference(mdb.GetOrAddString("mscorlib"),
            new Version(4, 0, 0, 0), default(StringHandle), default(BlobHandle), 0, default(BlobHandle));
        var taskRef = mdb.AddTypeReference(asmRef, mdb.GetOrAddString("System.Threading.Tasks"), mdb.GetOrAddString("Task"));
        mdb.AddTypeReference(asmRef, mdb.GetOrAddString("System"), mdb.GetOrAddString("Func`1"));
        var memberRef = mdb.AddMemberReference(taskRef, mdb.GetOrAddString("Run"), mdb.GetOrAddBlob(memberRefSignature));
        mdb.AddMethodSpecification(memberRef, mdb.GetOrAddBlob(genericSignature));
        return Serialize(mdb);
    }

    private static MemoryStream Serialize(MetadataBuilder mdb)
    {
        var root = new MetadataRootBuilder(mdb, "v4.0.30319");
        var peBuilder = new ManagedPEBuilder(new PEHeaderBuilder(
                machine: Machine.I386,
                imageCharacteristics: Characteristics.ExecutableImage | Characteristics.Dll),
            root, new BlobBuilder());
        var blob = new BlobBuilder();
        peBuilder.Serialize(blob);
        return new MemoryStream(blob.ToArray());
    }
}

// Task awaiter / async-builder mapping tests (synthetic PE): non-generic
// TaskAwaiter + non-generic/generic AsyncTaskMethodBuilder. The
// synchronous-completion model returns a completed task / void result and
// LOUDs every suspension-capable API.
public class MethodMapTestsTaskAwaiter
{
    // non-generic TaskAwaiter.GetResult() -> void
    [Fact]
    public void Resolve_TaskAwaiter_GetResult_MapsToVoidResult()
    {
        var resolved = ResolveMember(Synthesize("System.Runtime.CompilerServices", "TaskAwaiter", "GetResult",
            Blob(0x20, 0x00, 0x01)),
            "GetResult");
        Assert.Equal("il2cpp::runtime::icall_task_get_result", resolved.CppName);
        Assert.True(resolved.IsInstance);
        Assert.Equal(0, resolved.ParamCount);
    }

    // non-generic TaskAwaiter.get_IsCompleted() -> bool
    [Fact]
    public void Resolve_TaskAwaiter_GetIsCompleted_MapsToBool()
    {
        var resolved = ResolveMember(Synthesize("System.Runtime.CompilerServices", "TaskAwaiter", "get_IsCompleted",
            Blob(0x20, 0x00, 0x02)),
            "get_IsCompleted");
        Assert.Equal("il2cpp::runtime::icall_task_get_is_completed", resolved.CppName);
        Assert.Equal(0, resolved.ParamCount);
    }

    // non-generic TaskAwaiter.OnCompleted(Action) -> loud icall (not throw)
    [Fact]
    public void Resolve_TaskAwaiter_OnCompleted_MapsToAwaitUnsupported()
    {
        var resolved = ResolveMember(Synthesize("System.Runtime.CompilerServices", "TaskAwaiter", "OnCompleted",
            Blob(0x20, 0x01, 0x01, 0x12, 0x09)),
            "OnCompleted");
        Assert.Equal("il2cpp::runtime::icall_async_builder_await_unsupported", resolved.CppName);
        Assert.Equal(1, resolved.ParamCount);
    }

    // non-generic TaskAwaiter.UnsafeOnCompleted(Action) -> loud icall (not throw)
    [Fact]
    public void Resolve_TaskAwaiter_UnsafeOnCompleted_MapsToAwaitUnsupported()
    {
        var resolved = ResolveMember(Synthesize("System.Runtime.CompilerServices", "TaskAwaiter", "UnsafeOnCompleted",
            Blob(0x20, 0x01, 0x01, 0x12, 0x09)),
            "UnsafeOnCompleted");
        Assert.Equal("il2cpp::runtime::icall_async_builder_await_unsupported", resolved.CppName);
        Assert.Equal(1, resolved.ParamCount);
    }

    // non-generic AsyncTaskMethodBuilder.SetResult() -> void
    [Fact]
    public void Resolve_AsyncTaskMethodBuilder_SetResult_MapsToSetResult()
    {
        var resolved = ResolveMember(Synthesize("System.Runtime.CompilerServices", "AsyncTaskMethodBuilder", "SetResult",
            Blob(0x20, 0x00, 0x01)),
            "SetResult");
        Assert.Equal("il2cpp::runtime::icall_async_builder_set_result", resolved.CppName);
        Assert.True(resolved.IsInstance);
        Assert.Equal(0, resolved.ParamCount);
    }

    // non-generic AsyncTaskMethodBuilder.AwaitOnCompleted<TAwaiter,TStateMachine> -> loud icall
    [Fact]
    public void Resolve_AsyncTaskMethodBuilder_AwaitOnCompleted_MapsToAwaitUnsupported()
    {
        var resolved = ResolveMember(Synthesize("System.Runtime.CompilerServices", "AsyncTaskMethodBuilder", "AwaitOnCompleted",
            Blob(0x20, 0x02, 0x01, 0x13, 0x00, 0x13, 0x01)),
            "AwaitOnCompleted");
        Assert.Equal("il2cpp::runtime::icall_async_builder_await_unsupported", resolved.CppName);
        Assert.Equal(2, resolved.ParamCount);
    }

    // generic AsyncTaskMethodBuilder<T>.AwaitOnCompleted<TAwaiter,TStateMachine> -> loud icall
    [Fact]
    public void Resolve_AsyncTaskMethodBuilderGeneric_AwaitOnCompleted_MapsToAwaitUnsupported()
    {
        var resolved = ResolveMember(Synthesize("System.Runtime.CompilerServices", "AsyncTaskMethodBuilder`1", "AwaitOnCompleted",
            Blob(0x20, 0x02, 0x01, 0x13, 0x00, 0x13, 0x01)),
            "AwaitOnCompleted");
        Assert.Equal("il2cpp::runtime::icall_async_builder_await_unsupported", resolved.CppName);
        Assert.Equal(2, resolved.ParamCount);
    }

    //--------------------------------------------------------------------------
    // ConfiguredTaskAwaitable / ConfiguredTaskAwaitable`1 (batch 167)
    //--------------------------------------------------------------------------
    [Fact]
    public void Resolve_ConfiguredTaskAwaitable_GetAwaiter_MapsToTaskAwaiter()
    {
        var resolved = ResolveMember(Synthesize("System.Runtime.CompilerServices", "ConfiguredTaskAwaitable", "GetAwaiter",
            Blob(0x20, 0x00, 0x01)),
            "GetAwaiter");
        Assert.Equal("il2cpp::runtime::icall_task_get_awaiter", resolved.CppName);
        Assert.Equal("System.Runtime.CompilerServices.ConfiguredTaskAwaiter", resolved.ReturnTypeName);
    }

    [Fact]
    public void Resolve_ConfiguredTaskAwaitable_GetResult_MapsToTaskGetResult()
    {
        var resolved = ResolveMember(Synthesize("System.Runtime.CompilerServices", "ConfiguredTaskAwaitable", "GetResult",
            Blob(0x20, 0x00, 0x01)),
            "GetResult");
        Assert.Equal("il2cpp::runtime::icall_task_get_result", resolved.CppName);
        Assert.Equal(0, resolved.ParamCount);
    }

    [Fact]
    public void Resolve_ConfiguredTaskAwaitable_GetIsCompleted_MapsToTaskGetIsCompleted()
    {
        var resolved = ResolveMember(Synthesize("System.Runtime.CompilerServices", "ConfiguredTaskAwaitable", "get_IsCompleted",
            Blob(0x20, 0x00, 0x01)),
            "get_IsCompleted");
        Assert.Equal("il2cpp::runtime::icall_task_get_is_completed", resolved.CppName);
        Assert.Equal(0, resolved.ParamCount);
    }

    [Fact]
    public void Resolve_ConfiguredTaskAwaitable_OnCompleted_MapsToAwaitUnsupported()
    {
        var resolved = ResolveMember(Synthesize("System.Runtime.CompilerServices", "ConfiguredTaskAwaitable", "OnCompleted",
            Blob(0x20, 0x01, 0x01, 0x12, 0x09)),
            "OnCompleted");
        Assert.Equal("il2cpp::runtime::icall_async_builder_await_unsupported", resolved.CppName);
        Assert.Equal(1, resolved.ParamCount);
    }

    //--------------------------------------------------------------------------
    // YieldAwaitable / YieldAwaitableAwaiter (batch 167) -- LOUD unsupported
    //--------------------------------------------------------------------------
    [Fact]
    public void Resolve_YieldAwaitable_GetAwaiter_MapsToAwaitUnsupported()
    {
        var resolved = ResolveMember(Synthesize("System.Runtime.CompilerServices", "YieldAwaitable", "GetAwaiter",
            Blob(0x20, 0x00, 0x01)),
            "GetAwaiter");
        Assert.Equal("il2cpp::runtime::icall_async_builder_await_unsupported", resolved.CppName);
        Assert.Equal("System.Runtime.CompilerServices.YieldAwaitableAwaiter", resolved.ReturnTypeName);
    }

    [Fact]
    public void Resolve_YieldAwaitableAwaiter_GetResult_MapsToAwaitUnsupported()
    {
        var resolved = ResolveMember(Synthesize("System.Runtime.CompilerServices", "YieldAwaitableAwaiter", "GetResult",
            Blob(0x20, 0x00, 0x01)),
            "GetResult");
        Assert.Equal("il2cpp::runtime::icall_async_builder_await_unsupported", resolved.CppName);
        Assert.Equal(0, resolved.ParamCount);
    }

    [Fact]
    public void Resolve_YieldAwaitableAwaiter_GetIsCompleted_MapsToAwaitUnsupported()
    {
        var resolved = ResolveMember(Synthesize("System.Runtime.CompilerServices", "YieldAwaitableAwaiter", "get_IsCompleted",
            Blob(0x20, 0x00, 0x01)),
            "get_IsCompleted");
        Assert.Equal("il2cpp::runtime::icall_async_builder_await_unsupported", resolved.CppName);
        Assert.Equal(0, resolved.ParamCount);
    }

    [Fact]
    public void Resolve_YieldAwaitableAwaiter_OnCompleted_MapsToAwaitUnsupported()
    {
        var resolved = ResolveMember(Synthesize("System.Runtime.CompilerServices", "YieldAwaitableAwaiter", "OnCompleted",
            Blob(0x20, 0x01, 0x01, 0x12, 0x09)),
            "OnCompleted");
        Assert.Equal("il2cpp::runtime::icall_async_builder_await_unsupported", resolved.CppName);
        Assert.Equal(1, resolved.ParamCount);
    }

    private static ResolvedMethod ResolveMember(MemoryStream pe, string memberName)
    {
        using var reader = new PEReader(pe);
        var md = reader.GetMetadataReader();
        var handle = md.MemberReferences.Single(h => md.GetString(md.GetMemberReference(h).Name) == memberName);
        return MethodRefResolver.Resolve(md, MetadataTokens.GetToken(handle), Array.Empty<TypeDef>(),
            null, false, null, null);
    }

    private static byte[] Blob(params byte[] bytes) => bytes;

    private static MemoryStream Synthesize(string ns, string typeName, string memberName, byte[] signature)
    {
        var mdb = new MetadataBuilder();
        mdb.AddModule(0, mdb.GetOrAddString("synthetic.dll"), mdb.GetOrAddGuid(Guid.NewGuid()),
            default(GuidHandle), default(GuidHandle));
        var asmRef = mdb.AddAssemblyReference(mdb.GetOrAddString("mscorlib"),
            new Version(4, 0, 0, 0), default(StringHandle), default(BlobHandle), 0, default(BlobHandle));
        // Owner first (row 1); `Action` second (row 2) for CLASS(0x12) params.
        var typeRef = mdb.AddTypeReference(asmRef, mdb.GetOrAddString(ns), mdb.GetOrAddString(typeName));
        var actionRef = mdb.AddTypeReference(asmRef, mdb.GetOrAddString("System"), mdb.GetOrAddString("Action`1"));
        mdb.AddMemberReference(typeRef, mdb.GetOrAddString(memberName), mdb.GetOrAddBlob(signature));
        var root = new MetadataRootBuilder(mdb, "v4.0.30319");
        var peBuilder = new ManagedPEBuilder(new PEHeaderBuilder(
                machine: Machine.I386,
                imageCharacteristics: Characteristics.ExecutableImage | Characteristics.Dll),
            root, new BlobBuilder());
        var blob = new BlobBuilder();
        peBuilder.Serialize(blob);
        return new MemoryStream(blob.ToArray());
    }
}
