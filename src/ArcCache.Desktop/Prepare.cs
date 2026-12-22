using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Text.RegularExpressions;
using ArcCap;
namespace ArcDesktop {
static class Prepare {
    static string Run(string exe,string mode,string path,long before){
        var start=new ProcessStartInfo(exe,"igd12um64xeh.dll \"Intel(R) Arc(TM) A530M Graphics\" size "+mode+" \""+path+"\""){
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,
            WorkingDirectory=Path.GetDirectoryName(exe)};
        using(var p=Process.Start(start)){
            var output=p.StandardOutput.ReadToEndAsync();var error=p.StandardError.ReadToEndAsync();
            var timer=Stopwatch.StartNew();
            while(!p.WaitForExit(1000)){
                p.Refresh();
                if(timer.Elapsed.TotalMinutes>45||p.PrivateMemorySize64>10L<<30){
                    p.Kill();p.WaitForExit();throw new IOException("Перевищено час або обсяг пам’яті.");
                }
            }
            string log=output.Result;
            File.WriteAllText(Path.Combine(start.WorkingDirectory,mode+".log"),log+error.Result);
            var count=Regex.Match(log,@"compute PSOs (\d+)/(\d+)");
            if(p.ExitCode!=0||!count.Success||count.Groups[1].Value=="0"||count.Groups[1].Value!=count.Groups[2].Value||
               !log.Contains("LoadedCacheDriver: igd12um64xeh.dll")||
               !log.Split('\n').Any(l=>l.Trim()=="CacheCompletedReadBytes: "+before))
                throw new IOException("Не вдалося підтвердити повне читання. Перегляньте "+mode+".log");
            return count.Groups[1].Value;
        }
    }
    public static string Compute(GameState game,Action<string> status){
        if(!game.Poe||!game.Verified||game.Configured!=Xe1Patch.FourGiB9261)throw new IOException("Потрібна перевірена V3.");
        var folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Offline");
        var exe=Path.Combine(folder,"OfflineDX12.exe");
        var local=exe+".local";
        var cacheDir=Path.Combine(folder,"ShaderCache");
        var snapshot=Path.Combine(folder,"snapshot.mdb");
        var input=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Path of Exile 2","Shaders","data.mdb");
        Engine.CheckPath(input);Engine.CheckPath(exe);
        var backup=game.Save();
        var digest=File.ReadAllText(backup+".sha256");
        var path=Path.Combine(cacheDir,game.FileName);
        Directory.CreateDirectory(cacheDir);
        Engine.CheckPath(cacheDir);Engine.CheckPath(local);
        if(GameState.Digest(Path.Combine(local,Xe1Patch.FileName))!=game.Configured)throw new IOException("Інша версія драйвера.");
        foreach(var dest in new[]{path,snapshot})if(File.Exists(dest))Engine.CheckPath(dest);
        File.Copy(backup,path,true);
        File.Copy(input,snapshot,true);
        var snapshotHash=GameState.Digest(snapshot);
        status("2. Підготовка обчислювальних шейдерів…");
        string count=Run(exe,"write",path,GameState.Size(backup));
        var size=GameState.Size(path);
        if(size<GameState.Size(backup))throw new IOException("Розмір копії зменшився.");
        status("3. Повторна перевірка кешу…");
        if(Run(exe,"reload",path,size)!=count||GameState.Size(path)!=size||snapshotHash!=GameState.Digest(input))
            throw new IOException("Дані змінилися. Застосування скасовано.");
        // Accept only an append-only extension of the byte-identical backup.
        using(var a=File.OpenRead(backup))using(var b=File.OpenRead(path)){
            byte[] x=new byte[1<<20],y=new byte[x.Length];int n;
            while((n=a.Read(x,0,x.Length))>0){
                if(b.Read(y,0,n)!=n)throw new IOException("Неповні дані.");
                for(int i=0;i<n;i++)if(x[i]!=y[i])throw new IOException("Змінено початкові записи. Кеш гри збережено.");
            }
        }
        if(size>GameState.Size(backup))game.ReplaceFrom(path,GameState.Digest(path),digest);
        return "Готово · конвеєрів "+count+" · додано "+(size-GameState.Size(backup)).ToString("N0")+" байт";
    }
}
}
