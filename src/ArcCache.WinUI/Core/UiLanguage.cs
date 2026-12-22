using System.Globalization;
using System.Text.Json;
namespace ArcCache.Core;

public sealed record LanguagePack(string Name,string Culture,Dictionary<string,string> Strings,
    bool Fallback=false) {
    public string Code {get;internal set;}="";
    public override string ToString()=>Name;
}

public sealed class LanguageCatalog {
    readonly LanguagePack fallback;
    readonly string? preference;
    public IReadOnlyList<LanguagePack> Packs {get;}
    public LanguagePack Active {get;}
    public LanguagePack Saved {get;private set;}

    public LanguageCatalog(string directory,string? root=null){
        preference=root==null?null:Path.Combine(root,"language.txt");
        var packs=new List<LanguagePack>();
        if(Directory.Exists(directory))
        foreach(var path in Directory.EnumerateFiles(directory,"*.json").Order(StringComparer.OrdinalIgnoreCase)){
            try{
                var pack=JsonSerializer.Deserialize<LanguagePack>(File.ReadAllText(path));
                if(pack?.Strings==null||string.IsNullOrWhiteSpace(pack.Name)||string.IsNullOrWhiteSpace(pack.Culture))continue;
                _=CultureInfo.GetCultureInfo(pack.Culture);
                pack.Code=Path.GetFileNameWithoutExtension(path);
                packs.Add(pack);
            }catch(Exception e) when(e is IOException or JsonException or UnauthorizedAccessException or CultureNotFoundException){}
        }
        Packs=packs;
        fallback=packs.FirstOrDefault(p=>p.Fallback)??packs.FirstOrDefault()??new("","",new());
        string? code=null;
        if(preference!=null)try{code=File.ReadAllText(preference).Trim();}
        catch(Exception e) when(e is IOException or UnauthorizedAccessException){}
        Saved=Active=packs.FirstOrDefault(p=>p.Code==code)??fallback;
    }
    public bool Save(LanguagePack pack){
        if(preference==null||!Packs.Contains(pack))return false;
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(preference)!);
            File.WriteAllText(preference,pack.Code);
            Saved=pack;return true;
        }catch(Exception e) when(e is IOException or UnauthorizedAccessException){return false;}
    }
    public string Get(string key)=>Active.Strings.GetValueOrDefault(key)??fallback.Strings.GetValueOrDefault(key)??key;
    public string Format(string key,params object[] values){
        try{return string.Format(CultureInfo.GetCultureInfo(Active.Culture),Get(key),values);}
        catch(FormatException){return string.Format(CultureInfo.InvariantCulture,fallback.Strings.GetValueOrDefault(key)??key,values);}
    }
}

public static class UiLanguage {
    static string DirectoryPath=>Path.Combine(AppContext.BaseDirectory,"Languages");
    static LanguageCatalog? catalog;
    public static LanguageCatalog Catalog=>catalog??=new(DirectoryPath);
    public static void Initialize(string root)=>catalog=new(DirectoryPath,root);
    public static string Get(string key)=>Catalog.Get(key);
    public static string Format(string key,params object[] values)=>Catalog.Format(key,values);
    /// <summary>A number written with the decimal separator of the chosen interface language.</summary>
    public static string Number(double value,string format)=>value.ToString(format,CultureInfo.GetCultureInfo(Catalog.Active.Culture));
}
