using System;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Il2Cpp.Transpiler.Emit;
using Il2Cpp.Transpiler.Model;
using Xunit;

// 轮 210: Mutex / EventWaitHandle 具名构造族 + TaskCanceledException(Task)。
//
// net48 语义依据 (reference/netcore .../System.Private.CoreLib):
//   Mutex(bool initiallyOwned)                       : CreateMutexCore(initiallyOwned)
//   Mutex(bool initiallyOwned, string name)          : CreateMutexCore(initiallyOwned, name, out _)
//   Mutex(bool initiallyOwned, string name, out bool createdNew)
//   Mutex(bool initiallyOwned, string name, out bool createdNew, MutexSecurity)
//   EventWaitHandle(bool initialState, EventResetMode mode, string name)
//   EventWaitHandle(bool, EventResetMode, string, out bool createdNew)
//   EventWaitHandle(bool, EventResetMode, string, out bool, EventWaitHandleSecurity)
//   TaskCanceledException(Task task)
//       : base(defaultMessage, task != null ? task.CancellationToken : CancellationToken.None)
//
// 本 runtime（waithandle.cpp）无命名句柄注册表：name/security 丢弃，createdNew 恒 true
// （新建语义），initiallyOwned 生效（Mutex 立即获取）。Task 对象模型缺失 -> Task
// 参丢弃，message 取默认文本。均为已声明偏离。
public class MethodMapTestsWaitHandleNamed210
{
    private const string MutexEntry = "il2cpp::runtime::icall_waithandle_mutex_ctor_ex";
    private const string EventEntry = "il2cpp::runtime::icall_waithandle_event_ctor";
    private const string ExcEntry = "il2cpp::runtime::icall_exception_ctor_message_inner";

    [Theory]
    [InlineData("b")]
    [InlineData("b,r:System.String")]
    [InlineData("b,r:System.String,b")]
    [InlineData("b,r:System.String,b,r:System.Security.AccessControl.MutexSecurity")]
    public void Mutex_NamedShapes_Hit(string paramTypes)
    {
        Assert.True(MethodRefResolver.TryWaitHandleNamedCtorShape(
            "System.Threading.Mutex", paramTypes, out var kind, out _, out _));
        Assert.Equal(0, kind);
    }

    [Theory]
    [InlineData("b,V:System.Threading.EventResetMode,r:System.String")]
    [InlineData("b,V:System.Threading.EventResetMode,r:System.String,b")]
    [InlineData("b,V:System.Threading.EventResetMode,r:System.String,b,r:System.Security.AccessControl.EventWaitHandleSecurity")]
    public void EventWaitHandle_NamedShapes_Hit(string paramTypes)
    {
        Assert.True(MethodRefResolver.TryWaitHandleNamedCtorShape(
            "System.Threading.EventWaitHandle", paramTypes, out var kind, out _, out _));
        Assert.Equal(1, kind);
    }

    [Theory]
    [InlineData("System.Threading.Mutex", "")]
    [InlineData("System.Threading.Mutex", "r:System.String")]
    [InlineData("System.Threading.Mutex", "b,r:System.String,b,i")]
    [InlineData("System.Threading.Mutex", "b,V:System.Threading.EventResetMode,r:System.String")]
    [InlineData("System.Threading.EventWaitHandle", "b")]
    [InlineData("System.Threading.EventWaitHandle", "b,V:System.Threading.EventResetMode")]
    [InlineData("System.Threading.EventWaitHandle", "b,r:System.String")]
    [InlineData("System.Threading.Semaphore", "i,i")]
    [InlineData("System.Threading.AutoResetEvent", "b,r:System.String")]
    public void NamedShapes_RejectNonFamily(string owner, string paramTypes)
    {
        Assert.False(MethodRefResolver.TryWaitHandleNamedCtorShape(
            owner, paramTypes, out _, out _, out _));
    }

    // ---------- BclResolve 端到端 ----------

