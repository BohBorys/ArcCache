using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using ArcCap;

// Run only with a local 9261 fixture. No LoadLibrary or adapter discovery.
class Xe1TwoGiBTests {
    const int Start = 0x13AE920;
    delegate IntPtr Constructor(IntPtr obj);
    [DllImport("kernel32.dll")] static extern IntPtr VirtualAlloc(IntPtr p, UIntPtr size, uint type, uint flags);
    [DllImport("kernel32.dll")] static extern bool VirtualProtect(IntPtr p, UIntPtr size, uint flags, out uint old);
    [DllImport("kernel32.dll")] static extern bool VirtualFree(IntPtr p, UIntPtr size, uint type);
    [DllImport("kernel32.dll")] static extern bool FlushInstructionCache(IntPtr process, IntPtr address, UIntPtr size);

    static void Check(bool ok, string message) {
        if (!ok) throw new InvalidDataException(message);
        Console.WriteLine("PASS " + message);
    }

    static byte[] Run(byte[] image, byte fill) {
        var code = new byte[113];
        Array.Copy(image, Start, code, 0, code.Length);
        if (code[85] != 0xe8) throw new InvalidDataException();
        // As in Xe1ConstructorTests.cpp, skip the external string helper.
        for (int i=85; i<90; i++) code[i]=0x90;
        var size = (UIntPtr)113;
        var ptr = VirtualAlloc(IntPtr.Zero,size,0x3000,4);
        if (ptr==IntPtr.Zero) throw new InvalidOperationException();
        var obj = Marshal.AllocHGlobal(128);
        try {
            Marshal.Copy(code,0,ptr,113);
            uint old;
            if (!VirtualProtect(ptr,size,0x20,out old) ||
                !FlushInstructionCache(new IntPtr(-1),ptr,size)) throw new InvalidOperationException();
            var ctor=(Constructor)Marshal.GetDelegateForFunctionPointer(ptr,typeof(Constructor));
            var data=Enumerable.Repeat(fill,128).ToArray();
            Marshal.Copy(data,0,obj,128);
            if (ctor(obj)!=obj) throw new InvalidDataException("Return pointer");
            Marshal.Copy(obj,data,0,128);
            return data;
        } finally {
            Marshal.FreeHGlobal(obj);
            VirtualFree(ptr,UIntPtr.Zero,0x8000);
        }
    }

    static void Main(string[] args) {
        var original=File.ReadAllBytes(args[0]);
        Check(Engine.Hash(original)==Xe1Patch.Original9261,"original 9261");
        var patched=DriverTrial.Patch(original,2048,Xe1Patch.FileName);
        Check(Engine.Hash(patched)==Xe1Patch.TwoGiB9261,"2 GiB output SHA256");
        Check(Engine.Hash(original)==Xe1Patch.Original9261,"input unchanged");
        var restored=(byte[])patched.Clone();
        Array.Copy(original,Start+12,restored,Start+12,8);
        Array.Copy(original,Start+33,restored,Start+33,10);
        foreach(int offset in new[]{0x16C60D,0x27B599,0x4FCB12}){
            Check(patched[offset]==0xb8 && BitConverter.ToUInt32(patched,offset+1)==0x80000000U &&
                  patched[offset+8]==original[offset+17] && patched[offset+16]==original[offset+13],
                  "inline 2 GiB limit and budget destinations "+offset.ToString("X"));
            Array.Copy(original,offset,restored,offset,22);
        }
        Check(restored.SequenceEqual(original),"only five reviewed instruction ranges changed");
        Check(!Xe1Patch.IsCurrentTwoGiB(Xe1Patch.Original9261,"85C20323B802F94CD7421F8FD2FBA2FD626A376B7D6276B4EEF7BBA0C014CD3A"),"v1 result excluded");
        Check(Xe1Patch.IsCurrentTwoGiB(Engine.Hash(original),Engine.Hash(patched)),"v2 result accepted");
        foreach (byte fill in new byte[]{0,0xcc,0xff}) {
            var expected=Run(original,fill);
            Check(BitConverter.ToUInt64(expected,16)==0x20000000UL &&
                  BitConverter.ToUInt64(expected,8)==0x100000000UL,"control 512 MiB / 4 GiB");
            BitConverter.GetBytes(0x80000000UL).CopyTo(expected,16);
            Check(Run(patched,fill).SequenceEqual(expected),"2 GiB and all other bytes preserved, fill "+fill);
        }
        Check(GenericCachePatch.Discover(original,Xe1Patch.FileName,1024).CanBuild,"1 GiB available");
        var fourPlan=GenericCachePatch.Discover(original,Xe1Patch.FileName,4096);
        Check(fourPlan.CanBuild && !fourPlan.NeedsReloadWrapper,"9261 single-read plan");
        var four=DriverTrial.Patch(original,4096,Xe1Patch.FileName);
        Check(Engine.Hash(four)==Xe1Patch.FourGiB9261,"V3 stress-tested image");
        var target=Run(original,0xcc);
        var three=DriverTrial.Patch(original,3072,Xe1Patch.FileName);
        Check(Engine.Hash(three)==Xe1Patch.ThreeGiB9261,"3 GiB pinned output");
        BitConverter.GetBytes(0xc0000000UL).CopyTo(target,16);
        Check(Run(three,0xcc).SequenceEqual(target),"3 GiB and 4 GiB budget");
        Check(!GenericCachePatch.Discover(three,Xe1Patch.FileName,3072).CanBuild,"3 GiB double patch blocked");
        foreach(int offset in new[]{0x16C60D,0x27B599,0x4FCB12})
            Check(BitConverter.ToUInt32(three,offset+1)==0xc0000000U &&
                  BitConverter.ToUInt32(three,offset+12)==0x40000000U &&
                  three[offset+19]==original[offset+13],"3 GiB inline budget "+offset.ToString("X"));
        BitConverter.GetBytes(0xffffffffUL).CopyTo(target,16);
        Check(Run(four,0xcc).SequenceEqual(target),"4 GiB minus one byte, other fields unchanged");
        Check(!GenericCachePatch.Discover(four,Xe1Patch.FileName,4096).CanBuild,"V3 double patch blocked");
        foreach(int mib in new[]{8192,16384})
            Check(!GenericCachePatch.Discover(original,Xe1Patch.FileName,mib).CanBuild,"blocked "+mib);
        Check(!GenericCachePatch.Discover(patched,Xe1Patch.FileName,2048).CanBuild,"double patch blocked");
        restored[0x2000]^=1;
        Check(!GenericCachePatch.Discover(restored,Xe1Patch.FileName,4096).CanBuild,"unknown 4 GiB image blocked");
        Check(!GenericCachePatch.Discover(restored,Xe1Patch.FileName,2048).CanBuild,"unknown hash blocked");
        string path=Path.Combine(Path.GetDirectoryName(args[0]),"2GiB-v2",Xe1Patch.FileName);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        if (!File.Exists(path)) using(var stream=File.Open(path,FileMode.CreateNew)) stream.Write(patched,0,patched.Length);
        Check(Engine.Hash(File.ReadAllBytes(path))==Xe1Patch.TwoGiB9261,"saved isolated copy");
    }
}
