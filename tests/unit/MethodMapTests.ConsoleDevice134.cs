using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Il2Cpp.Transpiler.Emit;
using Il2Cpp.Transpiler.Model;
using Xunit;

// 轮 134: System.Console device surface -- the 24 members the core-publicapi
// gate reported unmapped. net48 contract, measured with BOTH stdio redirected
// (c134 f2/f4/f5/f6): device calls fail with IOException(0x80070006) AFTER the
// managed validation net48 performs first (CursorSize 1..100,
// SetCursorPosition non-negative, SetWindowSize >= 1); KeyAvailable raises
// InvalidOperationException; the lock-key and largest-window getters answer a
// constant; the CancelKeyPress subscription is accepted and dropped.
public class MethodMapTestsConsoleDevice134
{
    [Theory]
    [InlineData("get_CapsLock", "il2cpp::runtime::icall_console_get_caps_lock")]
    [InlineData("get_NumberLock", "il2cpp::runtime::icall_console_get_number_lock")]
    [InlineData("get_KeyAvailable", "il2cpp::runtime::icall_console_get_key_available")]
    [InlineData("get_LargestWindowWidth", "il2cpp::runtime::icall_console_get_largest_window_width")]
    [InlineData("get_LargestWindowHeight", "il2cpp::runtime::icall_console_get_largest_window_height")]
    public void Resolve_NoArgDeviceGetters(string name, string expected)
    {
        var m = ResolveMember(Synthesize(name, new byte[] { 0x00, 0x00, 0x02 }), name);
        Assert.Equal(expected, m.CppName);
    }

    [Theory]
    [InlineData("set_CursorSize", "il2cpp::runtime::icall_console_set_cursor_size")]
    [InlineData("set_TreatControlCAsInput", "il2cpp::runtime::icall_console_device_set_int")]
    [InlineData("set_WindowWidth", "il2cpp::runtime::icall_console_device_set_int")]
    [InlineData("set_WindowHeight", "il2cpp::runtime::icall_console_device_set_int")]
    [InlineData("set_WindowLeft", "il2cpp::runtime::icall_console_device_set_int")]
    [InlineData("set_WindowTop", "il2cpp::runtime::icall_console_device_set_int")]
    [InlineData("set_BufferWidth", "il2cpp::runtime::icall_console_device_set_int")]
    [InlineData("set_BufferHeight", "il2cpp::runtime::icall_console_device_set_int")]
    public void Resolve_IntDeviceSetters(string name, string expected)
    {
        var m = ResolveMember(Synthesize(name, new byte[] { 0x00, 0x01, 0x01, 0x08 }), name);
        Assert.Equal(expected, m.CppName);
    }

    [Theory]
    [InlineData("SetBufferSize", "il2cpp::runtime::icall_console_set_buffer_size")]
    [InlineData("SetWindowSize", "il2cpp::runtime::icall_console_set_window_size")]
    [InlineData("SetWindowPosition", "il2cpp::runtime::icall_console_set_window_position")]
    public void Resolve_TwoIntDeviceSetters(string name, string expected)
    {
        var m = ResolveMember(Synthesize(name, new byte[] { 0x00, 0x02, 0x01, 0x08, 0x08 }), name);
        Assert.Equal(expected, m.CppName);
    }

    [Fact]
    public void Resolve_MoveBufferArea_SixInts()
    {
        var sig = new byte[] { 0x00, 0x06, 0x01, 0x08, 0x08, 0x08, 0x08, 0x08, 0x08 };
        var m = ResolveMember(Synthesize("MoveBufferArea", sig), "MoveBufferArea");
        Assert.Equal("il2cpp::runtime::icall_console_move_buffer_area", m.CppName);
    }

    [Fact]
    public void Resolve_MoveBufferArea_NineArgsWithCharAndColors()
    {
        // (int,int,int,int,int,int,char,ConsoleColor,ConsoleColor): 0x09 is
        // ELEMENT_TYPE_I2? no -- char/ConsoleColor cross as the 0x11 value type
        // pair, matching the real MemberRef blob.
        var sig = new byte[] { 0x00, 0x09, 0x01, 0x08, 0x08, 0x08, 0x08, 0x08, 0x08, 0x09, 0x11, 0x05, 0x11, 0x05 };
        var m = ResolveMember(Synthesize("MoveBufferArea", sig), "MoveBufferArea");
        Assert.Equal("il2cpp::runtime::icall_console_move_buffer_area_char", m.CppName);
    }

    [Theory]
    [InlineData("add_CancelKeyPress", "il2cpp::runtime::icall_console_add_cancel_key_press")]
    [InlineData("remove_CancelKeyPress", "il2cpp::runtime::icall_console_remove_cancel_key_press")]
    public void Resolve_CancelKeyPressSubscription(string name, string expected)
    {
        var m = ResolveMember(Synthesize(name, new byte[] { 0x00, 0x01, 0x01, 0x12, 0x05 }), name);
        Assert.Equal(expected, m.CppName);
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
        var typeRef = mdb.AddTypeReference(asmRef, mdb.GetOrAddString("System"), mdb.GetOrAddString("Console"));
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
