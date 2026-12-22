namespace ArcCache.Core;
public sealed record IntroductionScreen(string Title,string Body,string[] Points,string Note);
public sealed class Introduction {
 // Raise Version when the screens change, so everyone sees the new introduction once.
 const string Version="3";
 readonly string path;
 public Introduction(string root){path=Path.Combine(root,"introduction-version.txt");}
 public static readonly IntroductionScreen[] Screens=[
  new(UiLanguage.Get("Intro0"),
   UiLanguage.Get("Intro1"),
   [UiLanguage.Get("Intro2"),
    UiLanguage.Get("Intro3"),
    UiLanguage.Get("Intro4")],
   UiLanguage.Get("Intro5")),
  new(UiLanguage.Get("Intro6"),
   UiLanguage.Get("Intro7"),
   [UiLanguage.Get("Intro8"),
    UiLanguage.Get("Intro9"),
    UiLanguage.Get("Intro10"),
    UiLanguage.Get("Intro11")],
   UiLanguage.Get("Intro12")),
  new(UiLanguage.Get("Intro13"),
   UiLanguage.Get("Intro14"),
   [UiLanguage.Get("Intro15"),
    UiLanguage.Get("Intro16"),
    UiLanguage.Get("Intro17"),
    UiLanguage.Get("Intro18"),
    UiLanguage.Get("Intro19")],
   UiLanguage.Get("Intro20"))];
 public bool ShouldShow {get{try{return !File.Exists(path)||new FileInfo(path).Length>16||File.ReadAllText(path).Trim()!=Version;}catch(IOException){return true;}catch(UnauthorizedAccessException){return true;}}}
 public void Dismiss(){Directory.CreateDirectory(Path.GetDirectoryName(path)!);File.WriteAllText(path,Version);}
}
