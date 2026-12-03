using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Il2Cpp.Transpiler.Emit;
using Il2Cpp.Transpiler.Model;
using Xunit;

// 轮 136: System.Threading.Thread local-data-slot surface (the last 6 Thread
// rows the core-publicapi gate reported unmapped). net48 contract measured on
// .NET Framework 4.8 (c135 t2); runtime side in threadobj.h.
public class MethodMapTestsThread136
{
    [Theory]
    [InlineData("AllocateDataSlot", new byte[] { 0x00, 0x00, 0x12, 0x05 },
        "il2cpp::runtime::icall_thread_allocate_data_slot")]
    [InlineData("GetData", new byte[] { 0x00, 0x01, 0x1C, 0x12, 0x05 },
        "il2cpp::runtime::icall_thread_get_data")]
    public void Resolve_ObjectReturningSlots(string name, byte[] sig, string expected)
    {
        var m = ResolveMember(Synthesize(name, sig), name);
        Assert.Equal(expected, m.CppName);
        Assert.True(m.ReturnsRef);
    }

    [Theory]
    [InlineData("AllocateNamedDataSlot", "il2cpp::runtime::icall_thread_allocate_named_data_slot")]
    [InlineData("GetNamedDataSlot", "il2cpp::runtime::icall_thread_get_named_data_slot")]
    public void Resolve_NamedSlotGetters(string name, string expected)
    {
        var m = ResolveMember(Synthesize(name, new byte[] { 0x00, 0x01, 0x12, 0x05, 0x12, 0x05 }), name);
        Assert.Equal(expected, m.CppName);
        Assert.True(m.ReturnsRef);
    }

    [Fact]
    public void Resolve_FreeNamedDataSlot()
    {
        var m = ResolveMember(Synthesize("FreeNamedDataSlot",
            new byte[] { 0x00, 0x01, 0x01, 0x12, 0x05 }), "FreeNamedDataSlot");
        Assert.Equal("il2cpp::runtime::icall_thread_free_named_data_slot", m.CppName);
        Assert.False(m.ReturnsValue);
    }

    [Fact]
    public void Resolve_SetData()
    {
        var m = ResolveMember(Synthesize("SetData",
            new byte[] { 0x00, 0x02, 0x01, 0x12, 0x05, 0x1C }), "SetData");
        Assert.Equal("il2cpp::runtime::icall_thread_set_data", m.CppName);
        Assert.Equal(2, m.ParamCount);
    }

    private static ResolvedMethod ResolveMember(MemoryStream pe, string memberName)
    {
        using var reader = new PEReader(pe);
        var md = reader.GetMetadataReader();
        var handle = md.MemberReferences.Single(h => md.GetString(md.GetMemberReference(h).Name) == memberName);
        return MethodRefResolver.Resolve(md, MetadataTokens.GetToken(handle), Array.Empty<TypeDef>(),
            null, false, null, null);
    }

    private static MemoryStream Synthesize(string memberName, byte[] signature)
    {
        var mdb = new MetadataBuilder();
        mdb.AddModule(0, mdb.GetOrAddString("synthetic.dll"), mdb.GetOrAddGuid(Guid.NewGuid()),
            default(GuidHandle), default(GuidHandle));
        var asmRef = mdb.AddAssemblyReference(mdb.GetOrAddString("mscorlib"),
            new Version(4, 0, 0, 0), default(StringHandle), default(BlobHandle), 0, default(BlobHandle));
        var typeRef = mdb.AddTypeReference(asmRef, mdb.GetOrAddString("System.Threading"),
            mdb.GetOrAddString("Thread"));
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
