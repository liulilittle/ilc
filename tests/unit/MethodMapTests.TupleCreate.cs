using System;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Il2Cpp.Transpiler.Emit;
using Il2Cpp.Transpiler.Model;
using Xunit;

// 轮 224: System.ValueTuple.Create<T1..TN> / System.Tuple.Create<T1..TN>
// (MethodSpec 形状，静态工厂，genArgs 来自 MethodSpec blob，count == arity)。
//
// 实测 (mscorlib v4.0.30319 + 真实 csc/net48):
//   ValueTuple.Create<T1,T2> blob = MethodSpec header 0x0A, arity 2,
//   然后跟每个元素的 TypeHandle。元素用 PRIMITIVE element type codes
//   (0x08=int32, 0x0E=string)，避免 GenericArgFullNames 必须读 TypeRef 行号。
//   ValueTuple.Create 返回 ValueTuple<T1,T2> BY VALUE，经 _New helper
//   (genlist/codegen: {T}_New(genArgs) -> ValueTuple<...>，resultKind "vt:...")。
//   Tuple.Create<T1,T2> 同理，前缀 "System.Tuple"。
public class MethodMapTestsTupleCreate
{
    private const string Vt2IntString = "System.ValueTuple`2_int_string";
    private const string T2IntString = "System.Tuple`2_int_string";

    //--------------------------------------------------------------------------
    // ValueTuple.Create<T1,T2> (MethodSpec, arity 2) -> ValueTuple_2_..._New
    //--------------------------------------------------------------------------
    [Fact]
    public void Resolve_ValueTuple_Create_IntString_MapsToNewHelper()
    {
        // genSig: 0x0A GENERICINST, arity 2, 0x08=int32, 0x0E=string
        var resolved = ResolveMethodSpec(SynthesizeGeneric("System", "ValueTuple", "Create",
            new byte[] { 0x20, 0x02, 0x02, 0x08, 0x0E },
            new byte[] { 0x0A, 0x02, 0x08, 0x0E }));

        Assert.Equal(ValueTupleSupport.StructName(Vt2IntString) + "_New", resolved.CppName);
        Assert.Equal(2, resolved.ParamCount);
        Assert.False(resolved.IsInstance);
        Assert.False(resolved.ReturnsRef);
        Assert.Equal("vt:" + Vt2IntString, resolved.ResultKind);
    }

    //--------------------------------------------------------------------------
    // ValueTuple.Create<T1..T8> (MethodSpec, arity 8) ->
    // ValueTuple_8_..._ValueTuple_1_int_New (第 8 个元素包裹在 ValueTuple`1 中)
    //--------------------------------------------------------------------------
    [Fact]
    public void Resolve_ValueTuple_Create_8Ints_MapsToNewHelper()
    {
        // genSig: 0x0A GENERICINST, arity 8, 8x 0x08=int32 (primitive元素不触及 TypeRef)
        var genSig = new byte[] { 0x0A, 0x08 };
        for (var i = 0; i < 8; i++) genSig = genSig.Concat(new byte[] { 0x08 }).ToArray();

        var memberSig = new byte[] { 0x20, 0x08, 0x02 };
        for (var i = 0; i < 8; i++) memberSig = memberSig.Concat(new byte[] { 0x08 }).ToArray();

        var resolved = ResolveMethodSpec(SynthesizeGeneric("System", "ValueTuple", "Create",
            memberSig, genSig));

        // arity 8 wraps the LAST element: ValueTuple`1_int
        var closed = "System.ValueTuple`8_int_int_int_int_int_int_int_System.ValueTuple`1_int";
        Assert.Equal(ValueTupleSupport.StructName(closed) + "_New", resolved.CppName);
        Assert.Equal(8, resolved.ParamCount);
        Assert.False(resolved.IsInstance);
        Assert.Equal("vt:" + closed, resolved.ResultKind);
    }

    //--------------------------------------------------------------------------
    // Tuple.Create<T1,T2> (MethodSpec, arity 2) -> Tuple_2_..._New
    //--------------------------------------------------------------------------
    [Fact]
    public void Resolve_Tuple_Create_IntString_MapsToNewHelper()
    {
        var resolved = ResolveMethodSpec(SynthesizeGeneric("System", "Tuple", "Create",
            new byte[] { 0x20, 0x02, 0x02, 0x08, 0x0E },
            new byte[] { 0x0A, 0x02, 0x08, 0x0E }));

        Assert.Equal(ValueTupleSupport.StructName(T2IntString) + "_New", resolved.CppName);
        Assert.Equal(2, resolved.ParamCount);
        Assert.False(resolved.IsInstance);
        Assert.Equal("vt:" + T2IntString, resolved.ResultKind);
    }

    //--------------------------------------------------------------------------
    // MethodSpec header not 0x0A -> LOUD (NotSupportedException)
    //--------------------------------------------------------------------------
    [Fact]
    public void Resolve_ValueTuple_Create_BadHeader_ThrowsLoud()
    {
        // 0x0B is not GENERICINST(0x0A)
        var ex = Assert.Throws<NotSupportedException>(() =>
            ResolveMethodSpec(SynthesizeGeneric("System", "ValueTuple", "Create",
                new byte[] { 0x20, 0x02, 0x02, 0x08, 0x0E },
                new byte[] { 0x0B, 0x02, 0x08, 0x0E })));

        Assert.Contains("generic instantiation signature byte 0x0B not GENERICINST(0x0A) in M5", ex.Message);
    }

    //--------------------------------------------------------------------------
    // Helpers -- 合成 MethodSpec PE
    //--------------------------------------------------------------------------
    private static ResolvedMethod ResolveMethodSpec(MemoryStream pe)
    {
        using var reader = new PEReader(pe);
        var md = reader.GetMetadataReader();
        var token = MetadataTokens.GetToken(MetadataTokens.MethodSpecificationHandle(1));
        return MethodRefResolver.Resolve(md, token, Array.Empty<TypeDef>(), null, false, null, null);
    }

        // TypeRef rows: 1=ns.typeName, 2=System.Int32, 3=System.String
        private static MemoryStream SynthesizeGeneric(string ns, string typeName, string memberName,
            byte[] memberRefSignature, byte[] genericSignature)
        {
            var mdb = new MetadataBuilder();
            mdb.AddModule(0, mdb.GetOrAddString("synthetic.dll"), mdb.GetOrAddGuid(Guid.NewGuid()),
                default(GuidHandle), default(GuidHandle));
            var asmRef = mdb.AddAssemblyReference(mdb.GetOrAddString("mscorlib"),
                new Version(4, 0, 0, 0), default(StringHandle), default(BlobHandle), 0, default(BlobHandle));
            var typeRef = mdb.AddTypeReference(asmRef, mdb.GetOrAddString(ns), mdb.GetOrAddString(typeName));
            var int32Ref = mdb.AddTypeReference(asmRef, mdb.GetOrAddString("System"), mdb.GetOrAddString("Int32"));
            var stringRef = mdb.AddTypeReference(asmRef, mdb.GetOrAddString("System"), mdb.GetOrAddString("String"));
            var memberRef = mdb.AddMemberReference(typeRef, mdb.GetOrAddString(memberName), mdb.GetOrAddBlob(memberRefSignature));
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
