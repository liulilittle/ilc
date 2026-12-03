using System;
using System.IO;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Il2Cpp.Transpiler.Emit;
using Il2Cpp.Transpiler.Model;
using Xunit;

// 轮 218: ValueTuple/Tuple 的 Equals(object) 缺口。
//
// 实测 (mscorlib v4.0.30319 + 真实 csc/net48):
//   ValueTuple`N.Equals(object) blob = 20 01 02 1C   (ret bool, ps=[CLASS object])
//   ValueTuple`N.Equals(VT`N<..>)   = 20 01 02 15 11 <row> 13 00
//   Tuple`N  只有 Equals(object)（无强类型重载）
//   net48 语义: 值语义 —— Equals((object)otherTuple) 在元素相等时为 TRUE；
//              null / 异类型为 FALSE。
// 真实调用点 (csc): `v.Equals(o)` -> ldloca v; constrained. VT`N<..>;
//   callvirt instance bool System.Object::Equals(object)
//   —— parent 是 System.Object，实参槽是 object（Il2CppObject*）。
// 缺陷: MethodRefResolver 的 tuple TypeSpec 臂只判「强类型重载」，object 形状
//   break 落到 Object 域/生成名；StackFold 的 tuple 折叠对 args.Count==2 直接
//   复用 {T}_Equals(self, other)，而 helper 形参是 const struct& —— 与
//   Il2CppObject* 实参不匹配（C++ 编译失败），且 null/异类型语义错误。
public class TupleEqualsObjectTests
{
    private const string Vt2 = "System.ValueTuple`2_int_string";
    private const string T2 = "System.Tuple`2_int_string";

    //------------------------------------------------------------------
    // RED#1: object 形状的 MemberRef 解析到专用 object 重载（不是强类型 helper）。
    // 修复前: 落生成名/LOUD（SignatureArgIsSameTuple=false -> break）。
    //------------------------------------------------------------------
    [Fact]
    public void Resolve_ValueTupleEqualsObject_MapsToObjectOverload()
    {
        using var pe = new PEReader(Synthesize("System.ValueTuple`2", "Equals",
            new byte[] { 0x20, 0x01, 0x02, 0x1C }));
        var md = pe.GetMetadataReader();
        var h = md.MemberReferences.Single(x => md.GetString(md.GetMemberReference(x).Name) == "Equals");

        var r = MethodRefResolver.Resolve(md, MetadataTokens.GetToken(h), Array.Empty<TypeDef>(),
            receiverType: Vt2, receiverIsAddress: false, arg0Type: null, arg1Type: null);

        Assert.NotNull(r);
        Assert.Equal(ValueTupleSupport.EqualsObjectFn(Vt2), r.CppName);
        Assert.True(r.IsInstance);
        Assert.False(r.ReturnsRef);
        Assert.Equal(new[] { "tupref", "vtobj" }, r.ParamTypeNames);
    }

    //------------------------------------------------------------------
    // RED#2: Tuple`N 的 Equals(object)（唯一重载）同样映射。
    //------------------------------------------------------------------
    [Fact]
    public void Resolve_TupleEqualsObject_MapsToObjectOverload()
    {
        using var pe = new PEReader(Synthesize("System.Tuple`2", "Equals",
            new byte[] { 0x20, 0x01, 0x02, 0x1C }));
        var md = pe.GetMetadataReader();
        var h = md.MemberReferences.Single(x => md.GetString(md.GetMemberReference(x).Name) == "Equals");

        var r = MethodRefResolver.Resolve(md, MetadataTokens.GetToken(h), Array.Empty<TypeDef>(),
            receiverType: T2, receiverIsAddress: false, arg0Type: null, arg1Type: null);

        Assert.NotNull(r);
        Assert.Equal(ValueTupleSupport.EqualsObjectFn(T2), r.CppName);
        Assert.Equal(new[] { "tupref", "vtobj" }, r.ParamTypeNames);
    }

