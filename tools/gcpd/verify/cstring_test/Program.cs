// GCPD, 2026: strings of 1-64 UTF-8 bytes (ASCII and Cyrillic) go through the bindings to the native core
// many times under memory pressure; the saved stage must hold every name and value exactly.
// Usage: cstring_test <folder with usd_exporter_revit.dll> <out.usda> [rounds]
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using usd.exporter.revit;

static class Program
{
    static readonly List<object> Junk = new List<object>();
    static readonly Random Rnd = new Random(12345);

    // Fills the heap with non-zero bytes and objects with non-zero headers, so that reading past
    // the end of a string array finds no NUL nearby.
    static void Pressure()
    {
        for (int i = 0; i < 8; ++i)
        {
            var a = new byte[8 * Rnd.Next(1, 9)];
            for (int k = 0; k < a.Length; ++k) a[k] = (byte)'F';
            var o = new object();
            RuntimeHelpers.GetHashCode(o);
            Junk.Add(a); Junk.Add(o);
        }
        if (Junk.Count > 20000) { Junk.RemoveRange(0, 10000); }
        if (Rnd.Next(200) == 0) GC.Collect();
    }

    // The bindings' encoder: stringutil.toCString when present, otherwise what the bindings used before
    // (Encoding.UTF8.GetBytes, no NUL). Lets the same test run against old and new bindings.
    static readonly Func<string, byte[]> Encode = MakeEncoder();
    static Func<string, byte[]> MakeEncoder()
    {
        MethodInfo m = typeof(stringutil).GetMethod("toCString", BindingFlags.Public | BindingFlags.Static);
        if (m != null) { Console.WriteLine("bindings: stringutil.toCString"); return s => (byte[])m.Invoke(null, new object[] { s }); }
        Console.WriteLine("bindings: Encoding.UTF8.GetBytes (old)");
        return s => Encoding.UTF8.GetBytes(s);
    }

    [DllImport("usd_exporter_revit", EntryPoint = "pxr_usd_createStringAttribute", CallingConvention = CallingConvention.Cdecl)]
    static extern void CreateStringAttributeRaw(long stage_id, IntPtr prim_path, IntPtr name, IntPtr value);

    // Puts the encoded bytes in native memory followed by non-zero bytes ('F') and only then a NUL:
    // what the native side reads is exactly what the encoder gave, plus whatever follows if there is no NUL.
    static IntPtr Native(string s, List<IntPtr> owned)
    {
        byte[] b = Encode(s);
        IntPtr p = Marshal.AllocHGlobal(b.Length + 9);
        Marshal.Copy(b, 0, p, b.Length);
        for (int i = 0; i < 8; ++i) Marshal.WriteByte(p, b.Length + i, (byte)'F');
        Marshal.WriteByte(p, b.Length + 8, 0);
        owned.Add(p);
        return p;
    }

    static string Ascii(int bytes, int seed)
    {
        var sb = new StringBuilder("a");
        const string abc = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789_";
        while (sb.Length < bytes) sb.Append(abc[(seed + sb.Length * 7) % abc.Length]);
        return sb.ToString();
    }

    // Cyrillic letters are 2 bytes in UTF-8; an odd length ends with one ASCII letter.
    static string Cyr(int bytes, int seed)
    {
        var sb = new StringBuilder();
        const string abc = "абвгдеёжзийклмнопрстуфхцчшщъыьэюяАБВГДЕЖЗИЙКЛМНОПРСТУФХЦЧШЩЭЮЯ";
        while (Encoding.UTF8.GetByteCount(sb.ToString()) + 2 <= bytes) sb.Append(abc[(seed + sb.Length * 5) % abc.Length]);
        if (Encoding.UTF8.GetByteCount(sb.ToString()) < bytes) sb.Append('z');
        return sb.ToString();
    }

    static int Main(string[] args)
    {
        string coreDir = Path.GetFullPath(args[0]);
        string outFile = Path.GetFullPath(args[1]);
        int rounds = args.Length > 2 ? int.Parse(args[2]) : 20;
        Environment.SetEnvironmentVariable("PATH", coreDir + ";" + Environment.GetEnvironmentVariable("PATH"));

        if (!core.startup()) { Console.WriteLine("RESULT FAIL: core.startup"); return 2; }
        long stage = core.createStage(outFile, "World");
        core.defineXform(stage, "/World");

        var expected = new List<string>();
        int n = 0;
        for (int r = 0; r < rounds; ++r)
        {
            for (int len = 1; len <= 64; ++len, ++n)
            {
                Pressure();
                string prim = "/World/P" + n;
                core.defineXform(stage, prim);
                string attr = Ascii(len, n);
                string value = (n % 2 == 0) ? Cyr(len, n) : Ascii(len, n + 3);
                string display = Cyr(len, n + 1);
                Pressure();
                pxr.usd.prim.createStringAttribute(stage, prim, attr, value);
                Pressure();
                pxr.usd.prim.setAttributeDisplayName(stage, prim, attr, display);
                Pressure();
                core.setDisplayName(stage, prim, Cyr(len, n + 2));
                expected.Add("string " + attr + " = \"" + value + "\" (");
                expected.Add("displayName = \"" + display + "\"");
                expected.Add("displayName = \"" + Cyr(len, n + 2) + "\"");
            }
        }
        // Deterministic part: bytes from the encoder, followed by non-zero memory.
        var owned = new List<IntPtr>();
        for (int len = 1; len <= 64; ++len, ++n)
        {
            string prim = "/World/R" + n;
            core.defineXform(stage, prim);
            string attr = Ascii(len, n);
            string value = (len % 2 == 0) ? Cyr(len, n) : Ascii(len, n + 3);
            CreateStringAttributeRaw(stage, Native(prim, owned), Native(attr, owned), Native(value, owned));
            expected.Add("def Xform \"R" + n + "\"");
            expected.Add("string " + attr + " = \"" + value + "\"\n");
        }
        core.saveStage(stage);
        foreach (var p in owned) Marshal.FreeHGlobal(p);

        string text = File.ReadAllText(outFile, Encoding.UTF8);
        int bad = 0;
        foreach (var e in expected)
        {
            if (!text.Contains(e))
            {
                if (bad < 5) Console.WriteLine("missing: " + e);
                ++bad;
            }
        }
        Console.WriteLine($"{Environment.Version} strings: {expected.Count}, wrong or missing: {bad}");
        Console.WriteLine(bad == 0 ? "RESULT OK" : "RESULT FAIL");
        return bad == 0 ? 0 : 1;
    }
}
