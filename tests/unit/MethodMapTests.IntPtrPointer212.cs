using System;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Il2Cpp.Transpiler.Emit;
using Il2Cpp.Transpiler.Model;
using Xunit;

// 轮 212: IntPtr(void*) ctor 与 (void*)IntPtr 显式转换。
//
// net48 语义依据 (reference/netcore .../System.Private.CoreLib/System/IntPtr.cs):
//   public IntPtr(void* value)        { _value = (void*)value; }
//   public static explicit operator void*(IntPtr value) => value._value;
// 二者都是同一比特位型的恒等 reinterpretation（UIntPtr.cs 的 轮204 同型臂已覆盖）。
public class MethodMapTestsIntPtrPointer212
{
    [Fact]
    public void Resolve_IntPtr_VoidPtrCtor_MapsToIntPtrCtor()
    {
        var r = Bcl("System.IntPtr", Sig(1, 0x01), ".ctor");
        Assert.Equal("il2cpp::runtime::il2cpp_intptr_ctor", r.CppName);
        Assert.True(r.ResultIsReceiver);
    }

    [Fact]
    public void Resolve_IntPtr_op_Explicit_ToVoidPtr_MapsToToPointer()
    {
        // ret = PTR(void*) -> RawSignature 返回字节 0x0F。
        var r = Bcl("System.IntPtr", SigRet(1), "op_Explicit");
        Assert.Equal("il2cpp::runtime::il2cpp_intptr_to_pointer", r.CppName);
        Assert.Equal("p", r.ResultKind);
    }

    private static ResolvedMethod Bcl(string owner, byte[] signature, string name)
    {
        using var pe = new PEReader(Synthesize(signature, name));
        var md = pe.GetMetadataReader();
        var handle = md.MemberReferences.Single(h => md.GetString(md.GetMemberReference(h).Name) == name);
        return MethodRefResolver.BclResolve(md, owner, name,
            md.GetMemberReference(handle).Signature, null, null, false, null, null)!;
    }

    // instance void .ctor(void*): header 0x20, count=1, ret 0x01, param PTR(0x0F)+void(0x01).
    private static byte[] Sig(int count, params byte[] ps)
    {
        var bytes = new byte[3 + ps.Length];
        bytes[0] = 0x20;
        bytes[1] = (byte)count;
        bytes[2] = 0x01;
        Array.Copy(ps, 0, bytes, 3, ps.Length);
        return bytes;
    }

    // op_Explicit: ret=PTR(0x0F)+void(0x01)；param 为 IntPtr，RawSignature 解码为 PTR->0x18。
    private static byte[] SigRet(int count)
    {
        var bytes = new byte[5];
        bytes[0] = 0x20;
        bytes[1] = (byte)count;
        bytes[2] = 0x0F;   // ret PTR
        bytes[3] = 0x01;   // PTR pointee void
        bytes[4] = 0x18;   // param IntPtr -> native int 0x18
        return bytes;
    }

    private static MemoryStream Synthesize(byte[] signature, string? memberName = null)
    {
        var mdb = new MetadataBuilder();
        mdb.AddModule(0, mdb.GetOrAddString("synthetic.dll"), mdb.GetOrAddGuid(Guid.NewGuid()),
            default(GuidHandle), default(GuidHandle));
        var asmRef = mdb.AddAssemblyReference(mdb.GetOrAddString("mscorlib"),
            new Version(4, 0, 0, 0), default(StringHandle), default(BlobHandle), 0, default(BlobHandle));
        var typeRef = mdb.AddTypeReference(asmRef, mdb.GetOrAddString("System"), mdb.GetOrAddString("IntPtr"));
        mdb.AddMemberReference(typeRef, mdb.GetOrAddString(memberName ?? ".ctor"), mdb.GetOrAddBlob(signature));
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
