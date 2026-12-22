using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Web.Script.Serialization;
using ArcCap;

namespace ArcDesktop {
class GameState {
#if DESKTOP_TEST
    internal static string Root,Intel;
#else
    internal static readonly string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"IntelArcCacheCap");
    static readonly string Intel=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"AppData","LocalLow","Intel","ShaderCache");
#endif
    internal string Receipt,Exe,FileName,Original,LocalDriver,Actual,Configured,Installed,Cache;
    internal int MiB,Pid;
    internal long Bytes=-1;
    internal bool Current,Verified;
    internal string Name {get{return Path.GetFileName(Path.GetDirectoryName(Exe));}}
    public override string ToString(){return Name;}
    internal bool CanEdit {get{return Current && Pid==0 && Bytes>0 && Bytes<=((long)MiB<<20);}}
    internal bool Poe {get{return Path.GetFileName(Receipt)=="steam-2694490.json" && Path.GetFileName(Exe).Equals("PathOfExileSteam.exe",StringComparison.OrdinalIgnoreCase);}}
    internal string Store {get{return Path.Combine(Root,"cache-backups",FileName,Original.Substring(0,24));}}
    internal static string Digest(string path){return IsolationControl.FileHash(path);}
    internal static long Size(string path){
        if(String.IsNullOrEmpty(path))return -1;
        try{using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))return f.Length;}catch(IOException){return -1;}catch(UnauthorizedAccessException){return -1;}
    }
    internal static string Version(string hash){
        if(hash==Xe1Patch.TwoGiB9261)return "V2 · 2 ГіБ";
        if(hash==Xe1Patch.ThreeGiB9261)return "3 ГіБ · тестова";
        if(hash==Xe1Patch.FourGiB9261)return "V3 · 4 ГіБ";
        if(hash==Xe1Patch.Original9261)return "Intel · 512 МіБ";
        return "Не підтверджено";
    }
    internal static GameState Load(string receipt){
        var r=MatchedSet.Read(receipt);
        if(r.Schema!=5||r.Status=="removed"||r.Driver!=Xe1Patch.FileName||r.OriginalHash!=Xe1Patch.Original9261)
            throw new InvalidDataException("Потрібна налаштована гра Xe1 9261.");
        var g=new GameState{Receipt=receipt,Exe=r.Executable,Original=r.OriginalHash,MiB=r.MiB,
            Configured=r.TrialPatchedHash,Verified=r.Status=="size-loading-verified"||r.Status=="original-control-loading-verified"};
        var map=Path.Combine(Root,"cache-files.json");
        if(File.Exists(map)){
            var dict=new JavaScriptSerializer().Deserialize<Dictionary<string,Dictionary<string,object>>>(File.ReadAllText(map));
            Dictionary<string,object> record;
            if(dict.TryGetValue(Path.GetFileName(g.Exe).ToLowerInvariant(),out record)&&record.ContainsKey("File")){
                string leaf=record["File"] as string;
                if(leaf!=null&&leaf.Length==64&&leaf.All(Uri.IsHexDigit)){g.FileName=leaf;g.Cache=Path.Combine(Intel,leaf);}
            }
        }
        g.LocalDriver=Path.Combine(g.Exe+".local",Xe1Patch.FileName);
        var package=DriverCatalog.Selected();
        if(package!=null){
            g.Installed=Path.Combine(package.Folder,Xe1Patch.FileName);
            g.Current=File.Exists(g.Installed)&&Digest(g.Installed)==g.Original&&File.Exists(g.LocalDriver)&&Digest(g.LocalDriver)==g.Configured;
        }
        g.Sample(true);
        return g;
    }
    internal void Sample(bool verify){
        Bytes=Size(Cache);
        int old=Pid;Pid=0;
        foreach(var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(Exe)))using(p){
            try{
                if(!String.Equals(p.MainModule.FileName,Exe,StringComparison.OrdinalIgnoreCase))continue;
                Pid=p.Id;
                if(old!=Pid||verify||Actual==null){
                    Actual=null;
                    foreach(ProcessModule m in p.Modules)if(String.Equals(m.FileName,LocalDriver,StringComparison.OrdinalIgnoreCase)){
                        Actual=Digest(m.FileName);break;
                    }
                }
                break;
            }catch(Exception){Pid=-1;Actual=null;}
        }
        if(Pid==0)Actual=null;
    }
    internal void CheckClosed(){
        Sample(false);
        if(!CanEdit)throw new IOException("Закрийте гру та перевірте драйвер і файл кешу.");
        Engine.CheckPath(Cache);
        if(Directory.Exists(Store))Engine.CheckPath(Store);
    }
    internal string Save(){
        CheckClosed();
        Directory.CreateDirectory(Store);
        Engine.CheckPath(Store);
        string file=Path.Combine(Store,DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff")+"-"+Guid.NewGuid().ToString("N")+".cache");
        using(var input=File.Open(Cache,FileMode.Open,FileAccess.Read,FileShare.Read))
        using(var output=File.Open(file,FileMode.CreateNew,FileAccess.Write,FileShare.None))input.CopyTo(output);
        string hash=Digest(file);
        if(Digest(Cache)!=hash)throw new IOException("Кеш змінився під час копіювання.");
        File.WriteAllText(file+".sha256",hash);
        return file;
    }
    internal string Latest(){
        if(Cache==null||!Directory.Exists(Store))return null;
        return Directory.GetFiles(Store,"*.cache").Where(f=>File.Exists(f+".sha256")).OrderByDescending(f=>f).FirstOrDefault();
    }
    internal void ReplaceFrom(string source,string expected,string previous){
        CheckClosed();
        Engine.CheckPath(source);
        if(Digest(source)!=expected||Size(source)<=0||Size(source)>((long)MiB<<20))throw new IOException("Несумісний розмір або контрольна сума.");
        string temp=Cache+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.Copy(source,temp,false);
            if(Digest(temp)!=expected)throw new IOException("Помилка перевірки копії.");
            var now=Load(Receipt);now.CheckClosed();
            if(now.Cache!=Cache||now.Configured!=Configured||Digest(Cache)!=previous)throw new IOException("Кеш або драйвер змінився.");
            File.Replace(temp,Cache,null);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
}
class Metrics {
    public double Average,Low;
    public double[] Frames;
    public static Metrics From(IEnumerable<double> samples){
        var f=samples.Where(x=>x>0&&!Double.IsInfinity(x)).ToArray();
        if(f.Length<100)throw new InvalidDataException("Потрібно щонайменше 100 кадрів.");
        return new Metrics{Frames=f,Average=1000/f.Average(),Low=1000/f.OrderByDescending(x=>x).Take((int)Math.Ceiling(f.Length*.01)).Average()};
    }
    public static Metrics Csv(string path,string exe){
        using(var csv=new Microsoft.VisualBasic.FileIO.TextFieldParser(path)){
            csv.SetDelimiters(",");
            var headers=csv.ReadFields();
            int col=Array.FindIndex(headers,s=>s=="MsBetweenPresents"||s=="FrameTime");
            int app=Array.IndexOf(headers,"Application");
            int chain=Array.IndexOf(headers,"SwapChainAddress");
            if(col<0)throw new InvalidDataException("У CSV немає FrameTime або MsBetweenPresents.");
            var groups=new Dictionary<string,List<double>>();
            while(!csv.EndOfData){
                var row=csv.ReadFields();double ms;
                if(row.Length!=headers.Length||app>=0&&!Path.GetFileName(row[app]).Equals(Path.GetFileName(exe),StringComparison.OrdinalIgnoreCase))continue;
                if(double.TryParse(row[col],NumberStyles.Float,CultureInfo.InvariantCulture,out ms)){
                    var key=chain<0?"":row[chain];
                    if(!groups.ContainsKey(key))groups[key]=new List<double>();
                    groups[key].Add(ms);
                }
            }
            if(groups.Count==0)throw new InvalidDataException("Немає кадрів вибраної гри.");
            return From(groups.Values.OrderByDescending(a=>a.Count).First());
        }
    }
}
}

