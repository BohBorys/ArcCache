using System;using System.IO;using System.Linq;
namespace ArcCap {
// Xe1/Xe-HPG has a different constructor layout. Never infer support from a similar constant.
public static class Xe1Patch {
 internal const string Original9261="DBCFB6FEDFAC7084D83A5D00F3CA4C2CA34AC861C2D4DE4D3FA216AAEAD499C7";
 internal const string TwoGiB9261="59A111738AD3E87E798C650BB3B4AC525112447C9CFAEADD9AD08F9F25BAD155";
 internal const string ThreeGiB9261="372AB85688FBEA462A4EC9C2CAB82B3DB846E3F9180DF2608AEF71540EE293DE";
 internal const string FourGiB9261="89DB3D0E024421C9A044916FDF487FBC51B3781E7DDE6C3E348993794E46F3C0";
 internal static bool IsCurrentTwoGiB(string original,string patched){
  return original==Original9261 && patched==TwoGiB9261;
 }
 // The three inlined constructors use different frame offsets for the same fields.
 static void PatchInline(byte[] copy,int start,string budget,string limit,string load,string lea){
  var expected=Engine.Hex("48B80000000001000000488945"+budget+"48C745"+limit+"00000020");
  Require(copy.Skip(start).Take(expected.Length).SequenceEqual(expected),"Unexpected Xe1 inline constructor.");
  // Store the zero-extended limit and restore the budget without changing flags.
  Engine.Hex(load+"488945"+limit+lea+"488945"+budget+(lea.Length==14?"9090":"9090909090")).CopyTo(copy,start);
 }
 internal static bool SupportsLargeCap(CachePatchPlan plan){
  return plan.IsXe1Layout && (plan.MiB==2048 || plan.MiB==3072 || plan.MiB==4096) && plan.OriginalHash==Original9261
      && plan.CapMatch==0x13AE920 && plan.CapRva==0x13AF520 && plan.CapMatchCount==1;
 }
 internal static byte[] BuildLargeCap(byte[] image,CachePatchPlan plan){
  Require(SupportsLargeCap(plan) && Engine.Hash(image)==Original9261,"Unexpected Xe1 image or layout.");
  var copy=(byte[])image.Clone();
  // V3 uses UINT32_MAX (4 GiB minus one byte) for a single DWORD read.
  // EAX zero-extends into RAX. LEA restores 4 GiB for the adjacent budget.
  bool four=plan.MiB==4096,three=plan.MiB==3072;
  string load=three?"B8000000C0":four?"B8FFFFFFFF":"B800000080";
  string lea=three?"488D8000000040":four?"488D4001":"488D0400";
  Engine.Hex(load+"909090").CopyTo(copy,plan.CapMatch+12);
  // The shorter ADD fits six bytes here. XOR r8d,r8d overwrites flags before any use.
  Engine.Hex("48894110"+(three?"480500000040":lea+"9090")).CopyTo(copy,plan.CapMatch+33);
  PatchInline(copy,0x16C60D,"08","10",load,lea);
  PatchInline(copy,0x27B599,"D8","E0",load,lea);
  PatchInline(copy,0x4FCB12,"B8","C0",load,lea);
  Require(Engine.Hash(copy)==(three?ThreeGiB9261:four?FourGiB9261:TwoGiB9261),"Xe1 9261 output hash mismatch.");
  return copy;
 }
 public const string FileName="igd12um64xeh.dll";
 public sealed class Definition{public string Version,Original,OneGiB;public int Size,Offset,Rva;public byte[] Context;}
 public static readonly Definition[] Definitions={
  new Definition{Version="32.0.101.9034",Size=63841952,Offset=0x130F940,Rva=0x1310540,Original="FDA1637450E828E5D00F445B127861A599C08CC39FB55172A0107ABBF1A7758E",OneGiB="135D6BFE2EB13BAB24DE231E97AF1CB5563AADA769E84107AAC5162DA8662D97",Context=Engine.Hex("48895c2408574883ec2033ff48c74110000000208939488d158385ee004088791848b8000000000100000048894108488bd94889791c0f57c0408879264533c066c7412401004883c1280f11014889791048897918e8f61dd9fe488bc3897b4866c7434c0001488b5c24304883c4205fc3")},
  new Definition{Version="32.0.101.9150",Size=64555688,Offset=0x1368C20,Rva=0x1369820,Original="D42F3E08F5A2A0CA73D16C6219496CD333427B7CD79B443F4407C2182A8934D1",OneGiB="8B4B1216F636AA120CC09736DDC084811A4561D0FFF7042B5C05FB8AE021C9D0",Context=Engine.Hex("48895c2408574883ec2033ff48c74110000000208939488d1593a8f2004088791848b8000000000100000048894108488bd94889791c0f57c0408879264533c066c7412401004883c1280f11014889791048897918e82699d3fe488bc3897b4866c7434c0001488b5c24304883c4205fc3")},
 };
 static void Require(bool yes,string text){if(!yes)throw new InvalidDataException(text);}
 public static Definition DefinitionFor(byte[] bytes){string hash=Engine.Hash(bytes);return Definitions.FirstOrDefault(d=>d.Size==bytes.Length&&d.Original==hash);}
 static void Layout(byte[] bytes,Definition d){
  Require(bytes.Length==d.Size&&bytes[0]==77&&bytes[1]==90,"Xe1 image size/header differs.");int nt=BitConverter.ToInt32(bytes,60);Require(nt>=64&&nt<bytes.Length-26&&BitConverter.ToUInt32(bytes,nt)==0x4550&&BitConverter.ToUInt16(bytes,nt+4)==0x8664&&BitConverter.ToUInt16(bytes,nt+24)==0x20b,"Expected an AMD64 PE32+ Xe1 driver.");int table=nt+24+BitConverter.ToUInt16(bytes,nt+20),count=BitConverter.ToUInt16(bytes,nt+6),matches=0;Require(count>0&&count<=96&&table>=0&&table<=bytes.Length-count*40,"Invalid Xe1 section table.");
  for(int i=0;i<count;i++){int q=table+i*40;uint va=BitConverter.ToUInt32(bytes,q+12),raw=BitConverter.ToUInt32(bytes,q+20),size=BitConverter.ToUInt32(bytes,q+16),flags=BitConverter.ToUInt32(bytes,q+36);if(va<=d.Rva&&(ulong)d.Rva+(uint)d.Context.Length<=(ulong)va+size){Require((ulong)raw+(uint)d.Rva-va==(ulong)d.Offset&&(flags&0x20000000)!=0,"Xe1 constructor does not map to executable code.");matches++;}}
  Require(matches==1&&bytes.Skip(d.Offset).Take(d.Context.Length).SequenceEqual(d.Context),"Xe1 instruction context changed.");
 }
 public static int[] CandidateOffsets(byte[] bytes){var d=DefinitionFor(bytes);if(d==null)return new int[0];Layout(bytes,d);return new[]{d.Offset};}
 public static byte[] Patch(byte[] original,int mib){
  var plan=GenericCachePatch.Discover(original,FileName,mib);Require(plan.CanBuild,plan.Reason);var result=GenericCachePatch.Build(original,mib,FileName);var d=DefinitionFor(original);
  if(d!=null&&mib==1024)Require(Engine.Hash(result)==d.OneGiB,"Xe1 output differs from the reviewed 1 GiB fixture.");
  return result;
 }
}
}