    [Fact]
    public void Resolve_Mutex_Bool_MapsToMutexExEntry()
    {
        var r = Bcl("System.Threading.Mutex", Sig(1, 0x02));
        Assert.Equal(MutexEntry, r.CppName);
        Assert.Equal(2, r.ParamCount);
        Assert.Equal(new[] { "", "b" }, r.ParamTypeNames);
    }

    [Fact]
    public void Resolve_EventWaitHandle_BoolModeString_MapsToEventExEntry()
    {
        var r = Bcl("System.Threading.EventWaitHandle", Sig(3, 0x02, 0x11, 0x05, 0x0E));
        Assert.Equal(EventEntry, r.CppName);
        Assert.Equal(2, r.ParamCount);
        Assert.Equal(new[] { "", "b", "i" }, r.ParamTypeNames);
    }

    // 反证: 既有 (bool, EventResetMode) 与 Mutex() 形状不得被新臂改写。
    [Fact]
    public void Resolve_EventWaitHandle_UnnamedShape_KeepsExistingArm()
    {
        var r = Bcl("System.Threading.EventWaitHandle", Sig(2, 0x02, 0x11, 0x05));
        Assert.Equal("il2cpp::runtime::icall_waithandle_event_ctor", r.CppName);
    }

    [Fact]
    public void Resolve_Mutex_Parameterless_KeepsExistingArm()
    {
        var r = Bcl("System.Threading.Mutex", Sig(0));
        Assert.Equal("il2cpp::runtime::icall_waithandle_mutex_ctor", r.CppName);
    }

    // TaskCanceledException(Task): 单参 CLASS Task -> message/inner 槽均无源。
    [Fact]
    public void Resolve_TaskCanceledException_Task_MapsToMessageInnerEntry()
    {
        Assert.True(MethodRefResolver.TryExceptionExtraArgCtorShape(
            "System.Threading.Tasks.TaskCanceledException",
            "r:System.Threading.Tasks.Task", out var m, out var i));
        Assert.Equal(-1, m);
        Assert.Equal(-1, i);
    }

    private static ResolvedMethod Bcl(string owner, byte[] signature)
    {
        var ns = owner.Substring(0, owner.LastIndexOf('.'));
        var typeName = owner.Substring(owner.LastIndexOf('.') + 1);
        using var pe = new PEReader(Synthesize(signature, ns, typeName));
        var md = pe.GetMetadataReader();
        var handle = md.MemberReferences.Single(h => md.GetString(md.GetMemberReference(h).Name) == ".ctor");
        return MethodRefResolver.BclResolve(md, owner, ".ctor",
            md.GetMemberReference(handle).Signature, null, null, false, null, null)!;
    }

    private static byte[] Sig(int count, params byte[] ps)
    {
        var bytes = new byte[3 + ps.Length];
        bytes[0] = 0x20;   // DEFAULT|HAS_THIS
        bytes[1] = (byte)count;
        bytes[2] = 0x01;   // VOID
        Array.Copy(ps, 0, bytes, 3, ps.Length);
        return bytes;
    }

    private static MemoryStream Synthesize(byte[] signature, string? ns = null, string? typeName = null)
    {
        var mdb = new MetadataBuilder();
        mdb.AddModule(0, mdb.GetOrAddString("synthetic.dll"), mdb.GetOrAddGuid(Guid.NewGuid()),
            default(GuidHandle), default(GuidHandle));
        var asmRef = mdb.AddAssemblyReference(mdb.GetOrAddString("mscorlib"),
            new Version(4, 0, 0, 0), default(StringHandle), default(BlobHandle), 0, default(BlobHandle));
        _ = mdb.AddTypeReference(asmRef, mdb.GetOrAddString("System"), mdb.GetOrAddString("Exception"));
        _ = mdb.AddTypeReference(asmRef, mdb.GetOrAddString("System.Threading"),
            mdb.GetOrAddString("EventResetMode"));
        var typeRef = mdb.AddTypeReference(asmRef,
            mdb.GetOrAddString(ns ?? "System"),
            mdb.GetOrAddString(typeName ?? "Exception"));
        mdb.AddMemberReference(typeRef, mdb.GetOrAddString(".ctor"), mdb.GetOrAddBlob(signature));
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
