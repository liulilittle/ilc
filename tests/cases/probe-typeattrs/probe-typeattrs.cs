using System;
using System.Reflection;
using System.Runtime.InteropServices;

namespace Cases
{
    public class PubCls { }
    public class Holder
    {
        public class NestedPub { }
        public class NestedPriv { }
        public class NestedFam { }
        public class NestedAsm { }
        public class NestedFamORAssem { }
        public class NestedFamANDAssem { }
    }
    public struct SeqS { public int X; }
    [StructLayout(LayoutKind.Explicit)]
    public struct ExpS { [FieldOffset(0)] public int A; [FieldOffset(4)] public int B; }
    public interface IMarker { }
    public enum Shade { Red, Green }
    [Serializable]
    public class SerCls { }
    public delegate void Del1();

    public static class Prog
    {
        static string B(bool v) { return v ? "T" : "F"; }

        static void Dump(string id, Type t)
        {
            Console.WriteLine(id
                + " attrs=0x" + ((int)t.Attributes).ToString("X8")
                + " ansi=" + B(t.IsAnsiClass)
                + " auto=" + B(t.IsAutoClass)
                + " autolayout=" + B(t.IsAutoLayout)
                + " explicit=" + B(t.IsExplicitLayout)
                + " seq=" + B(t.IsLayoutSequential)
                + " import=" + B(t.IsImport)
                + " serializable=" + B(t.IsSerializable)
                + " special=" + B(t.IsSpecialName)
                + " unicode=" + B(t.IsUnicodeClass)
                + " notpublic=" + B(t.IsNotPublic)
                + " nestAsm=" + B(t.IsNestedAssembly)
                + " nestFamANDAssem=" + B(t.IsNestedFamANDAssem)
                + " nestFamORAssem=" + B(t.IsNestedFamORAssem)
                + " nestFam=" + B(t.IsNestedFamily)
                + " secCrit=" + B(t.IsSecurityCritical)
                + " secSafe=" + B(t.IsSecuritySafeCritical)
                + " secTrans=" + B(t.IsSecurityTransparent));
        }

        public static void Main()
        {
            Console.WriteLine("-- shard typeattrs start --");
            Dump("cls.pub", typeof(PubCls));
            Dump("cls.nestpub", typeof(Holder.NestedPub));
            Dump("cls.nestpriv", typeof(Holder.NestedPriv));
            Dump("cls.nestfam", typeof(Holder.NestedFam));
            Dump("cls.nestasm", typeof(Holder.NestedAsm));
            Dump("cls.nestfamorassem", typeof(Holder.NestedFamORAssem));
            Dump("cls.nestfamandassem", typeof(Holder.NestedFamANDAssem));
            Dump("struct.seq", typeof(SeqS));
            Dump("struct.exp", typeof(ExpS));
            Dump("iface", typeof(IMarker));
            Dump("enum", typeof(Shade));
            Dump("serializable", typeof(SerCls));
            Dump("delegate", typeof(Del1));
            Dump("int", typeof(int));
            Dump("string", typeof(string));
            Dump("array", typeof(int[]));
            Console.WriteLine("-- shard typeattrs end --");
        }
    }
}
