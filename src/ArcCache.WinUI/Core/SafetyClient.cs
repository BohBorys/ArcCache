using System.Diagnostics;
using System.Text.Json;

namespace ArcCache.Core;
public sealed record WorkerRequest(string Action, string? Executable=null, string? ReceiptPath=null, string? DriverFolder=null, int MiB=512, bool Confirmed=false, string? SourceReceipt=null, uint SteamAppId=0, string? InstallDirectory=null, bool RiskConfirmed=false, bool ReadOnly=false,string? DriverFile=null,string? AdapterId=null,string? LibrarySource=null,string? ExternalId=null,string? SelectedExecutable=null,string? CurrentLogPath=null,string? Confirmation=null);
public sealed record WorkerReply(bool Ok, string Message, JsonElement Data);
public sealed class SafetyClient(string workerPath) {
    public Action<string,object>? Diagnostic {get;set;}
    public Action<int,string>? Progress {get;set;}
    async Task<string> ReadErrors(StreamReader reader){var errors=new System.Text.StringBuilder();while(await reader.ReadLineAsync() is string line){if(line.StartsWith("ARCCACHE_PROGRESS ")){try{using var message=JsonDocument.Parse(line[18..]);int value=message.RootElement.GetProperty("Percent").GetInt32();string text=message.RootElement.GetProperty("Message").GetString()??"";Progress?.Invoke(Math.Clamp(value,0,100),text);}catch(Exception error){Trace("progress-error",error.Message);}}else{if(errors.Length<65536)errors.AppendLine(line);}}return errors.ToString();}
    void Trace(string kind,object value){try{Diagnostic?.Invoke(kind,value);}catch{}}
    /// <summary>Requests the app sends on its own (polling, showing a page) that must answer quickly. A hung engine then
    /// stops after this limit instead of leaving background checks waiting forever. Actions the user starts, and checks that
    /// save a result (VerifySize, VerifyControl), have none: stopping those mid-save could leave a staging file behind.</summary>
    public static readonly IReadOnlySet<string> QuickActions=new HashSet<string>(StringComparer.Ordinal){"GameState","ObserveGame","DiscoverGame","DriverIdentity","Routing","GraphicsStats","Safety"};
    public static TimeSpan QuickLimit {get;set;}=TimeSpan.FromMinutes(2);
    public async Task<WorkerReply> RunAsync(WorkerRequest request,CancellationToken cancellationToken=default) {
        if(QuickActions.Contains(request.Action)){
            using var limit=CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);limit.CancelAfter(QuickLimit);
            try{return await RunCore(request,limit.Token);}
            catch(OperationCanceledException)when(!cancellationToken.IsCancellationRequested){throw new TimeoutException(UiLanguage.Format("TheSafetyEngineDidNotAnswerWithinSItWas",QuickLimit.TotalSeconds,request.Action));}
        }
        return await RunCore(request,cancellationToken);
    }
    async Task<WorkerReply> RunCore(WorkerRequest request,CancellationToken cancellationToken) {
        var watch=Stopwatch.StartNew();Trace("worker-request",request);
        try {
        var info=new ProcessStartInfo(workerPath) {UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true};
        using var process=Process.Start(info)??throw new IOException(UiLanguage.Get("TheSafetyEngineCouldNotStart"));
        Task<string> output=process.StandardOutput.ReadToEndAsync(),errors=ReadErrors(process.StandardError);
        await process.StandardInput.WriteAsync(JsonSerializer.Serialize(request));process.StandardInput.Close();
        try{await process.WaitForExitAsync(cancellationToken);}
        catch(OperationCanceledException){try{if(!process.HasExited)process.Kill(entireProcessTree:true);}catch{}try{await process.WaitForExitAsync();}catch{}await Task.WhenAll(output,errors);throw;}
        string raw=await output,stderr=await errors;
        if(string.IsNullOrWhiteSpace(raw))throw new IOException(UiLanguage.Get("TheSafetyEngineStoppedWithoutAResult")+stderr);
        var reply=JsonSerializer.Deserialize<WorkerReply>(raw,new JsonSerializerOptions{PropertyNameCaseInsensitive=true})??throw new IOException(UiLanguage.Get("InvalidSafetyEngineResponse"));
        if(process.ExitCode!=0&&reply.Ok)throw new IOException(UiLanguage.Get("TheEngineExitedUnexpectedlyInspectThe"));
        Trace("worker-result",new{Action=request.Action,ElapsedMs=watch.ElapsedMilliseconds,ExitCode=process.ExitCode,reply.Ok,reply.Message,reply.Data,Stderr=stderr});
        return reply;
        }catch(Exception e){Trace("worker-error",new{Action=request.Action,ElapsedMs=watch.ElapsedMilliseconds,Error=e.ToString()});throw;}
    }
}
public sealed record ReceiptState(int Schema,string Executable,string Folder,int MiB,string Status,Dictionary<string,string> Files,bool Trial=false,string? OriginalHash=null);
public sealed record GameSetupState(bool ReceiptExists,bool FolderExists,bool RecordValid,bool ContentsValid,ReceiptState? Receipt,string? Error,bool CompatibilityRepairRequired=false,bool TrialNeedsRetest=false) {
    public bool Configured => !CompatibilityRepairRequired&&RecordValid&&ContentsValid&&FolderExists&&Receipt!=null;
    public bool CanPrepare => !FolderExists&&(!ReceiptExists||(RecordValid&&ContentsValid&&Receipt?.Status=="removed"));
    public static GameSetupState FromReply(WorkerReply reply) => reply.Data.Deserialize<GameSetupState>(new JsonSerializerOptions{PropertyNameCaseInsensitive=true})??throw new InvalidDataException("Missing setup state.");
}
public sealed class AppStore {
    public string Root {get;}
    public string GamesDirectory=>Path.Combine(Root,"games");
    public string RecentGamesPath=>Path.Combine(Root,"recent-games.json");
    public string LogPath {get;}
    public AppStore(string? root=null){Root=root??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"IntelArcCacheCap");Directory.CreateDirectory(GamesDirectory);Directory.CreateDirectory(Path.Combine(Root,"logs"));PruneLogs(Path.Combine(Root,"logs"),TimeSpan.FromDays(30));LogPath=Path.Combine(Root,"logs",DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff")+"-"+Environment.ProcessId+"-"+Guid.NewGuid().ToString("N")+"-winui.log");}
    /// <summary>Deletes this app's own session logs and overlay CSVs older than <paramref name="age"/>. Only those two file
    /// patterns directly in the logs folder; diagnostics rotate by size on their own.</summary>
    public static int PruneLogs(string folder,TimeSpan age){
        int removed=0;DateTime cutoff=DateTime.UtcNow-age;
        try{foreach(string pattern in new[]{"*-winui.log","cache-monitor-*.csv"})foreach(var file in new DirectoryInfo(folder).EnumerateFiles(pattern,SearchOption.TopDirectoryOnly))
            try{if(!file.Attributes.HasFlag(FileAttributes.ReparsePoint)&&file.LastWriteTimeUtc<cutoff){file.Delete();removed++;}}catch(Exception e)when(e is IOException or UnauthorizedAccessException){}}
        catch(Exception e)when(e is IOException or UnauthorizedAccessException){}
        return removed;
    }
    public string Receipt(uint appId)=>Path.Combine(GamesDirectory,"steam-"+appId+".json");
    public string Receipt(SteamGame game)=>Receipt(game.Key);
    public string Receipt(string key){if(!ArcCap.GameIdentity.ValidKey(key))throw new InvalidDataException("Invalid game identity.");return Path.Combine(GamesDirectory,key+".json");}
    public IReadOnlyList<string> ReadRecentGames(){try{if(!File.Exists(RecentGamesPath)||new FileInfo(RecentGamesPath).Length>65536)return [];return (JsonSerializer.Deserialize<string[]>(File.ReadAllText(RecentGamesPath))??[]).Where(ArcCap.GameIdentity.ValidKey).Distinct(StringComparer.OrdinalIgnoreCase).Take(8).ToArray();}catch(Exception e)when(e is IOException or UnauthorizedAccessException or JsonException){return [];}}
    public void MarkRecentGame(string key){if(!ArcCap.GameIdentity.ValidKey(key))throw new InvalidDataException("Invalid game identity.");var items=new[]{key}.Concat(ReadRecentGames().Where(x=>!string.Equals(x,key,StringComparison.OrdinalIgnoreCase))).Take(8).ToArray();string temp=RecentGamesPath+".tmp";File.WriteAllText(temp,JsonSerializer.Serialize(items));File.Move(temp,RecentGamesPath,true);}
    public ReceiptState? Read(uint appId) => File.Exists(Receipt(appId))?JsonSerializer.Deserialize<ReceiptState>(File.ReadAllText(Receipt(appId)),new JsonSerializerOptions{PropertyNameCaseInsensitive=true}):null;
    public void Log(string message){try{File.AppendAllText(LogPath,DateTime.Now.ToString("HH:mm:ss ")+message+Environment.NewLine);}catch(IOException){}catch(UnauthorizedAccessException){}}
}

public sealed record GraphicsChipChoice(string Id,string Adapter,string Version);
