using System;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Il2Cpp.Transpiler.Emit;
using Il2Cpp.Transpiler.Model;
using Xunit;

// 轮 125: System.Collections.Generic.List`1 的 TrimExcess / AsReadOnly /
// ConvertAll 映射断言。
public class MethodMapList125Tests
{
    [Fact]
    public void Resolve_List_TrimExcess_Int32()
    {
        var m = Resolve(Synthesize("System", "Collections.Generic.List`1", "TrimExcess",
            Sig(), inst: "System.Collections.Generic.List`1_int"), "TrimExcess", inst: "System.Collections.Generic.List`1_int");
        Assert.Equal("il2cpp::il2cpp_list_i4_trim_excess", m.CppName);
        Assert.False(m.ReturnsValue);
        Assert.True(m.IsInstance);
        Assert.Equal(0, m.ParamCount);
    }

    [Fact]
    public void Resolve_List_TrimExcess_Reference()
    {
        var m = Resolve(Synthesize("System", "Collections.Generic.List`1", "TrimExcess",
            Sig(), inst: "System.Collections.Generic.List`1_object"), "TrimExcess", inst: "System.Collections.Generic.List`1_object");
        Assert.Equal("il2cpp::il2cpp_list_obj_trim_excess", m.CppName);
    }

    [Fact]
    public void Resolve_List_AsReadOnly_ViewsTheList()
    {
        var m = Resolve(Synthesize("System", "Collections.Generic.List`1", "AsReadOnly",
            Sig(), inst: "System.Collections.Generic.List`1_int"), "AsReadOnly", inst: "System.Collections.Generic.List`1_int");
        Assert.Equal("il2cpp::il2cpp_list_i4_as_readonly", m.CppName);
        Assert.Equal("System.Collections.ObjectModel.ReadOnlyCollection`1", m.ReturnTypeName);
    }

    [Fact]
    public void Resolve_List_ConvertAll_ToString_RidesListObj()
    {
        var m = Resolve(Synthesize("System", "Collections.Generic.List`1", "ConvertAll",
            Sig(0x15), genArgs: new byte[] { 0x0E },
            inst: "System.Collections.Generic.List`1_int"), "ConvertAll", new byte[] { 0x0E }, "System.Collections.Generic.List`1_int");
        Assert.Equal("il2cpp::il2cpp_list_i4_convert_all", m.CppName);
        Assert.Equal(1, m.ParamCount);
        Assert.Equal("System.Collections.Generic.List`1_object", m.ReturnTypeName);
    }

    [Fact]
    public void Resolve_List_ConvertAll_ToInt32_RidesListI4()
    {
        var m = Resolve(Synthesize("System", "Collections.Generic.List`1", "ConvertAll",
            Sig(0x15), genArgs: new byte[] { 0x08 },
            inst: "System.Collections.Generic.List`1_int"), "ConvertAll", new byte[] { 0x08 }, "System.Collections.Generic.List`1_int");
        Assert.Equal("il2cpp::il2cpp_list_i4_convert_all", m.CppName);
        Assert.Equal("System.Collections.Generic.List`1_int", m.ReturnTypeName);
    }

    // 反证: 未映射的结果族(既非 int32 也非引用)不得套用该臂 -- 该臂返回
    // Loud(NotSupportedException), 不允许静默回落到别的符号。
    [Fact]
    public void Resolve_List_ConvertAll_UnsupportedFamily_IsLoud()
    {
        var ex = Assert.Throws<NotSupportedException>(() =>
            Resolve(Synthesize("System", "Collections.Generic.List`1", "ConvertAll",
                Sig(0x15), genArgs: new byte[] { 0x11 },
                inst: "System.Collections.Generic.List`1_int"), "ConvertAll", new byte[] { 0x11 },
                "System.Collections.Generic.List`1_int"));
        Assert.Contains("ConvertAll", ex.Message);
    }

    private static ResolvedMethod Resolve(MemoryStream pe, string memberName, byte[]? genArgs = null, string? inst = null)
    {
        using var reader = new PEReader(pe);
        var md = reader.GetMetadataReader();
        var handle = md.MemberReferences.Single(h => md.GetString(md.GetMemberReference(h).Name) == memberName);
        return MethodRefResolver.BclResolve(md, "System.Collections.Generic.List`1", memberName,
            md.GetMemberReference(handle).Signature, genArgs, inst, false, null, null)!;
    }

    private static byte[] Sig(params byte[] ps)
    {
        // GENERICINST (0x15) is emitted in FULL form here: marker + TypeRef
        // coded index + arg count + the arg byte. The resolver's ReadParamByte
        // consumes exactly that, so a truncated shape reads out of bounds.
        var bytes = new byte[3 + ps.Length + ps.Count(p => p == 0x15) * 3];
        bytes[0] = 0x00;
        bytes[1] = (byte)ps.Length;
        bytes[2] = 0x01;
        var idx = 3;
        foreach (var p in ps)
        {
            bytes[idx++] = p;
            if (p == 0x15)
            {
                bytes[idx++] = 0x12; // CLASS marker
                bytes[idx++] = 0x05; // TypeRef row 1
                bytes[idx++] = 0x00; // zero generic args
            }
        }
        return bytes;
    }

    private static MemoryStream Synthesize(string ns, string typeName, string memberName, byte[] signature,
        byte[]? genArgs = null, string? inst = null)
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
