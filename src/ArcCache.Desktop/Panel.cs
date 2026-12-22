using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using ArcCap;

namespace ArcDesktop {
class Plot:Control {
    public double[] Data=new double[0];
    public double Max;
    public Plot(){DoubleBuffered=true;Height=84;Width=760;}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;
        g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        for(int i=1;i<=4;i++)using(var p=new Pen(Color.FromArgb(57,63,72)))g.DrawLine(p,0,i*(Height-1)/4,Width,i*(Height-1)/4);
        if(Data.Length==0){TextRenderer.DrawText(g,"Очікування даних",Font,ClientRectangle,Color.LightGray);return;}
        double max=Math.Max(1,Max>0?Max:Data.Max());
        var points=Data.Select((x,i)=>new PointF(i*(Width-2f)/Math.Max(1,Data.Length-1),(Height-5)*(float)(1-Math.Min(1,x/max))+2)).ToArray();
        using(var p=new Pen(Color.FromArgb(86,211,193),2)){
            if(points.Length>1)g.DrawLines(p,points);
            var end=points.Last();g.FillEllipse(p.Brush,end.X-3,end.Y-3,6,6);
        }
    }
}
class Dashboard:Form {
    readonly Color card=Color.FromArgb(35,39,47),ink=Color.FromArgb(238,241,245),muted=Color.FromArgb(185,194,205);
    readonly FlowLayoutPanel body=new FlowLayoutPanel();
    readonly ComboBox games=new ComboBox();
    readonly Timer timer=new Timer{Interval=3000};
    readonly NotifyIcon alert=new NotifyIcon{Icon=SystemIcons.Information,Text="ArcCache"};
    readonly List<Tuple<DateTime,long>> history=new List<Tuple<DateTime,long>>();
    readonly List<Button> buttons=new List<Button>();
    Label usage,session,driver,warning,info,performance,report,status,backupLabel;
    Button restore,save,prepare,test,apply;
    Plot growth,frames;
    GameState game;
    Metrics before,after;
    long baseline;
    int pid,tick;
    bool busy,notified;
    DateTime clear;
    string home=AppDomain.CurrentDomain.BaseDirectory;
    FlowLayoutPanel Row(Control parent,Color bg,int padding){
        var row=new FlowLayoutPanel{AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,BackColor=bg,Padding=new Padding(padding),Margin=new Padding(0,0,0,10),WrapContents=true};
        parent.Controls.Add(row);return row;
    }
    FlowLayoutPanel Section(string title){
        var box=Row(body,card,16);box.FlowDirection=FlowDirection.TopDown;
        TextLine(box,title,13,true);return box;
    }
    Label TextLine(Control parent,string text,float size=10,bool bold=false){
        var label=new Label{Text=text,AutoSize=true,MaximumSize=new Size(758,0),ForeColor=bold?ink:muted,
            Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular),Margin=new Padding(3,2,3,6)};
        parent.Controls.Add(label);return label;
    }
    Button ActionButton(Control parent,string title,Action action,bool primary=false){
        var b=new Button{Text=title,AutoSize=true,MinimumSize=new Size(0,34),FlatStyle=FlatStyle.Flat,
            BackColor=primary?Color.FromArgb(248,152,110):Color.FromArgb(52,58,69),ForeColor=primary?Color.Black:ink,Padding=new Padding(8,2,8,2)};
        b.FlatAppearance.BorderSize=0;b.Click+=(s,e)=>{try{action();}catch(Exception x){Error(x);}};
        buttons.Add(b);parent.Controls.Add(b);return b;
    }
    public Dashboard(){
        Text="ArcCache · Моніторинг";BackColor=Color.FromArgb(22,25,31);ForeColor=ink;
        Font=new Font("Segoe UI",10);ClientSize=new Size(900,870);MinimumSize=new Size(760,560);
        AutoScaleMode=AutoScaleMode.Dpi;StartPosition=FormStartPosition.CenterScreen;
        body.Dock=DockStyle.Fill;body.AutoScroll=true;body.WrapContents=false;body.FlowDirection=FlowDirection.TopDown;body.Padding=new Padding(22);
        Controls.Add(body);
        var header=Row(body,BackColor,0);
        TextLine(header,"ARC CACHE    /    Моніторинг",16,true);
        games.DropDownStyle=ComboBoxStyle.DropDownList;games.Width=230;games.BackColor=card;games.ForeColor=ink;games.FlatStyle=FlatStyle.Flat;header.Controls.Add(games);
        ActionButton(header,"Оновити",Reload);
        ActionButton(header,"Відкрити ArcCache",()=>Process.Start(Path.Combine(home,"ArcCache.exe")),true);
        var live=Section("Кеш гри");
        usage=TextLine(live,"Виберіть налаштовану гру",18,true);
        session=TextLine(live,"");
        growth=new Plot();live.Controls.Add(growth);
        driver=TextLine(live,"");warning=TextLine(live,"");warning.ForeColor=Color.FromArgb(255,187,117);
        var copy=Section("Копія драйвера");
        info=TextLine(copy,"");
        var actions=Row(copy,card,0);
        test=ActionButton(actions,"1. Перевірити 3 ГіБ",()=>Trial(false));
        apply=ActionButton(actions,"2. Застосувати 3 ГіБ",()=>Trial(true));
        prepare=ActionButton(actions,"Підготувати шейдери PoE 2",Compile);
        report=TextLine(copy,"");
        var backups=Section("Резервні копії");
        backupLabel=TextLine(backups,"");
        var br=Row(backups,card,0);
        save=ActionButton(br,"Створити копію",()=>Job("Збереження…",g=>{g.Save();return "Копію збережено";}));
        restore=ActionButton(br,"Відновити останню",Restore);
        var stats=Section("Час кадру · мс");
        performance=TextLine(stats,"Завантажте два звіти PresentMon для тієї самої гри.");
        frames=new Plot();stats.Controls.Add(frames);
        var pr=Row(stats,card,0);
        ActionButton(pr,"До · CSV",()=>Import(false));
        ActionButton(pr,"Після · CSV",()=>Import(true));
        status=TextLine(this,"");status.AutoSize=false;status.Height=27;status.Dock=DockStyle.Bottom;status.ForeColor=ink;
        games.SelectedIndexChanged+=(s,e)=>SelectGame();
        timer.Tick+=(s,e)=>{try{Sample();}catch(Exception x){timer.Stop();Error(x);}};
        Shown+=(s,e)=>{Reload();timer.Start();};
        FormClosing+=(s,e)=>{if(busy){e.Cancel=true;status.Text="Зачекайте до завершення операції.";}};FormClosed+=(s,e)=>alert.Dispose();
        body.Resize+=(s,e)=>Fit();Fit();
    }
    void Fit(){
        int width=Math.Max(625,Math.Min(1030,body.ClientSize.Width-68));
        foreach(Control c in body.Controls){c.MinimumSize=new Size(width,0);c.MaximumSize=new Size(width,0);
            foreach(Control item in c.Controls)if(item is FlowLayoutPanel)item.MaximumSize=new Size(width-40,0);}
        growth.Width=frames.Width=width-40;
    }
    void Reload(){
        var selected=game==null?null:game.Receipt;
        games.Items.Clear();
        string root=Path.Combine(GameState.Root,"games");
        if(Directory.Exists(root))foreach(string file in Directory.GetFiles(root,"*.json")){
            try{games.Items.Add(GameState.Load(file));}catch(Exception x){Debug.WriteLine(x);}
        }
        if(games.Items.Count>0)games.SelectedItem=games.Items.Cast<GameState>().FirstOrDefault(g=>g.Receipt==selected)??games.Items[0];
        else SelectGame();
    }
    void SelectGame(){
        game=games.SelectedItem as GameState;
        history.Clear();notified=false;pid=0;tick=0;
        baseline=game==null?-1:game.Bytes;before=after=null;
        frames.Data=new double[0];frames.Invalidate();
        performance.Text="Звіти PresentMon · FrameTime або MsBetweenPresents · мінімум 100 кадрів";
        report.Text="";Sample();
    }
    void Sample(){
        if(!busy&&DateTime.UtcNow>clear)status.Text="";
        if(busy)return;
        var g=game;
        bool present=g!=null;
        if(present){
            g.Sample(++tick%10==0);
            if(g.Pid!=pid){pid=g.Pid;baseline=g.Bytes;history.Clear();}
        }
        bool known=present&&g.Bytes>=0;
        save.Visible=known&&g.CanEdit;
        restore.Visible=save.Visible&&g.Latest()!=null;
        prepare.Visible=save.Visible&&g.Poe&&g.Verified&&g.Configured==Xe1Patch.FourGiB9261;
        test.Visible=present&&g.Current&&g.Pid==0&&g.MiB!=3072;
        apply.Visible=test.Visible&&tested==g.Original&&save.Visible;
        if(!known){
            usage.Text=present?"Файл кешу не визначено":"Немає налаштованих ігор Xe1 9261";
            session.Text="Відкрийте ArcCache, щоб перевірити налаштування.";
            growth.Data=new double[0];growth.Invalidate();
        }else{
            var now=DateTime.UtcNow;
            if(baseline<0)baseline=g.Bytes;
            history.Add(Tuple.Create(now,g.Bytes));
            history.RemoveAll(x=>(now-x.Item1).TotalMinutes>15);
            var start=history.First(x=>(now-x.Item1).TotalSeconds<=60);
            double minutes=(now-start.Item1).TotalMinutes;
            double percent=100.0*g.Bytes/(g.MiB*1048576L);
            usage.Text=String.Format("{0:N1} / {1:N0} МіБ     {2:N1} %",g.Bytes/1048576.0,g.MiB,percent);
            session.Text=String.Format("{0} {1:+0.0;-0.0;0} МіБ     ·     {2}     ·     графік за 15 хв",pid>0?"За час спостереження в грі":"Від відкриття панелі",(g.Bytes-baseline)/1048576.0,
                minutes<.05?"Збір даних":((g.Bytes-start.Item2)/1048576.0/minutes).ToString("0.0")+" МіБ/хв");
            growth.Max=g.MiB;growth.Data=history.Select(x=>x.Item2/1048576.0).ToArray();growth.Invalidate();
            if(percent>=90&&!notified){alert.Visible=true;alert.ShowBalloonTip(5000,"ArcCache",g.Name+" · кеш заповнено на 90% або більше",ToolTipIcon.Warning);notified=true;}
            if(percent<90)notified=false;
        }
        driver.Text=!present?"":("Налаштовано "+GameState.Version(g.Configured)+"    ·    "+(pid==0?"Гру закрито":g.Actual==null?"Завантаження не підтверджено":"Завантажено "+GameState.Version(g.Actual)));
        warning.Text=!present?"":!g.Current?"Драйвер змінився. Потрібна повторна перевірка.":pid>0&&g.Actual!=null&&g.Actual!=g.Configured?"Завантажено іншу копію.":g.MiB==4096?"З повним кешем 4 ГіБ вихід із гри може тривати довго.":"";
        info.Text=!present?"Налаштування ігор доступне в ArcCache.":!g.Current?"Зміни заблоковано до перевірки.":pid!=0?"Для змін закрийте гру.":g.MiB==3072?"✓ 3 ГіБ налаштовано. Інші розміри доступні в ArcCache.":tested==g.Original?"✓ 1. Окрему перевірку пройдено.":"3 ГіБ · експериментальний режим. Спочатку перевірте окрему копію.";
        backupLabel.Text=!known?"Потрібен пов’язаний файл кешу.":!save.Visible?"Збереження доступне для сумісного кешу після закриття гри.":restore.Visible?"Остання копія · "+File.GetLastWriteTime(g.Latest()).ToString("g"):"Перед змінами в панелі копія створюється автоматично.";
    }
    string tested;
    void Error(Exception e){MessageBox.Show(this,e.Message,"ArcCache · Помилка",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
    bool Allow(string text){return MessageBox.Show(this,text,"ArcCache",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)==DialogResult.Yes;}
    async void Job(string label,Func<GameState,string> run){
        if(game==null||busy)return;
        var path=game.Receipt;
        busy=true;games.Enabled=false;foreach(var b in buttons)b.Visible=false;
        report.Text=label;
        try{
            string result=await Task.Run(()=>run(GameState.Load(path)));
            busy=false;Reload();status.Text=result;clear=DateTime.UtcNow.AddSeconds(5);report.Text=result;
        }catch(Exception x){Error(x);report.Text="Операцію перервано.";}
        finally{busy=false;games.Enabled=true;foreach(var b in buttons)b.Visible=true;Sample();}
    }
    void Restore(){
        var file=game.Latest();if(file==null||!Allow("Відновити кеш за "+File.GetLastWriteTime(file).ToString("g")+"? Поточні дані буде збережено окремо."))return;
        Job("Відновлення…",g=>{
            if(g.Latest()!=file)throw new IOException("Перелік копій змінився.");
            var backup=g.Save();
            g.ReplaceFrom(file,File.ReadAllText(file+".sha256"),File.ReadAllText(backup+".sha256"));
            return "Кеш відновлено";
        });
    }
    void Compile(){
        if(!Allow("Зберегти резервну копію та додати перевірені обчислювальні конвеєри до кешу PoE 2? Не запускайте гру до завершення. Використання даних грою не гарантовано."))return;
        Job("1. Резервне копіювання…",g=>Prepare.Compute(g,s=>BeginInvoke(new Action(()=>report.Text=s))));
    }
    void Trial(bool change){
        if(!Allow((change?"Змінити копію драйвера для "+game.Name+"? Античит може заблокувати обліковий запис.":"Перевірити окрему непідписану копію драйвера 3 ГіБ на цьому ПК?")+" Експериментальна функція."))return;
        Job(change?"2. Застосування…":"1. Перевірка…",g=>{
            if(!g.Current||g.Pid!=0)throw new IOException("Перевірте драйвер і закрийте гру.");
            if(change)g.Save();
            var json=new JavaScriptSerializer{MaxJsonLength=16777216};
            var si=new ProcessStartInfo(Path.Combine(home,"ArcCache.SafetyEngine.exe")){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true};
            using(var p=Process.Start(si)){
                var output=p.StandardOutput.ReadToEndAsync();var errors=p.StandardError.ReadToEndAsync();
                p.StandardInput.Write(json.Serialize(new{Action=change?"ChangeGameTrial":"TryDriverTrial",ReceiptPath=g.Receipt,DriverFile=g.Installed,MiB=3072,Confirmed=true,RiskConfirmed=true}));p.StandardInput.Close();
                p.WaitForExit();var r=json.Deserialize<Dictionary<string,object>>(output.Result);
                if(!(bool)r["Ok"])throw new IOException((string)r["Message"]);
                if(!change){var data=(Dictionary<string,object>)r["Data"];if(!(bool)data["Passed"])throw new IOException((string)data["Summary"]);tested=g.Original;}
            }
            return change?"Готово · перевірте запуск гри в ArcCache":"✓ 1. Перевірку пройдено";
        });
    }
    void Import(bool second){
        if(game==null)throw new IOException("Спочатку виберіть гру.");
        using(var picker=new OpenFileDialog{Filter="PresentMon (*.csv)|*.csv"}){
            if(picker.ShowDialog()!=DialogResult.OK)return;
            var m=Metrics.Csv(picker.FileName,game.Exe);
            if(second)after=m;else before=m;
            Func<Metrics,string> fmt=a=>a==null?"—":String.Format("{0:F1} FPS · 1% low {1:F1}",a.Average,a.Low);
            performance.Text="До  "+fmt(before)+"     /     Після  "+fmt(after)+"     ·     Графік "+(second?"після":"до");
            int step=Math.Max(1,m.Frames.Length/600);
            frames.Data=Enumerable.Range(0,(m.Frames.Length+step-1)/step).Select(i=>m.Frames.Skip(i*step).Take(step).Max()).ToArray();frames.Invalidate();
        }
    }
    [STAThread] public static void Main(string[] args){
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        bool first;
        using(var instance=new System.Threading.Mutex(true,@"Local\ArcCache.UA.9261",out first)){
            if(first)Application.Run(new Dashboard());
            else MessageBox.Show("Панель уже відкрита.","ArcCache");
        }
    }
}
}
