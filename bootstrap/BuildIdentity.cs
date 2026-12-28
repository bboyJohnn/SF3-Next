// Build-time only, before code signing. Finalize the one client identity
// resource in a fresh copy of the linker output. No PE offsets are used.
using System;
using System.IO;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Security.Cryptography;

public static class Sf3BuildIdentity {
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, ExactSpelling=true, SetLastError=true)]
    static extern IntPtr BeginUpdateResourceW(string file, bool deleteExisting);
    [DllImport("kernel32.dll", ExactSpelling=true, SetLastError=true)]
    static extern bool UpdateResourceW(IntPtr handle, IntPtr type, IntPtr name, ushort language, byte[] bytes, uint length);
    [DllImport("kernel32.dll", ExactSpelling=true, SetLastError=true)]
    static extern bool EndUpdateResourceW(IntPtr handle, bool discard);

    public static void Build(string linkFolder, string outputFolder, bool template) {
        string digest = new string('0',64);
        if (!template) {
            using (var file = File.OpenRead(Path.Combine(outputFolder,"system","client.exe")))
            using (var sha = SHA256.Create())
                digest = BitConverter.ToString(sha.ComputeHash(file)).Replace("-","").ToLowerInvariant();
        }
        byte[] record = Encoding.ASCII.GetBytes("SF3NEXT-CLIENT-SHA256="+digest);
        string launcher = Path.Combine(outputFolder,"SF3-Next.exe");
        File.Copy(Path.Combine(linkFolder,"SF3-Next.exe"),launcher,false);
        IntPtr h = BeginUpdateResourceW(launcher,false);
        if (h == IntPtr.Zero) throw new Win32Exception();
        bool commit = false;
        try {
            commit = UpdateResourceW(h,new IntPtr(10),new IntPtr(201),0,record,(uint)record.Length);
            if (!commit) throw new Win32Exception();
        } finally {
            if (!EndUpdateResourceW(h,!commit) && commit) throw new Win32Exception();
        }
    }
}
