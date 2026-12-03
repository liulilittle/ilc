using System;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Il2Cpp.Transpiler.Emit;
using Il2Cpp.Transpiler.Model;
using Xunit;

// 轮 208: 异常 ctor 「附加操作数」族 -- message(+inner) 之外还携带一个本模型
// 无字段的值参/数组参。15 行，9 个 owner：
//   NotFiniteNumberException      (double) / (string,double) / (string,double,inner)
//   OperationCanceledException    (CT) / (string,CT) / (string,inner,CT)
//   AbandonedMutexException       (int,WaitHandle) / (string,int,WaitHandle)
//                                 / (string,inner,int,WaitHandle)
//   ReflectionTypeLoadException   (Type[],Exception[]) / (Type[],Exception[],string)
//   TargetInvocationException     (Exception)
//   TaskSchedulerException        (Exception)
//   DecoderFallbackException      (string,byte[],int)
//   HostProtectionException       (string,HPR,HPR)
//
// net48 语义依据 (reference/netcore .../System.Private.CoreLib):
//   NotFiniteNumber(double)                  : HResult=COR_E_NOTFINITENUMBER; _offendingNumber
//   NotFiniteNumber(string,double)           : base(message); _offendingNumber
//   NotFiniteNumber(string,double,inner)     : base(message, inner)
//   OperationCanceled(CT)                    : this(); CancellationToken=token
//   OperationCanceled(string,CT)             : this(message)
//   OperationCanceled(string,inner,CT)       : this(message,inner)
//   AbandonedMutex(int,WaitHandle)           : base(default); SetupException(location,handle)
//   AbandonedMutex(string,int,WaitHandle)    : base(message ?? default); SetupException
//   AbandonedMutex(string,inner,int,WH)      : base(message ?? default, inner); SetupException
//   ReflectionTypeLoad(Type[],Exception[])   : this(types, exceptions, null)
//   ReflectionTypeLoad(Type[],Exception[],s) : base(message); Types/LoaderExceptions
//   TargetInvocation(Exception inner)        : base(default, inner); HResult=COR_E_TARGETINVOCATION
//   TaskScheduler(Exception inner)           : base(default, inner)
//   DecoderFallback(string,byte[],int)       : base(message); BytesUnknown/Index
//   HostProtection(string,HPR,HPR)           : base(message)
//
// 本模型不携带 _offendingNumber/CancellationToken/Mutex/MutexIndex/Types/
// LoaderExceptions/BytesUnknown/Index/DemandedResources/ProtectedResources
// （已声明偏离），保留 Message + InnerException；统一映射到既有入口
// il2cpp::runtime::icall_exception_ctor_message_inner（槽 self/message/inner）。
//
// 测试分两半：
//   (a) TryExceptionExtraArgCtorShape 直测 -- 用与真实 mscorlib 一致的解码文本
//       （MethodSignatureCoder 编码：VALUETYPE -> "V:{FullName}"，SZARRAY 元素
//       为基本类型时保留其码，故 byte[] -> "r:u1[]"）；
//   (b) BclResolve 端到端 -- 合成 PE 只带必要的 TypeRef 行，验证臂的接线与
//       ArgOrder（槽位语义）。
public class MethodMapTestsExceptionExtraArg208
{
    private const string Entry = "il2cpp::runtime::icall_exception_ctor_message_inner";

    // ---------- (a) helper 直测：判定 + 槽位 ----------

    [Theory]
    [InlineData("System.NotFiniteNumberException", "d", -1, -1)]
    [InlineData("System.NotFiniteNumberException", "r:System.String,d", 0, -1)]
    [InlineData("System.NotFiniteNumberException", "r:System.String,d,r:System.Exception", 0, 2)]
    [InlineData("System.OperationCanceledException", "V:System.Threading.CancellationToken", -1, -1)]
    [InlineData("System.OperationCanceledException", "r:System.String,V:System.Threading.CancellationToken", 0, -1)]
    [InlineData("System.OperationCanceledException",
        "r:System.String,r:System.Exception,V:System.Threading.CancellationToken", 0, 1)]
    [InlineData("System.Threading.AbandonedMutexException", "i,r:System.Threading.WaitHandle", -1, -1)]
    [InlineData("System.Threading.AbandonedMutexException",
        "r:System.String,i,r:System.Threading.WaitHandle", 0, -1)]
    [InlineData("System.Threading.AbandonedMutexException",
        "r:System.String,r:System.Exception,i,r:System.Threading.WaitHandle", 0, 1)]
    [InlineData("System.Reflection.ReflectionTypeLoadException",
        "r:System.Type[],r:System.Exception[]", -1, -1)]
    [InlineData("System.Reflection.ReflectionTypeLoadException",
        "r:System.Type[],r:System.Exception[],r:System.String", 2, -1)]
    [InlineData("System.Reflection.TargetInvocationException", "r:System.Exception", -1, 0)]
    [InlineData("System.Threading.Tasks.TaskSchedulerException", "r:System.Exception", -1, 0)]
    [InlineData("System.Text.DecoderFallbackException", "r:System.String,r:u1[],i", 0, -1)]
    [InlineData("System.Security.HostProtectionException",
        "r:System.String,V:System.Security.Permissions.HostProtectionResource," +
        "V:System.Security.Permissions.HostProtectionResource", 0, -1)]
    public void Shape_HitsWithExpectedSlots(string owner, string paramTypes, int msgArg, int innerArg)
    {
        Assert.True(MethodRefResolver.TryExceptionExtraArgCtorShape(owner, paramTypes,
            out var m, out var i));
        Assert.Equal(msgArg, m);
        Assert.Equal(innerArg, i);
    }