    //------------------------------------------------------------------
    // GREEN: 强类型重载仍走原 helper（不得被本轮改动回归）。
    //------------------------------------------------------------------
    [Fact]
    public void Resolve_ValueTupleEqualsStronglyTyped_KeepsStrongHelper()
    {
        // 20 01 02 15 11 <row> 13 00 : GENERICINST VALUETYPE ValueTuple`2<VAR0>
        using var pe = new PEReader(SynthesizeGenericArg("System.ValueTuple`2", "Equals"));
        var md = pe.GetMetadataReader();
        var h = md.MemberReferences.Single(x => md.GetString(md.GetMemberReference(x).Name) == "Equals");

        var r = MethodRefResolver.Resolve(md, MetadataTokens.GetToken(h), Array.Empty<TypeDef>(),
            receiverType: Vt2, receiverIsAddress: false, arg0Type: null, arg1Type: null);

        Assert.NotNull(r);
        Assert.Equal(ValueTupleSupport.EqualsFn(Vt2), r.CppName);
        Assert.Equal(new[] { "tupref", "tupref" }, r.ParamTypeNames);
    }

    private static MemoryStream Synthesize(string defType, string name, byte[] signature)
    {
        var mdb = new MetadataBuilder();
        mdb.AddModule(0, mdb.GetOrAddString("synthetic.dll"), mdb.GetOrAddGuid(Guid.NewGuid()),
            default(GuidHandle), default(GuidHandle));
        var asmRef = mdb.AddAssemblyReference(mdb.GetOrAddString("mscorlib"),
            new Version(4, 0, 0, 0), default(StringHandle), default(BlobHandle), 0, default(BlobHandle));
        var tr =         // TypeRef row1 = System.ValueTuple`2, row2 = System.Int32, row3 = System.String
        mdb.AddTypeReference(asmRef, mdb.GetOrAddString(""), mdb.GetOrAddString(defType));
        mdb.AddTypeReference(asmRef, mdb.GetOrAddString("System"), mdb.GetOrAddString("Int32"));
        mdb.AddTypeReference(asmRef, mdb.GetOrAddString("System"), mdb.GetOrAddString("String"));
        // GENERICINST CLASS(0x12) TypeRef(row1 -> 0x05) <int32, string>
        var spec = mdb.AddTypeSpecification(mdb.GetOrAddBlob(
            new byte[] { 0x15, 0x12, 0x05, 0x02, 0x08, 0x0E }));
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

    // parent = TypeSpec ValueTuple`2<VAR0,VAR1>; sig param = GENERICINST VALUETYPE
    // ValueTuple`2<VAR0,VAR1>: 20 01 02 15 11 05 02 13 00 13 01
    private static MemoryStream SynthesizeGenericArg(string defType, string name)
    {
        var mdb = new MetadataBuilder();
        mdb.AddModule(0, mdb.GetOrAddString("synthetic.dll"), mdb.GetOrAddGuid(Guid.NewGuid()),
            default(GuidHandle), default(GuidHandle));
        var asmRef = mdb.AddAssemblyReference(mdb.GetOrAddString("mscorlib"),
            new Version(4, 0, 0, 0), default(StringHandle), default(BlobHandle), 0, default(BlobHandle));
        // TypeRef row1 = System.ValueTuple`2, row2 = System.Int32, row3 = System.String
        mdb.AddTypeReference(asmRef, mdb.GetOrAddString(""), mdb.GetOrAddString(defType));
        mdb.AddTypeReference(asmRef, mdb.GetOrAddString("System"), mdb.GetOrAddString("Int32"));
        mdb.AddTypeReference(asmRef, mdb.GetOrAddString("System"), mdb.GetOrAddString("String"));
        // GENERICINST CLASS(0x12) TypeRef(row1 -> 0x05) <int32, string>
        var spec = mdb.AddTypeSpecification(mdb.GetOrAddBlob(
            new byte[] { 0x15, 0x12, 0x05, 0x02, 0x08, 0x0E }));
        var sig = mdb.GetOrAddBlob(new byte[] { 0x20, 0x01, 0x02, 0x15, 0x12, 0x05, 0x02, 0x08, 0x0E });
        mdb.AddMemberReference(spec, mdb.GetOrAddString(name), sig);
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
