using ArcCache.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
namespace ArcCache;

public partial class MainWindow {
    readonly DispatcherTimer trendTimer=new(){Interval=TimeSpan.FromSeconds(3)};
    readonly CacheTrend trend=new();
    CacheReading? reading;

    void RefreshTrend(){
        if(closing||TrendCard is null)return;
        var receipt=selectedReceipt;
        if(preview||!receiptValid||receipt is null||receipt.MiB<=0||
           selected?.SupportedExecutable is not string exe||
           !exe.Equals(receipt.Executable,StringComparison.OrdinalIgnoreCase)){
            TrendCard.Visibility=Visibility.Collapsed;
            BackupPanel.Visibility=Visibility.Collapsed;
            trend.Reset();reading=null;return;
        }
        TrendCard.Visibility=Visibility.Visible;
        var link=cacheFiles?.For(exe);
        if(link is null||CacheFileMap.CurrentBytes(link.File) is not long bytes){
            trend.Reset();reading=null;
            TrendBody.Visibility=Visibility.Collapsed;
            TrendSize.Text="";
            TrendDriver.Text=link is null?UiLanguage.Get("LinkGame"):UiLanguage.Get("Unavailable");
            return;
        }
        bool running=string.Equals(observedRunningExe,exe,StringComparison.OrdinalIgnoreCase);
        bool loaded=running&&gameLoadResult==MyGamesLoadResult.DriverCopyLoaded;
        receipt.Files.TryGetValue("igd12um64xeh.dll",out var hash);
        string version=hash?.ToUpperInvariant() switch {
            ArcCap.Xe1Hashes.TwoGiB9261=>"V2",
            ArcCap.Xe1Hashes.FourGiB9261=>"V3",
            ArcCap.Xe1Hashes.ThreeGiB9261=>UiLanguage.Get("Test3"),
            _=>UiLanguage.Get("CopyName")
        };
        TrendDriver.Text=loaded?UiLanguage.Format("CopyLoaded",version):UiLanguage.Get("ConfiguredLimit");
        var r=reading=trend.Sample($"{exe}|{link.File}|{running}",receipt.MiB,bytes,Environment.TickCount64/1000d);
        TrendBody.Visibility=Visibility.Visible;
        RefreshBackup(exe,link.File,receipt);
        TrendSize.Text=UiLanguage.Format("Capacity",bytes/1048576d,receipt.MiB,r.Percent);
        TrendBar.Value=Math.Min(100,r.Percent);
        TrendWarning.Visibility=r.High?Visibility.Visible:Visibility.Collapsed;
        var rate=r.Rate is double v?UiLanguage.Format("Speed",v):UiLanguage.Get("Measuring");
        TrendStats.Text=UiLanguage.Format("Growth",UiLanguage.Get(running?"Session":"Baseline"),r.Growth/1048576d,rate);
        DrawTrend();
    }
    // Backup row: no driver hash in the setup record -> hidden; game running -> one line, no buttons;
    // game closed -> "Back up", plus "Restore" once a backup exists.
    void RefreshBackup(string exe,string cacheFile,ReceiptState receipt){
        if(receipt.OriginalHash is not {Length:>=24} driver){BackupPanel.Visibility=Visibility.Collapsed;return;}
        BackupPanel.Visibility=Visibility.Visible;
        bool running=GameProcessRunning(exe);
        BackupButtons.Visibility=running||busy?Visibility.Collapsed:Visibility.Visible;
        if(running){BackupStatus.Text=UiLanguage.Get("CloseGameToBackUp");return;}
        string? latest=null;
        try{latest=new CacheBackup(store.Root,cacheFile,driver,receipt.MiB).Latest();}
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or ArgumentException){Log("Cache backups could not be listed: "+e.Message);}
        BackupStatus.Text=latest is null?UiLanguage.Get("NoBackupYet"):UiLanguage.Format("LatestBackup",File.GetLastWriteTime(latest));
        RestoreCacheButton.Visibility=latest is null?Visibility.Collapsed:Visibility.Visible;
    }
    CacheBackup? SelectedBackup(out string exe){
        exe=selected?.SupportedExecutable??"";
        var receipt=selectedReceipt;
        if(receipt?.OriginalHash is not {Length:>=24} driver||cacheFiles?.For(exe) is not {} link)return null;
        return new CacheBackup(store.Root,link.File,driver,receipt.MiB);
    }
    static void RequireClosed(string exe){if(GameProcessRunning(exe))throw new InvalidOperationException(UiLanguage.Get("CloseGameToBackUp"));}
    async void BackUpCache(object sender,RoutedEventArgs e){
        if(PreviewOnlyFeedback()||busy||SelectedBackup(out string exe) is not {} backup)return;
        await Run(UiLanguage.Get("BackingUpCache"),async()=>{RequireClosed(exe);await Task.Run(backup.Save);});
        RefreshTrend();
    }
    async void RestoreCache(object sender,RoutedEventArgs e){
        if(PreviewOnlyFeedback()||busy||SelectedBackup(out string exe) is not {} backup||backup.Latest() is not {} latest)return;
        if(!await Confirm(UiLanguage.Get("RestoreCacheTitle"),UiLanguage.Format("RestoreCacheMessage",File.GetLastWriteTime(latest)),UiLanguage.Get("Restore")))return;
        await Run(UiLanguage.Get("RestoringCache"),async()=>{RequireClosed(exe);await Task.Run(()=>backup.Restore(latest));trend.Reset();});
        RefreshTrend();
    }
    void ResizeTrend(object sender,SizeChangedEventArgs e)=>DrawTrend();
    void DrawTrend(){
        if(reading is null||TrendPlot.ActualWidth<4||TrendLine is null)return;
        var samples=reading.Samples;
        long low=samples.Min(x=>x.Bytes),high=samples.Max(x=>x.Bytes);
        double span=samples[^1].Seconds-samples[0].Seconds;
        var points=new PointCollection();
        foreach(var p in samples){
            double x=1+(p.Seconds-samples[0].Seconds)/Math.Max(1,span)*(TrendPlot.ActualWidth-2);
            double y=high==low?31:59-56d*(p.Bytes-low)/(high-low);
            points.Add(new Windows.Foundation.Point(x,y));
        }
        TrendLine.Points=points;
        TrendRange.Text=span<1?UiLanguage.Get("Gathering"):UiLanguage.Format("Range",TimeSpan.FromSeconds(span).ToString(@"mm\:ss"),low/1048576d,high/1048576d);
    }
}
