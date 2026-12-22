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
            trend.Reset();reading=null;return;
        }
        TrendCard.Visibility=Visibility.Visible;
        var link=cacheFiles?.For(exe);
        if(link is null||CacheFileMap.CurrentBytes(link.File) is not long bytes){
            trend.Reset();reading=null;
            TrendBody.Visibility=Visibility.Collapsed;
            TrendSize.Text="";
            TrendDriver.Text=link is null?"Запустіть гру з відкритою сторінкою, щоб визначити файл кешу.":"Файл кешу тимчасово недоступний.";
            return;
        }
        bool running=string.Equals(observedRunningExe,exe,StringComparison.OrdinalIgnoreCase);
        bool loaded=running&&gameLoadResult==MyGamesLoadResult.DriverCopyLoaded;
        receipt.Files.TryGetValue("igd12um64xeh.dll",out var hash);
        string version=hash?.ToUpperInvariant() switch {
            "59A111738AD3E87E798C650BB3B4AC525112447C9CFAEADD9AD08F9F25BAD155"=>"V2",
            "89DB3D0E024421C9A044916FDF487FBC51B3781E7DDE6C3E348993794E46F3C0"=>"V3",
            "372AB85688FBEA462A4EC9C2CAB82B3DB846E3F9180DF2608AEF71540EE293DE"=>"3 ГіБ · тестова",
            _=>"копію драйвера"
        };
        TrendDriver.Text=loaded?$"Завантажено {version} · файл на диску": "Ліміт за налаштуваннями гри · файл на диску";
        var r=reading=trend.Sample($"{exe}|{link.File}|{running}",receipt.MiB,bytes,Environment.TickCount64/1000d);
        TrendBody.Visibility=Visibility.Visible;
        TrendSize.Text=$"{bytes/1048576d:N1} / {receipt.MiB:N0} МіБ  ·  {r.Percent:F1}%";
        TrendBar.Value=Math.Min(100,r.Percent);
        TrendWarning.Visibility=r.High?Visibility.Visible:Visibility.Collapsed;
        var rate=r.Rate is double v?$"{v:F2} МіБ/хв":"Вимірюємо швидкість…";
        TrendStats.Text=$"{(running?"За час спостереження в грі":"Від початку вимірювання")}  {r.Growth/1048576d:+0.00;-0.00;0} МіБ    ·    {rate}";
        DrawTrend();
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
        TrendRange.Text=span<1?"Збираємо дані · оновлення кожні 3 с":$"Останні {TimeSpan.FromSeconds(span):mm\\:ss}    ·    {low/1048576d:N2} – {high/1048576d:N2} МіБ";
    }
}
