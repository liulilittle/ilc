using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Il2Cpp.Transpiler.Emit;
using Il2Cpp.Transpiler.Model;
using Xunit;

// MethodMap GetTypeCode family tests (轮 119): the four primitive owners the
// publicapi probe still reported unmapped -- System.Boolean / System.Char /
// System.Double / System.Single -- plus the System.Enum.GetHashCode row.
//
// net48 values (measured on the v4.0.30319 reference runtime):
//   true.GetTypeCode()   == TypeCode.Boolean (3)
//   'a'.GetTypeCode()    == TypeCode.Char    (4)
//   1.5.GetTypeCode()    == TypeCode.Double  (14)
//   1.5f.GetTypeCode()   == TypeCode.Single  (13)
// The runtime answers through icall_type_code_of_kind (parse.cpp), whose kind
// indices differ from NarrowKind: Boolean=10, Char=11, Single=8, Double=9.
//
// System.Enum.GetHashCode: Roslyn boxes an enum value and emits
// `callvirt Object::GetHashCode` (ildasm-verified), so the value already
// reaches the runtime as a box; the runtime's boxed-enum branch
// (valuesemantics.cpp il2cpp_enum_boxed_get_hash_code) answers the net48
// underlying-value hash. The owner-level arm therefore maps to
// icall_object_get_hash_code with an uncast receiver slot.
//
// Same synthetic-PE pipeline as MethodMapTests.Enum.
public class MethodMapTestsTypeCode
{
    //--------------------------------------------------------------------------
    // Boolean.GetTypeCode() -> icall_type_code_of_kind(10) == 3.
    //--------------------------------------------------------------------------
    [Fact]
    public void Resolve_Boolean_GetTypeCode_MapsToKind10()
    {
        var resolved = ResolveMember("System", "Boolean", "GetTypeCode", Sig(0x11));

        Assert.Equal("il2cpp::runtime::icall_type_code_of_kind", resolved.CppName);
        Assert.Equal(0, resolved.ParamCount);
        Assert.Equal(new[] { "drop" }, resolved.ParamTypeNames);
        Assert.Equal(new[] { "10" }, resolved.AppendLiterals);
    }

    //--------------------------------------------------------------------------
    // Char.GetTypeCode() -> icall_type_code_of_kind(11) == 4.
    //--------------------------------------------------------------------------
    [Fact]
    public void Resolve_Char_GetTypeCode_MapsToKind11()
    {
        var resolved = ResolveMember("System", "Char", "GetTypeCode", Sig(0x11));

        Assert.Equal("il2cpp::runtime::icall_type_code_of_kind", resolved.CppName);
        Assert.Equal(new[] { "drop" }, resolved.ParamTypeNames);
        Assert.Equal(new[] { "11" }, resolved.AppendLiterals);
    }

    //--------------------------------------------------------------------------
    // Double.GetTypeCode() -> icall_type_code_of_kind(9) == 14.
    //--------------------------------------------------------------------------
    [Fact]
    public void Resolve_Double_GetTypeCode_MapsToKind9()
    {
        var resolved = ResolveMember("System", "Double", "GetTypeCode", Sig(0x11));

        Assert.Equal("il2cpp::runtime::icall_type_code_of_kind", resolved.CppName);
        Assert.Equal(new[] { "drop" }, resolved.ParamTypeNames);
        Assert.Equal(new[] { "9" }, resolved.AppendLiterals);
    }

    //--------------------------------------------------------------------------
    // Single.GetTypeCode() -> icall_type_code_of_kind(8) == 13.
    //--------------------------------------------------------------------------
    [Fact]
    public void Resolve_Single_GetTypeCode_MapsToKind8()
    {
        var resolved = ResolveMember("System", "Single", "GetTypeCode", Sig(0x11));

        Assert.Equal("il2cpp::runtime::icall_type_code_of_kind", resolved.CppName);
        Assert.Equal(new[] { "drop" }, resolved.ParamTypeNames);
        Assert.Equal(new[] { "8" }, resolved.AppendLiterals);
    }

    //--------------------------------------------------------------------------
    // The pre-existing narrow family must stay exact (nb114 regression):
    // UInt64 -> kind 7 (NOT NarrowKind 5).
    //--------------------------------------------------------------------------
    [Fact]
    public void Resolve_UInt64_GetTypeCode_KeepsKind7()
    {
        var resolved = ResolveMember("System", "UInt64", "GetTypeCode", Sig(0x11));

        Assert.Equal(new[] { "7" }, resolved.AppendLiterals);
    }

    //--------------------------------------------------------------------------
    // Enum.GetHashCode() -> the boxed-value dispatch (the net48 underlying
    // value hash; valuesemantics.cpp resolves the enum box by klass name).
    //--------------------------------------------------------------------------
    [Fact]
    public void Resolve_Enum_GetHashCode_MapsToObjectHashCode()
    {
        var resolved = ResolveMember("System", "Enum", "GetHashCode", Sig(0x08));

        Assert.Equal("il2cpp::runtime::icall_object_get_hash_code", resolved.CppName);
        Assert.True(resolved.IsInstance);
        Assert.True(resolved.ReturnsValue);
        Assert.Equal(0, resolved.ParamCount);
    }

    //--------------------------------------------------------------------------
    // Helpers -- synthetic PE construction (the Enum-test pipeline).
    //--------------------------------------------------------------------------
    private static ResolvedMethod ResolveMember(string ns, string typeName, string memberName, byte[] signature)
    {
        using var reader = new PEReader(Synthesize(ns, typeName, memberName, signature));
        var md = reader.GetMetadataReader();
        var handle = md.MemberReferences.Single(h => md.GetString(md.GetMemberReference(h).Name) == memberName);
        return MethodRefResolver.Resolve(md, MetadataTokens.GetToken(handle), Array.Empty<TypeDef>());
    }

    private static byte[] Sig(byte ret, params byte[] ps)
    {
        var bytes = new byte[3 + ps.Length];
        bytes[0] = 0x00;
        bytes[1] = (byte)ps.Length;
        bytes[2] = ret;
        Array.Copy(ps, 0, bytes, 3, ps.Length);
        return bytes;
    }

    private static MemoryStream Synthesize(string ns, string typeName, string memberName, byte[] signature)
    {
        var mdb = new MetadataBuilder();
        mdb.AddModule(0, mdb.GetOrAddString("synthetic.dll"), mdb.GetOrAddGuid(Guid.NewGuid()),
            default(GuidHandle), default(GuidHandle));
        var asmRef = mdb.AddAssemblyReference(mdb.GetOrAddString("mscorlib"),
            new Version(4, 0, 0, 0), default(StringHandle), default(BlobHandle), 0, default(BlobHandle));
        var sysTypeRef = mdb.AddTypeReference(asmRef, mdb.GetOrAddString("System"), mdb.GetOrAddString("Type"));
        var typeCoded = (byte)((MetadataTokens.GetRowNumber(sysTypeRef) << 2) | 1);
        // 0x11 VALUETYPE (the TypeCode return) and 0x12 CLASS both carry a
        // TypeDefOrRef coded index the decoders consume with ReadTypeHandle.
        var fixedSig = signature.SelectMany(b => b is 0x11 or 0x12
            ? new[] { b, typeCoded }
            : new[] { b }).ToArray();
        var typeRef = mdb.AddTypeReference(asmRef, mdb.GetOrAddString(ns), mdb.GetOrAddString(typeName));
        mdb.AddMemberReference(typeRef, mdb.GetOrAddString(memberName), mdb.GetOrAddBlob(fixedSig));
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