    [Theory]
    [InlineData("System.NotFiniteNumberException", "")]
    [InlineData("System.NotFiniteNumberException", "r:System.String")]
    [InlineData("System.NotFiniteNumberException", "r:System.String,r:System.Exception")]
    [InlineData("System.OperationCanceledException", "r:System.String")]
    [InlineData("System.Threading.AbandonedMutexException", "r:System.String")]
    [InlineData("System.IO.IOException", "d")]
    [InlineData("System.IO.FileNotFoundException", "r:System.String,d")]
    [InlineData("System.Text.BinaryReader", "r:System.String,d")]
    public void Shape_RejectsNonFamilyForms(string owner, string paramTypes)
    {
        Assert.False(MethodRefResolver.TryExceptionExtraArgCtorShape(owner, paramTypes,
            out _, out _));
    }

    // ---------- (b) BclResolve 端到端：映射接线 + ArgOrder ----------

    [Fact]
    public void Resolve_NotFiniteNumber_StringDouble_MapsToMessageInnerEntry()
    {
        // 合成 PE 只需 string + double 两个参（无 CLASS 参），解码文本稳定。
        var r = Bcl("System.NotFiniteNumberException", Sig(2, 0x0E, 0x0D));
        Assert.Equal(Entry, r.CppName);
        Assert.Equal(2, r.ParamCount);
        Assert.Equal(new[] { "", "s", "" }, r.ParamTypeNames);
        Assert.Equal(new[] { 0, 1, -1 }, r.ArgOrder);
    }

    [Fact]
    public void Resolve_TargetInvocation_Exception_MapsToMessageInnerEntry()
    {
        // (Exception): TypeRef #1 = System.Exception；inner 收 IL[0]，message 无源。
        var r = Bcl("System.Reflection.TargetInvocationException", Sig(1, 0x12, 0x05));
        Assert.Equal(Entry, r.CppName);
        Assert.Equal(new[] { 0, -1, 1 }, r.ArgOrder);
    }

    [Fact]
    public void Resolve_TaskScheduler_Exception_MapsToMessageInnerEntry()
    {
        var r = Bcl("System.Threading.Tasks.TaskSchedulerException", Sig(1, 0x12, 0x05));
        Assert.Equal(Entry, r.CppName);
        Assert.Equal(new[] { 0, -1, 1 }, r.ArgOrder);
    }

    // 反证: (string,string) 形状不得被本臂捕获 (轮206 second-arg 已收)。
    [Fact]
    public void Resolve_TwoStringCtor_KeepsSecondArgArm()
    {
        var r = Bcl("System.IO.FileNotFoundException", Sig(2, 0x0E, 0x0E));
        Assert.Equal("il2cpp::runtime::icall_exception_ctor_second_arg", r.CppName);
    }

    // 反证: (string, Exception) 保持既有 message_inner 臂（同一入口，回归保护）。
    [Fact]
    public void Resolve_StringInnerCtor_KeepsMessageInnerArm()
    {
        var r = Bcl("System.IO.IOException", Sig(2, 0x0E, 0x12, 0x05));
        Assert.Equal(Entry, r.CppName);
    }

    // 反证: 非异常 owner 同签名不得捕获。
    [Fact]
    public void Resolve_NonExceptionOwner_SameShape_IsNotCaptured()
    {
        using var pe = new PEReader(Synthesize(Sig(2, 0x0E, 0x0D), "System.IO", "BinaryReader"));
        var md = pe.GetMetadataReader();
        var handle = md.MemberReferences.Single(h => md.GetString(md.GetMemberReference(h).Name) == ".ctor");
        var r = MethodRefResolver.Resolve(md, MetadataTokens.GetToken(handle), Array.Empty<TypeDef>())!;
        Assert.NotEqual(Entry, r.CppName);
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
        // The CLASS-parameter TypeRef (System.Exception) must exist BEFORE the
        // owner row, so its coded index is (row 1 << 2) | tag 1 == 0x05.
        _ = mdb.AddTypeReference(asmRef, mdb.GetOrAddString("System"), mdb.GetOrAddString("Exception"));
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
