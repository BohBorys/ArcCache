using System.Security.Cryptography;

namespace ArcCache.Core;

/// <summary>Copies of one game's Intel shader cache file, kept per cache file and per driver so a copy is only ever put
/// back under the driver that wrote it. These are the only methods that write an Intel cache file, and Restore always
/// saves the current data first. The caller makes sure the game is closed.</summary>
public sealed class CacheBackup {
    readonly string cache, store;
    readonly long maximum;

    public CacheBackup(string root,string cacheFile,string driverHash,int limitMiB,string? intelRoot=null) {
        if(!CacheFileMap.IsCacheName(cacheFile))throw new ArgumentException("Not an Intel shader cache file name.",nameof(cacheFile));
        if(driverHash.Length<24||!driverHash.All(Uri.IsHexDigit))throw new ArgumentException("Not a driver hash.",nameof(driverHash));
        if(limitMiB<=0)throw new ArgumentOutOfRangeException(nameof(limitMiB));
        cache=Path.Combine(intelRoot??CacheFileMap.IntelRoot,cacheFile);
        store=Path.Combine(root,"cache-backups",cacheFile,driverHash[..24].ToUpperInvariant());
        maximum=(long)limitMiB<<20;
    }

    public string? Latest() {
        if(!Directory.Exists(store))return null;
        return Directory.EnumerateFiles(store,"*.cache").Where(f=>File.Exists(f+".sha256")).OrderByDescending(Path.GetFileName,StringComparer.Ordinal).FirstOrDefault();
    }

    public string Save() {
        Plain(cache);
        long length=new FileInfo(cache).Length;
        if(length<=0||length>maximum)throw new IOException("The cache file is empty or larger than the game's cache size.");
        Directory.CreateDirectory(store);
        if(new DirectoryInfo(store).Attributes.HasFlag(FileAttributes.ReparsePoint))throw new IOException("The backup folder is a link.");
        string file=Path.Combine(store,DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff")+"-"+Guid.NewGuid().ToString("N")+".cache");
        using(var input=new FileStream(cache,FileMode.Open,FileAccess.Read,FileShare.Read))
        using(var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None))input.CopyTo(output);
        string hash=Hash(file);
        if(Hash(cache)!=hash){File.Delete(file);throw new IOException("The cache changed while it was being copied.");}
        File.WriteAllText(file+".sha256",hash);
        return file;
    }

    public void Restore(string backup) {
        if(!string.Equals(Path.GetDirectoryName(Path.GetFullPath(backup)),Path.GetFullPath(store),StringComparison.OrdinalIgnoreCase))
            throw new IOException("This backup belongs to another game or driver.");
        Plain(backup);
        string expected=File.ReadAllText(backup+".sha256").Trim();
        long length=new FileInfo(backup).Length;
        if(length<=0||length>maximum||Hash(backup)!=expected)throw new IOException("The backup is damaged or larger than the game's cache size.");
        Save();
        string temporary=cache+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {
            File.Copy(backup,temporary,false);
            if(Hash(temporary)!=expected)throw new IOException("The restored copy could not be verified.");
            File.Replace(temporary,cache,null);
        } finally { if(File.Exists(temporary))File.Delete(temporary); }
    }

    static void Plain(string path) {
        var file=new FileInfo(path);
        if(!file.Exists||file.Attributes.HasFlag(FileAttributes.ReparsePoint))throw new IOException("The file is missing or is a link: "+path);
    }
    static string Hash(string path) {
        using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        return Convert.ToHexString(SHA256.HashData(stream));
    }
}
