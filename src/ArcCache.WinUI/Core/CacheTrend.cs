namespace ArcCache.Core;

public sealed record CacheReading(long Bytes, int LimitMiB, long Growth, double? Rate,
    IReadOnlyList<(double Seconds,long Bytes)> Samples) {
    public double Percent => 100d*Bytes/(LimitMiB*1048576d);
    public bool High => Percent>=90;
}

public sealed class CacheTrend {
    readonly List<(double Seconds,long Bytes)> samples=new();
    string? key;
    long baseline;
    int limit;
    public void Reset(){samples.Clear();key=null;}
    public CacheReading Sample(string id,int mib,long bytes,double seconds){
        if(mib<=0 || bytes<0) throw new ArgumentOutOfRangeException();
        if(key!=id || limit!=mib || samples.Count==0 || seconds<samples[^1].Seconds){
            Reset();key=id;limit=mib;baseline=bytes;
        }
        samples.RemoveAll(p=>seconds-p.Seconds>900);
        if(samples.Count>0 && seconds-samples[^1].Seconds<1)samples.RemoveAt(samples.Count-1);
        samples.Add((seconds,bytes));
        var first=samples.First(p=>seconds-p.Seconds<=60);
        double elapsed=seconds-first.Seconds;
        return new(bytes,mib,bytes-baseline,elapsed<2?null:(bytes-first.Bytes)*60d/elapsed/1048576d,samples.ToArray());
    }
}
