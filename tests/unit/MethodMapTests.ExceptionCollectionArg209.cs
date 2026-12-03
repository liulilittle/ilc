using System;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Il2Cpp.Transpiler.Emit;
using Il2Cpp.Transpiler.Model;
using Xunit;

// 轮 209: AggregateException 集合参 ctor 族 + SecurityException(string,Type,string)。
//
// net48 语义依据 (reference/netcore .../System.Private.CoreLib):
//   AggregateException(IEnumerable<Exception> innerExceptions)
//       : this(defaultMessage, innerExceptions ?? throw new ANE(...))
//   AggregateException(params Exception[] innerExceptions)
//       : this(defaultMessage, innerExceptions ?? throw new ANE(...))
//   AggregateException(string message, IEnumerable<Exception> innerExceptions)
//       : this(message, new List<Exception>(...).ToArray(), cloneExceptions: false)
//   AggregateException(string message, params Exception[] innerExceptions)
//       : this(message, ..., cloneExceptions: true)
//   private AggregateException(string message, Exception[] innerExceptions, bool clone)
//       : base(message ?? defaultMessage, innerExceptions.Length > 0 ? innerExceptions[0] : null)
//       { _innerExceptions = ... }
//   SecurityException(string message, Type type, string state)
//       : base(message ?? SR.Arg_SecurityException)   // PermissionType = type
//
// 本模型无 _innerExceptions / InnerExceptions 只读集合 / PermissionType 字段，
// 且 runtime 侧表不枚举 IEnumerable（已声明偏离）：集合参与 Type/state 全部
// 丢弃，仅保留 Message（+ AggregateException 的默认文本）。
public class MethodMapTestsExceptionCollectionArg209
{
    private const string Entry = "il2cpp::runtime::icall_exception_ctor_message_inner";

    [Theory]
    [InlineData("System.AggregateException",
        "r:System.Collections.Generic.IEnumerable`1<r:System.Exception>", -1)]
    [InlineData("System.AggregateException", "r:System.Exception[]", -1)]
    [InlineData("System.AggregateException",
        "r:System.String,r:System.Collections.Generic.IEnumerable`1<r:System.Exception>", 0)]
    [InlineData("System.AggregateException", "r:System.String,r:System.Exception[]", 0)]
    [InlineData("System.Security.SecurityException",
        "r:System.String,r:System.Type,r:System.String", 0)]
    public void Shape_HitsWithMessageSlot(string owner, string paramTypes, int msgArg)
    {
        Assert.True(MethodRefResolver.TryExceptionCollectionArgCtorShape(owner, paramTypes,
            out var m, out var i));
        Assert.Equal(msgArg, m);
        Assert.Equal(-1, i);
    }

    [Theory]
    [InlineData("System.AggregateException", "")]
    [InlineData("System.AggregateException", "r:System.String")]
    [InlineData("System.AggregateException", "r:System.String,r:System.Exception")]
    [InlineData("System.AggregateException", "d")]
    [InlineData("System.Security.SecurityException", "r:System.String")]
    [InlineData("System.Security.SecurityException", "r:System.String,r:System.Exception")]
    [InlineData("System.Security.SecurityException", "r:System.String,r:System.Type")]
    [InlineData("System.Security.SecurityException", "d")]
    [InlineData("System.IO.IOException", "r:System.Exception[]")]
    [InlineData("System.IO.FileNotFoundException", "r:System.String,r:System.Exception[]")]
    [InlineData("System.Text.BinaryReader", "r:System.String,r:System.Exception[]")]
    public void Shape_RejectsNonFamilyForms(string owner, string paramTypes)
    {
        Assert.False(MethodRefResolver.TryExceptionCollectionArgCtorShape(owner, paramTypes,
            out _, out _));
    }

    [Fact]
    public void Resolve_AggregateException_ExceptionArray_MapsToMessageInnerEntry()
    {
        // SZARRAY 元素为 CLASS System.Exception（TypeRef #1，coded 0x05）-> "r:System.Exception[]"。
        var r = Bcl("System.AggregateException", Sig(1, 0x1D, 0x12, 0x05));
        Assert.Equal(Entry, r.CppName);
        Assert.Equal(2, r.ParamCount);
        Assert.Equal(new[] { "", "s", "" }, r.ParamTypeNames);
        Assert.Equal(new[] { 0, -1, -1 }, r.ArgOrder);
    }

    [Fact]
    public void Resolve_AggregateException_StringExceptionArray_MapsToMessageInnerEntry()
    {
        var r = Bcl("System.AggregateException", Sig(2, 0x0E, 0x1D, 0x12, 0x05));
        Assert.Equal(Entry, r.CppName);
        Assert.Equal(new[] { 0, 1, -1 }, r.ArgOrder);
    }

    // 反证: (string,string[,inner]) 仍走轮206 second-arg；(string,Exception) 仍走 message_inner。
    [Fact]
    public void Resolve_TwoStringCtor_KeepsSecondArgArm()
    {
        var r = Bcl("System.IO.FileNotFoundException", Sig(2, 0x0E, 0x0E));
        Assert.Equal("il2cpp::runtime::icall_exception_ctor_second_arg", r.CppName);
    }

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
        using var pe = new PEReader(Synthesize(Sig(2, 0x0E, 0x1D, 0x0E), "System.IO", "BinaryReader"));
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
