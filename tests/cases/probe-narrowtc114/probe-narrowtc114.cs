using System;

// probe-narrowtc114 -- the six narrow primitives' GetTypeCode() (the PUBLIC
// instance method each primitive declares on itself, so the MemberRef owner is
// the primitive -- the row the wiring probe reports) and Parse(string).
//
// The earlier draft used ((IConvertible)x).GetTypeCode(), which resolves on the
// IConvertible owner (already wired) and so did NOT exercise these arms.
// `b.GetTypeCode()` on the value-typed local is the shape that names the
// primitive's own member.
//
// Each TypeCode is cast to int before printing: Console.WriteLine(enum) goes
// through il2cpp_enum_to_string, a separate (already-registered) gap, and this
// probe's subject is the GetTypeCode VALUE.
//
// Deterministic: no culture, no time, no random.
class Prog
{
    static void Main()
    {
        byte b = 1;
        Console.WriteLine((int)b.GetTypeCode());
        sbyte sb = 1;
        Console.WriteLine((int)sb.GetTypeCode());
        short s = 1;
        Console.WriteLine((int)s.GetTypeCode());
        ushort us = 1;
        Console.WriteLine((int)us.GetTypeCode());
        uint ui = 1;
        Console.WriteLine((int)ui.GetTypeCode());
        ulong ul = 1;
        Console.WriteLine((int)ul.GetTypeCode());

        // The reference (already-wired) shapes, to pin the same integers.
        Console.WriteLine((int)((IConvertible)(int)1).GetTypeCode());
        Console.WriteLine((int)((IConvertible)(long)1).GetTypeCode());

        Console.WriteLine(byte.Parse("200"));
        Console.WriteLine(sbyte.Parse("-100"));
        Console.WriteLine(short.Parse("-30000"));
        Console.WriteLine(ushort.Parse("60000"));
        Console.WriteLine(uint.Parse("4000000000"));
        Console.WriteLine(ulong.Parse("18000000000000000000"));
        Console.WriteLine("done");
    }
}
