using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Il2Cpp.Transpiler.Emit;
using Il2Cpp.Transpiler.Model;
using Xunit;

// 轮 214: ValueTuple`N CompareTo 缺口 + probe generic-owner closed-name 重试。
//
// 依据 (.opencode/tmp/sigdump, mscorlib v4.0.30319 实测 blob):
//   ValueTuple`1 .ctor            2001011300              (ret void, ps=[VAR0])
//   ValueTuple`1 Equals(object)   2001021C                 (ret bool, ps=[CLASS object])
//   ValueTuple`1 Equals(VT`1<>)   200102151181A8011300     (ret bool, ps=[GENERICINST VT`1<VAR0>])
//   ValueTuple`1 CompareTo        200108151181A8011300     (ret int32, ps=[GENERICINST VT`1<VAR0>])
//   ValueTuple`1 GetHashCode      200008                   (ret int32)
//   ValueTuple`1 ToString         20000E                   (ret string)
// 关键: csc 生成的 callvirt parent 是 TypeSpecification(ValueTuple`1<int>),
// 结构成员名({T}_CompareTo 等)只在 TypeSpec 里; probe 遍历 MethodDefinition
// (parent=TypeDef) 时 owner 级 dispatch 收不到实例名 -> 恒 unmapped。
public class MethodMapTestsResidual214
{
    private const string Vt1Int = "System.ValueTuple`1_int";

    [Fact]
    public void Resolve_ValueTupleCompareTo_MapsToStructHelper()
    {
        // parent = TypeSpec ValueTuple`1<int>: [15 12 05 01 08]
        using var pe = new PEReader(SynthesizeValueTuple(
            "CompareTo",
            new byte[] { 0x20, 0x01, 0x08, 0x15, 0x12, 0x05, 0x01, 0x13, 0x00 }));
        var md = pe.GetMetadataReader();
        var handle = md.MemberReferences.Single(h => md.GetString(md.GetMemberReference(h).Name) == "CompareTo");

        var r = MethodRefResolver.Resolve(md, MetadataTokens.GetToken(handle), Array.Empty<TypeDef>(),
            receiverType: Vt1Int, receiverIsAddress: false, arg0Type: null, arg1Type: null);

        Assert.NotNull(r);
        Assert.Equal(ValueTupleSupport.CompareToFn(Vt1Int), r.CppName);
        Assert.True(r.IsInstance);
        Assert.False(r.ReturnsRef);
        Assert.Equal(new[] { "tupref", "tupref" }, r.ParamTypeNames);
    }

    //----------------------------------------------------------------------
    // 既有三个成员臂(ToString/GetHashCode/.ctor)在同一 TypeSpec 路径下仍须解析
    // -- 防止本轮 CompareTo 改动破坏同族臂。
    //----------------------------------------------------------------------
    [Fact]
    public void Resolve_ValueTupleClosedInstance_OtherMembersStillResolve()
    {
        using var pe = new PEReader(SynthesizeValueTuple("ToString", new byte[] { 0x20, 0x00, 0x0E }));
        var md = pe.GetMetadataReader();
        var h1 = md.MemberReferences.Single(h => md.GetString(md.GetMemberReference(h).Name) == "ToString");
        var ts = MethodRefResolver.Resolve(md, MetadataTokens.GetToken(h1), Array.Empty<TypeDef>(),
            Vt1Int, false, null, null);
        Assert.Equal(ValueTupleSupport.ToStringFn(Vt1Int), ts.CppName);

        using var pe2 = new PEReader(SynthesizeValueTuple(".ctor", new byte[] { 0x20, 0x01, 0x01, 0x13, 0x00 }));
        var md2 = pe2.GetMetadataReader();
        var h2 = md2.MemberReferences.Single(h => md2.GetString(md2.GetMemberReference(h).Name) == ".ctor");
        var ctor = MethodRefResolver.Resolve(md2, MetadataTokens.GetToken(h2), Array.Empty<TypeDef>(),
            Vt1Int, false, null, null);
        Assert.Equal(ValueTupleSupport.StructName(Vt1Int) + "_ctor", ctor.CppName);
        Assert.Equal(1, ctor.ParamCount);
    }

