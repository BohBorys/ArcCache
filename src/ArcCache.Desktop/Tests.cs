using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
namespace ArcDesktop {
class Tests {
 [STAThread] static void Main(){
  Application.EnableVisualStyles();
  var dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"QA-"+Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(dir);
  string csv=Path.Combine(dir,"frames.csv");
  File.WriteAllLines(csv,new[]{"Application,FrameTime,SwapChainAddress","other.exe,100,1","sample.exe,50,1"}.Concat(Enumerable.Repeat("sample.exe,10,1",99)));
  var m=Metrics.Csv(csv,"sample.exe");
  if(m.Frames.Length!=100||m.Low!=20||Math.Abs(m.Average-100000.0/1040)>.001)throw new Exception("FPS");
  Console.WriteLine("FPS OK");
  try{Metrics.From(new double[99]);throw new Exception("Short sample");}catch(InvalidDataException){}
  using(var panel=new Dashboard()){
   panel.CreateControl();panel.PerformLayout();
   Console.WriteLine("Panel OK");
  }
  GameState.Root=GameState.Intel=dir;
  string source=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),@"AppData\Local\IntelArcCacheCap");
  string receipt=Path.Combine(source,@"games\steam-2694490.json");
  if(File.Exists(receipt)){
   File.Copy(Path.Combine(source,"cache-files.json"),Path.Combine(dir,"cache-files.json"));
   var game=GameState.Load(receipt);
   if(!game.Poe||!game.Current||game.Cache==null||Path.GetDirectoryName(game.Cache)!=dir)throw new Exception("Mapping");
   Console.WriteLine("PoE receipt {0} verified {1}, current {2}",game.MiB,game.Verified,game.Current);
   if(game.Pid==0){
    File.WriteAllText(game.Cache,"fixture");
    var backup=game.Save();
    File.WriteAllText(game.Cache,"modified");
    game.ReplaceFrom(backup,File.ReadAllText(backup+".sha256"),GameState.Digest(game.Cache));
    if(File.ReadAllText(game.Cache)!="fixture")throw new Exception("Restore");
    Console.WriteLine("Fixture backup + restore OK");
   }
  }
 }
}
}