    //----------------------------------------------------------------------
    // EqualityComparer`1<T>.GetHashCode(T) -- 真缺口: 域内只有 get_Default /
    // Equals, 无 GetHashCode 臂。net48 语义 = 元素自身的 GetHashCode
    // (int32 值本身 / long 低^高 / double HashDouble / string ordinal 内容哈希 /
    // object 引用身份), 由 il2cpp_value_semantics 的既有 icall 承担。
    //----------------------------------------------------------------------
    [Theory]
    [InlineData("int", "il2cpp::runtime::icall_int32_get_hash_code")]
    [InlineData("long", "il2cpp::runtime::icall_int64_get_hash_code")]
    [InlineData("double", "il2cpp::runtime::icall_double_get_hash_code")]
    public void Resolve_EqualityComparerGetHashCode_MapsToElementHash(string kind, string expected)
    {
        // instance int GetHashCode(!0): 20 01 08 13 00
        var r = BclComparer("System.Collections.Generic.EqualityComparer`1", "GetHashCode",
            new byte[] { 0x20, 0x01, 0x08, 0x13, 0x00 },
            receiverType: "System.Collections.Generic.EqualityComparer`1_" + kind);

        Assert.NotNull(r);
        Assert.Equal(expected, r.CppName);
        Assert.True(r.IsInstance);
        Assert.False(r.ReturnsRef);
    }

    private static ResolvedMethod? BclComparer(string owner, string name, byte[] signature,
        string? receiverType = null)
    {
        using var pe = new PEReader(SynthesizeComparer(owner, name, signature));
        var md = pe.GetMetadataReader();
        var handle = md.MemberReferences.Single(h => md.GetString(md.GetMemberReference(h).Name) == name);
        return MethodRefResolver.BclResolve(md, owner, name,
            md.GetMemberReference(handle).Signature, null, receiverType, false, null, null);
    }

    // EqualityComparer`1 / Comparer`1 的 owner 是 TypeSpec 形态的通用类型,
    // 这里用普通 TypeRef 合成(与 MethodMapTests.GenericComparer 同一构造)。
    private static MemoryStream SynthesizeComparer(string owner, string name, byte[] signature)
    {
        var ns = owner.Substring(0, owner.LastIndexOf('.'));
        var typeName = owner[(owner.LastIndexOf('.') + 1)..];
        var mdb = new MetadataBuilder();
        mdb.AddModule(0, mdb.GetOrAddString("synthetic.dll"), mdb.GetOrAddGuid(Guid.NewGuid()),
            default(GuidHandle), default(GuidHandle));
        var asmRef = mdb.AddAssemblyReference(mdb.GetOrAddString("mscorlib"),
            new Version(4, 0, 0, 0), default(StringHandle), default(BlobHandle), 0, default(BlobHandle));
        var typeRef = mdb.AddTypeReference(asmRef, mdb.GetOrAddString(ns), mdb.GetOrAddString(typeName));
        mdb.AddMemberReference(typeRef, mdb.GetOrAddString(name), mdb.GetOrAddBlob(signature));
        var root = new MetadataRootBuilder(mdb, "v4.0.30319");
        var peBuilder = new ManagedPEBuilder(new PEHeaderBuilder(
                machine: Machine.I386,
                imageCharacteristics: Characteristics.ExecutableImage | Characteristics.Dll),
            root, new BlobBuilder());
        var blob = new BlobBuilder();
        peBuilder.Serialize(blob);
        return new MemoryStream(blob.ToArray());
    }

    private static MemoryStream SynthesizeValueTuple(string name, byte[] signature)
    {
        var mdb = new MetadataBuilder();
        mdb.AddModule(0, mdb.GetOrAddString("synthetic.dll"), mdb.GetOrAddGuid(Guid.NewGuid()),
            default(GuidHandle), default(GuidHandle));
        var asmRef = mdb.AddAssemblyReference(mdb.GetOrAddString("mscorlib"),
            new Version(4, 0, 0, 0), default(StringHandle), default(BlobHandle), 0, default(BlobHandle));
        var typeRef = mdb.AddTypeReference(asmRef, mdb.GetOrAddString("System"),
            mdb.GetOrAddString("ValueTuple`1"));
        // GENERICINST CLASS(0x12) TypeRef(row1 -> 0x05) <int32(0x08)>
        var spec = mdb.AddTypeSpecification(mdb.GetOrAddBlob(new byte[] { 0x15, 0x12, 0x05, 0x01, 0x08 }));
        mdb.AddMemberReference(spec, mdb.GetOrAddString(name), mdb.GetOrAddBlob(signature));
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
