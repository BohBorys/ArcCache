using ArcCache.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media.Imaging;
using System.Diagnostics;
using System.Text.Json;
using Windows.Storage.Pickers;
using Windows.Graphics.Imaging;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Runtime.InteropServices;
namespace ArcCache;
public partial class MainWindow : Window {
    readonly AppStore store=new();
    DiagnosticLog? diagnostics;
    bool initializingDiagnostics;
    readonly SafetyClient safety=new(Path.Combine(AppContext.BaseDirectory,"ArcCache.SafetyEngine.exe"));
    IReadOnlyList<SteamGame> games=[];
    SteamGame? selected;
    ReceiptState? selectedReceipt;
    GameSetupState? setupState;
    bool fillingGraphics;
    string? successfulTrial,successfulTrialDriver;
    string? loadedCapabilityDriver;
    bool TrialMode=>selectedReceipt?.Trial==true||successfulTrial!=null&&(!driverOriginal||successfulTrialDriver is "igd12um64xe3.dll" or "igd12um64xeh.dll");
    readonly Dictionary<int,DriverLimitCapability> limitCapabilities=[];
    readonly Dictionary<int,DriverLimitCapability> trialLimitCapabilities=[];
    bool GameDriverReady=>selectedReceipt!=null&&selectedReceipt.Status!="removed"?(selectedReceipt.Trial?successfulTrial!=null:driverOriginal&&successfulTrialDriver is not ("igd12um64xe3.dll" or "igd12um64xeh.dll")):driverOriginal||successfulTrial!=null;
    GameGuide? gameGuide;
    int introductionIndex;
    bool introductionVisible;
    bool busy,driverOriginal,routingReady,receiptValid,recordValid;
    bool isAdministrator,routingTurnOffAvailable,routingTurnOffRestart,windowsManageOpen;string[] gamesUsingCopies=[];long driverTestsBytes=-1;readonly bool vanguardInstalled=AntiCheatHints.VanguardInstalled();
    static string VanguardNote=>UiLanguage.Get("RiotVanguardIsInstalledOnThisPCWhileGame");
    string? steamRoot;
    Process? cacheMonitor;
    bool safetyAllowed;
    ScsKillerBridge? scs;
    CancellationTokenSource? scsCancellation;
    ScsKillerInfo? scsInfo;bool scsInfoChecking,scsOptionsLoading;string? scsProgressGameKey;
    Dictionary<string,ScsKillerGameStatus> scsStatuses=new(StringComparer.OrdinalIgnoreCase);string? scsStatusPath;
    CacheFileMap? cacheFiles;
    CancellationTokenSource? driverTrialCancellation;
    int trialProgressPercent;
    string trialProgressStage="";
    readonly DispatcherTimer driverWatchTimer=new(){Interval=TimeSpan.FromSeconds(30)};
    readonly DispatcherTimer footerStatusTimer=new(){Interval=TimeSpan.FromSeconds(5)};
    string driverIdentity="";bool checkingDriver,closing;
    string homeAdapter="Intel graphics",homeVersion="";
    GraphicsCheckState graphicsCheckState=GraphicsCheckState.NotRun;
    GraphicsDriverState graphicsDriverState=GraphicsDriverState.Unknown;
    GraphicsWindowsState graphicsWindowsState=GraphicsWindowsState.Unknown;
    GraphicsCopyTestState graphicsCopyTestState=GraphicsCopyTestState.NotRun;
    GraphicsPageState? graphicsPageState;
    GraphicsPageInputs? statePreviewInput=null;
    bool developerStatePreview=false;
#if DEBUG
    bool developerSizePreview;
    string? developerSizePreviewKey;
#endif
    int? previewSizeMiB;
    ulong installedRamBytes;
    bool developerMyGamesPreview=false;
    MyGamesPageInputs? myGamesPreviewInput=null;
    MyGamesPageState? myGamesPageState;
    MyGamesLoadResult gameLoadResult=MyGamesLoadResult.Unknown;
    LocalModBlocker? activeModBlocker;
    string? activeModBlockerGameKey;
    // Mod blocks found per game this session: a block is found only while the game runs, so choosing another game and
    // coming back must not forget it. Kept while the file is there (and, for SCSKiller's recorder, still the older kind).
    readonly Dictionary<string,LocalModBlocker> knownBlockers=new();
    void RestoreBlocker(SteamGame? game){
        if(activeModBlocker is not null&&activeModBlockerGameKey is not null)knownBlockers[activeModBlockerGameKey]=activeModBlocker;
        activeModBlocker=null;activeModBlockerGameKey=null;
        if(game is null||!knownBlockers.TryGetValue(game.Key,out var known))return;
        bool still=known.IsDirectory?Directory.Exists(known.Path):File.Exists(known.Path)&&!ScsKillerBridge.IsDotLocalAware(known.Path);
        if(still){activeModBlocker=known;activeModBlockerGameKey=game.Key;}else knownBlockers.Remove(game.Key);
    }
    void ForgetBlocker(){if(activeModBlockerGameKey is not null)knownBlockers.Remove(activeModBlockerGameKey);activeModBlocker=null;activeModBlockerGameKey=null;}
    bool setupOperationRunning;
    int myGamesChangeStep;
    int selectedCacheMiB=512;
    bool chipChoiceConfirmed;
    readonly DispatcherTimer discoveryTimer=new(){Interval=TimeSpan.FromSeconds(4)};
    // The game whose driver copy was confirmed loading; while it runs, polling only checks that it is still running.
    string? observedRunningExe; // the selected game's run the page has seen; null = not running (or not seen yet)
    static string GameClosedMessage=>UiLanguage.Get("ThisGameIsNotRunningStartItThroughIts");
    string discoveryMessage="";
    bool preview;
    readonly Dictionary<string,int> desiredLimits=new();
    bool updatingChoice, synchronizingSelection, backgroundCheck;
    string? activePageTag;
    string lastBackgroundError="", displayedArtwork="";
    int foregroundRuns, backgroundPolls, previewWatchSeconds;
    public MainWindow() {
        UiLanguage.Initialize(store.Root);
        InitializeComponent();ConfigureLanguage();ExtendsContentIntoTitleBar=true;SetTitleBar(TitleArea);
        safety.Progress=(percent,message)=>DispatcherQueue.TryEnqueue(()=>TrialUpdate(percent,message));
        trendTimer.Tick+=(_,_)=>RefreshTrend();
        graphicsStatsTimer.Tick+=async (_,_)=>{if(!busy)await GraphicsStats();};
        footerStatusTimer.Tick+=(_,_)=>{if(!busy)FooterStatus.Text=string.Empty;footerStatusTimer.Stop();};
#if DEBUG
        string? stateArg=Environment.GetCommandLineArgs().FirstOrDefault(a=>a.StartsWith("--preview-state=",StringComparison.Ordinal));
        if(stateArg is not null){preview=true;string key=stateArg["--preview-state=".Length..];var gameRow=MyGamesPageStates.StateTable.FirstOrDefault(r=>r.Key==key);if(gameRow.Key is not null){developerStatePreview=true;developerMyGamesPreview=true;myGamesPreviewInput=gameRow.Input;}else if(SizePickerPreviewStates.Contains(key)){developerStatePreview=true;developerSizePreview=true;developerSizePreviewKey=key;}else{developerStatePreview=true;var selectedRow=GraphicsPageState.StateTable.FirstOrDefault(r=>r.Key==key);if(selectedRow.Key is null)selectedRow=GraphicsPageState.StateTable.First(r=>r.Key=="check-failed");statePreviewInput=selectedRow.Input;}}
#endif
#if DEBUG
        AppWindow.Resize(stateArg is null?new Windows.Graphics.SizeInt32(1320,940):new Windows.Graphics.SizeInt32(1614,1007));
        Nav.SelectedItem=developerMyGamesPreview?LibraryNav:HomeNav;
        if(developerMyGamesPreview)HomeNav.UseSystemFocusVisuals=false;
#else
        AppWindow.Resize(new Windows.Graphics.SizeInt32(1320,940));
        Nav.SelectedItem=HomeNav;
#endif
        AppWindow.Closing+=(_,e)=>{if(busy)e.Cancel=true;else if(scsRunning&&!closeAfterScs){e.Cancel=true;DispatcherQueue.TryEnqueue(async()=>await CloseDuringScs());}else{closing=true;trendTimer.Stop();graphicsStatsTimer.Stop();discoveryTimer.Stop();driverWatchTimer.Stop();footerStatusTimer.Stop();overlayWatchTimer.Stop();StopCacheMonitor();}};
#if DEBUG
        if(stateArg is not null){Root.Loaded+=(_,_)=>{if(developerMyGamesPreview){string key=stateArg["--preview-state=".Length..];var row=MyGamesPageStates.StateTable.First(r=>r.Key==key);LoadMyGamesPreview(row.Input,row.Key);}else if(developerSizePreview)LoadSizePickerPreview(developerSizePreviewKey!);else LoadDeveloperStatePreview(statePreviewInput!,stateArg["--preview-state=".Length..]);};return;}
#endif
        diagnostics=new DiagnosticLog(store.Root,Environment.GetCommandLineArgs().Contains("--debug"));
        safety.Diagnostic=diagnostics.Write;initializingDiagnostics=true;DiagnosticToggle.IsOn=diagnostics.Enabled;initializingDiagnostics=false;
        diagnostics.Write("session-start",new{Version=typeof(MainWindow).Assembly.GetName().Version?.ToString(),OS=Environment.OSVersion.ToString(),Runtime=Environment.Version.ToString(),Variant=typeof(MainWindow).Assembly.GetName().Name});
        Root.Loaded+=async (_,_)=>{await Run(UiLanguage.Get("ReadingYourGameLibraries"),LoadLibrary);if(!preview){driverWatchTimer.Start();if(new Introduction(store.Root).ShouldShow)ShowIntroduction();else if(Environment.GetCommandLineArgs().Contains("--open-graphics"))NavigateTo("Driver");}};
        driverWatchTimer.Tick+=async (_,_)=>await CheckDriverChanged();
        Activated+=async (_,e)=>{if(e.WindowActivationState!=WindowActivationState.Deactivated)await CheckDriverChanged();};
        discoveryTimer.Tick+=async (_,_)=>await PollGame();
        try{scs=new ScsKillerBridge(Path.Combine(store.Root,"scskiller-bridge.json")).Load();string bundled=Path.Combine(AppContext.BaseDirectory,"SCSKiller","cli","scskiller.exe");if(scs.CliPath==null&&File.Exists(bundled))scs.SelectCli(bundled);ScsPath.Text=scs.CliPath??UiLanguage.Get("ChooseTheScskillerCommandlineProgramScskillerexe");}catch(Exception e){Log("SCSKiller configuration could not be read: "+e.Message);scs=new ScsKillerBridge(Path.Combine(store.Root,"scskiller-bridge.json"));}
        scsStatusPath=Path.Combine(store.Root,"scskiller-status.json");scsStatuses=ScsPresentation.LoadStatuses(scsStatusPath);
        overlayWatchTimer.Tick+=async (_,_)=>await WatchForGames();LoadOverlaySettings();
        cacheFiles=new CacheFileMap(Path.Combine(store.Root,"cache-files.json"));sightings=new AntiCheatSightings(Path.Combine(store.Root,"anticheat-sightings.json"));hintCache=new AntiCheatHintCache(Path.Combine(store.Root,"anticheat-hints.json"));overrides=new AntiCheatOverrides(Path.Combine(store.Root,"anticheat-overrides.json"));ShowScsOptions();DispatcherQueue.TryEnqueue(async()=>await RefreshScsInfo());
    }
#if DEBUG
    void LoadDeveloperStatePreview(GraphicsPageInputs input,string requestedKey){
        string selectedKey=GraphicsPageState.StateTable.FirstOrDefault(r=>r.Key==requestedKey).Key;
        graphicsCheckState=input.Check;graphicsDriverState=input.Driver;graphicsWindowsState=input.Windows;graphicsCopyTestState=input.CopyTest;
        chipChoiceConfirmed=input.ChipSelectionComplete;
        homeAdapter=input.ChipName;homeVersion=input.DriverVersion;driverOriginal=input.Driver==GraphicsDriverState.Checked;
        successfulTrial=input.Driver==GraphicsDriverState.UncheckedTestable&&input.CopyTest==GraphicsCopyTestState.Passed?"debug-preview-driver-copy":null;
        successfulTrialDriver="igd12um64xe2.dll";routingReady=input.Windows==GraphicsWindowsState.On;
        string cacheSizes=input.AvailableSizes;
        fillingGraphics=true;try{var chips=input.MultipleChips?new[]{new GraphicsChipChoice("preview-arc-b580","Intel Arc B580","32.0.101.9150"),new GraphicsChipChoice("preview-xe-igpu","Intel Xe integrated graphics","32.0.101.9150")}:new[]{new GraphicsChipChoice("preview-chip",input.ChipName,input.DriverVersion)};GraphicsChoice.ItemsSource=chips;GraphicsChoice.SelectedItem=chips[0];}finally{fillingGraphics=false;}
        var fakeFiles=new[]{new TrialFileChoice("igd12um64xe2.dll", "preview/igd12um64xe2.dll"),new TrialFileChoice("igd12um64xe3.dll", "preview/igd12um64xe3.dll"),new TrialFileChoice("igd12um64xeh.dll", "preview/igd12um64xeh.dll")};fillingTrial=true;try{TrialFile.ItemsSource=fakeFiles;TrialFile.SelectedItem=fakeFiles[0];}finally{fillingTrial=false;}
        DriverDetailsSummary.Text=input.Driver==GraphicsDriverState.Checked
            ?"The exact installed driver is on the checked list. Files marked 'direct setup allowed' can prepare game copies."
            :input.CopyTest==GraphicsCopyTestState.Passed
                ?"The installed files below are unchanged and are not approved for direct game setup. The driver copy passed its check and is available for game-specific copies."
                :"Only a file marked 'direct setup allowed' can prepare a game copy. This preview does not inspect installed driver files.";
        DriverDetails.Text=$"PREVIEW DATA · {input.ChipName} · Driver {input.DriverVersion}\nigd12um64xe2.dll · direct setup allowed: {(input.Driver==GraphicsDriverState.Checked?"Yes":"No")}\nigd12um64xe3.dll · direct setup allowed: No\nigd12um64xeh.dll · direct setup allowed: No\nAvailable cache sizes for this state: {cacheSizes}";
        TrialLog.Text=input.CopyTest is GraphicsCopyTestState.Failed or GraphicsCopyTestState.Stopped
            ?"PREVIEW DATA\nThe driver-copy check did not pass. No files were changed."
            :string.Empty;
        TrialLogTitle.Text=string.IsNullOrWhiteSpace(TrialLog.Text)?"Test log · no entries yet":"Test log";
        TrialLog.Visibility=string.IsNullOrWhiteSpace(TrialLog.Text)?Visibility.Collapsed:Visibility.Visible;
        TrialProgress.Value=input.CopyTest==GraphicsCopyTestState.Passed?100:input.CopyTestProgress;
        TrialProgress.IsIndeterminate=input.CopyTest==GraphicsCopyTestState.Running;
        TrialStage.Text=input.CopyTest==GraphicsCopyTestState.Passed?UiLanguage.Get("Done"):input.CopyTest==GraphicsCopyTestState.Running?$"Step 2 of 3 · {input.CopyTestStage} · {input.CopyTestProgress}%":string.Empty;
        DriverCopyActionReason.Text="Preview only. No recovery files were created.";
        DeveloperPreviewNotice.IsOpen=true;HomeDeveloperPreviewNotice.IsOpen=true;
        HomeEmptyGames.Text="No games are loaded in this fake-data preview.";
        if(selectedKey is null){GlobalNotice.Title="Unknown preview state";GlobalNotice.Message=$"'{requestedKey}' is not in the Graphics state table. Showing the check-failed example.";GlobalNotice.IsOpen=true;}
        RenderGraphicsPage();RefreshHome();
        NavigateTo("Driver");
    }
    static readonly HashSet<string> SizePickerPreviewStates=new(StringComparer.OrdinalIgnoreCase){"size-untested","size-test-running","size-passed","size-locked","size-ram-warning-8","size-ram-warning-16"};
    void LoadSizePickerPreview(string key){
        var row=SizePickerPreviewStates.Contains(key)?key:"size-untested";int selectedSize=row switch{"size-test-running"=>8192,"size-passed"=>2048,"size-locked"=>4096,"size-ram-warning-8"=>8192,"size-ram-warning-16"=>16384,_=>2048};
        var buildable=new HashSet<int>{512,1024,2048,4096};if(row is not "size-locked") {buildable.Add(8192);buildable.Add(16384);}
        var tested=new HashSet<int>{512,1024};if(row=="size-passed")tested.Add(2048);
        limitCapabilities.Clear();foreach(int mib in new[]{512,1024,2048,4096,8192,16384}){bool can=buildable.Contains(mib),pass=tested.Contains(mib);string evidence=pass?"Passed its own test on this exact driver.":can?"Needs its own test on this exact driver.":"This driver's reload code couldn't be identified safely; 8/16 GB stay locked.";limitCapabilities[mib]=new(mib,pass,evidence,can,pass);}
        previewSizeMiB=selectedSize;installedRamBytes=16UL*1024*1024*1024;graphicsCheckState=GraphicsCheckState.Passed;graphicsDriverState=GraphicsDriverState.UncheckedTestable;graphicsWindowsState=GraphicsWindowsState.On;chipChoiceConfirmed=true;homeAdapter="Intel Arc B580";homeVersion="32.0.101.9150";driverOriginal=false;routingReady=true;
        var copy=row=="size-test-running"?GraphicsCopyTestState.Running:row=="size-passed"?GraphicsCopyTestState.Passed:GraphicsCopyTestState.NotRun;
        graphicsCopyTestState=copy;trialProgressPercent=copy==GraphicsCopyTestState.Running?57:0;trialProgressStage=copy==GraphicsCopyTestState.Running?"Checking the driver copy":"";
        successfulTrial=copy==GraphicsCopyTestState.Passed?"preview-size-proof":null;successfulTrialDriver="igd12um64xe2.dll";
        statePreviewInput=new(GraphicsCheckState.Passed,GraphicsDriverState.UncheckedTestable,GraphicsWindowsState.On,copy,ChipName:homeAdapter,DriverVersion:homeVersion,AvailableSizes:row=="size-passed"?"Default, 1 GB, 2 GB":"Default, 1 GB",ChipSelectionComplete:true,CopyTestProgress:trialProgressPercent,CopyTestStage:trialProgressStage);
        var fakeFiles=new[]{new TrialFileChoice("igd12um64xe2.dll","preview/igd12um64xe2.dll"),new TrialFileChoice("igd12um64xe3.dll","preview/igd12um64xe3.dll"),new TrialFileChoice("igd12um64xeh.dll","preview/igd12um64xeh.dll")};fillingTrial=true;try{TrialFile.ItemsSource=fakeFiles;TrialFile.SelectedItem=fakeFiles[0];}finally{fillingTrial=false;}
        fillingGraphics=true;try{var chip=new GraphicsChipChoice("preview-b580",homeAdapter,homeVersion);GraphicsChoice.ItemsSource=new[]{chip};GraphicsChoice.SelectedItem=chip;}finally{fillingGraphics=false;}
        DriverDetailsSummary.Text="Preview data only. No installed driver or recovery record was read.";DriverDetails.Text=$"PREVIEW DATA · {homeAdapter} · Driver {homeVersion}\nSelected size: {SetupPresentation.Limit(selectedSize)}\nThis screen does not inspect or change Windows files.";
        TrialLog.Text=copy==GraphicsCopyTestState.Running?"PREVIEW DATA\nThe selected cache-size test is running. No files are being changed.":copy==GraphicsCopyTestState.Passed?"PREVIEW DATA\nThis size passed its own isolated load test. Cache capacity has not been measured.":string.Empty;
        TrialLogTitle.Text=string.IsNullOrWhiteSpace(TrialLog.Text)?"Test log · no entries yet":"Test log";TrialLog.Visibility=string.IsNullOrWhiteSpace(TrialLog.Text)?Visibility.Collapsed:Visibility.Visible;
        DeveloperPreviewNotice.IsOpen=true;HomeDeveloperPreviewNotice.IsOpen=true;HomeEmptyGames.Text="No games are loaded in this fake-data preview.";HomeEmptyGames.Visibility=Visibility.Visible;
        TrialSizeChoice.SelectedItem=null;RenderGraphicsPage();NavigateTo("Driver");
    }
    void LoadMyGamesPreview(MyGamesPageInputs input,string requestedKey){
        driverOriginal=true;successfulTrial=null;successfulTrialDriver="igd12um64xe2.dll";routingReady=true;limitCapabilities.Clear();
        foreach(int mib in new[]{512,1024,2048,4096,8192,16384})limitCapabilities[mib]=new(mib,input.AvailableSizes.Split(',',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries).Contains(CacheLabel(mib),StringComparer.OrdinalIgnoreCase),"Preview fixture");
        var fake=new SteamGame(292030,"Assetto Corsa Rally",Path.Combine(Path.GetTempPath(),"ArcCache Preview","Assetto Corsa Rally"),null,DetectedExecutable:Path.Combine(Path.GetTempPath(),"ArcCache Preview","Assetto Corsa Rally","rally.exe"),Detected:true,Source:"Steam",ExternalId:"preview",ManualExecutable:null);
        games=input.HasGames?[fake,new SteamGame(0,"A Very Long Example Game Title Used To Check Two Line Truncation",fake.InstallDirectory,null,DetectedExecutable:fake.SupportedExecutable,Detected:true,Source:"Epic",ExternalId:"preview-epic")]:[];
        selected=input.HasSelection?fake:null;myGamesPreviewInput=input;gameLoadResult=input.LoadResult;selectedCacheMiB=int.TryParse(input.CacheSize.Replace(" GB","",StringComparison.OrdinalIgnoreCase),out int parsed)?parsed*1024:512;
        if(requestedKey is "setup-running" or "size-apply-running")setupOperationRunning=true;else setupOperationRunning=false;
        if(selected is not null)desiredLimits[selected.Key]=input.ChosenDefault?512:selectedCacheMiB;
        GameStatusFilter.ItemsSource=StatusFilters;GameStatusFilter.SelectedIndex=0;
        SourceFilter.ItemsSource=new[]{UiLanguage.Get("AllLibraries"),"Epic","Steam"};SourceFilter.SelectedItem=UiLanguage.Get("AllLibraries");
        Search.Text="";Nav.IsEnabled=true;Nav.SelectedItem=LibraryNav;activePageTag=null;NavigateTo("Library");
        GameTitle.Text=selected?.Name??"Choose a game";GameSource.Text=selected?.Source.ToUpperInvariant()+" LIBRARY"??"GAME LIBRARY";
        GameArtwork.Source=null;GamePlaceholder.Visibility=Visibility.Visible;displayedArtwork="";
        LibraryNotice.IsOpen=false;LibraryPanel.Visibility=Visibility.Visible;RenderMyGames();
    }
#endif
    // Read-only visual verification; off-screen so a running game never loses focus.
    public void StartPreview(string path,uint appId=0,int watchSeconds=0,bool simulateDriverUpdate=false) {
        previewWatchSeconds=Math.Clamp(watchSeconds,0,20);
        preview=true;
        AppWindow.IsShownInSwitchers=false;AppWindow.Move(new Windows.Graphics.PointInt32(-20000,-20000));AppWindow.Show(false);
        Root.Loaded+=async (_,_)=>{
            try {
                await Task.Delay(1500);while(busy)await Task.Delay(200);
                if(appId!=0){selected=games.FirstOrDefault(g=>g.AppId==appId);await Run("Showing selected game for read-only preview…",ShowGame);Filter();}
                int sourceAt=Array.IndexOf(Environment.GetCommandLineArgs(),"--preview-source");if(sourceAt>=0&&sourceAt+1<Environment.GetCommandLineArgs().Length){string source=Environment.GetCommandLineArgs()[sourceAt+1];await Run("Showing a library for read-only preview…",async()=>{SourceFilter.SelectedItem=source;selected=games.FirstOrDefault(g=>g.Source==source);Filter();await ShowGame();});}
                await Task.Delay(700);while(busy)await Task.Delay(200);Root.Background=new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255,32,32,32));Root.UpdateLayout();
                if(simulateDriverUpdate){ShowDriverChange(driverIdentity+"-preview-fixture");File.WriteAllText(path+".driver-checks.json",JsonSerializer.Serialize(new{ApplyEnabled=ApplyButton.IsEnabled,ApplyLabel=ApplyButton.Content?.ToString(),LaunchEnabled=LaunchButton.IsEnabled,RecoveryEnabled=RestoreButton.IsEnabled,NoticeVisible=DriverUpdateNotice.IsOpen}));}
                if(Environment.GetCommandLineArgs().Contains("--preview-trial")){NavigateTo("Driver");await CheckTrialSupport();await Task.Delay(300);Root.UpdateLayout();File.WriteAllText(path+".trial-checks.json",JsonSerializer.Serialize(new{Eligible=trialEligible,State=graphicsPageState,Summary=TrialSummary.Text,Progress=TrialProgress.Value,ReadOnly=preview}));}
                if(Environment.GetCommandLineArgs().Contains("--preview-settings")){NavigateTo("Settings");Root.UpdateLayout();}
                if(Environment.GetCommandLineArgs().Contains("--preview-library")){await ScanAntiCheat();Nav.SelectedItem=LibraryNav;NavigateTo("Library");Root.UpdateLayout();}
                if(Environment.GetCommandLineArgs().Contains("--preview-welcome")){ShowIntroduction();if(Environment.GetCommandLineArgs().Contains("--preview-last")){introductionIndex=Introduction.Screens.Length-1;RenderIntroduction();}}
                File.WriteAllText(path+".libraries.json",JsonSerializer.Serialize(new{Count=games.Count,Sources=games.GroupBy(g=>g.Source).ToDictionary(g=>g.Key,g=>g.Count()),UniqueKeys=games.Select(g=>g.Key).Distinct().Count()==games.Count,ReadOnly=preview}));
                int runsBefore=foregroundRuns,pollsBefore=backgroundPolls;
                if(previewWatchSeconds>0)await Task.Delay(previewWatchSeconds*1000);
                if(previewWatchSeconds>0)File.WriteAllText(path+".checks.json",JsonSerializer.Serialize(new{ForegroundRunsBefore=runsBefore,ForegroundRunsAfter=foregroundRuns,BackgroundPolls=backgroundPolls-pollsBefore,NavigationEnabled=Nav.IsEnabled}));
                var bitmap=new RenderTargetBitmap();await bitmap.RenderAsync(Root);
                using var file=File.Create(Path.GetFullPath(path));var encoder=await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId,file.AsRandomAccessStream());
                encoder.SetPixelData(BitmapPixelFormat.Bgra8,BitmapAlphaMode.Premultiplied,(uint)bitmap.PixelWidth,(uint)bitmap.PixelHeight,96,96,(await bitmap.GetPixelsAsync()).ToArray());await encoder.FlushAsync();
            }catch(Exception e){Log("Preview failed: "+e);File.WriteAllText(path+".error.txt",e.ToString());}
            Close();
        };
    }
    void ShowIntroduction(){introductionIndex=0;introductionVisible=true;Nav.IsEnabled=false;WelcomePanel.Visibility=Visibility.Visible;RenderIntroduction();}
    void RenderIntroduction(){var screen=Introduction.Screens[introductionIndex];WelcomeTitle.Text=screen.Title;WelcomeBody.Text=screen.Body;WelcomeCount.Text=UiLanguage.Format("HowItWorksStep",introductionIndex+1,Introduction.Screens.Length);
        WelcomePoints.Children.Clear();bool numbered=screen.Points.All(point=>point.Length>1&&char.IsDigit(point[0]));foreach(string point in screen.Points)WelcomePoints.Children.Add(new TextBlock{Text=numbered?point:"•  "+point,TextWrapping=TextWrapping.Wrap,FontWeight=numbered?Microsoft.UI.Text.FontWeights.SemiBold:Microsoft.UI.Text.FontWeights.Normal});
        WelcomePointsBox.Visibility=screen.Points.Length>0?Visibility.Visible:Visibility.Collapsed;WelcomeNote.Text=screen.Note;WelcomeNote.Visibility=screen.Note.Length>0?Visibility.Visible:Visibility.Collapsed;
        WelcomeBack.Visibility=introductionIndex>0?Visibility.Visible:Visibility.Collapsed;WelcomeNext.Content=introductionIndex==Introduction.Screens.Length-1?UiLanguage.Get("GoToArcCache"):UiLanguage.Get("Next");WelcomeNext.Focus(FocusState.Programmatic);}
    async void FinishIntroduction(bool graphics){if(!preview)try{new Introduction(store.Root).Dismiss();}catch(Exception error){Log("Introduction preference could not be saved: "+error.Message);}introductionVisible=false;WelcomePanel.Visibility=Visibility.Collapsed;Nav.IsEnabled=!busy;if(graphics){NavigateTo("Driver");await CheckTrialSupport();}}
    void ReplayIntroduction(object sender,RoutedEventArgs e){if(!busy)ShowIntroduction();}
    async void ReviewDriverTestCleanup(object sender,RoutedEventArgs e){
        if(PreviewOnlyFeedback()||busy)return;
        try{
            var reply=await Engine(new WorkerRequest("PlanDriverTestCleanup",ReadOnly:true));
            int count=reply.Data.GetProperty("Folders").GetArrayLength();long bytes=reply.Data.GetProperty("BytesToFree").GetInt64();int skipped=reply.Data.GetProperty("SkippedUnsafe").GetInt32();
            string message=count==0?UiLanguage.Get("NoSafelyRemovableOldTestFoldersWereFound"):UiLanguage.Format("ArcCacheCanRemoveOldDriverTestFolderAnd",count,(count==1?"":"s"),bytes/1073741824.0);
            if(skipped>0)message+=UiLanguage.Format("FolderSkippedBecauseItsOwnershipCouldNot",skipped,(skipped==1?" was":"s were"));
            if(count==0){await new ContentDialog{XamlRoot=Root.XamlRoot,Title=UiLanguage.Get("DriverTests"),Content=message,CloseButtonText=UiLanguage.Get("Close"),RequestedTheme=Root.RequestedTheme}.ShowAsync();return;}
            if(!await Confirm(UiLanguage.Get("CleanUpOldDriverTests"),message+UiLanguage.Get("EachSelectedFolderWillBeCheckedAgain"),UiLanguage.Get("CleanUp")))return;
            await Run(UiLanguage.Get("CleaningUpOldDriverTests"),async()=>{var result=await Engine(new WorkerRequest("CleanupDriverTests",Confirmed:true));int removed=result.Data.GetProperty("RemovedFolders").GetArrayLength();long freed=result.Data.GetProperty("BytesFreed").GetInt64();int errors=result.Data.GetProperty("Errors").GetArrayLength();GlobalNotice.Severity=errors==0?InfoBarSeverity.Success:InfoBarSeverity.Warning;GlobalNotice.Title=UiLanguage.Get("DriverTestCleanupFinished");GlobalNotice.Message=UiLanguage.Format("RemovedFolderFreedGB",removed,(removed==1?"":"s"),freed/1073741824.0)+(errors==0?"":UiLanguage.Get("SomeFoldersWereLeftInPlaceBecauseTheir"));GlobalNotice.IsOpen=true;});
            await MeasureDriverTests();
        }catch(Exception error){Log("Driver-test cleanup review failed: "+error.Message);GlobalNotice.Severity=InfoBarSeverity.Warning;GlobalNotice.Title=UiLanguage.Get("CleanupCouldNotBeReviewed");GlobalNotice.Message=PlainLanguage.Error(error.Message);GlobalNotice.IsOpen=true;}
    }
    async void ResetArcCache(object sender,RoutedEventArgs e){
        if(PreviewOnlyFeedback()||busy||ScsBlocks(UiLanguage.Get("ResetArcCache")))return;
        var panel=new StackPanel{Spacing=8};
        foreach(string line in new[]{UiLanguage.Get("EveryGameIsReturnedToDefaultByRemoving"),UiLanguage.Get("TheSavedWindowsGameSpecificSettingIs"),driverTestsBytes>0?UiLanguage.Format("AllDriverTestsAreDeletedGBIn",driverTestsBytes/1073741824.0,DriverTestsFolder):UiLanguage.Get("AllDriverTestsAreDeleted"),UiLanguage.Get("SavedSetupsProfilesReportsBackupsIcons"),UiLanguage.Get("ArcCacheStartsFreshThisCantBeUndone"),UiLanguage.Get("IfAGameIsRunningOrAGameFolderContains")})panel.Children.Add(new TextBlock{Text="• "+line,TextWrapping=TextWrapping.Wrap});
        panel.Children.Add(new TextBlock{Text=UiLanguage.Get("TypeRESETToContinue"),FontWeight=Microsoft.UI.Text.FontWeights.SemiBold});
        var input=new TextBox{PlaceholderText="RESET",MaxLength=5,Width=220};panel.Children.Add(input);
        var dialog=new ContentDialog{XamlRoot=Root.XamlRoot,Title=new TextBlock{Text=UiLanguage.Get("ResetEverything"),Foreground=new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255,255,105,105)),FontSize=22,FontWeight=Microsoft.UI.Text.FontWeights.SemiBold},Content=panel,PrimaryButtonText=UiLanguage.Get("ResetEverything2"),CloseButtonText=UiLanguage.Get("Cancel"),DefaultButton=ContentDialogButton.Close,IsPrimaryButtonEnabled=false,RequestedTheme=Root.RequestedTheme};
        input.TextChanged+=(_,_)=>dialog.IsPrimaryButtonEnabled=string.Equals(input.Text,"RESET",StringComparison.Ordinal);
        if(await dialog.ShowAsync()!=ContentDialogResult.Primary)return;
        string[] blocked=[];
        await Run(UiLanguage.Get("ResettingArcCache"),async()=>{var result=await Engine(new WorkerRequest("ResetArcCache",Confirmed:true,CurrentLogPath:store.LogPath,Confirmation:input.Text));bool completed=result.Data.GetProperty("Completed").GetBoolean();long freed=result.Data.GetProperty("BytesFreed").GetInt64();bool restart=result.Data.GetProperty("RestartRequired").GetBoolean();string detail=result.Data.GetProperty("Message").GetString()??result.Message;blocked=result.Data.GetProperty("BlockedFolders").EnumerateArray().Select(x=>x.GetString()).Where(x=>!string.IsNullOrWhiteSpace(x)).Cast<string>().ToArray();GlobalNotice.Severity=completed?InfoBarSeverity.Success:InfoBarSeverity.Warning;GlobalNotice.Title=completed?UiLanguage.Get("ArcCacheReset"):blocked.Length>0?UiLanguage.Get("AGameFolderNeedsAttention"):UiLanguage.Get("ResetCouldNotFinish");GlobalNotice.Message=completed?UiLanguage.Format("RemovedArcCacheDataAndFreedAboutGB",freed/1073741824.0)+(restart?UiLanguage.Get("RestartWindowsToFinishRestoringThe"):UiLanguage.Get("NoRestartIsNeeded")):detail;GlobalNotice.IsOpen=true;});
        if(blocked.Length>0){var list=new StackPanel{Spacing=10};list.Children.Add(new TextBlock{Text=UiLanguage.Get("ArcCacheStoppedBeforeRestoringWindowsOr"),TextWrapping=TextWrapping.Wrap});foreach(string path in blocked){list.Children.Add(new TextBlock{Text=path,TextWrapping=TextWrapping.Wrap,IsTextSelectionEnabled=true});var open=new Button{Content=UiLanguage.Get("OpenFolder"),HorizontalAlignment=HorizontalAlignment.Left};open.Click+=(_,_)=>{try{Process.Start(new ProcessStartInfo("explorer.exe"){UseShellExecute=true,ArgumentList={path}});}catch(Exception error){Log("Could not open blocked game folder: "+error.Message);}};list.Children.Add(open);}await new ContentDialog{XamlRoot=Root.XamlRoot,Title=UiLanguage.Get("ResetPaused"),Content=list,CloseButtonText=UiLanguage.Get("Close"),RequestedTheme=Root.RequestedTheme}.ShowAsync();}
    }
    void IntroductionBack(object sender,RoutedEventArgs e){if(introductionIndex>0){introductionIndex--;RenderIntroduction();}}
    void IntroductionNext(object sender,RoutedEventArgs e){if(introductionIndex<Introduction.Screens.Length-1){introductionIndex++;RenderIntroduction();}else FinishIntroduction(false);}
    void IntroductionSkip(object sender,RoutedEventArgs e)=>FinishIntroduction(false);
    void SelectSize(object sender,RoutedEventArgs e){if(PreviewOnlyFeedback()||sender is not ButtonBase button||busy)return;CapChoice.SelectedItem=CapChoice.Items.OfType<ComboBoxItem>().First(i=>Equals(i.Tag?.ToString(),button.Tag?.ToString()));UpdateButtons();RenderMyGames();}
    void DiagnosticToggled(object sender,RoutedEventArgs e) {
        if(initializingDiagnostics||diagnostics==null)return;
        try{diagnostics.SetEnabled(DiagnosticToggle.IsOn);Log(diagnostics.Enabled?"Detailed diagnostics enabled. Files stay local; review them before sharing.":"Detailed diagnostics disabled. Existing logs are retained.");}
        catch(Exception error){Log("Diagnostic setting could not be saved: "+error.Message);initializingDiagnostics=true;DiagnosticToggle.IsOn=diagnostics.Enabled;initializingDiagnostics=false;}
    }
    void OpenLogs(object sender,RoutedEventArgs e) {
        try{Process.Start(new ProcessStartInfo("explorer.exe"){UseShellExecute=true,ArgumentList={System.IO.Path.GetDirectoryName(store.LogPath)!}});}catch(Exception error){Log("Could not open logs: "+error.Message);}
    }
    // The Activity page shows the newest lines only (a long SCSKiller compile writes thousands); the session file keeps all.
    const int ActivityLines=500;readonly Queue<string> activityLines=new();
    void Log(string text){store.Log(text);foreach(string line in text.Split('\n')){activityLines.Enqueue(DateTime.Now.ToString("HH:mm:ss ")+line.TrimEnd('\r'));while(activityLines.Count>ActivityLines)activityLines.Dequeue();}ActivityLog.Text=string.Join(Environment.NewLine,activityLines)+Environment.NewLine;}
    public void ShowUnhandledFailure(Exception error){GlobalNotice.Severity=InfoBarSeverity.Error;GlobalNotice.Title=UiLanguage.Get("ArcCacheRecoveredFromAnError");GlobalNotice.Message=UiLanguage.Get("TheErrorWasSavedInActivityLogs")+PlainLanguage.Error(error.Message);GlobalNotice.IsOpen=true;}
    async Task Run(string label,Func<Task> action,bool showStatus=true) {
        if(busy)return;if(showStatus){footerStatusTimer.Stop();FooterStatus.Text=label;}foregroundRuns++;busy=true;Nav.IsEnabled=false;GlobalNotice.IsOpen=false;BusyRing.Visibility=Visibility.Visible;BusyRing.IsActive=true;Log(label);
        UpdateButtons();RenderMyGames();
        try{await action();if(showStatus)FooterStatus.Text=UiLanguage.Get("Complete")+label.Trim().TrimEnd('…','.');}
        catch(Exception e){diagnostics?.Write("action-error",new{Action=label,Error=e.ToString()});var blocker=BlockerFromError(e.Message,selected?.SupportedExecutable);if(blocker is not null&&selected is not null){activeModBlocker=blocker;activeModBlockerGameKey=selected.Key;discoveryTimer.Stop();Log("Game setup blocked by another mod: "+blocker.Path);if(showStatus)FooterStatus.Text=UiLanguage.Get("BlockedByAnotherMod");GlobalNotice.IsOpen=false;}else{Log("Stopped: "+e.Message);if(showStatus)FooterStatus.Text=UiLanguage.Get("StoppedNoFurtherChangesAttempted");GlobalNotice.Severity=InfoBarSeverity.Warning;GlobalNotice.Title=UiLanguage.Get("CouldNotFinishThisStep");GlobalNotice.Message=PlainLanguage.Error(e.Message);GlobalNotice.IsOpen=true;}}
        finally{busy=false;setupOperationRunning=false;Nav.IsEnabled=!introductionVisible;BusyRing.IsActive=false;BusyRing.Visibility=Visibility.Collapsed;UpdateButtons();if(LibraryPanel?.Visibility==Visibility.Visible)RenderMyGames();if(DriverPanel?.Visibility==Visibility.Visible)RenderGraphicsPage();if(showStatus)footerStatusTimer.Start();}
    }
    bool PreviewOnlyFeedback(){if(!developerStatePreview)return false;footerStatusTimer.Stop();FooterStatus.Text=UiLanguage.Get("PreviewOnlyThisButtonMakesNoChanges");footerStatusTimer.Start();return true;}
    async Task<WorkerReply> Engine(WorkerRequest request,CancellationToken cancellationToken=default) {
        if(preview)request=request with{ReadOnly=true};
        WorkerReply reply=await safety.RunAsync(request,cancellationToken);Log(reply.Message);if(!reply.Ok)throw new InvalidOperationException(reply.Message);return reply;
    }
    async Task LoadLibrary() {
        string? previousId=selected?.Key;var previousGames=games.ToDictionary(g=>g.Key);
        LibraryResult result=await Task.Run(()=>GameLibraries.Discover(steamRoot,store.Root));games=result.Games.Select(g=>previousGames.TryGetValue(g.Key,out var old)?g with{Detected=old.Detected,DetectedExecutable=old.DetectedExecutable}:g).ToArray();steamRoot=result.SteamRoot;
        LibraryCount.Text=UiLanguage.Format("InstalledGamesLocalDiscovery",games.Count);
        LibraryNotice.IsOpen=result.Warnings.Count>0;LibraryNotice.Title=UiLanguage.Get("LibraryDiscovery");LibraryNotice.Message=string.Join(Environment.NewLine,result.Warnings.Take(3));
        var source=SourceFilter.SelectedItem as string??UiLanguage.Get("AllLibraries");SourceFilter.ItemsSource=new[]{UiLanguage.Get("AllLibraries")}.Concat(games.Select(g=>g.Source).Distinct().OrderBy(x=>x)).ToArray();SourceFilter.SelectedItem=SourceFilter.Items.Contains(source)?source:UiLanguage.Get("AllLibraries");
        if(GameStatusFilter.Items.Count==0){GameStatusFilter.ItemsSource=StatusFilters;GameStatusFilter.SelectedIndex=0;}
        Filter();_=ScanAntiCheat();await LoadDriver();
        var visible=GamesList.Items.OfType<SteamGame>().ToArray();SteamGame? next=previousId is null?visible.FirstOrDefault(g=>g.AppId==292030)??visible.FirstOrDefault():visible.FirstOrDefault(g=>g.Key==previousId);
        if(previousId is not null&&next is null&&previousGames.TryGetValue(previousId,out var missing))next=missing;
        GamesList.SelectedItem=visible.FirstOrDefault(g=>g.Key==next?.Key);selected=next;await ShowGame();RefreshHome();
    }
    static string[] StatusFilters=>[UiLanguage.Get("AllGames"),UiLanguage.Get("SetUp"),UiLanguage.Get("NeedsAttention"),UiLanguage.Get("NoAntiCheatFound"),UiLanguage.Get("AntiCheatBadge")];
    readonly Dictionary<string,AntiCheatHint> antiCheatHints=new();
    AntiCheatSightings? sightings;AntiCheatHintCache? hintCache;AntiCheatOverrides? overrides;string? acSessionKey;DateTime acSessionStart,lastAcSample;bool acSessionSeen;
    static readonly TimeSpan CleanRunNeeded=TimeSpan.FromSeconds(30);
    // Watches the selected game while it runs: an anti-cheat process next to it blocks setup (or, with a driver copy,
    // asks for default settings); 30 seconds without one clear an earlier sighting, e.g. Halo MCC without anti-cheat.
    async Task SampleAntiCheat(SteamGame game){
        if(preview||sightings is null||DateTime.UtcNow-lastAcSample<TimeSpan.FromSeconds(4))return;lastAcSample=DateTime.UtcNow;
        var (running,name)=await Task.Run(()=>(AntiCheatRuntime.AnyProcessUnder(game.InstallDirectory),AntiCheatRuntime.RunningName()));
        if(!running){if(acSessionKey==game.Key)acSessionKey=null;return;}
        var now=DateTime.UtcNow;if(acSessionKey!=game.Key){acSessionKey=game.Key;acSessionStart=now;acSessionSeen=false;}
        if(name is not null){
            if(acSessionSeen)return;acSessionSeen=true;
            bool withCopy=selected?.Key==game.Key&&selectedReceipt is not null&&selectedReceipt.Status!="removed";
            sightings.Record(game.Key,new AntiCheatSighting(name,now,withCopy));
            Log(withCopy?UiLanguage.Format("IsRunningWhileUsesItsDriverCopyCloseThe",name,game.Name):UiLanguage.Format("IsRunningWithArcCacheWontSetThisGameUp",name,game.Name));
            if(withCopy&&overrides?.Get(game.Key) is null){GlobalNotice.Severity=InfoBarSeverity.Error;GlobalNotice.Title=UiLanguage.Format("IsRunningWithSDriverCopy",name,game.Name);GlobalNotice.Message=UiLanguage.Get("TheAntiCheatCanSeeTheChangedIntelDriver");GlobalNotice.IsOpen=true;}
            Filter();RenderMyGames();
        }else if(!acSessionSeen&&now-acSessionStart>=CleanRunNeeded&&sightings.Get(game.Key) is { } old&&!old.WithDriverCopy){
            sightings.Clear(game.Key);Log($"{game.Name} ran for 30 seconds without {old.Name}. Setup is available again.");Filter();RenderMyGames();
        }
    }

    // A quick, bounded look into each game folder so the list can mark anti-cheat games before one is opened.
    async Task ScanAntiCheat(){
        if(preview&&developerMyGamesPreview||hintCache is null)return;
        var pending=games.Where(g=>!antiCheatHints.ContainsKey(g.Key)).Select(g=>(g.Key,g.InstallDirectory)).ToArray();if(pending.Length==0)return;
        // Cached results (folder unchanged since the last scan) show at once; only new or changed folders are walked.
        var stamps=await Task.Run(()=>pending.Select(g=>(g.Key,g.InstallDirectory,Stamp:AntiCheatHints.Stamp(g.InstallDirectory))).ToArray());
        var toScan=new List<(string Key,string InstallDirectory,long Stamp)>();
        foreach(var g in stamps){if(hintCache.Get(g.Key,g.Stamp) is { } cached)antiCheatHints[g.Key]=cached;else toScan.Add(g);}
        Filter();if(toScan.Count==0)return;
        int done=0;var progress=new Progress<int>(n=>{if(n>=toScan.Count||activePageTag!="Library")return;LibraryCount.Text=UiLanguage.Format("OfGamesCheckingForAntiCheat",GamesList.Items.Count,games.Count,n,toScan.Count);});
        var found=await Task.Run(()=>{var results=new System.Collections.Concurrent.ConcurrentBag<(string Key,AntiCheatHint Hint,long Stamp)>();IProgress<int> report=progress;Parallel.ForEach(toScan,new ParallelOptions{MaxDegreeOfParallelism=4},game=>{AntiCheatHint hint;try{hint=AntiCheatHints.Scan(game.InstallDirectory);}catch(Exception){hint=AntiCheatHint.NotChecked;}results.Add((game.Key,hint,game.Stamp));report.Report(Interlocked.Increment(ref done));});return results.ToArray();});
        foreach(var r in found)antiCheatHints[r.Key]=r.Hint;
        await Task.Run(()=>hintCache.Put(found));
        Filter();if(selected is not null)RenderMyGames();
    }
    // The user may go ahead with an anti-cheat game, but only after reading what can happen and confirming it twice.
    async void AcceptAntiCheatRisk(object sender,RoutedEventArgs e){
        if(PreviewOnlyFeedback()||busy||selected is null||overrides is null)return;var game=selected;
        var seen=sightings?.Get(game.Key);string name=seen?.Name??(antiCheatHints.TryGetValue(game.Key,out var hint)&&hint.Level is AntiCheatLevel.AlwaysOn or AntiCheatLevel.Optional?hint.Name:UiLanguage.Get("TheAntiCheat"));
        var panel=new StackPanel{Spacing=8};
        panel.Children.Add(new TextBlock{Text=UiLanguage.Format("ChecksEveryFileThatIsLoadedIntoWithArc",name,game.Name),TextWrapping=TextWrapping.Wrap});
        foreach(string line in new[]{
            UiLanguage.Get("TheGameMayRefuseToStartCrashOrKickYou"),
            UiLanguage.Get("YourAccountCanBeBannedTheGamesDeveloper"),
            UiLanguage.Get("SinglePlayerOfflineOrPracticeModesDont"),
            UiLanguage.Get("NeitherArcCacheNorItsDevelopersCanUndoOr"),
            UiLanguage.Get("UseDefaultSettingsRemovesTheDriverCopy")})
            panel.Children.Add(new TextBlock{Text="• "+line,TextWrapping=TextWrapping.Wrap});
        var check=new CheckBox{Content=new TextBlock{Text=UiLanguage.Get("IUnderstandThatMyAccountCanBeBanned"),TextWrapping=TextWrapping.Wrap}};panel.Children.Add(check);
        panel.Children.Add(new TextBlock{Text=UiLanguage.Get("TypeBANRISKToContinue"),FontWeight=Microsoft.UI.Text.FontWeights.SemiBold});
        var input=new TextBox{PlaceholderText="BAN RISK",MaxLength=8,Width=220,HorizontalAlignment=HorizontalAlignment.Left};panel.Children.Add(input);
        var dialog=new ContentDialog{XamlRoot=Root.XamlRoot,Title=new TextBlock{Text=UiLanguage.Format("UseArcCacheWithAnyway",game.Name),Foreground=new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255,255,105,105)),FontSize=22,FontWeight=Microsoft.UI.Text.FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap},Content=new ScrollViewer{Content=panel,MaxHeight=460},PrimaryButtonText=UiLanguage.Get("AcceptTheRisk"),CloseButtonText=UiLanguage.Get("Cancel"),DefaultButton=ContentDialogButton.Close,IsPrimaryButtonEnabled=false,RequestedTheme=Root.RequestedTheme};
        void Update(){dialog.IsPrimaryButtonEnabled=check.IsChecked==true&&string.Equals(input.Text.Trim(),"BAN RISK",StringComparison.Ordinal);}
        check.Checked+=(_,_)=>Update();check.Unchecked+=(_,_)=>Update();input.TextChanged+=(_,_)=>Update();
        if(await dialog.ShowAsync()!=ContentDialogResult.Primary)return;
        overrides.Set(game.Key);Log($"Anti-cheat risk accepted for {game.Name} ({name}). Arc Cache now allows its setup; the account can be banned.");
        if(selected?.Key==game.Key){if(!game.Supported)discoveryTimer.Start();RenderMyGames();}
    }
    void RevokeAntiCheatRisk(object sender,RoutedEventArgs e){
        if(PreviewOnlyFeedback()||selected is null||overrides is null)return;overrides.Clear(selected.Key);
        Log(UiLanguage.Format("AntiCheatRiskNoLongerAcceptedFor",selected.Name)+(selectedReceipt is not null&&selectedReceipt.Status!="removed"?" Choose Use default settings to remove its driver copy.":""));RenderMyGames();
    }
    string ListBadge(SteamGame game)=>GameSummary(game).Badge;
    /// <summary>The one short description of a game used by its list badge and Home's recent games. The selected game uses
    /// its page state (the same words as its header); others only have their saved setup record to go by.
    /// The anti-cheat pill already shows anti-cheat, so the badge doesn't repeat it.</summary>
    (string Badge,string Line) GameSummary(SteamGame game){
        if(selected?.Key==game.Key&&myGamesPageState is {} state)return (state.ListBadge==UiLanguage.Get("AntiCheatBadge")?"":state.ListBadge,state.HeaderStatus);
        if(developerMyGamesPreview)return ("","");
        string path=store.Receipt(game);
        if(!File.Exists(path))return ("",game.Supported?UiLanguage.Get("NotSetUp"):UiLanguage.Get("GameNotDetectedYet"));
        try{
            using var doc=JsonDocument.Parse(File.ReadAllText(path));var root=doc.RootElement;
            if(root.TryGetProperty("Status",out var status)&&status.GetString()=="removed")return ("",game.Supported?UiLanguage.Get("NotSetUp"):UiLanguage.Get("GameNotDetectedYet"));
            // The setup record keeps whether the game's last check saw its driver copy load: verified = Ready, same words
            // as the game's header. Opening the game re-checks its files and can still turn this into Needs attention.
            int size=root.TryGetProperty("MiB",out var mib)&&mib.TryGetInt32(out int m)?m:0;
            string label=size<=512?UiLanguage.Get("Default"):SetupPresentation.Limit(size);
            string recorded=root.TryGetProperty("Status",out var st)?st.GetString()??"":"";
            bool verified=size>0&&recorded==(size<=512?"original-control-loading-verified":"size-loading-verified");
            return verified?(UiLanguage.Get("Ready"),UiLanguage.Get("ReadyToPlay")+label):(UiLanguage.Get("SetUp"),size>0?UiLanguage.Get("SetUp2")+label:UiLanguage.Get("SetUp"));
        }catch(Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or InvalidOperationException){return (UiLanguage.Get("NeedsAttention"),UiLanguage.Get("SetupNeedsAttention"));}
    }
    // Filter rebuilds the list to refresh badges after every selection. A new ItemsSource scrolls a ListView to the top,
    // so when the same games are listed in the same order, the scroll position is put back.
    static T? FindDescendant<T>(DependencyObject root) where T:DependencyObject{
        for(int i=0;i<Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(root);i++){
            var child=Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(root,i);
            if(child is T hit)return hit;if(FindDescendant<T>(child) is T deeper)return deeper;
        }
        return null;
    }
    void Filter(){
        synchronizingSelection=true;try{
            var scroll=FindDescendant<ScrollViewer>(GamesList);double offset=scroll?.VerticalOffset??0;
            var shownBefore=(GamesList.ItemsSource as IEnumerable<SteamGame>)?.Select(g=>g.Key).ToArray();
            string? id=selected?.Key;string query=Search.Text??"";string? source=SourceFilter.SelectedItem as string;string? status=GameStatusFilter.SelectedItem as string;
            var visible=games.Where(g=>g.Name.Contains(query,StringComparison.OrdinalIgnoreCase)&&(source is null||source==UiLanguage.Get("AllLibraries")||g.Source==source))
                .Select(g=>g with{SetupBadge=ListBadge(g),AntiCheat=sightings?.Get(g.Key) is { } seen?AntiCheatHint.Seen(seen):antiCheatHints.TryGetValue(g.Key,out var hint)?hint:AntiCheatHint.NotChecked})
                .Where(g=>status is null||status==UiLanguage.Get("AllGames")||status==UiLanguage.Get("NoAntiCheatFound")&&g.AntiCheat.Level==AntiCheatLevel.NoneFound||status==UiLanguage.Get("AntiCheatBadge")&&g.AntiCheat.Level is AntiCheatLevel.AlwaysOn or AntiCheatLevel.Optional||status==UiLanguage.Get("SetUp")&&g.HasSetupBadge&&g.SetupBadge!=UiLanguage.Get("NeedsAttention")&&g.SetupBadge!=UiLanguage.Get("Blocked")||status==UiLanguage.Get("NeedsAttention")&&(g.SetupBadge==UiLanguage.Get("NeedsAttention")||g.SetupBadge==UiLanguage.Get("Blocked"))).ToArray();
            GamesList.ItemsSource=visible;if(id!=null)GamesList.SelectedItem=visible.FirstOrDefault(g=>g.Key==id);
            if(scroll!=null&&offset>0&&shownBefore!=null&&shownBefore.SequenceEqual(visible.Select(g=>g.Key))){
                GamesList.UpdateLayout();scroll.ChangeView(null,offset,null,true);
                DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low,()=>scroll.ChangeView(null,offset,null,true)); // after virtualized items are measured
            }
            LibraryCount.Text=UiLanguage.Format("OfGames",visible.Length,games.Count);LibraryEmptyState.Visibility=Visibility.Collapsed;SearchEmptyState.Visibility=games.Count>0&&visible.Length==0?Visibility.Visible:Visibility.Collapsed;GamesList.Visibility=visible.Length==0?Visibility.Collapsed:Visibility.Visible;
        }finally{synchronizingSelection=false;}
    }
    // Filtering only changes what the list shows, so it works while a check runs in the background.
    void StatusFilterChanged(object sender,SelectionChangedEventArgs e){if(GameStatusFilter is null||GamesList is null)return;Filter();}
    void FillGraphics(JsonElement data) {
        fillingGraphics=true;try{
            var choices=data.GetProperty("Adapters").Deserialize<GraphicsChipChoice[]>()??[];GraphicsChoice.ItemsSource=choices;
            string? id=data.GetProperty("AdapterId").GetString();GraphicsChoice.SelectedItem=choices.FirstOrDefault(c=>c.Id==id);
        }finally{fillingGraphics=false;}
    }
    async void GraphicsChanged(object sender,SelectionChangedEventArgs e) {
        if(fillingGraphics||busy||GraphicsChoice.SelectedItem is not GraphicsChipChoice)return;
        if(PreviewOnlyFeedback())return;
        chipChoiceConfirmed=false;RenderGraphicsPage();
    }
    async Task LoadDriver(bool detailed=false) {
        graphicsCheckState=GraphicsCheckState.Running;graphicsDriverState=GraphicsDriverState.Unknown;graphicsWindowsState=GraphicsWindowsState.Unknown;graphicsCopyTestState=GraphicsCopyTestState.NotRun;RenderGraphicsPage();
        driverOriginal=false;successfulTrial=null;routingReady=false;
        try {
            var reply=await Engine(new(detailed?"CheckDriverCompatibility":"Status"));var d=reply.Data;
            driverOriginal=d.GetProperty("Compatible").GetBoolean();successfulTrial=d.GetProperty("SuccessfulTrial").GetString();successfulTrialDriver=d.GetProperty("SuccessfulTrialDriver").GetString();loadedCapabilityDriver=d.GetProperty("CapabilityDriver").GetString();driverIdentity=d.GetProperty("IdentityTag").GetString()??"";
            limitCapabilities.Clear();foreach(var capability in d.GetProperty("LimitCapabilities").EnumerateArray()){var parsed=capability.Deserialize<DriverLimitCapability>();if(parsed!=null)limitCapabilities[parsed.MiB]=parsed;}
            trialLimitCapabilities.Clear();foreach(var capability in d.GetProperty("TrialCapabilities").EnumerateArray()){var parsed=capability.Deserialize<DriverLimitCapability>();if(parsed!=null)trialLimitCapabilities[parsed.MiB]=parsed;}
            trialEligible=d.GetProperty("TrialInspection").ValueKind==JsonValueKind.Object&&d.GetProperty("TrialInspection").GetProperty("Eligible").GetBoolean();
            bool routingEnabled=d.GetProperty("DeveloperOverride").GetBoolean();bool routingReboot=d.GetProperty("RebootRequired").GetBoolean();
            routingReady=routingEnabled&&!routingReboot;
            if(d.TryGetProperty("SmartAppControl",out var sac)&&sac.ValueKind==JsonValueKind.Number&&sac.GetInt32()==1&&!smartAppControlNoted){smartAppControlNoted=true;Log("Smart App Control is on. Windows may block the changed Intel driver file in a game's driver copy; this hasn't been tested. If a set-up game fails to start, use default settings for it.");}
            EnableRouteButton.IsEnabled=(driverOriginal||successfulTrial!=null||!string.IsNullOrWhiteSpace(d.GetProperty("Version").GetString()))&&!routingEnabled&&!routingReboot;ApplyRoutingFacts(d);
            homeAdapter=d.GetProperty("Adapter").GetString()??UiLanguage.Get("IntelGraphics");homeVersion=d.GetProperty("Version").GetString()??"";
            // FillTrial resets trialEligible while it rebuilds the file list. Keep the Status
            // inspection result when it describes the selected file; otherwise inspect again.
            // Without this, the test button stayed disabled once any size had passed.
            bool statusTrialEligible=trialEligible;FillGraphics(d);FillTrial(d);
            trialEligible=statusTrialEligible&&TrialFile.SelectedItem is TrialFileChoice statusTrialChoice&&String.Equals(statusTrialChoice.Name,loadedCapabilityDriver,StringComparison.OrdinalIgnoreCase);
            if(!driverOriginal&&!trialEligible&&TrialFile.SelectedItem is TrialFileChoice)await InspectTrial();
            var adapterChoices=d.GetProperty("Adapters").Deserialize<GraphicsChipChoice[]>()??[];
            graphicsCheckState=adapterChoices.Length==0?GraphicsCheckState.NoIntel:GraphicsCheckState.Passed;
            graphicsWindowsState=routingReboot?GraphicsWindowsState.RestartRequired:routingEnabled?GraphicsWindowsState.On:GraphicsWindowsState.Off;
            graphicsDriverState=driverOriginal?GraphicsDriverState.Checked:successfulTrial!=null?GraphicsDriverState.UncheckedTestable:TrialFile.SelectedItem is TrialFileChoice?(trialEligible?GraphicsDriverState.UncheckedTestable:GraphicsDriverState.Unsupported):GraphicsDriverState.Unknown;
            graphicsCopyTestState=successfulTrial!=null?GraphicsCopyTestState.Passed:GraphicsCopyTestState.NotRun;
            DriverSummary.Text=UiLanguage.Format("Driver",d.GetProperty("Adapter").GetString(),d.GetProperty("Version").GetString(),CapabilitySummary());
            var details=new List<string>{"Package: "+d.GetProperty("DriverFolder").GetString()};
            DriverDetailsSummary.Text=successfulTrial!=null
                ?UiLanguage.Get("TheInstalledFilesBelowAreUnchangedAndAre")
                :UiLanguage.Get("OnlyAnInstalledFileMarkedDirectSetup");
            foreach(var f in d.GetProperty("Files").EnumerateArray())details.Add(UiLanguage.Format("SHA256ConstructorMatchesDirectSetup",f.GetProperty("Name").GetString(),f.GetProperty("State").GetString(),f.GetProperty("Hash").GetString(),f.GetProperty("CandidateCount").GetInt32(),(f.GetProperty("PatchEnabled").GetBoolean()?UiLanguage.Get("Yes"):UiLanguage.Get("No")),f.GetProperty("Signature").GetString()));
            DriverDetails.Text=string.Join("\n\n",details);
            RoutingHint.Text=routingReboot?UiLanguage.Get("RestartWindowsToFinishTheSettingIs"):driverOriginal||successfulTrial!=null?UiLanguage.Get("ThisSettingIsReadyToUseWhenYouSetUpAGame"):UiLanguage.Get("CheckGraphicsSupportFirstThisSettingIs");
            bool changedSinceLastReview=false;
            string baseline=Path.Combine(store.Root,"last-qualified-driver.json");
            if(File.Exists(baseline)){try{if(new FileInfo(baseline).Length>65536)throw new InvalidDataException("Previous review is too large.");using var old=JsonDocument.Parse(File.ReadAllText(baseline));changedSinceLastReview=old.RootElement.GetProperty("IdentityTag").GetString()!=driverIdentity;}catch(Exception ex){Log("Previous driver review unavailable: "+ex.Message);}}
            if(!preview){try{
                if(driverOriginal)File.WriteAllText(baseline,JsonSerializer.Serialize(new{IdentityTag=driverIdentity,Version=d.GetProperty("Version").GetString(),CheckedUtc=DateTime.UtcNow}));
                if(detailed){string reports=Path.Combine(store.Root,"driver-reports");Directory.CreateDirectory(reports);string report=Path.Combine(reports,DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff")+".json");File.WriteAllText(report,JsonSerializer.Serialize(d,new JsonSerializerOptions{WriteIndented=true}));Log("Read-only compatibility report: "+report);}
            }catch(Exception ex){Log("Driver review could not be saved: "+ex.Message);}}
            DriverUpdateNotice.IsOpen=!driverOriginal&&successfulTrial==null;DriverUpdateNotice.Title=driverOriginal?UiLanguage.Get("DriverChecked"):changedSinceLastReview?UiLanguage.Get("YourGraphicsDriverHasChanged"):UiLanguage.Get("CheckYourGraphicsDriverBeforeContinuing");
            DriverUpdateNotice.Message=driverOriginal?UiLanguage.Get("TheInstalledFilesMatchASupportedVersion"):UiLanguage.Get("YourSavedSetupMayUseAnOlderDriverCheck");
            RenderGraphicsPage();
            if(selected!=null)RenderSetup();UpdateButtons();RenderMyGames();RefreshHome();
        }catch(Exception e){EnableRouteButton.IsEnabled=false;bool noIntel=e.Message.Contains("no Intel",StringComparison.OrdinalIgnoreCase)||e.Message.Contains("Intel graphics device was not found",StringComparison.OrdinalIgnoreCase);graphicsCheckState=noIntel?GraphicsCheckState.NoIntel:GraphicsCheckState.Failed;graphicsDriverState=noIntel?GraphicsDriverState.Unsupported:GraphicsDriverState.Unknown;graphicsWindowsState=GraphicsWindowsState.Error;DriverSummary.Text=PlainLanguage.Error(e.Message);DriverUpdateNotice.IsOpen=true;DriverUpdateNotice.Title=UiLanguage.Get("GraphicsCheckCouldNotFinish");DriverUpdateNotice.Message=UiLanguage.Get("FinishInstallingTheGraphicsDriverThen");Log("Driver inspection stopped: "+e.Message);RenderGraphicsPage();if(selected!=null)RenderSetup();UpdateButtons();RenderMyGames();RefreshHome();}
    }
    bool LimitAvailable(int mib)=>DriverLimitChoices.IsAvailable(mib,limitCapabilities,TrialMode||selectedReceipt?.Trial==true);
    string CapabilitySummary(){
        var available=limitCapabilities.Where(p=>p.Value.Available).Select(p=>SetupPresentation.Limit(p.Key)).ToArray();
        if(available.Length==0)return UiLanguage.Get("NoGameSpecificPatchSizesAreVerifiedFor");
        if(driverOriginal)return UiLanguage.Get("VerifiedPatchSizesForThisExactDriver")+string.Join(", ",available)+UiLanguage.Get("ThisChecksThePatchFilesGameBehaviorAnd");
        if(successfulTrial!=null)return UiLanguage.Get("ThisExactDriverPassedIsolatedLoadChecks")+string.Join(", ",available)+UiLanguage.Get("CacheCapacityHasNotBeenMeasured");
        return UiLanguage.Get("NoGameSpecificPatchSizesAreVerifiedFor");
    }
    string CacheSizesForGame(){
        var sizes=new SortedSet<int>{512};
        foreach(var capability in limitCapabilities.Values.Where(c=>c.Available&&DriverLimitChoices.IsAvailable(c.MiB,limitCapabilities,TrialMode)))sizes.Add(capability.MiB);
        return string.Join(", ",sizes.Select(CacheLabel));
    }
    async Task CheckDriverChanged() {
        if(busy||checkingDriver||closing||preview||driverIdentity.Length==0)return;checkingDriver=true;
        try {
            var reply=await safety.RunAsync(new("DriverIdentity",ReadOnly:true));if(!reply.Ok)throw new IOException(reply.Message);
            string current=reply.Data.GetProperty("IdentityTag").GetString()??"";if(closing)return;
            if(current==driverIdentity){
                if(DriverPanel.Visibility==Visibility.Visible){var status=await safety.RunAsync(new("Routing",ReadOnly:true));if(status.Ok){bool enabled=status.Data.GetProperty("DeveloperOverride").GetBoolean(),reboot=status.Data.GetProperty("RebootRequired").GetBoolean();var route=reboot?GraphicsWindowsState.RestartRequired:enabled?GraphicsWindowsState.On:GraphicsWindowsState.Off;if(route!=graphicsWindowsState){graphicsWindowsState=route;routingReady=enabled&&!reboot;RenderGraphicsPage();RefreshHome();}}}
                return;
            }
            ShowDriverChange(current);
        }catch(Exception e){if(!closing)Log("Driver update check unavailable: "+e.Message);}finally{checkingDriver=false;}
    }
    void ShowDriverChange(string current) {
        driverIdentity=current;driverOriginal=false;successfulTrial=null;successfulTrialDriver=null;trialEligible=false;graphicsCheckState=GraphicsCheckState.Running;graphicsDriverState=GraphicsDriverState.Changed;graphicsCopyTestState=GraphicsCopyTestState.Stale;
        DriverUpdateNotice.IsOpen=true;DriverUpdateNotice.Title=UiLanguage.Get("YourGraphicsDriverHasChanged");
        DriverUpdateNotice.Message=UiLanguage.Get("SetUpGamesStillLoadTheirCopyOfTheOld");
        DriverSummary.Text=UiLanguage.Get("TheInstalledGraphicsSoftwareHasChanged");
        homeVersion="";Log("Driver change detected from registry/file metadata. Rechecking automatically.");if(selected!=null)RenderSetup();UpdateButtons();RefreshHome();if(DriverPanel.Visibility==Visibility.Visible)_=CheckTrialSupport();
    }
    async Task PollGame() {
        if(busy||backgroundCheck||selected==null||activeModBlocker is not null||LibraryPanel.Visibility!=Visibility.Visible)return;
        var game=selected;string id=game.Key;backgroundCheck=true;backgroundPolls++;
        try {
            await SampleAntiCheat(game);if(selected?.Key!=id)return;
            if(TrialMode&&!game.TrialProfileReady) {
                await DiscoverSelected(true);
                if(selected?.Key==id&&selected.TrialProfileReady&&!busy)await ShowGame();
                else if(activeModBlocker is not null&&selected?.Key==id&&!busy)RenderMyGames(); // blocked: polling stops, so show it now
            }else if(!game.Supported) {
                if(await DiscoverSelected(true)&&selected?.Key==id&&!busy)await ShowGame();
                else if(activeModBlocker is not null&&selected?.Key==id&&!busy)RenderMyGames();
            }else if(NeedsControlObservation()) {
                // Polling never enters global busy mode, clears artwork, or rechecks Steam safety. The worker only runs
                // once the game does: Steam can take a while to start it.
                if(!GameProcessRunning(game.SupportedExecutable))return;
                var result=await safety.RunAsync(new("VerifyControl",ReceiptPath:store.Receipt(id),ReadOnly:preview));
                if(!result.Ok)throw new InvalidOperationException(result.Message);
                if(selected?.Key!=id||busy)return;
                if(result.Data.GetProperty("Verified").GetBoolean()) {
                    if(!await ReadSetup(game))return;
                    gameLoadResult=MyGamesLoadResult.DriverCopyLoaded;
                    RenderSetup();Log("Original private-driver loading checked automatically.");
                }
            }else if(selectedReceipt is not null&&game.Supported){
                // Watches the game as long as its page is open, however it was started: a cheap in-process check every
                // tick, and the worker's module scan and driver hash only while a run isn't classified yet.
                if(!GameProcessRunning(game.SupportedExecutable)){
                    if(observedRunningExe is null)return;
                    observedRunningExe=null;var before=gameLoadResult;gameLoadResult=MyGamesLoadResult.Unknown;RuntimeDetails.Text=GameClosedMessage;
                    if(GamePollPolicy.ShouldRender(before,gameLoadResult))RenderMyGames();
                    return;
                }
                if(observedRunningExe is not null&&gameLoadResult!=MyGamesLoadResult.Unknown)return; // this run is classified
                observedRunningExe=game.SupportedExecutable;
                var observed=await safety.RunAsync(new("ObserveGame",game.SupportedExecutable,ReadOnly:preview));
                if(selected?.Key!=id||busy)return;
                string message=observed.Message;RuntimeDetails.Text=message;
                var previous=gameLoadResult;ClassifyGameObservation(game,message);
                bool saved=false;
                if(gameLoadResult==MyGamesLoadResult.DriverCopyLoaded&&!ReceiptLoadVerified()&&!preview) {
                    // Persist the check so it survives closing the game. The worker re-verifies by itself.
                    try{var verify=await safety.RunAsync(new("VerifySize",ReceiptPath:store.Receipt(id)));
                        if(verify.Ok&&verify.Data.GetProperty("Verified").GetBoolean()&&selected?.Key==id&&!busy&&await ReadSetup(game)){saved=true;RenderSetup();Log("Cache size "+CacheLabel(selectedReceipt?.MiB??512)+" loaded in game; check saved.");}}
                    catch(Exception ex){Log("Saving the load check failed: "+ex.Message);}
                }
                if(gameLoadResult==MyGamesLoadResult.DriverCopyLoaded&&ReceiptLoadVerified())await LinkCacheFileFromGame(game);
                if(saved||GamePollPolicy.ShouldRender(previous,gameLoadResult))RenderMyGames();
            }
            lastBackgroundError="";
        }catch(Exception e){if(lastBackgroundError!=e.Message){Log("Automatic check paused: "+e.Message);lastBackgroundError=e.Message;}}
        finally{backgroundCheck=false;}
    }
    void ClassifyGameObservation(SteamGame game,string message){
        if(message.Contains("not running",StringComparison.OrdinalIgnoreCase)||message.Contains("could not be fully inspected",StringComparison.OrdinalIgnoreCase)||message.Contains("No Xe2 driver path was observed",StringComparison.OrdinalIgnoreCase)){gameLoadResult=MyGamesLoadResult.Unknown;return;}
        string[] lines=message.Split(new[]{"\r\n","\n"},StringSplitOptions.RemoveEmptyEntries);
        string? moduleLine=lines.FirstOrDefault(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains("PID ",StringComparison.OrdinalIgnoreCase));
        string? path=moduleLine?.Split(": ",2,StringSplitOptions.None).LastOrDefault();
        string? diskHash=lines.FirstOrDefault(line=>line.StartsWith("Disk SHA-256:",StringComparison.OrdinalIgnoreCase))?.Split(':',2)[1].Trim();
        bool copyPath=path?.StartsWith(game.SupportedExecutable+".local\\",StringComparison.OrdinalIgnoreCase)==true;
        bool matching=false;
        if(copyPath&&path is not null&&diskHash is not null&&selectedReceipt is not null&&selectedReceipt.Files.TryGetValue(Path.GetFileName(path),out string? expected))matching=expected.Equals(diskHash,StringComparison.OrdinalIgnoreCase);
        gameLoadResult=matching?MyGamesLoadResult.DriverCopyLoaded:moduleLine is not null?MyGamesLoadResult.NormalDriverLoaded:MyGamesLoadResult.Unknown;
    }
    async Task<bool> ReadSetup(SteamGame game) {
        GameSetupState? state=null;
        if(game.SupportedExecutable!=null)try {
            var reply=await safety.RunAsync(new("GameState",game.SupportedExecutable,store.Receipt(game)));
            if(!reply.Ok)throw new InvalidOperationException(reply.Message);state=GameSetupState.FromReply(reply);
        }catch(Exception e){var blocker=BlockerFromError(e.Message,game.SupportedExecutable);if(blocker is not null){activeModBlocker=blocker;activeModBlockerGameKey=game.Key;discoveryTimer.Stop();}state=new(false,false,false,false,null,e.Message);}
        if(selected?.Key!=game.Key)return false;
        setupState=state;selectedReceipt=state?.Receipt;recordValid=state?.RecordValid==true;receiptValid=state?.ContentsValid==true;
        return true;
    }
    void RenderSetup() {
        if(selected==null)return;
        var presentation=SetupPresentation.From(setupState,selected.Supported,routingReady,GameDriverReady);if(successfulTrial!=null&&setupState?.Configured==true&&selectedReceipt?.Trial!=true&&!GameDriverReady)presentation=new SetupPresentation(UiLanguage.Format("SavedOlderSetup",SetupPresentation.Limit(selectedReceipt!.MiB)),UiLanguage.Get("UpdateThisGamesSetup"),UiLanguage.Get("TheDriverCheckPassedUseDefaultSettings"),false);
        GameStatus.Text=presentation.Installed;CurrentCap.Text=presentation.Installed;
        GameNotice.Title=presentation.Title;GameNotice.Message=presentation.Next;
        GameNotice.Severity=setupState?.Error!=null||setupState?.CompatibilityRepairRequired==true?InfoBarSeverity.Warning:InfoBarSeverity.Informational;
        GameNotice.IsOpen=setupState?.Error!=null||setupState?.CompatibilityRepairRequired==true;
        gameGuide=GameGuide.From(setupState,selected.Supported,routingReady,GameDriverReady,successfulTrial!=null);GuideTitle.Text=gameGuide.Title;GuideBody.Text=gameGuide.Body;GuideButton.Content=gameGuide.Action=="Launch"?GameLaunch.For(selected).Caption:gameGuide.Button;
        GameSource.Text=UiLanguage.Format("LibraryCaption",selected.Source.ToUpperInvariant());
        bool ready=setupState?.Configured==true&&selectedReceipt?.MiB>512&&GameDriverReady&&routingReady&&setupState?.Error==null;
        GuideCard.Visibility=ready?Visibility.Collapsed:Visibility.Visible;
        SetupStage.Text=gameGuide.Action switch{"Graphics"=>UiLanguage.Get("BeforeGameSetup"),"Prepare"=>UiLanguage.Get("Step2Of4PrepareGameFiles"),"Apply"=>UiLanguage.Get("Step4Of4ChooseACacheSize"),"Launch" when NeedsControlObservation()=>UiLanguage.Get("Step3Of4CheckTheGameFiles"),"Launch"=>UiLanguage.Get("Step1Of4FindTheGameFiles"),_=>UiLanguage.Get("SetupNeedsAttention")};
        bool inGameSetup=gameGuide.Action is "Launch" or "Prepare" or "Apply";int progress=gameGuide.Action switch{"Launch" when NeedsControlObservation()=>50,"Prepare"=>25,"Apply"=>75,_=>0};SetupProgress.Value=progress;SetupProgress.Visibility=inGameSetup?Visibility.Visible:Visibility.Collapsed;SetupProgress.IsIndeterminate=false;
        GuideButton.Visibility=gameGuide.Action is "Apply" or "Prepare" or "Launch" or "Restore"?Visibility.Collapsed:Visibility.Visible;
        updatingChoice=true;
        int desired=desiredLimits.GetValueOrDefault(selected.Key,selectedReceipt?.MiB??512);if(!LimitAvailable(desired)&&desired!=512&&!(setupState?.Configured==true&&selectedReceipt?.MiB==desired)){desired=DriverLimitChoices.Fallback(limitCapabilities,TrialMode||selectedReceipt?.Trial==true);desiredLimits[selected.Key]=desired;}foreach(var item in CapChoice.Items.OfType<ComboBoxItem>())item.IsEnabled=LimitAvailable(int.Parse(item.Tag.ToString()!));
        CapChoice.SelectedItem=CapChoice.Items.OfType<ComboBoxItem>().FirstOrDefault(i=>int.Parse(i.Tag.ToString()!)==desired);
        updatingChoice=false;UpdateButtons();RenderMyGames();RefreshHome();
    }
    string LaunchThroughLabel()=>selected is null?UiLanguage.Get("LaunchGame"):selected.Source=="Manual"?UiLanguage.Get("StartGame"):UiLanguage.Get("LaunchThrough")+selected.Source;
    static string CacheLabel(int mib)=>mib<=512?UiLanguage.Get("Default"):SetupPresentation.Limit(mib);
    void RenderMyGames(){
        RenderMonitorButton();
        if(GameStep1==null||LibraryPanel.Visibility!=Visibility.Visible)return;
        RefreshTrend();
        MyGamesPageInputs input;
        if(developerMyGamesPreview&&myGamesPreviewInput is not null) input=myGamesPreviewInput;
        else {
            int chosen=selected is null?512:desiredLimits.GetValueOrDefault(selected.Key,selectedReceipt?.MiB is >512?selectedReceipt.MiB:512);
            selectedCacheMiB=chosen;
            bool installed=selected is not null&&Directory.Exists(selected.InstallDirectory);
            bool exists=setupState?.FolderExists==true||setupState?.ReceiptExists==true;
            bool valid=!exists||setupState?.RecordValid==true&&setupState?.ContentsValid==true;
            input=new(
                GraphicsReady:graphicsPageState?.ReadyForGames==true,
                HasGames:games.Count>0,HasSelection:selected is not null,GameInstalled:selected is not null&&games.Any(g=>g.Key==selected.Key),
                ProfileFound:selected?.Supported==true,Dx12Unavailable:false,
                SetupExists:exists,SetupValid:valid,SetupRunning:setupOperationRunning,
                ControlVerified:!NeedsControlObservation(),SizeApplyRunning:setupOperationRunning&&setupState?.Configured==true,
                AppliedDefault:selectedReceipt?.MiB is null or <=512,ChosenDefault:chosen<=512,
                LoadResult:EffectiveLoadResult(),LaunchLabel:LaunchThroughLabel(),CacheSize:CacheLabel(chosen),AvailableSizes:CacheSizesForGame(),AppliedChoiceMatches:selectedReceipt?.MiB==chosen,TrialNeedsRetest:setupState?.TrialNeedsRetest==true,DiscoveryMessage:discoveryMessage,SizeVerified:setupState?.Configured==true&&selectedReceipt?.MiB>512&&selectedReceipt.Status=="size-loading-verified",
                ModBlocker:selected?.Key==activeModBlockerGameKey?activeModBlocker:null,
                RecorderUpdate:selected?.Key==activeModBlockerGameKey&&activeModBlocker is {IsDirectory:false} blockingDll&&ScsKillerBridge.IsRecorder(blockingDll.Path)&&(ScsKillerBridge.IsDotLocalAware(scs?.RecorderSource())||ScsKillerBridge.RecorderLoaderSource!=null&&scs?.RecorderSource()!=null),
                RequiresTrialProfile:TrialMode,TrialProfileFound:selected?.TrialProfileReady==true,
                AntiCheatSeen:selected is null?null:sightings?.Get(selected.Key),
                AntiCheatFiles:selected is not null&&antiCheatHints.TryGetValue(selected.Key,out var acFiles)&&acFiles.AlwaysOn?acFiles:null,
                AntiCheatOverride:selected is null?null:overrides?.Get(selected.Key));
        }
        var state=MyGamesPageStates.Resolve(input);
        if(myGamesChangeStep==2&&state.Step2Complete)state=state with{HeaderStatus=UiLanguage.Get("SetUpLaunchToCheck"),ListBadge=UiLanguage.Get("SetUp"),Step2Result=UiLanguage.Get("ReadyToCheckAgain"),Step2Body=UiLanguage.Get("StartTheGameInDirectX12ArcCacheChecksIts"),Step2Complete=false,Step3Result=UiLanguage.Get("WaitingForStep2"),Step3Body="",Step3Complete=false,ExpandedStep=2,ShowSizeChoices=false,ShowSizeApply=false,ShowStep2Launch=true,ShowStep3Launch=false,AccentButton=input.LaunchLabel,AccentAction=MyGamesAction.Launch,Warning=null};
        if(myGamesChangeStep==3&&state.Step3Complete&&state.ShowGameFlow)state=state with{ExpandedStep=3,ShowSizeChoices=true,ShowStep3Launch=true,ShowSizeApply=false,AccentButton=input.LaunchLabel,AccentAction=MyGamesAction.Launch};
        if(!developerMyGamesPreview&&GameProcessRunning(selected?.SupportedExecutable))state=MyGamesPageStates.WhileGameRunning(state);myGamesPageState=state;
        GameTitle.Text=selected?.Name??UiLanguage.Get("ChooseAGame");GameSource.Text=selected is null?UiLanguage.Get("GameLibrary"):UiLanguage.Format("LibraryCaption",selected.Source.ToUpperInvariant());
        GameStatus.Text=state.HeaderStatus;
        GameFlowCard.Visibility=state.ShowGameFlow?Visibility.Visible:Visibility.Collapsed;
        GraphicsGateCard.Visibility=state.ShowGraphicsGate?Visibility.Visible:Visibility.Collapsed;
        GameHeaderCard.Visibility=selected is null?Visibility.Collapsed:Visibility.Visible;
        bool message=state.ShowEmptyLibrary||state.ShowNoSelection||state.Key is "dx12-unavailable" or "game-uninstalled" or "problem-recovery" or "size-retest-required" or "blocked-by-another-mod" or "blocked-by-old-recorder" or "setup-needs-attention" or "anticheat-running" or "anticheat-files" or "anticheat-with-copy";
        LibraryMessageCard.Visibility=message?Visibility.Visible:Visibility.Collapsed;
        LibraryMessageTitle.Text=state.HeaderStatus;
        LibraryMessageText.Text=state.Warning??(state.ShowNoSelection?UiLanguage.Get("SelectAGameFromTheListToSeeItsSetupSteps"):state.ShowEmptyLibrary?UiLanguage.Get("AddAGameToStartSettingUpGameSpecific"):string.Empty);
        SetupAttentionDetails.Visibility=state.Key=="setup-needs-attention"&&!string.IsNullOrWhiteSpace(input.DiscoveryMessage)?Visibility.Visible:Visibility.Collapsed;
        if(state.Key!="setup-needs-attention")SetupAttentionDetails.IsExpanded=false;SetupAttentionRawDetails.Text=input.DiscoveryMessage??string.Empty;
        LibraryMessageButton.Content=state.AccentButton;LibraryMessageButton.Visibility=state.AccentButton.Length>0?Visibility.Visible:Visibility.Collapsed;LibraryMessageButton.IsEnabled=!busy;
        MyGamesAdvancedCard.Visibility=state.ShowEmptyLibrary||state.ShowNoSelection||state.Key is "blocked-by-another-mod" or "blocked-by-old-recorder" or "setup-needs-attention"?Visibility.Collapsed:Visibility.Visible;
        BlockerCheckAgainLink.Visibility=state.Key is "blocked-by-another-mod" or "blocked-by-old-recorder"?Visibility.Visible:Visibility.Collapsed;
        AntiCheatOverrideButton.Visibility=state.Key is "anticheat-running" or "anticheat-files" or "anticheat-with-copy"?Visibility.Visible:Visibility.Collapsed;AntiCheatOverrideButton.IsEnabled=!busy;
        AntiCheatOverrideButton.Content=state.Key=="anticheat-with-copy"?UiLanguage.Get("KeepUsingTheDriverCopyAnyway"):UiLanguage.Get("UseArcCacheWithThisGameAnyway");
        var accepted=selected is null?null:overrides?.Get(selected.Key);
        AntiCheatOverrideBar.IsOpen=accepted is not null;
        if(accepted is not null&&selected is not null){string who=input.AntiCheatSeen?.Name??input.AntiCheatFiles?.Name??(antiCheatHints.TryGetValue(selected.Key,out var acHint)&&acHint.Level is AntiCheatLevel.AlwaysOn or AntiCheatLevel.Optional?acHint.Name:UiLanguage.Get("AnAntiCheat"));AntiCheatOverrideBar.Message=UiLanguage.Format("YouAcceptedTheRiskOnCanSeeThisGames",accepted.Value.ToLocalTime(),who);}
        FlowWarningBorder.Visibility=string.IsNullOrWhiteSpace(state.Warning)||state.Key is "problem-normal-driver" or "problem-size-normal-driver" or "problem-check-failed"?Visibility.Collapsed:Visibility.Visible;
        FlowWarningText.Text=state.Warning??string.Empty;
        GameStep1Mark.Text=state.Step1Complete?"✓":"1";GameStep2Mark.Text=state.Step2Complete?"✓":"2";GameStep3Mark.Text=state.Step3Complete?"✓":"3";
        GameStep1Result.Text=state.Step1Result;GameStep2Result.Text=state.Step2Result;GameStep3Result.Text=state.Step3Result;
        ChangeCheckLink.Visibility=state.Step2Complete?Visibility.Visible:Visibility.Collapsed;ChangeCheckLink.Content=UiLanguage.Get("CheckAgain");ChangeSizeLink.Visibility=state.Step3Complete?Visibility.Visible:Visibility.Collapsed;
        GameStep1Body.Text=state.ExpandedStep==1?state.Step1Body:string.Empty;
        GameStep2Body.Text=state.ExpandedStep==2?state.Step2Body:string.Empty;
        GameStep3Body.Text=state.ExpandedStep==3?state.Step3Body:string.Empty;
        GameStep1Body.Visibility=string.IsNullOrWhiteSpace(GameStep1Body.Text)?Visibility.Collapsed:Visibility.Visible;
        GameStep2Body.Visibility=string.IsNullOrWhiteSpace(GameStep2Body.Text)?Visibility.Collapsed:Visibility.Visible;
        GameStep3Body.Visibility=string.IsNullOrWhiteSpace(GameStep3Body.Text)?Visibility.Collapsed:Visibility.Visible;
        GameStep1.Visibility=state.ShowGameFlow?Visibility.Visible:Visibility.Collapsed;
        GameStep2.Visibility=state.ShowGameFlow?Visibility.Visible:Visibility.Collapsed;
        GameStep3.Visibility=state.ShowGameFlow?Visibility.Visible:Visibility.Collapsed;
        SetupGameButton.Visibility=state.AccentAction is MyGamesAction.SetUp or MyGamesAction.LaunchForDiscovery?Visibility.Visible:Visibility.Collapsed;
        SetupGameButton.Content=state.AccentButton;
        SetupGameButton.IsEnabled=!busy;
        bool launch2=state.ExpandedStep==2&&state.AccentAction is MyGamesAction.Launch or MyGamesAction.LaunchAgain;
        bool launch3=state.ExpandedStep==3&&state.AccentAction is MyGamesAction.Launch or MyGamesAction.LaunchAgain;
        LaunchInitialButton.Visibility=launch2?Visibility.Visible:Visibility.Collapsed;
        LaunchConfirmButton.Visibility=launch3?Visibility.Visible:Visibility.Collapsed;
        LaunchInitialButton.Content=state.AccentAction==MyGamesAction.LaunchAgain?UiLanguage.Get("LaunchAgain"):input.LaunchLabel;
        LaunchConfirmButton.Content=state.AccentAction==MyGamesAction.LaunchAgain?UiLanguage.Get("LaunchAgain"):input.LaunchLabel;
        LaunchInitialButton.IsEnabled=!busy;LaunchConfirmButton.IsEnabled=!busy;
        ApplySizeButton.Visibility=state.AccentAction==MyGamesAction.ApplySize?Visibility.Visible:Visibility.Collapsed;
        ApplySizeButton.Content=state.AccentButton;ApplySizeButton.IsEnabled=!busy;
        GameSizeOptions.Children.Clear();GameSizeOptions.Visibility=state.ShowSizeChoices&&state.ExpandedStep==3?Visibility.Visible:Visibility.Collapsed;
        if(state.ShowSizeChoices){
            var supported=new SortedSet<int>{512};
            if(developerMyGamesPreview){foreach(string item in input.AvailableSizes.Split(',',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries)){if(item.Equals("Default",StringComparison.OrdinalIgnoreCase))supported.Add(512);else if(int.TryParse(item.Replace(" GB",string.Empty,StringComparison.OrdinalIgnoreCase),out int gb))supported.Add(gb*1024);}}
            else foreach(var c in limitCapabilities.Values.Where(c=>c.Available&&DriverLimitChoices.IsAvailable(c.MiB,limitCapabilities,TrialMode)))supported.Add(c.MiB);
            foreach(int mib in supported){
                var choice=CapChoice.Items.OfType<ComboBoxItem>().FirstOrDefault(x=>int.TryParse(x.Tag?.ToString(),out int value)&&value==mib);
                if(choice is null)continue;
                bool isSelected=mib==selectedCacheMiB;
                var option=new Button{Content=CacheLabel(mib),Tag=mib.ToString(),IsEnabled=!busy,MinWidth=86,MinHeight=40,Margin=new Thickness(0,0,5,0),Background=new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255,isSelected?(byte)48:(byte)55,isSelected?(byte)59:(byte)58,isSelected?(byte)63:(byte)62)),BorderBrush=new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255,isSelected?(byte)82:(byte)82,isSelected?(byte)199:(byte)88,isSelected?(byte)242:(byte)94)),BorderThickness=new Thickness(isSelected?2:1)};
                option.Click+=SelectSize;GameSizeOptions.Children.Add(option);
            }
        }
        GameStep1Progress.Visibility=state.ShowProgress&&state.ExpandedStep==1?Visibility.Visible:Visibility.Collapsed;
        GameStep1Progress.IsIndeterminate=false;GameStep1Progress.Value=state.ShowProgress?45:0;
        GameStep1ProgressText.Text=state.ProgressText;GameStep1ProgressText.Visibility=state.ShowProgress&&state.ExpandedStep==1?Visibility.Visible:Visibility.Collapsed;
        GameFlowProgress.Visibility=state.ShowProgress&&state.ExpandedStep==2?Visibility.Visible:Visibility.Collapsed;
        GameFlowProgress.IsIndeterminate=false;GameFlowProgress.Value=state.ShowProgress?45:0;
        GameFlowProgressText.Text=state.ProgressText;GameFlowProgressText.Visibility=state.ShowProgress&&state.ExpandedStep==2?Visibility.Visible:Visibility.Collapsed;
        GameStep3Progress.Visibility=state.ShowProgress&&state.ExpandedStep==3?Visibility.Visible:Visibility.Collapsed;
        GameStep3Progress.IsIndeterminate=false;GameStep3Progress.Value=state.Key=="size-apply-running"?70:state.ShowProgress?45:0;
        GameStep3ProgressText.Text=state.ProgressText;GameStep3ProgressText.Visibility=state.ShowProgress&&state.ExpandedStep==3?Visibility.Visible:Visibility.Collapsed;
        StopFlowButton.Visibility=state.ShowStop&&state.ExpandedStep==2?Visibility.Visible:Visibility.Collapsed;StopFlowButton.IsEnabled=developerMyGamesPreview||!busy;
        StopSizeCheckButton.Visibility=state.ShowStop&&state.ExpandedStep==3?Visibility.Visible:Visibility.Collapsed;StopSizeCheckButton.IsEnabled=developerMyGamesPreview||!busy;
        ScsCard.Visibility=state.ShowGameFlow&&state.Step2Complete?Visibility.Visible:Visibility.Collapsed;
        ScsStatusButton.IsEnabled=!busy&&!scsRunning&&selected!=null&&scs?.CliPath!=null&&selected?.Source=="Steam"&&!developerMyGamesPreview;
        var preparation=ScsPreparation();
        ScsCompileButton.IsEnabled=preparation.CanCompile&&!developerMyGamesPreview;
        ScsSummary.Text=preparation.Summary;ScsCompileReason.Text=preparation.BlockReason??"";ScsCompileReason.Visibility=preparation.BlockReason==null?Visibility.Collapsed:Visibility.Visible;
        RenderScsTool();
        RestoreButton.Visibility=setupState?.ReceiptExists==true&&state.Key is not "empty-library" and not "no-selection"?Visibility.Visible:Visibility.Collapsed;
        RestoreButton.IsEnabled=!busy&&recordValid&&selected?.SupportedExecutable is not null&&!developerMyGamesPreview;
        RemoveManualButton.Visibility=selected?.Source=="Manual"?Visibility.Visible:Visibility.Collapsed;
        RemoveManualButton.IsEnabled=!busy&&!developerMyGamesPreview;
        ImportButton.IsEnabled=!busy&&selected is not null&&!developerMyGamesPreview;
        ObserveButton.IsEnabled=!busy&&selected?.SupportedExecutable is not null&&!developerMyGamesPreview;
        MonitorButton.IsEnabled=!busy&&selected?.Supported==true&&!developerMyGamesPreview;
        RuntimeStatus.Text=gameLoadResult switch{MyGamesLoadResult.DriverCopyLoaded=>UiLanguage.Get("DriverCopyLoadedTheProcessPathAndOn"),MyGamesLoadResult.NormalDriverLoaded=>UiLanguage.Get("NormalIntelDriverLoadedCloseTheGameThen"),MyGamesLoadResult.Checking=>UiLanguage.Get("CheckingTheLoadedDriver"),MyGamesLoadResult.Failed=>UiLanguage.Get("TheCheckCouldNotConfirmTheLoadedDriver"),_=>UiLanguage.Get("NoLoadedDriverCheckHasBeenRunFor")};
        if(!string.IsNullOrWhiteSpace(input.AvailableSizes))LimitAvailability.Text=UiLanguage.Get("CacheSizesAvailable")+input.AvailableSizes;
        GameDetails.Text=selected is null?UiLanguage.Get("SelectAGameToSeeItsFolders"):UiLanguage.Format("StoreIDInstallFolderRecoveryRecord",selected.Source,selected.ExternalId??selected.AppId.ToString(),selected.InstallDirectory,store.Receipt(selected));
        if(developerMyGamesPreview){
            HomePanel.Visibility=Visibility.Collapsed;DriverPanel.Visibility=Visibility.Collapsed;ActivityPanel.Visibility=Visibility.Collapsed;SettingsPanel.Visibility=Visibility.Collapsed;LibraryPanel.Visibility=Visibility.Visible;
            GlobalNotice.IsOpen=false;FooterStatus.Text=string.Empty;
        }
        Filter();
        if(developerMyGamesPreview){if(GamesList.Visibility==Visibility.Visible)GamesList.Focus(FocusState.Programmatic);else if(LibraryMessageButton.Visibility==Visibility.Visible)LibraryMessageButton.Focus(FocusState.Programmatic);}
    }
    void Step1Action(object sender,RoutedEventArgs e){if(myGamesPageState?.AccentAction==MyGamesAction.LaunchForDiscovery)LaunchGame(sender,e);else ApplyGame(sender,e);}
    void ChangeGameStep1(object sender,RoutedEventArgs e){if(PreviewOnlyFeedback())return;GamesList.Focus(FocusState.Programmatic);}
    void ChangeGameStep2(object sender,RoutedEventArgs e){if(PreviewOnlyFeedback())return;myGamesChangeStep=2;gameLoadResult=MyGamesLoadResult.Unknown;RenderMyGames();}
    void ChangeGameStep3(object sender,RoutedEventArgs e){if(PreviewOnlyFeedback())return;myGamesChangeStep=3;RenderMyGames();}
    void LibraryMessageAction(object sender,RoutedEventArgs e){
        if(PreviewOnlyFeedback())return;
        switch(myGamesPageState?.AccentAction){case MyGamesAction.AddGame:AddManualGame(sender,e);break;case MyGamesAction.OpenGraphics:OpenGraphics(sender,e);break;case MyGamesAction.OpenGameFolder:OpenSelectedGameFolder();break;case MyGamesAction.UpdateRecorder:UpdateBlockingRecorder();break;case MyGamesAction.LaunchForDiscovery:LaunchGame(sender,e);break;case MyGamesAction.RestoreGame:RestoreGame(sender,e);break;case MyGamesAction.ChooseAnotherGame:GamesList.Focus(FocusState.Programmatic);break;case MyGamesAction.ReviewSetup:case MyGamesAction.ReviewSavedSetup:MyGamesAdvanced.IsExpanded=true;break;}
    }
    void OpenSelectedGameFolder(){if(selected is null)return;try{Process.Start(new ProcessStartInfo("explorer.exe"){UseShellExecute=true,ArgumentList={selected.InstallDirectory}});}catch(Exception e){Log("Could not open game folder: "+e.Message);}}
    async void RecheckBlockedGame(object sender,RoutedEventArgs e){if(PreviewOnlyFeedback())return;ForgetBlocker();discoveryTimer.Stop();await ShowGame();}
    void StopGameCheck(object sender,RoutedEventArgs e){
        if(PreviewOnlyFeedback())return;discoveryTimer.Stop();gameLoadResult=MyGamesLoadResult.Failed;RenderMyGames();
    }
    async Task ShowGame() {
        discoveryTimer.Stop();var game=selected;if(!string.Equals(observedRunningExe,game?.SupportedExecutable,StringComparison.OrdinalIgnoreCase))observedRunningExe=null;if(activeModBlockerGameKey!=game?.Key)RestoreBlocker(game);Details.Visibility=Visibility.Visible;if(game==null){GameTitle.Text=UiLanguage.Get("ChooseAGame");GameStatus.Text=UiLanguage.Get("ChooseAGameFromTheList");UpdateButtons();RenderMyGames();RefreshHome();return;}
        if(!games.Any(g=>g.Key==game.Key)){
            GameTitle.Text=game.Name;GameSource.Text=UiLanguage.Format("LibraryCaption",game.Source.ToUpperInvariant());setupState=null;recordValid=false;receiptValid=false;selectedReceipt=null;
            try{string receipt=store.Receipt(game);if(File.Exists(receipt))selectedReceipt=JsonSerializer.Deserialize<ReceiptState>(File.ReadAllText(receipt),new JsonSerializerOptions{PropertyNameCaseInsensitive=true});}catch(Exception error){Log("Saved setup could not be read: "+error.Message);}
            RenderMyGames();UpdateButtons();return;
        }
        await DiscoverSelected();if(selected?.Key!=game.Key)return;game=selected;
        GameTitle.Text=game.Name;
        string artKey=string.Join("|",game.ArtworkSources);
        if(displayedArtwork!=artKey){displayedArtwork=artKey;GamePlaceholder.Visibility=Visibility.Visible;GameArtwork.Source=ArtworkImages.Get(game.ArtworkSources,240);}
        GameDetails.Text=UiLanguage.Format("LibraryIDInstallFolderRecoveryRecord",game.Source,game.ExternalId??game.AppId.ToString(),game.InstallDirectory,store.Receipt(game));
        safetyAllowed=false;
        try {
            var assessment=(await safety.RunAsync(new("Safety",SteamAppId:game.AppId,InstallDirectory:game.InstallDirectory))).Data;
            if(selected?.Key!=game.Key)return;
            var notice=SafetyPresentation.From(assessment,game.Source);safetyAllowed=!notice.Warn;
            SafetyPanel.Visibility=notice.Warn?Visibility.Visible:Visibility.Collapsed;
            SafetyNotice.IsOpen=notice.Warn;SafetyNotice.Title=notice.Title;SafetyNotice.Message=notice.Message;SafetyNotice.Severity=InfoBarSeverity.Warning;
            SafetyDetails.Text=assessment.GetProperty("Message").GetString()+"\n"+assessment.GetProperty("Multiplayer").GetString()+"\n"+assessment.GetProperty("SteamStatus").GetString();
            Log("Safety: "+SafetyDetails.Text);
        }catch(Exception e){if(selected?.Key!=game.Key)return;SafetyPanel.Visibility=Visibility.Visible;SafetyNotice.IsOpen=true;SafetyNotice.Title=UiLanguage.Get("GameSafetyCouldNotBeConfirmed");SafetyNotice.Message=UiLanguage.Get("AModifiedDriverMayCauseLaunchFailuresOr");SafetyNotice.Severity=InfoBarSeverity.Warning;SafetyDetails.Text=e.Message;Log("Safety check: "+e.Message);}
        if(!await ReadSetup(game))return;
        if(selectedReceipt?.MiB==512&&selectedReceipt.Status=="original-control-loading-verified")gameLoadResult=MyGamesLoadResult.DriverCopyLoaded;
        if(setupState?.Configured==true&&selectedReceipt?.MiB>512)desiredLimits[game.Key]=selectedReceipt.MiB;
        RenderSetup();
        if(activeModBlocker is null&&(!preview||previewWatchSeconds>0)&&(!game.Supported||TrialMode&&!game.TrialProfileReady||NeedsControlObservation()||selectedReceipt is not null||sightings?.Get(game.Key) is not null))discoveryTimer.Start();RenderMyGames();RefreshHome();
    }
    void ArtworkOpened(object sender,RoutedEventArgs e)=>GamePlaceholder.Visibility=Visibility.Collapsed;
    void ArtworkFailed(object sender,ExceptionRoutedEventArgs e)=>GamePlaceholder.Visibility=Visibility.Visible;
    // A load check saved in the receipt counts after the game closes or the app restarts.
    MyGamesLoadResult EffectiveLoadResult()=>MyGamesPageStates.EffectiveLoadResult(gameLoadResult,setupState?.Configured==true,selectedReceipt?.MiB,selectedReceipt?.Status);
    bool ReceiptLoadVerified()=>setupState?.Configured==true&&selectedReceipt is not null&&(selectedReceipt.MiB<=512?selectedReceipt.Status=="original-control-loading-verified":selectedReceipt.Status=="size-loading-verified");
    // By full path: SCSKiller's compile process runs under the game's exe name from its own folder and is not the game.
    // A process whose path can't be read (anti-cheat protected) counts as the game.
    /// <summary>Links the Intel cache file the running game itself has open (Restart Manager): exact, unlike watching which
    /// file grows. Runs once per game start, when its driver copy is confirmed.</summary>
    async Task LinkCacheFileFromGame(SteamGame game){
        if(cacheFiles==null||game.SupportedExecutable is not string exe)return;
        try{
            int? pid=GameProcessId(exe);if(pid==null)return;
            string? file=await Task.Run(()=>CacheFileMap.FileOpenBy(pid.Value));if(file==null)return;
            var current=cacheFiles.For(exe);if(current?.File==file)return;
            var link=cacheFiles.Remember(exe,file,CacheFileMap.CurrentBytes(file)??0,"running game");
            Log(current==null?$"Linked {game.Name} to Intel cache file {file[..8]}… ({Size(link.Bytes)}), the file the running game has open.":$"Corrected {game.Name}'s Intel cache file: the running game uses {file[..8]}… ({Size(link.Bytes)}), not {current.File[..8]}….");
            RenderScsTool();
        }catch(Exception e){Log("The game's Intel cache file could not be checked: "+e.Message);}
    }
    static int? GameProcessId(string executable){
        string full=Path.GetFullPath(executable);
        foreach(var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(full)))using(process){
            try{if(string.Equals(process.MainModule?.FileName,full,StringComparison.OrdinalIgnoreCase))return process.Id;}
            catch(Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException){}
        }
        return null;
    }
    static bool GameProcessRunning(string? executable){
        if(string.IsNullOrWhiteSpace(executable))return false;
        try{
            string full=Path.GetFullPath(executable);bool running=false;
            foreach(var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(full)))using(process){
                if(running)continue;
                try{running=string.Equals(process.MainModule?.FileName,full,StringComparison.OrdinalIgnoreCase);}
                catch(Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException){running=true;}
            }
            return running;
        }catch(Exception e) when (e is ArgumentException or IOException or InvalidOperationException){return false;}
    }
    bool NeedsControlObservation()=>setupState?.Configured==true&&selectedReceipt?.MiB==512&&selectedReceipt.Status!="original-control-loading-verified";
    async Task<bool> DiscoverSelected(bool quiet=false) {
        if(selected==null)return false;var game=selected;
        try {
            var request=new WorkerRequest("DiscoverGame",ReceiptPath:store.Receipt(game),SourceReceipt:successfulTrial,SteamAppId:game.AppId,InstallDirectory:game.InstallDirectory,ReadOnly:preview,LibrarySource:game.Source,ExternalId:game.ExternalId,SelectedExecutable:game.ManualExecutable);
            var reply=quiet?await safety.RunAsync(request):await Engine(request);if(!reply.Ok)throw new InvalidOperationException(reply.Message);
            if(selected?.Key!=game.Key)return false;
            // A check without the game running sees no mod: it keeps a block found earlier. One that saw the game decides.
            var replyBlocker=ReadBlocker(reply.Data);
            if(replyBlocker is not null||reply.Data.GetProperty("Validated").GetBoolean()){activeModBlocker=replyBlocker;activeModBlockerGameKey=replyBlocker is null?null:game.Key;if(replyBlocker is null)knownBlockers.Remove(game.Key);}
        if(activeModBlocker is not null)discoveryTimer.Stop();
            bool found=reply.Data.GetProperty("Validated").GetBoolean();string? exe=reply.Data.GetProperty("Executable").GetString();
            discoveryMessage=reply.Data.GetProperty("Message").GetString()??"";bool trialProfileReady=reply.Data.TryGetProperty("TrialProfileReady",out var trialProfile)&&trialProfile.ValueKind==JsonValueKind.True;bool changed=game.Detected!=found||game.DetectedExecutable!=exe||game.TrialProfileReady!=trialProfileReady;
            var updated=game with{Detected=found,DetectedExecutable=exe,TrialProfileReady=trialProfileReady,Icon=found?(game.Icon??GameIconResolver.FromExecutable(exe)):game.Icon};games=games.Select(g=>g.Key==game.Key?updated:g).ToArray();selected=updated;
            if(changed)Filter();
            if(found||activeModBlocker is not null)discoveryTimer.Stop();return found;
        }catch(Exception e){
            var blocker=BlockerFromError(e.Message,game.SupportedExecutable);
            if(blocker is not null){activeModBlocker=blocker;activeModBlockerGameKey=game.Key;discoveryMessage=e.Message;discoveryTimer.Stop();if(selected?.Key==game.Key)selected=game with{Detected=false,TrialProfileReady=false};return false;}
            if(quiet)throw;discoveryMessage="Automatic detection unavailable: "+e.Message;Log(discoveryMessage);if(selected?.Key==game.Key)selected=game with{Detected=false,TrialProfileReady=false};return false;
        }
    }
    static LocalModBlocker? ReadBlocker(JsonElement data) {
        if(!data.TryGetProperty("BlockedByAnotherMod",out var flag)||flag.ValueKind!=JsonValueKind.True)return null;
        string Text(string name)=>data.TryGetProperty(name,out var value)&&value.ValueKind==JsonValueKind.String?value.GetString()??"":"";
        bool directory=data.TryGetProperty("BlockerIsDirectory",out var isDirectory)&&isDirectory.ValueKind==JsonValueKind.True;
        return new LocalModBlocker(Text("BlockerPath"),directory,Text("BlockerProductName"),Text("BlockerFileDescription"),Text("BlockerCompanyName"));
    }
    static LocalModBlocker? BlockerFromError(string message,string? executable=null) {
        bool proxyError=message.Contains(".local setup is blocked",StringComparison.OrdinalIgnoreCase)||message.Contains("already has a local",StringComparison.OrdinalIgnoreCase);
        bool foreignFolderError=message.Contains("private folder exists without this app's recovery record",StringComparison.OrdinalIgnoreCase);
        if(!proxyError&&!foreignFolderError)return null;
        string? path=message.Split(new[]{"\r\n","\n"},StringSplitOptions.RemoveEmptyEntries).LastOrDefault(line=>line.EndsWith(".dll",StringComparison.OrdinalIgnoreCase)||line.EndsWith(".local",StringComparison.OrdinalIgnoreCase));
        if((string.IsNullOrWhiteSpace(path)||!File.Exists(path)&&!Directory.Exists(path))&&executable is not null){
            string directory=Path.GetDirectoryName(Path.GetFullPath(executable))!;
            if(proxyError)path=new[]{"d3d12.dll","dxgi.dll"}.Select(name=>Path.Combine(directory,name)).FirstOrDefault(File.Exists);
            if(path is null&&foreignFolderError){string local=executable+".local";if(File.Exists(local)||Directory.Exists(local))path=local;}
        }
        if(string.IsNullOrWhiteSpace(path)||!File.Exists(path)&&!Directory.Exists(path))return null;
        bool isDirectory=Directory.Exists(path);string? product=null,description=null,company=null;
        if(!isDirectory)try{var info=FileVersionInfo.GetVersionInfo(path);product=info.ProductName;description=info.FileDescription;company=info.CompanyName;}catch{}
        return new LocalModBlocker(path,isDirectory,product,description,company);
    }
    void CapChanged(object sender,SelectionChangedEventArgs e) {
        if(updatingChoice||selected==null||CapChoice.SelectedItem is not ComboBoxItem item)return;
        int selectedLimit=int.Parse(item.Tag.ToString()!);desiredLimits[selected.Key]=selectedLimit;selectedCacheMiB=selectedLimit;
        if(selectedReceipt?.MiB!=selectedLimit)gameLoadResult=MyGamesLoadResult.Unknown;
        UpdateButtons();RenderMyGames();
    }
    void UpdateButtons() {
        TrialButton.IsEnabled=!busy&&trialEligible;TrialFile.IsEnabled=!busy;GuideButton.IsEnabled=!busy&&selected!=null;
        if(ApplyButton==null)return;
        if(selected!=null){LaunchButton.Content=GameLaunch.For(selected).Caption;RemoveManualButton.Visibility=selected.Source=="Manual"?Visibility.Visible:Visibility.Collapsed;}
        SetupProgress.IsIndeterminate=busy&&SetupProgress.Visibility==Visibility.Visible;
        bool supported=selected?.Supported==true;bool configured=setupState?.Configured==true;
        bool chosenLimitAvailable=CapChoice.SelectedItem is ComboBoxItem selectedCap&&LimitAvailable(int.Parse(selectedCap.Tag.ToString()!));
        ApplyButton.IsEnabled=!busy&&supported&&GameDriverReady&&routingReady&&chosenLimitAvailable&&(configured||setupState?.CanPrepare==true)&&!NeedsControlObservation();
        RestoreButton.IsEnabled=!busy&&selected?.SupportedExecutable!=null&&recordValid&&selectedReceipt?.Status!="removed";LaunchButton.IsEnabled=!busy&&selected!=null;ImportButton.IsEnabled=!busy&&selected!=null;CapChoice.IsEnabled=!busy&&supported;
        RestoreButton.Content=UiLanguage.Get("UseDefaultSettings");
        if(setupState?.FolderExists==true&&!routingReady)LaunchButton.IsEnabled=false;
        if(setupState?.FolderExists==true&&(!configured||!GameDriverReady))LaunchButton.IsEnabled=false;
        ApplyButton.Content=NeedsControlObservation()?UiLanguage.Get("StartTheGameToCheckSetup"):configured?UiLanguage.Get("ApplyThisCacheSize"):UiLanguage.Get("SetUpThisGame");

        bool same=configured&&CapChoice.SelectedItem is ComboBoxItem choice&&int.Parse(choice.Tag.ToString()!)==selectedReceipt?.MiB;
        if(same&&!NeedsControlObservation()){ApplyButton.IsEnabled=false;ApplyButton.Content=UiLanguage.Get("ThisSizeIsAlreadySet");}
        if(!GameDriverReady&&supported)ApplyButton.Content=UiLanguage.Get("CheckGraphicsSupportFirst");
        if(selected!=null)SafetyPanel.Visibility=!safetyAllowed?Visibility.Visible:Visibility.Collapsed;
        foreach(var button in SizeButtons.Children.OfType<ToggleButton>()){
            var option=CapChoice.Items.OfType<ComboBoxItem>().First(i=>Equals(i.Tag?.ToString(),button.Tag?.ToString()));
            if(ReferenceEquals(button,Size3Button))button.Visibility=limitCapabilities.ContainsKey(3072)||selectedReceipt?.MiB==3072?Visibility.Visible:Visibility.Collapsed;button.IsEnabled=CapChoice.IsEnabled&&option.IsEnabled;button.IsChecked=Equals(CapChoice.SelectedItem,option);
            ToolTipService.SetToolTip(button,option.IsEnabled?UiLanguage.Get("Choose")+button.Content:LimitEvidence(int.Parse(button.Tag.ToString()!)));
        }
        LimitAvailability.Text=!GameDriverReady?UiLanguage.Get("OpenGraphicsAndChooseCheckSupportBefore"):!supported?UiLanguage.Get("CacheSizesWillBeAvailableWhenArcCache"):selectedReceipt?.Trial==true?TrialSetupSummary():CapabilitySummary();
        if((selectedCacheMiB>=4096||selectedReceipt?.MiB>=4096)&&selectedReceipt?.Trial==true)LimitAvailability.Text+=UiLanguage.Get("LargerSizesAreExperimentalTheDriverCopy");
        if(configured&&!same&&GameDriverReady&&routingReady&&!NeedsControlObservation()&&CapChoice.SelectedItem is ComboBoxItem cap)ApplyButton.Content=UiLanguage.Get("Apply")+SetupPresentation.Limit(int.Parse(cap.Tag.ToString()!));
        ScsStatusButton.IsEnabled=!busy&&!scsRunning&&selected!=null&&scs?.CliPath!=null&&selected?.Source=="Steam";
        var preparation=ScsPreparation();
        ScsCompileButton.IsEnabled=preparation.CanCompile&&!developerMyGamesPreview;
        ScsSummary.Text=preparation.Summary;ScsCompileReason.Text=preparation.BlockReason??"";ScsCompileReason.Visibility=preparation.BlockReason==null?Visibility.Collapsed:Visibility.Visible;
        RenderScsTool();
    }
    string LimitEvidence(int mib){
        if(limitCapabilities.TryGetValue(mib,out var capability)&&!string.IsNullOrWhiteSpace(capability.Evidence))return capability.Evidence;
        return UiLanguage.Get("CheckSupportForThisExactDriverBefore");
    }
    string TrialSetupSummary()=>driverOriginal
        ?UiLanguage.Get("ThisGameStillUsesAnOlderTestCopyUse")
        :UiLanguage.Get("ThisGameUsesAPrivateCopyOfThisDriver");
    async Task<bool> Confirm(string title,string message,string primary,bool requireOriginalTest=false,bool requireRisk=false) {
        var panel=new StackPanel{Spacing=12};panel.Children.Add(new TextBlock{Text=message,TextWrapping=TextWrapping.Wrap});
        var dialog=new ContentDialog{XamlRoot=Root.XamlRoot,Title=title,Content=panel,PrimaryButtonText=primary,CloseButtonText=UiLanguage.Get("Cancel"),DefaultButton=ContentDialogButton.Close,RequestedTheme=Root.RequestedTheme};
        CheckBox? original=null,risk=null;
        void Update()=>dialog.IsPrimaryButtonEnabled=(!requireOriginalTest||original?.IsChecked==true)&&(!requireRisk||risk?.IsChecked==true);
        if(requireOriginalTest){original=new CheckBox{Content=UiLanguage.Get("ICheckedTheUnchangedCopyFirstIUnderstand")};panel.Children.Add(original);original.Checked+=(_,_)=>Update();original.Unchecked+=(_,_)=>Update();}
        if(requireRisk){risk=new CheckBox{Content=new TextBlock{Text=UiLanguage.Get("IUnderstandThisMayStopTheGameFrom"),TextWrapping=TextWrapping.Wrap}};panel.Children.Add(risk);risk.Checked+=(_,_)=>Update();risk.Unchecked+=(_,_)=>Update();}
        Update();
        return await dialog.ShowAsync()==ContentDialogResult.Primary;
    }
    sealed record TrialFileChoice(string Name,string File){public string DisplayName=>Name switch{"igd12um64xeh.dll"=>UiLanguage.Get("IntelArcASeriesXe1"),"igd12um64xe2.dll"=>UiLanguage.Get("IntelXe2GraphicsCardsAndBuiltIn"),"igd12um64xe3.dll"=>UiLanguage.Get("IntelXe3Graphics"),_=>Name};}
    bool fillingTrial,trialEligible,graphicsStatsBusy;
    long? graphicsCacheBaseline;
    readonly DispatcherTimer graphicsStatsTimer=new(){Interval=TimeSpan.FromSeconds(3)};
    static string DefaultTrialDriver(string? adapter)=>System.Text.RegularExpressions.Regex.IsMatch(adapter??"",@"\bA\d{2,3}(?:M)?\b",System.Text.RegularExpressions.RegexOptions.IgnoreCase)?"igd12um64xeh.dll":"igd12um64xe2.dll";
    void FillTrial(JsonElement data){
        string? previous=(TrialFile.SelectedItem as TrialFileChoice)?.File;fillingTrial=true;
        try{string folder=data.GetProperty("DriverFolder").GetString()??"";var choices=data.GetProperty("Files").EnumerateArray().Where(f=>f.GetProperty("Hash").ValueKind==JsonValueKind.String).Select(f=>new TrialFileChoice(f.GetProperty("Name").GetString()!,Path.Combine(folder,f.GetProperty("Name").GetString()!))).Where(f=>f.Name=="igd12um64xe2.dll"||f.Name=="igd12um64xe3.dll"||f.Name=="igd12um64xeh.dll").ToArray();TrialFile.ItemsSource=choices;TrialFile.SelectedItem=choices.FirstOrDefault(c=>c.File.Equals(previous,StringComparison.OrdinalIgnoreCase))??choices.FirstOrDefault(c=>c.Name==successfulTrialDriver)??choices.FirstOrDefault(c=>c.Name==DefaultTrialDriver(data.GetProperty("Adapter").GetString()))??choices.FirstOrDefault();trialEligible=false;TrialFilesButton.IsEnabled=Directory.Exists(Path.Combine(store.Root,"driver-trials"));}
        finally{fillingTrial=false;}
    }
    async void TrialFileChanged(object sender,SelectionChangedEventArgs e){
        if(fillingTrial||busy||PreviewOnlyFeedback())return;trialEligible=false;graphicsCopyTestState=GraphicsCopyTestState.Stale;TrialProgress.Value=0;TrialProgress.IsIndeterminate=false;TrialStage.Text=string.Empty;trialProgressPercent=0;trialProgressStage=string.Empty;RenderGraphicsPage();
        if(graphicsDriverState==GraphicsDriverState.UncheckedTestable)await Run(UiLanguage.Get("CheckingSelectedDriverFile"),InspectTrial);
    }
    void TrialUpdate(int percent,string message){
        int safePercent=Math.Clamp(percent,0,100);TrialProgress.Visibility=Visibility.Visible;TrialProgress.IsIndeterminate=false;TrialProgress.Value=safePercent;
        trialProgressPercent=safePercent;trialProgressStage=safePercent>=100?UiLanguage.Get("Done"):PlainLanguage.Progress(message);
        TrialStage.Text=safePercent>=100?UiLanguage.Get("Done"):UiLanguage.Format("Step2Of3",trialProgressStage,safePercent);TrialLog.Text+=DateTime.Now.ToString("HH:mm:ss ")+message+Environment.NewLine;RenderTrialLog();Log(message);
    }
    void RenderTrialLog(){bool hasLog=!string.IsNullOrWhiteSpace(TrialLog.Text);TrialLogTitle.Text=hasLog?UiLanguage.Get("TestLog"):UiLanguage.Get("TestLogNoEntriesYet");TrialLog.Visibility=hasLog?Visibility.Visible:Visibility.Collapsed;}
    async Task InspectTrial(){
        if(driverOriginal){graphicsDriverState=GraphicsDriverState.Checked;graphicsCopyTestState=GraphicsCopyTestState.NotRun;trialEligible=false;RenderGraphicsPage();return;}
        if(TrialFile.SelectedItem is not TrialFileChoice file){trialEligible=false;graphicsDriverState=GraphicsDriverState.Unsupported;graphicsCopyTestState=GraphicsCopyTestState.NotRun;TrialSummary.Text=UiLanguage.Get("NoSupportedIntelDriverFileWasFoundInThis");RenderGraphicsPage();return;}
        var result=await Engine(new("InspectDriverTrial",DriverFile:file.File));var inspected=result.Data.GetProperty("Inspection");trialEligible=inspected.GetProperty("Eligible").GetBoolean();graphicsDriverState=trialEligible?GraphicsDriverState.UncheckedTestable:GraphicsDriverState.Unsupported;graphicsCopyTestState=GraphicsCopyTestState.NotRun;
        trialLimitCapabilities.Clear();foreach(var capability in result.Data.GetProperty("Capabilities").EnumerateArray()){var parsed=capability.Deserialize<DriverLimitCapability>();if(parsed!=null)trialLimitCapabilities[parsed.MiB]=parsed;}previewSizeMiB=null;
        TrialSummary.Text=trialEligible?UiLanguage.Get("ArcCacheCanTestThisDriverCopyWithout"):UiLanguage.Get("ArcCacheCannotSafelyTestThisDriverFile");RenderGraphicsPage();
    }
    int SelectedTrialMiB=>TrialSizeChoice.SelectedItem is ComboBoxItem selectedItem&&int.TryParse(selectedItem.Tag?.ToString(),out int selectedMiB)?selectedMiB:1024;
    void FillTrialSizes(){
        if(TrialSizeChoice==null)return;
        int previous=previewSizeMiB??SelectedTrialMiB;
        var choices=trialLimitCapabilities.Values.Where(c=>c.MiB>512&&c.Buildable).OrderBy(c=>c.MiB).ToArray();
        var existing=TrialSizeChoice.Items.OfType<ComboBoxItem>().ToArray();
        bool sameItems=existing.Length==choices.Length&&existing.Select(i=>i.Tag?.ToString()).SequenceEqual(choices.Select(c=>c.MiB.ToString()));
        fillingTrial=true;
        try{
            if(sameItems){
                // A size change calls RenderGraphicsPage. Keep the active ComboBox
                // selection transaction intact; only its status labels may have changed.
                for(int i=0;i<choices.Length;i++)existing[i].Content=SetupPresentation.Limit(choices[i].MiB)+(choices[i].Tested?UiLanguage.Get("TestPassed2"):UiLanguage.Get("TestNeeded"));
            }else{
                TrialSizeChoice.Items.Clear();
                foreach(var c in choices)TrialSizeChoice.Items.Add(new ComboBoxItem{Content=SetupPresentation.Limit(c.MiB)+(c.Tested?UiLanguage.Get("TestPassed2"):UiLanguage.Get("TestNeeded")),Tag=c.MiB.ToString()});
                existing=TrialSizeChoice.Items.OfType<ComboBoxItem>().ToArray();
            }
            if(TrialSizeChoice.SelectedItem is null){var keep=existing.FirstOrDefault(i=>i.Tag?.ToString()==previous.ToString());TrialSizeChoice.SelectedItem=keep??existing.FirstOrDefault();}
        }finally{fillingTrial=false;}
    }
    void RenderTrialSizeGuidance(int selectedMiB){
        var locked=trialLimitCapabilities.Values.Where(c=>c.MiB>512&&!c.Buildable).OrderBy(c=>c.MiB).ToArray();
        TrialSizeReason.Text=locked.Length==0?string.Empty:UiLanguage.Get("LockedSizes")+string.Join(", ",locked.Select(c=>SetupPresentation.Limit(c.MiB)))+". "+(locked.Select(c=>c.Evidence).FirstOrDefault(e=>!string.IsNullOrWhiteSpace(e))??UiLanguage.Get("ThisDriverFileCouldNotBeIdentifiedSafely"));
        TrialSizeReason.Visibility=locked.Length==0?Visibility.Collapsed:Visibility.Visible;
        if(selectedMiB>=4096){if(installedRamBytes==0)installedRamBytes=ReadInstalledRam();string memoryLine=installedRamBytes==0?UiLanguage.Get("InstalledMemoryCouldNotBeRead"):UiLanguage.Get("ThisPCHas")+(installedRamBytes/1073741824.0).ToString("0.#",System.Globalization.CultureInfo.InvariantCulture)+UiLanguage.Get("GBInstalled");TrialRamWarning.Text=selectedMiB>=8192?UiLanguage.Format("ExperimentalThisDriverCopyLoadsButIts",selectedMiB/1024,memoryLine):UiLanguage.Get("ExperimentalThisDriverCopyLoadsButIts2");TrialRamWarning.Visibility=Visibility.Visible;return;}
        if(selectedMiB<8192){TrialRamWarning.Text=string.Empty;TrialRamWarning.Visibility=Visibility.Collapsed;return;}
        if(installedRamBytes==0)installedRamBytes=ReadInstalledRam();
        string installed=installedRamBytes==0?UiLanguage.Get("InstalledMemoryCouldNotBeRead"):UiLanguage.Get("ThisPCHas")+(installedRamBytes/1073741824.0).ToString("0.#",System.Globalization.CultureInfo.InvariantCulture)+UiLanguage.Get("GBInstalled");
        TrialRamWarning.Text=UiLanguage.Format("HighlyExperimentalThisPathMayUseUpToGBOf",selectedMiB/1024,installed);
        TrialRamWarning.Visibility=Visibility.Visible;
    }
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Auto)] struct MemoryStatusEx {public uint Length;public uint MemoryLoad;public ulong TotalPhys,AvailPhys,TotalPageFile,AvailPageFile,TotalVirtual,AvailVirtual,AvailExtendedVirtual;}
    [DllImport("kernel32.dll",SetLastError=true)] static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx status);
    static ulong ReadInstalledRam(){try{var s=new MemoryStatusEx{Length=(uint)Marshal.SizeOf<MemoryStatusEx>()};return GlobalMemoryStatusEx(ref s)?s.TotalPhys:0;}catch{return 0;}}
    bool trialSizeRenderQueued;
    void TrialSizeChanged(object sender,SelectionChangedEventArgs e){
        if(fillingTrial||busy||developerStatePreview||trialSizeRenderQueued)return;
        graphicsCopyTestState=GraphicsCopyTestState.NotRun;
        // RenderGraphicsPage refreshes this ComboBox's items and selection. Doing that
        // synchronously inside SelectionChanged can invalidate WinUI's active selection
        // transaction and terminate the process in Microsoft.UI.Xaml.dll.
        trialSizeRenderQueued=true;
        if(!DispatcherQueue.TryEnqueue(()=>{
            trialSizeRenderQueued=false;
            if(!closing&&!busy&&!developerStatePreview)RenderGraphicsPage();
        }))trialSizeRenderQueued=false;
    }
    string AvailableCacheSizes(){
        if(developerStatePreview&&statePreviewInput is not null)return statePreviewInput.AvailableSizes;
        var names=limitCapabilities.Values.Where(c=>DriverLimitChoices.IsAvailable(c.MiB,limitCapabilities,successfulTrial!=null)).OrderBy(c=>c.MiB).Select(c=>c.MiB<=512?UiLanguage.Get("Default"):SetupPresentation.Limit(c.MiB)).Distinct().ToArray();
        return names.Length==0?UiLanguage.Get("None"):string.Join(", ",names);
    }
    void RenderStep3Result(GraphicsPageState state,GraphicsCopyTestState copyState){
        Step3Result.Inlines.Clear();
        Step3Result.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run{Text=state.Step3Result});
        if(!state.ShowAmberDriverNote||!state.Step3Complete)return;
        var amber=new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255,250,190,95));
        Step3Result.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run{Text=UiLanguage.Get("NotPreReviewedByArcCache"),Foreground=amber});
        if(copyState==GraphicsCopyTestState.Passed)Step3Result.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run{Text=UiLanguage.Get("PassedItsTestOnThisPc")});
    }
    void RenderGraphicsPage(){
        if(DriverPanel==null)return;
        FillTrialSizes();int testSize=SelectedTrialMiB;GraphicsCopyTestState copyState=developerStatePreview&&statePreviewInput is not null?statePreviewInput.CopyTest:trialLimitCapabilities.TryGetValue(testSize,out var selectedSizeCapability)&&selectedSizeCapability.Tested?GraphicsCopyTestState.Passed:graphicsCopyTestState==GraphicsCopyTestState.Running?GraphicsCopyTestState.Running:GraphicsCopyTestState.NotRun;
        bool controlCopyPassed=trialLimitCapabilities.TryGetValue(512,out var controlCapability)&&controlCapability.Tested;
        var input=developerStatePreview&&statePreviewInput is not null?statePreviewInput:new GraphicsPageInputs(graphicsCheckState,graphicsDriverState,graphicsWindowsState,copyState,GraphicsChoice.Items.Count>1,homeAdapter,homeVersion,AvailableCacheSizes(),chipChoiceConfirmed||GraphicsChoice.Items.Count<=1,trialProgressPercent,trialProgressStage,controlCopyPassed,SelectedTrialMiB);
        var state=GraphicsPageState.Resolve(input);graphicsPageState=state;
        Step1Mark.Text=state.Step1Complete?"✓":"1";Step2Mark.Text=state.Step2Complete?"✓":"2";Step3Mark.Text=state.Step3Complete?"✓":"3";
        Step1Result.Text=state.Step1Result;Step2Result.Text=state.Step2Result;RenderStep3Result(state,copyState);
        bool hasStep1Details=!string.IsNullOrWhiteSpace(state.Step1Body)||state.ShowChipPicker;
        Step1Details.Visibility=state.Step1Expanded&&hasStep1Details?Visibility.Visible:Visibility.Collapsed;Step2Details.Visibility=state.Step2Expanded||windowsManageOpen&&state.Step2Complete?Visibility.Visible:Visibility.Collapsed;Step3Details.Visibility=state.Step3Expanded?Visibility.Visible:Visibility.Collapsed;
        DriverSummary.Text=state.Step1Body;SupportProgress.Visibility=input.Check is GraphicsCheckState.Running or GraphicsCheckState.NotRun?Visibility.Visible:Visibility.Collapsed;SupportProgress.IsActive=SupportProgress.Visibility==Visibility.Visible;
        GraphicsChoice.Visibility=state.ShowChipPicker?Visibility.Visible:Visibility.Collapsed;GraphicsChoice.IsEnabled=!busy;
        CheckChipButton.Visibility=state.PrimaryAction==GraphicsPrimaryAction.CheckSelectedChip?Visibility.Visible:Visibility.Collapsed;CheckChipButton.Content=state.AccentButton;CheckChipButton.IsEnabled=!busy;
        ChipChangeLink.Visibility=state.Step1Complete&&input.MultipleChips?Visibility.Visible:Visibility.Collapsed;CheckAgainLink.Visibility=state.ShowCheckAgainLink?Visibility.Visible:Visibility.Collapsed;
        RetryCheckButton.Visibility=state.PrimaryAction==GraphicsPrimaryAction.CheckAgain&&state.CurrentStep==GraphicsStep.Chip?Visibility.Visible:Visibility.Collapsed;RetryCheckButton.Content=state.AccentButton;RetryCheckButton.IsEnabled=!busy;
        WindowsChangeLink.Visibility=state.Step2Complete?Visibility.Visible:Visibility.Collapsed;RoutingHint.Text=state.Step2Body;
        EnableRouteButton.Visibility=state.PrimaryAction==GraphicsPrimaryAction.EnableWindowsSetting?Visibility.Visible:Visibility.Collapsed;EnableRouteButton.Content=state.AccentButton;EnableRouteButton.IsEnabled=!busy;
        RetryWindowsButton.Visibility=state.PrimaryAction==GraphicsPrimaryAction.CheckAgain&&state.CurrentStep==GraphicsStep.Windows?Visibility.Visible:Visibility.Collapsed;RetryWindowsButton.Content=state.AccentButton;RetryWindowsButton.IsEnabled=!busy;
        RestartCheckButton.Visibility=state.PrimaryAction==GraphicsPrimaryAction.RestartAndCheck?Visibility.Visible:Visibility.Collapsed;RestartCheckButton.Content=state.AccentButton;RestartCheckButton.IsEnabled=!busy;
        bool anotherSize=trialLimitCapabilities.Values.Any(c=>c.MiB>512&&c.Buildable&&!c.Tested);Step3ChangeLink.Content=anotherSize?UiLanguage.Get("TestAnotherSize"):UiLanguage.Get("Details");Step3ChangeLink.Visibility=state.Step3Complete&&anotherSize?Visibility.Visible:Visibility.Collapsed;TrialSizeChoice.Visibility=state.Step3Expanded&&!state.Step3Complete&&TrialSizeChoice.Items.Count>0?Visibility.Visible:Visibility.Collapsed;RenderTrialSizeGuidance(testSize);TrialSizeReason.Visibility=state.Step3Expanded&&!state.Step3Complete&&TrialSizeReason.Text.Length>0?Visibility.Visible:Visibility.Collapsed;TrialRamWarning.Visibility=state.Step3Expanded&&!state.Step3Complete&&testSize>=8192?Visibility.Visible:Visibility.Collapsed;
        bool hasTrialFiles=developerStatePreview?copyState is GraphicsCopyTestState.Passed or GraphicsCopyTestState.Failed or GraphicsCopyTestState.Stopped:Directory.Exists(Path.Combine(store.Root,"driver-trials"));
        TrialFileSelector.Visibility=input.Driver==GraphicsDriverState.UncheckedTestable&&!state.Step3Complete?Visibility.Visible:Visibility.Collapsed;TrialFile.IsEnabled=!busy;
        TrialFilesButton.Visibility=hasTrialFiles&&!developerStatePreview?Visibility.Visible:Visibility.Collapsed;DiscardTrialButton.Visibility=hasTrialFiles&&!developerStatePreview?Visibility.Visible:Visibility.Collapsed;RenderWindowsSetting();
        DriverCopyActionReason.Text=developerStatePreview?UiLanguage.Get("PreviewOnlyNoTestFilesOrRecoveryRecords"):hasTrialFiles?string.Empty:UiLanguage.Get("NoDriverCopyIsPresent");DriverCopyActionReason.Visibility=developerStatePreview||!hasTrialFiles?Visibility.Visible:Visibility.Collapsed;
        DriverCopyStatus.Text=copyState switch{GraphicsCopyTestState.Passed=>UiLanguage.Format("TheDriverCopyPassedAvailableCacheSizes",state.CacheSizes),GraphicsCopyTestState.Failed=>UiLanguage.Get("TheDriverCopyTestDidNotPassNoGameFiles"),GraphicsCopyTestState.Stopped=>UiLanguage.Get("TheDriverCopyTestStoppedNoGameFilesWere"),_=>UiLanguage.Get("ADriverCopyKeepsTheInstalledWindows")};
        DriverWarning.IsOpen=state.ShowAmberDriverNote&&state.Step3Expanded;DriverWarning.Title=UiLanguage.Get("NotPreReviewedByArcCacheDetail");DriverWarning.Message=copyState is GraphicsCopyTestState.Failed or GraphicsCopyTestState.Stopped?UiLanguage.Get("ThisExactDriverHasntBeenReviewedByArc"):UiLanguage.Get("ThisExactDriverHasnTBeenReviewedBy");
        TrialSummary.Text=state.Step3Body;TrialButton.Visibility=state.PrimaryAction==GraphicsPrimaryAction.TestDriverCopy?Visibility.Visible:Visibility.Collapsed;TrialButton.Content=state.PrimaryAction==GraphicsPrimaryAction.TestDriverCopy?UiLanguage.Get("Test")+SetupPresentation.Limit(testSize)+" first":state.AccentButton;TrialButton.IsEnabled=!busy&&(trialEligible||developerStatePreview);
        TrialStopButton.Visibility=state.ShowStopTest?Visibility.Visible:Visibility.Collapsed;TrialStopButton.IsEnabled=developerStatePreview||driverTrialCancellation is not null;
        UpdateDriverLink.Visibility=state.ShowUpdateDriverLink?Visibility.Visible:Visibility.Collapsed;
        TrialProgress.Visibility=copyState==GraphicsCopyTestState.Running?Visibility.Visible:Visibility.Collapsed;
        if(developerStatePreview&&copyState==GraphicsCopyTestState.Running){TrialProgress.IsIndeterminate=false;TrialProgress.Value=state.CopyTestProgress;TrialStage.Text=UiLanguage.Format("Step2Of3",state.CopyTestStage,state.CopyTestProgress);}
        else if(copyState==GraphicsCopyTestState.Running){TrialStage.Text=TrialStage.Text==UiLanguage.Get("Done")?string.Empty:TrialStage.Text;}
        else TrialStage.Text=TrialProgress.Value>=100?UiLanguage.Get("Done"):string.Empty;
        RenderTrialLog();
        GraphicsFinishCard.Visibility=state.ShowFinish?Visibility.Visible:Visibility.Collapsed;GraphicsFinishTitle.Text=state.FinishText;GraphicsFinishSizes.Text=UiLanguage.Get("CacheSizesAvailable")+state.CacheSizes;ChooseGameButton.Content=state.AccentButton;ChooseGameButton.IsEnabled=!busy;
    }    async Task GraphicsStats(){if(graphicsStatsBusy||closing)return;graphicsStatsBusy=true;try{var reply=await safety.RunAsync(new("GraphicsStats",ReadOnly:true));if(!reply.Ok)throw new IOException(reply.Message);var d=reply.Data;ulong total=d.GetProperty("RamTotal").GetUInt64(),available=d.GetProperty("RamAvailable").GetUInt64();long disk=d.GetProperty("DiskBytes").GetInt64();graphicsCacheBaseline??=disk;GraphicsRam.Text=UiLanguage.Format("Ram",(total-available)/1073741824.0,total/1073741824.0);GraphicsCache.Text=$"{ScsPresentation.Size(disk)} · {UiLanguage.Format("Files",d.GetProperty("Files").GetInt32())}";long grew=disk-graphicsCacheBaseline.Value;int unreadable=d.GetProperty("Unreadable").GetInt32();
            GraphicsStatsStatus.Text=string.Join(" · ",new[]{UiLanguage.Get("AllGames"),grew!=0?UiLanguage.Format("Since",(grew>0?"+":"−")+ScsPresentation.Size(Math.Abs(grew))):null,unreadable>0?UiLanguage.Format("Unreadable",unreadable):null,UiLanguage.Format("Updated",DateTime.Now)}.OfType<string>());}catch(Exception e){GraphicsStatsStatus.Text=UiLanguage.Get("StatsError")+PlainLanguage.Error(e.Message);}finally{graphicsStatsBusy=false;}}
    async void RefreshGraphicsStats(object sender,RoutedEventArgs e)=>await GraphicsStats();
    async void TryDriverPatch(object sender,RoutedEventArgs e){
        if(PreviewOnlyFeedback())return;
        if(busy||!trialEligible||TrialFile.SelectedItem is not TrialFileChoice file)return;
        string selectedDriverFile=file.File;
        int requestedSize=SelectedTrialMiB;string sizeName=SetupPresentation.Limit(requestedSize);string ramWarning=requestedSize>=8192?UiLanguage.Get("ThisSettingCanUseUpToAbout")+(requestedSize/1024)+UiLanguage.Get("GBOfSystemRAMYourPCHas")+(ReadInstalledRam()/1073741824.0).ToString("0.#",System.Globalization.CultureInfo.CurrentCulture)+UiLanguage.Get("GBInstalled"):"";
        if(!await Confirm(UiLanguage.Get("TestADriverCopy"),UiLanguage.Get("ArcCacheWillBackUpTheOriginalDriverAnd")+sizeName+UiLanguage.Get("CopyItAlsoChecksTheUnchangedDefaultCopy")+ramWarning,UiLanguage.Get("TestDriverCopy")))return;
        TrialLog.Text="";TrialProgress.Value=0;TrialProgress.Visibility=Visibility.Visible;TrialProgress.IsIndeterminate=true;trialProgressPercent=0;trialProgressStage=UiLanguage.Get("PreparingTheDriverCopy");graphicsCopyTestState=GraphicsCopyTestState.Running;TrialStage.Text=UiLanguage.Get("Step1Of3PreparingTheDriverCopy0");TrialSummary.Text="";driverTrialCancellation=new CancellationTokenSource();RenderGraphicsPage();
        await Run(UiLanguage.Get("TestingDriverCopy"),async()=>{
            try{
                var reply=await Engine(new("TryDriverTrial",DriverFile:selectedDriverFile,MiB:requestedSize,Confirmed:true,RiskConfirmed:true),driverTrialCancellation.Token);
                bool passed=reply.Data.GetProperty("Passed").GetBoolean();TrialProgress.Value=100;TrialProgress.IsIndeterminate=false;trialProgressPercent=100;trialProgressStage=UiLanguage.Get("Done");TrialStage.Text=UiLanguage.Get("Done");TrialFilesButton.IsEnabled=true;TrialLog.Text+=JsonSerializer.Serialize(reply.Data,new JsonSerializerOptions{WriteIndented=true})+Environment.NewLine;
                if(passed&&reply.Data.TryGetProperty("Cleanup",out var cleanup)&&cleanup.ValueKind==JsonValueKind.Object){int removedTests=cleanup.GetProperty("RemovedFolders").GetArrayLength();if(removedTests>0)Log($"Removed {removedTests} older driver test{(removedTests==1?"":"s")} and freed {cleanup.GetProperty("BytesFreed").GetInt64()/1073741824.0:0.0} GB. The newest passing test for each cache size and the tests your games use are kept.");}
                if(passed){var tested=reply.Data.GetProperty("Patched");successfulTrialDriver=tested.GetProperty("Driver").GetString()??reply.Data.GetProperty("Control").GetProperty("LoadedCacheDriver").GetString()??file.Name;successfulTrial=tested.GetProperty("Receipt").GetString()??reply.Data.GetProperty("Control").GetProperty("Receipt").GetString();graphicsCopyTestState=GraphicsCopyTestState.Passed;await LoadDriver(true);await InspectTrial();}
                else{graphicsCopyTestState=GraphicsCopyTestState.Failed;TrialSummary.Text=UiLanguage.Get("ArcCacheCouldNotVerifyTheDriverCopy");RenderGraphicsPage();}
            }catch(OperationCanceledException){
                graphicsCopyTestState=GraphicsCopyTestState.Stopped;TrialLog.Text+=UiLanguage.Get("TheDriverCopyTestWasStoppedNoGameFiles")+Environment.NewLine;TrialStage.Text=UiLanguage.Get("Done");TrialProgress.Value=100;trialProgressPercent=100;trialProgressStage=UiLanguage.Get("Done");TrialProgress.IsIndeterminate=false;RenderGraphicsPage();
            }catch{
                graphicsCopyTestState=GraphicsCopyTestState.Stopped;TrialFilesButton.IsEnabled=Directory.Exists(Path.Combine(store.Root,"driver-trials"));TrialSummary.Text=UiLanguage.Get("TheDriverCopyTestStoppedBeforeFinishing");TrialStage.Text=UiLanguage.Get("Done");TrialProgress.Value=100;trialProgressPercent=100;trialProgressStage=UiLanguage.Get("Done");TrialProgress.IsIndeterminate=false;RenderGraphicsPage();throw;
            }finally{driverTrialCancellation?.Dispose();driverTrialCancellation=null;}
        });
    }
    void StopDriverTrial(object sender,RoutedEventArgs e){if(PreviewOnlyFeedback())return;driverTrialCancellation?.Cancel();}
    async void DiscardTrialCopy(object sender,RoutedEventArgs e){if(PreviewOnlyFeedback()||busy)return;var picker=new FileOpenPicker();picker.FileTypeFilter.Add(".json");WinRT.Interop.InitializeWithWindow.Initialize(picker,WinRT.Interop.WindowNative.GetWindowHandle(this));var file=await picker.PickSingleFileAsync();if(file==null)return;if(!await Confirm(UiLanguage.Get("RemoveThisDriverCopy"),UiLanguage.Get("SelectExperimentJsonInsideADriverTrials"),UiLanguage.Get("RemoveDriverCopy")))return;await Run(UiLanguage.Get("RemovingTheDriverCopy"),async()=>{await Engine(new("DiscardDriverTrial",ReceiptPath:file.Path,Confirmed:true));successfulTrial=null;successfulTrialDriver=null;graphicsCopyTestState=GraphicsCopyTestState.NotRun;await LoadDriver(true);await InspectTrial();});}
    void ChooseGameForTrial(object sender,RoutedEventArgs e){if(PreviewOnlyFeedback())return;NavigateTo("Library");}
    void OpenDriverDownloads(object sender,RoutedEventArgs e){if(PreviewOnlyFeedback())return;Process.Start(new ProcessStartInfo("https://www.intel.com/content/www/us/en/download-center/home.html"){UseShellExecute=true});}
    async Task CheckTrialSupport(bool showStatus=false){if(busy||closing)return;SupportProgress.Visibility=Visibility.Visible;SupportProgress.IsActive=true;await Run(UiLanguage.Get("CheckingYourIntelGraphics"),async()=>{try{await LoadDriver(true);if(TrialFile.SelectedItem is TrialFileChoice choice&&!String.Equals(choice.Name,loadedCapabilityDriver,StringComparison.OrdinalIgnoreCase))await InspectTrial();}finally{SupportProgress.IsActive=false;SupportProgress.Visibility=Visibility.Collapsed;RenderGraphicsPage();}},showStatus);}
    void OpenAdvancedChip(object sender,RoutedEventArgs e){chipChoiceConfirmed=false;RenderGraphicsPage();Step1Card.StartBringIntoView();}
    void OpenAdvancedRouting(object sender,RoutedEventArgs e){windowsManageOpen=!windowsManageOpen;RenderGraphicsPage();if(windowsManageOpen)DisableRouteButton.StartBringIntoView();}
    void OpenAdvancedTrial(object sender,RoutedEventArgs e){var next=limitCapabilities.Values.Where(c=>c.MiB>512&&c.Buildable&&!c.Tested).OrderBy(c=>c.MiB).FirstOrDefault();if(next!=null){fillingTrial=true;TrialSizeChoice.SelectedItem=TrialSizeChoice.Items.OfType<ComboBoxItem>().FirstOrDefault(i=>i.Tag?.ToString()==next.MiB.ToString());fillingTrial=false;graphicsCopyTestState=GraphicsCopyTestState.NotRun;RenderGraphicsPage();TrialCard.StartBringIntoView();}else{GraphicsAdvanced.IsExpanded=true;DriverCopySection.StartBringIntoView();}}
    void FollowGameGuide(object sender,RoutedEventArgs e){if(busy||gameGuide==null)return;switch(gameGuide.Action){case "Graphics":case "Settings":NavigateTo("Driver");break;case "Restore":RestoreGame(sender,e);break;case "Prepare":case "Apply":ApplyGame(sender,e);break;case "Launch":LaunchGame(sender,e);break;default:RecoveryExpander.IsExpanded=true;break;}}
    void OpenTrialResults(object sender,RoutedEventArgs e){if(PreviewOnlyFeedback())return;string root=Path.Combine(store.Root,"driver-trials");if(Directory.Exists(root))Process.Start(new ProcessStartInfo("explorer.exe"){UseShellExecute=true,ArgumentList={root}});}
    void Navigate(NavigationView sender,NavigationViewSelectionChangedEventArgs args){string? tag=(args.SelectedItem as NavigationViewItem)?.Tag as string;if(developerMyGamesPreview&&tag!="Library"){PreviewOnlyFeedback();Nav.SelectedItem=LibraryNav;return;}ActivatePage(tag);}
    void NavigateTo(string tag){
        NavigationViewItem? item=Nav.MenuItems.OfType<NavigationViewItem>().Concat(Nav.FooterMenuItems.OfType<NavigationViewItem>()).FirstOrDefault(i=>Equals(i.Tag,tag));
        if(item is null)return;
        Nav.SelectedItem=item;
        ActivatePage(tag);
    }
    void ActivatePage(string? tag){
        if(tag is null||LibraryPanel is null)return;
        if(activePageTag==tag)return;
        activePageTag=tag;footerStatusTimer.Stop();FooterStatus.Text=string.Empty;if(tag!="Library")discoveryTimer.Stop();
        HomePanel.Visibility=tag=="Home"?Visibility.Visible:Visibility.Collapsed;LibraryPanel.Visibility=tag=="Library"?Visibility.Visible:Visibility.Collapsed;DriverPanel.Visibility=tag=="Driver"?Visibility.Visible:Visibility.Collapsed;ActivityPanel.Visibility=tag=="Activity"?Visibility.Visible:Visibility.Collapsed;SettingsPanel.Visibility=tag=="Settings"?Visibility.Visible:Visibility.Collapsed;
        if(tag=="Home"){if(!preview){graphicsStatsTimer.Start();_=GraphicsStats();}}else graphicsStatsTimer.Stop();
        if(tag=="Driver"&&!preview)_=CheckTrialSupport();
        if(tag=="Settings"){RenderWindowsSetting();if(!preview){_=MeasureDriverTests();if(!busy)_=RefreshWindowsSetting();}}
        if(tag=="Library"&&!preview)trendTimer.Start();else trendTimer.Stop();
        if(tag=="Library"){RenderMyGames();if(selected is not null&&(selectedReceipt is not null&&selected.Supported||!selected.Supported))discoveryTimer.Start();}
    }
    string DriverTestsFolder=>Path.Combine(store.Root,"driver-trials");
    async Task MeasureDriverTests(){
        string folder=DriverTestsFolder;
        long bytes=await Task.Run(()=>{try{if(!Directory.Exists(folder))return 0L;long total=0;foreach(var file in new DirectoryInfo(folder).EnumerateFiles("*",new EnumerationOptions{RecurseSubdirectories=true,AttributesToSkip=FileAttributes.ReparsePoint,IgnoreInaccessible=true}))total+=file.Length;return total;}catch(Exception){return -1L;}});
        driverTestsBytes=bytes;int count=0;try{if(Directory.Exists(folder))count=Directory.GetDirectories(folder).Length;}catch(Exception){}
        DriverTestsSize.Text=bytes<0?UiLanguage.Get("TheSizeOfTheDriverTestsCouldNotBe"):count==0?UiLanguage.Get("NoDriverTestsAreSaved"):UiLanguage.Format("DriverTestUseGBIn",count,(count==1?"":"s"),bytes/1073741824.0,folder);
    }
    void OpenGraphics(object sender,RoutedEventArgs e){if(PreviewOnlyFeedback())return;NavigateTo("Driver");}
    void OpenSettings(object sender,RoutedEventArgs e)=>NavigateTo("Settings");
    void OpenLibrary(object sender,RoutedEventArgs e)=>NavigateTo("Library");
    void HomeSetupAction(object sender,RoutedEventArgs e){if(PreviewOnlyFeedback())return;if(HomeSetupButton.Tag?.ToString()=="Library")OpenLibrary(sender,e);else OpenGraphics(sender,e);}
    async void HomeGameClicked(object sender,RoutedEventArgs e){if(sender is not Button b||b.Tag is not string key)return;var game=games.FirstOrDefault(g=>g.Key==key);if(game==null)return;try{store.MarkRecentGame(game.Key);}catch(Exception error){Log("Could not save recent game: "+error.Message);}NavigateTo("Library");selected=game;synchronizingSelection=true;GamesList.SelectedItem=game;synchronizingSelection=false;await Run(UiLanguage.Get("Checking2")+game.Name+"…",ShowGame);}
    void RefreshHome(){
        if(HomeRecentGames==null)return;
        var pageState=graphicsPageState??GraphicsPageState.Resolve(new(graphicsCheckState,graphicsDriverState,graphicsWindowsState,graphicsCopyTestState));
        HomeGreeting.Text=pageState.HomeHeader;
        HomeGraphicsModel.Text=pageState.CheckState switch{GraphicsCheckState.NoIntel=>UiLanguage.Get("NoIntelGraphicsFound"),GraphicsCheckState.Failed=>UiLanguage.Get("NotChecked"),GraphicsCheckState.Running or GraphicsCheckState.NotRun=>UiLanguage.Get("Checking"),_=>homeAdapter};
        HomeGraphicsDriver.Text=pageState.CheckState==GraphicsCheckState.NoIntel?UiLanguage.Get("DriverNotAvailable"):string.IsNullOrWhiteSpace(homeVersion)?UiLanguage.Get("DriverDetailsUnavailable"):UiLanguage.Get("Driver2")+homeVersion;
        if(developerStatePreview){RefreshHomePreview(pageState);return;}
bool checking=pageState.CheckState is GraphicsCheckState.NotRun or GraphicsCheckState.Running;HomeSetupButton.Visibility=checking||pageState.IsBusy?Visibility.Collapsed:Visibility.Visible;
        if(checking){HomeSetupLabel.Text=UiLanguage.Get("CheckingSetup");HomeSetupTitle.Text=pageState.HomeTitle;HomeSetupDetails.Text=UiLanguage.Get("ArcCacheIsCheckingYourIntelGraphics");HomeSetupButton.Visibility=Visibility.Collapsed;HomeRoutingStatus.Text=UiLanguage.Get("Checking");HomeRoutingDetails.Text=UiLanguage.Get("WaitingForTheGraphicsCheck");HomeSetupCard.Background=new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255,39,41,45));HomeSetupCard.BorderBrush=new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255,65,69,76));}
        else if(pageState.CheckState is GraphicsCheckState.Failed or GraphicsCheckState.NoIntel){HomeSetupLabel.Text=UiLanguage.Get("GraphicsCheck");HomeSetupTitle.Text=pageState.HomeTitle;HomeSetupDetails.Text=UiLanguage.Get("OpenGraphicsToReviewTheMessageAndTry");HomeSetupButton.Content=UiLanguage.Get("OpenGraphics");HomeSetupButton.Tag="Graphics";HomeRoutingStatus.Text=UiLanguage.Get("NeedsAttention");HomeRoutingDetails.Text=UiLanguage.Get("OpenGraphicsToSeeWhatToDoNext");}
        else if(driverOriginal&&routingReady){HomeSetupLabel.Text=UiLanguage.Get("SetupComplete");HomeSetupTitle.Text=UiLanguage.Get("WindowsIsReadyForGameSpecificSettings");HomeSetupDetails.Text=UiLanguage.Format("Driver3",homeAdapter,homeVersion);HomeSetupButton.Content=UiLanguage.Get("ChooseAGame");HomeSetupButton.Tag="Library";HomeSetupCard.Background=new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255,24,56,44));HomeSetupCard.BorderBrush=new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255,40,90,67));HomeRoutingStatus.Text=UiLanguage.Get("On");HomeRoutingStatus.Foreground=new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255,127,225,174));HomeRoutingDetails.Text=UiLanguage.Get("NeededForPerGameDriverCopies");}
        else if(pageState.CurrentStep==GraphicsStep.DriverCopy&&pageState.IsBusy){HomeSetupLabel.Text=UiLanguage.Get("DriverCopyTestDetail");HomeSetupTitle.Text=UiLanguage.Get("TestingDriverCopyDetail");HomeSetupDetails.Text=UiLanguage.Get("YourInstalledDriverAndGameFilesAreUnchanged");HomeSetupButton.Visibility=Visibility.Collapsed;HomeRoutingStatus.Text=pageState.Step2Result;HomeRoutingDetails.Text=UiLanguage.Get("NeededForPerGameDriverCopies");}
        else if(pageState.PrimaryAction==GraphicsPrimaryAction.TestDriverCopy){HomeSetupLabel.Text=UiLanguage.Get("OneStepLeft");HomeSetupTitle.Text=UiLanguage.Get("TestTheDriverCopy");HomeSetupDetails.Text=UiLanguage.Get("OpenGraphicsToRunTheSeparateDriverCopy");HomeSetupButton.Content=UiLanguage.Get("OpenGraphics");HomeSetupButton.Tag="Graphics";HomeRoutingStatus.Text=pageState.Step2Result;HomeRoutingDetails.Text=UiLanguage.Get("NeededForPerGameDriverCopies");}
        else if(!driverOriginal&&successfulTrial!=null&&routingReady){HomeSetupLabel.Text=UiLanguage.Get("GraphicsCheckPassed");HomeSetupTitle.Text=UiLanguage.Get("ChooseAGameToSetUp");HomeSetupDetails.Text=UiLanguage.Get("YourInstalledDriverStaysUnchangedEachGameGets");HomeSetupButton.Content=UiLanguage.Get("ChooseAGame");HomeSetupButton.Tag="Library";HomeSetupCard.Background=new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255,31,43,55));HomeSetupCard.BorderBrush=new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255,58,79,101));HomeRoutingStatus.Text=UiLanguage.Get("On");HomeRoutingStatus.Foreground=new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255,127,225,174));HomeRoutingDetails.Text=UiLanguage.Get("NeededForPerGameDriverCopies");}
        else if(pageState.RestartRequired){HomeSetupLabel.Text=UiLanguage.Get("RestartWindows");HomeSetupTitle.Text=UiLanguage.Get("RestartWindowsToFinishSetup");HomeSetupDetails.Text=UiLanguage.Get("SaveYourWorkRestartThenReturnHereTo");HomeSetupButton.Content=UiLanguage.Get("ViewGraphics");HomeSetupButton.Tag="Graphics";HomeSetupCard.Background=new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255,48,43,30));HomeSetupCard.BorderBrush=new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255,104,82,38));HomeRoutingStatus.Text=UiLanguage.Get("RestartNeeded");HomeRoutingDetails.Text=UiLanguage.Get("RestartWindowsToFinish");}
        else {HomeSetupLabel.Text=successfulTrial!=null?UiLanguage.Get("GraphicsCheckPassed"):UiLanguage.Get("OneStepLeft");HomeSetupTitle.Text=successfulTrial!=null?UiLanguage.Get("FinishWindowsSetupToUseThisCopy"):UiLanguage.Get("EnableGameSpecificSettings");HomeSetupDetails.Text=successfulTrial!=null?UiLanguage.Get("TheGraphicsTestPassedOpenGraphicsToTurn"):driverOriginal?UiLanguage.Get("OpenGraphicsAndTurnOnTheWindowsSetting"):UiLanguage.Get("OpenGraphicsToCheckWhetherYourIntelDriver");HomeSetupButton.Content=driverOriginal||successfulTrial!=null?UiLanguage.Get("FinishSetup"):UiLanguage.Get("CheckSupport");HomeSetupButton.Tag="Graphics";HomeSetupCard.Background=new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255,48,43,30));HomeSetupCard.BorderBrush=new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255,104,82,38));HomeRoutingStatus.Text=driverOriginal||successfulTrial!=null?UiLanguage.Get("Off"):UiLanguage.Get("NotChecked");HomeRoutingStatus.Foreground=new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255,250,190,95));HomeRoutingDetails.Text=driverOriginal||successfulTrial!=null?UiLanguage.Get("TurnItOnInGraphics"):UiLanguage.Get("CheckSupportOnTheGraphicsPage");}
        SetHomeEyebrowTone(pageState.CheckState is GraphicsCheckState.Failed or GraphicsCheckState.NoIntel,pageState.ShowFinish||HomeSetupLabel.Text==UiLanguage.Get("SetupComplete")||HomeSetupLabel.Text==UiLanguage.Get("GraphicsCheckPassed"));
        if(developerStatePreview){HomeSetupButton.Visibility=Visibility.Collapsed;HomeRecentGames.Children.Clear();HomeEmptyGames.Text="No games are loaded in this fake-data preview.";HomeEmptyGames.Visibility=Visibility.Visible;return;}
        var recents=store.ReadRecentGames().Select(k=>games.FirstOrDefault(g=>string.Equals(g.Key,k,StringComparison.OrdinalIgnoreCase))).Where(g=>g!=null).Cast<SteamGame>().ToList();if(recents.Count==0)recents.AddRange(games.Where(g=>File.Exists(store.Receipt(g))).OrderByDescending(g=>File.GetLastWriteTimeUtc(store.Receipt(g))));if(selected!=null&&!recents.Any(g=>g.Key==selected.Key))recents.Insert(0,selected);foreach(var game in games)if(recents.Count<3&&!recents.Any(g=>g.Key==game.Key))recents.Add(game);HomeRecentGames.Children.Clear();HomeEmptyGames.Visibility=recents.Count==0?Visibility.Visible:Visibility.Collapsed;
        foreach(var game in recents.Take(3)){string status=GameSummary(game).Line;var row=new Grid{ColumnSpacing=12,Margin=new Thickness(12)};row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(38)});row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});row.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});var initials=new TextBlock{Text=string.Concat(game.Name.Split(' ',StringSplitOptions.RemoveEmptyEntries).Take(2).Select(s=>char.ToUpperInvariant(s[0]))),FontWeight=Microsoft.UI.Text.FontWeights.SemiBold,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};var tileContent=new Grid();tileContent.Children.Add(initials);var icon=ArtworkImages.Get(game.IconSources,76);if(icon!=null){var image=new Image{Source=icon,Stretch=Microsoft.UI.Xaml.Media.Stretch.UniformToFill};image.ImageFailed+=(_,_)=>image.Opacity=0;tileContent.Children.Add(image);}var tile=new Border{Width=38,Height=38,CornerRadius=new CornerRadius(8),Background=new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255,55,70,78)),Child=tileContent};Grid.SetColumn(tile,0);row.Children.Add(tile);var labels=new StackPanel{Spacing=2,VerticalAlignment=VerticalAlignment.Center};labels.Children.Add(new TextBlock{Text=game.Name,FontWeight=Microsoft.UI.Text.FontWeights.SemiBold,TextTrimming=TextTrimming.CharacterEllipsis});labels.Children.Add(new TextBlock{Text=game.Source+" · "+status,FontSize=12,Foreground=new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255,180,180,180)),TextTrimming=TextTrimming.CharacterEllipsis});Grid.SetColumn(labels,1);row.Children.Add(labels);var arrow=new FontIcon{Glyph="\uE76C",FontSize=12,VerticalAlignment=VerticalAlignment.Center};Grid.SetColumn(arrow,2);row.Children.Add(arrow);var surface=new Border{CornerRadius=new CornerRadius(9),BorderThickness=new Thickness(1),BorderBrush=new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255,65,69,76)),Background=new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255,39,41,45)),Child=row};var button=new Button{Tag=game.Key,Content=surface,Padding=new Thickness(0),Background=new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(0,0,0,0)),BorderThickness=new Thickness(0),HorizontalContentAlignment=HorizontalAlignment.Stretch,HorizontalAlignment=HorizontalAlignment.Stretch};button.Click+=HomeGameClicked;HomeRecentGames.Children.Add(button);}
    }
    void RefreshHomePreview(GraphicsPageState state){
        
        HomeRecentGames.Children.Clear();HomeEmptyGames.Text="No games are loaded in this fake-data preview.";HomeEmptyGames.Visibility=Visibility.Visible;
        HomeSetupButton.Visibility=Visibility.Visible;HomeSetupButton.Tag="Graphics";HomeSetupButton.Content=UiLanguage.Get("OpenGraphics");
        HomeRoutingStatus.Text=state.CheckState switch{GraphicsCheckState.Running or GraphicsCheckState.NotRun=>UiLanguage.Get("Checking"),GraphicsCheckState.NoIntel or GraphicsCheckState.Failed=>UiLanguage.Get("WaitingForGraphicsCheck"),_=>state.Step2Result};
        HomeRoutingDetails.Text=state.CheckState switch{GraphicsCheckState.NoIntel=>UiLanguage.Get("NotChecked2"),GraphicsCheckState.Failed=>UiLanguage.Get("CheckTheMessageUnderGraphics"),_=>state.Step2Body.Length>0?state.Step2Body:UiLanguage.Get("NeededForPerGameDriverCopies")};
        string label,title,details;
        if(state.CheckState is GraphicsCheckState.Running or GraphicsCheckState.NotRun){label=UiLanguage.Get("CheckingSetup");title=UiLanguage.Get("CheckingYourGraphics");details=UiLanguage.Get("ArcCacheIsCheckingForAnIntelGraphicsChip");HomeSetupButton.Visibility=Visibility.Collapsed;}
        else if(state.CheckState==GraphicsCheckState.NoIntel){label=UiLanguage.Get("NeedsAttentionCaps");title=UiLanguage.Get("GraphicsSetupNeedsAttention");details=UiLanguage.Get("ArcCacheNeedsAnIntelArcOrXeGraphicsChip");HomeGraphicsModel.Text=UiLanguage.Get("NoIntelGraphicsFound");}
        else if(state.CheckState==GraphicsCheckState.Failed){label=UiLanguage.Get("NeedsAttentionCaps");title=UiLanguage.Get("GraphicsCheckCouldNotFinish");details=UiLanguage.Get("CheckTheIntelDriverInstallationThenTry");}
        else if(state.ShowFinish){label=UiLanguage.Get("READYFORGAMES");title=UiLanguage.Get("ChooseAGame");details=UiLanguage.Get("CacheSizesAvailable")+state.CacheSizes;HomeSetupButton.Content=UiLanguage.Get("ChooseAGame");HomeSetupButton.Tag="Library";}
        else if(state.IsBusy&&state.CurrentStep==GraphicsStep.DriverCopy){label=UiLanguage.Get("DriverCopyTestDetail");title=UiLanguage.Get("TestingDriverCopyDetail");details=UiLanguage.Get("YourInstalledDriverAndGameFilesAreUnchanged");HomeSetupButton.Visibility=Visibility.Collapsed;}
        else if(state.RestartRequired){label=UiLanguage.Get("RestartWindows");title=UiLanguage.Get("RestartWindowsToFinish2");details=UiLanguage.Get("ReturnToGraphicsAfterRestarting");}
        else if(state.PrimaryAction==GraphicsPrimaryAction.TestDriverCopy){label=UiLanguage.Get("OneStepLeft");title=UiLanguage.Get("TestTheDriverCopy");details=UiLanguage.Get("OpenGraphicsToCheckATemporaryDriverCopy");}
        else if(state.PrimaryAction==GraphicsPrimaryAction.EnableWindowsSetting){label=UiLanguage.Get("OneStepLeft");title=UiLanguage.Get("TurnOnGameSpecificSettingsAction");details=UiLanguage.Get("OpenGraphicsToFollowTheWindowsSetupStep");}
        else {label=UiLanguage.Get("GRAPHICSSETUP");title=UiLanguage.Get("FinishGraphicsSetup");details=UiLanguage.Get("OpenGraphicsToSeeTheNextStep");}
        HomeSetupLabel.Text=label;HomeSetupTitle.Text=title;HomeSetupDetails.Text=details;SetHomeEyebrowTone(state.CheckState is GraphicsCheckState.Failed or GraphicsCheckState.NoIntel,state.ShowFinish);
        var fill=state.CheckState is GraphicsCheckState.NoIntel or GraphicsCheckState.Failed
            ?Windows.UI.Color.FromArgb(255,61,48,30)
            :state.ShowFinish?Windows.UI.Color.FromArgb(255,24,56,44):Windows.UI.Color.FromArgb(255,39,41,45);
        var stroke=state.CheckState is GraphicsCheckState.NoIntel or GraphicsCheckState.Failed
            ?Windows.UI.Color.FromArgb(255,128,94,38)
            :state.ShowFinish?Windows.UI.Color.FromArgb(255,40,90,67):Windows.UI.Color.FromArgb(255,65,69,76);
        HomeSetupCard.Background=new Microsoft.UI.Xaml.Media.SolidColorBrush(fill);HomeSetupCard.BorderBrush=new Microsoft.UI.Xaml.Media.SolidColorBrush(stroke);
    }
    void SetHomeEyebrowTone(bool attention,bool ready){var color=attention?Windows.UI.Color.FromArgb(255,250,190,95):ready?Windows.UI.Color.FromArgb(255,127,225,174):Windows.UI.Color.FromArgb(255,180,180,180);HomeSetupLabel.Foreground=new Microsoft.UI.Xaml.Media.SolidColorBrush(color);}
    async void RefreshGame(object sender,RoutedEventArgs e){if(PreviewOnlyFeedback())return;await Run(UiLanguage.Get("RefreshingInstalledSetup"),ShowGame);}
    async void RefreshLibrary(object sender,RoutedEventArgs e){if(PreviewOnlyFeedback())return;await Run(UiLanguage.Get("RefreshingInstalledGames"),LoadLibrary);}
    void SearchChanged(AutoSuggestBox sender,AutoSuggestBoxTextChangedEventArgs args){if(GamesList is not null)Filter();}
    async void GameSelected(object sender,SelectionChangedEventArgs e){if(busy||synchronizingSelection||PreviewOnlyFeedback())return;var next=GamesList.SelectedItem as SteamGame;if(next?.Key==selected?.Key)return;selected=next;myGamesChangeStep=0;gameLoadResult=MyGamesLoadResult.Unknown;if(next!=null)try{store.MarkRecentGame(next.Key);}catch(Exception error){Log("Could not save recent game: "+error.Message);}await Run(UiLanguage.Get("CheckingThisGamesSetup"),ShowGame);}
    async void InspectDriver(object sender,RoutedEventArgs e){if(PreviewOnlyFeedback())return;await CheckTrialSupport(true);}
    async void CheckSelectedChip(object sender,RoutedEventArgs e){
        if(PreviewOnlyFeedback())return;
        if(busy||GraphicsChoice.SelectedItem is not GraphicsChipChoice choice)return;
        chipChoiceConfirmed=true;
        await Run(UiLanguage.Get("CheckingTheSelectedGraphicsChip"),async()=>{fillingTrial=true;TrialFile.SelectedItem=null;fillingTrial=false;graphicsCopyTestState=GraphicsCopyTestState.Stale;await Engine(new("SelectGraphics",Confirmed:true,AdapterId:choice.Id));await LoadDriver(true);await InspectTrial();if(selected!=null)await ShowGame();});
    }
    async void ApplyGame(object sender,RoutedEventArgs e) {
        if(PreviewOnlyFeedback()||ScsBlocks(UiLanguage.Get("ChangeThisGamesSetup")))return;
        SteamGame? game=selected;if(game==null)return;
        // Never return silently: the button is visible, so the user must see why nothing happens.
        if(busy){GlobalNotice.Severity=InfoBarSeverity.Informational;GlobalNotice.Title=UiLanguage.Get("ArcCacheIsStillWorking");GlobalNotice.Message=UiLanguage.Get("WaitUntilTheCurrentCheckFinishesThenTry");GlobalNotice.IsOpen=true;return;}
        if(game.Supported!=true){GlobalNotice.Severity=InfoBarSeverity.Warning;GlobalNotice.Title=UiLanguage.Get("ThisGamesSetupNeedsAttentionFirst");GlobalNotice.Message=string.IsNullOrWhiteSpace(discoveryMessage)?UiLanguage.Get("StartTheGameOnceInDirectX12SoArcCacheCan"):discoveryMessage;GlobalNotice.IsOpen=true;Log(UiLanguage.Get("SizeChangeStopped")+GlobalNotice.Message);return;}
        bool trialMode=TrialMode;string? sourceTrial=successfulTrial;
        if(trialMode){
            await Run(UiLanguage.Get("CheckingThisGamesSetup"),async()=>{await DiscoverSelected();RenderMyGames();});
            if(selected?.Key!=game.Key)return;game=selected;
            if(!game.TrialProfileReady){GlobalNotice.Severity=InfoBarSeverity.Informational;GlobalNotice.Title=UiLanguage.Get("OneGameCheckIsStillNeeded");GlobalNotice.Message=UiLanguage.Get("StartTheGameOnceWithTheNormalIntelDriver");GlobalNotice.IsOpen=true;return;}
            trialMode=TrialMode;sourceTrial=successfulTrial;
        }
        if(CapChoice.SelectedItem is not ComboBoxItem chosenSize){GlobalNotice.Severity=InfoBarSeverity.Warning;GlobalNotice.Title=UiLanguage.Get("ChooseACacheSize");GlobalNotice.Message=UiLanguage.Get("SelectACacheSizeThenApplyIt");GlobalNotice.IsOpen=true;return;}
        setupOperationRunning=true;selectedCacheMiB=int.Parse(chosenSize.Tag.ToString()!);gameLoadResult=MyGamesLoadResult.Unknown;myGamesChangeStep=0;RenderMyGames();
        await Run(UiLanguage.Get("CheckingSafetyAndConfirmingThisPrivate"),async()=>{
        string receipt=store.Receipt(game);int mib=int.Parse(((ComboBoxItem)CapChoice.SelectedItem).Tag.ToString()!);
        bool configured=setupState?.Configured==true;
        string message=configured?UiLanguage.Format("SetSCacheSizeToCloseTheGameFirstOnlyThis",game.Name,SetupPresentation.Limit(mib)):UiLanguage.Format("SetUpArcCacheWillCreateASeparateSetOf",game.Name);
        // Recheck before showing consent; the worker independently repeats this check.
        WorkerReply assessment;try{assessment=await safety.RunAsync(new("Safety",SteamAppId:game.AppId,InstallDirectory:game.InstallDirectory));}catch(Exception ex){assessment=new(false,ex.Message,default);}
        bool riskRequired=SafetyPresentation.RequiresPerGameAcknowledgement(assessment.Data,game.Source,mib,TrialMode,assessment.Ok);
        if(riskRequired)message=UiLanguage.Get("ThisGameMayHaveMultiplayerOrAntiCheatA")+message;
        if(game.Source is "HoYoPlay" or "Kuro" && mib>512)message=UiLanguage.Get("LikelyKernelAntiCheatThisGameMayBlockA")+message;
        if(mib>=8192)message+=UiLanguage.Get("8GBAnd16GBHaveNotBeenTestedInGames");
        else if(mib>=2048)message+=UiLanguage.Get("LargerLimitsCanIncreaseDiskUseAndRAM");
        if(TrialMode)message+=UiLanguage.Get("ThisDriverCopyPassedItsOwnIsolatedTest");
        if(!await Confirm(riskRequired?UiLanguage.Get("ApplyAnyway"):configured?UiLanguage.Get("ChangeThisGamesCacheSize"):UiLanguage.Get("SetUpThisGame"),message,configured?UiLanguage.Get("Apply2"):UiLanguage.Get("SetUp"),requireOriginalTest:configured&&mib>=8192,requireRisk:riskRequired))return;
            if(trialMode!=TrialMode){await ShowGame();GlobalNotice.Severity=InfoBarSeverity.Informational;GlobalNotice.Title=UiLanguage.Get("GraphicsCheckChanged");GlobalNotice.Message=UiLanguage.Get("TheSelectedDriverChangedWhileYouWere");GlobalNotice.IsOpen=true;return;}
            if(configured)await Engine(new(trialMode?"ChangeGameTrial":"Change",ReceiptPath:receipt,MiB:mib,Confirmed:true,RiskConfirmed:riskRequired));
            else await Engine(new(trialMode?"PrepareGameTrial":"Prepare",game.SupportedExecutable,receipt,MiB:512,Confirmed:true,RiskConfirmed:riskRequired,SourceReceipt:trialMode?sourceTrial:null));
            await ShowGame();
            GlobalNotice.Severity=InfoBarSeverity.Success;GlobalNotice.Title=configured?UiLanguage.Get("LimitInstalled"):UiLanguage.Get("OriginalCopyPrepared");
            GlobalNotice.Message=configured?UiLanguage.Format("SetForSetupFilesCheckedStartTheGameTo",SetupPresentation.Limit(mib),game.Name):UiLanguage.Get("NextStartTheGameThroughItsLauncherIn");
            GlobalNotice.IsOpen=true;
        });
    }
    async void RestoreGame(object sender,RoutedEventArgs e) {
        if(PreviewOnlyFeedback()||ScsBlocks(UiLanguage.Get("ReturnThisGameToDefaultSettings")))return;
        if(selected?.SupportedExecutable==null)return;string receipt=store.Receipt(selected);
        if(!await Confirm(UiLanguage.Get("UseDefaultSettingsForThisGame"),UiLanguage.Get("CloseTheGameFirstArcCacheWillRemoveOnly"),UiLanguage.Get("UseDefaultSettingsDetail")))return;
        await Run(UiLanguage.Get("RemovingThisGamesVerifiedPrivateSet"),async()=>{await Engine(new("Remove",ReceiptPath:receipt,Confirmed:true));await ShowGame();});
    }
    async void ObserveGame(object sender,RoutedEventArgs e) {
        if(PreviewOnlyFeedback())return;
        string? executable=selected?.SupportedExecutable;
        if(executable==null){GlobalNotice.Title=UiLanguage.Get("StartThisGameFirst");GlobalNotice.Message=UiLanguage.Get("StartThisGameInDirectX12SoArcCacheCan");GlobalNotice.IsOpen=true;return;}
        await Run(UiLanguage.Get("CheckingThisGamesLoadedIntelDriver"),async()=>{
            var result=await Engine(new("ObserveGame",executable));RuntimeDetails.Text=result.Message;
            if(result.Message.Contains(".local\\",StringComparison.OrdinalIgnoreCase))gameLoadResult=MyGamesLoadResult.DriverCopyLoaded;
            else if(result.Message.Contains(".dll",StringComparison.OrdinalIgnoreCase))gameLoadResult=MyGamesLoadResult.NormalDriverLoaded;
            else gameLoadResult=MyGamesLoadResult.Unknown;
            RenderMyGames();
        });
    }
    // On-screen stats: one overlay at a time, for monitorGameKey. Hiding it while its game runs keeps auto-start from
    // reopening it until that game closes (overlaySuppressedKey).
    string? monitorGameKey,overlaySuppressedKey;OverlaySettings overlaySettings=new();string overlaySettingsPath="";bool overlaySettingsLoading;
    readonly DispatcherTimer overlayWatchTimer=new(){Interval=TimeSpan.FromSeconds(5)};
    bool MonitorRunning=>cacheMonitor is {HasExited:false};
    void StopCacheMonitor() {
        if(cacheMonitor!=null){if(!cacheMonitor.HasExited)cacheMonitor.Kill();cacheMonitor.Dispose();cacheMonitor=null;}
        monitorGameKey=null;RenderMonitorButton();
    }
    void RenderMonitorButton()=>MonitorButton.Content=MonitorRunning&&monitorGameKey==selected?.Key?UiLanguage.Get("HideOnScreenStats"):UiLanguage.Get("ShowOnscreenStats");
    async Task StartCacheMonitor(SteamGame game,int mib){
        string exe=game.SupportedExecutable??throw new InvalidOperationException(UiLanguage.Get("LaunchThisGameInDirectX12FirstSoArcCache"));
        StopCacheMonitor();var info=new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory,"ArcCache.SafetyEngine.exe")){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
        var link=cacheFiles?.For(exe);
        foreach(string arg in new[]{"--cache-monitor",exe,mib.ToString(System.Globalization.CultureInfo.InvariantCulture),link?.File??"-",
            (scsStatuses.GetValueOrDefault(game.Key)?.EstimateBytes??0).ToString(System.Globalization.CultureInfo.InvariantCulture),new string(game.Name.Where(c=>!char.IsControl(c)).Take(200).ToArray()),overlaySettings.Corner,overlaySettings.SmoothUpdates?"smooth":"standard"})info.ArgumentList.Add(arg);
        cacheMonitor=Process.Start(info)??throw new IOException(UiLanguage.Get("TheCacheMonitorCouldNotStart"));monitorGameKey=game.Key;
        await Task.Delay(1000);
        if(cacheMonitor.HasExited){string result=await cacheMonitor.StandardOutput.ReadToEndAsync();StopCacheMonitor();throw new IOException("Monitor could not start: "+result);}
        RenderMonitorButton();
        Log(link is {} shown?UiLanguage.Format("OnScreenStatsStartedForItsLinkedIntel",game.Name,shown.File[..8]):UiLanguage.Format("OnScreenStatsStartedForItsCacheFileIsnt",game.Name));
    }
    async void ToggleCacheMonitor(object sender,RoutedEventArgs e) {
        if(MonitorRunning&&monitorGameKey==selected?.Key){if(GameProcessRunning(selected?.SupportedExecutable))overlaySuppressedKey=selected?.Key;StopCacheMonitor();Log("On-screen stats hidden.");return;}
        if(selected?.Supported!=true){GlobalNotice.Title=UiLanguage.Get("StartThisGameFirst");GlobalNotice.Message=UiLanguage.Get("LaunchThisGameInDirectX12FirstSoArcCache");GlobalNotice.IsOpen=true;return;}
        var game=selected;int mib=selectedReceipt?.MiB??512;overlaySuppressedKey=null;
        await Run(UiLanguage.Get("OpeningOnScreenStats"),()=>StartCacheMonitor(game,mib));
    }
    // Auto-start: every 5 s, the first running set-up game gets the overlay. Only reads process names and setup records.
    async Task WatchForGames(){
        if(!overlaySettings.AutoStart||closing||busy||MonitorRunning)return;
        if(cacheMonitor!=null)StopCacheMonitor(); // its game closed
        foreach(var game in games){
            if(game.SupportedExecutable is not string exe||!File.Exists(store.Receipt(game)))continue;
            string badge=GameSummary(game).Badge;if(badge!=UiLanguage.Get("Ready")&&badge!=UiLanguage.Get("SetUp"))continue;
            if(!GameProcessRunning(exe)){if(overlaySuppressedKey==game.Key)overlaySuppressedKey=null;continue;}
            if(overlaySuppressedKey==game.Key)continue;
            try{await StartCacheMonitor(game,ReceiptMiB(game));}
            catch(Exception e){overlaySuppressedKey=game.Key;if(GameProcessRunning(exe))Log("On-screen stats could not start for "+game.Name+": "+e.Message);} // a game that just closed needs no message
            return;
        }
    }
    int ReceiptMiB(SteamGame game){
        try{using var doc=JsonDocument.Parse(File.ReadAllText(store.Receipt(game)));return doc.RootElement.TryGetProperty("MiB",out var m)&&m.TryGetInt32(out int v)?v:512;}
        catch(Exception e) when (e is JsonException or IOException or UnauthorizedAccessException){return 512;}
    }
    void LoadOverlaySettings(){
        overlaySettingsPath=Path.Combine(store.Root,"overlay-settings.json");overlaySettings=OverlaySettings.Load(overlaySettingsPath);
        overlaySettingsLoading=true;
        try{
            OverlayAutoStart.IsOn=overlaySettings.AutoStart;OverlaySmoothUpdates.IsOn=overlaySettings.SmoothUpdates;OverlayCorner.Items.Clear();
            foreach(var (tag,label) in OverlaySettings.Corners)OverlayCorner.Items.Add(new ComboBoxItem{Content=label,Tag=tag});
            OverlayCorner.SelectedItem=OverlayCorner.Items.OfType<ComboBoxItem>().First(i=>(string)i.Tag==overlaySettings.Corner);
        }finally{overlaySettingsLoading=false;}
        if(overlaySettings.AutoStart)overlayWatchTimer.Start();
    }
    async void OverlaySettingChanged(object sender,RoutedEventArgs e){
        if(overlaySettingsLoading)return;
        string corner=OverlayCorner.SelectedItem is ComboBoxItem {Tag:string tag}?tag:"top-right";bool moved=corner!=overlaySettings.Corner;bool cadenceChanged=OverlaySmoothUpdates.IsOn!=overlaySettings.SmoothUpdates;
        overlaySettings=new(OverlayAutoStart.IsOn,corner,OverlaySmoothUpdates.IsOn);
        try{overlaySettings.Save(overlaySettingsPath);}catch(Exception error) when (error is IOException or UnauthorizedAccessException){Log("On-screen stats setting could not be saved: "+error.Message);}
        if(overlaySettings.AutoStart)overlayWatchTimer.Start();else overlayWatchTimer.Stop();
        // The overlay reads its corner when it starts: reopen a running one in the new place.
        if((moved||cadenceChanged)&&MonitorRunning&&games.FirstOrDefault(g=>g.Key==monitorGameKey) is {} shown){try{await StartCacheMonitor(shown,ReceiptMiB(shown));}catch(Exception error){Log("On-screen stats could not move: "+error.Message);}}
        else if(overlaySettings.AutoStart)await WatchForGames();
        FooterStatus.Text=cadenceChanged?(overlaySettings.SmoothUpdates?UiLanguage.Get("SmoothOverlayUpdatesOn"):UiLanguage.Get("SmoothOverlayUpdatesOff")):moved?UiLanguage.Get("OnScreenStats")+OverlaySettings.Corners.First(c=>c.Tag==corner).Label.ToLowerInvariant():overlaySettings.AutoStart?UiLanguage.Get("OnScreenStatsOpenWhenASetUpGameStarts"):UiLanguage.Get("OnScreenStatsOpenOnlyFromAGamesPage");footerStatusTimer.Stop();footerStatusTimer.Start();
    }
    void OverlayCornerChanged(object sender,SelectionChangedEventArgs e)=>OverlaySettingChanged(sender,new RoutedEventArgs());
    async void LaunchGame(object sender,RoutedEventArgs e) {
        if(PreviewOnlyFeedback()||ScsBlocks(UiLanguage.Get("StartTheGame")))return;
        if(selected==null)return;SteamGame game=selected;string id=game.Key;
        await CheckDriverChanged();
        await Run(UiLanguage.Get("CheckingThisGameBeforeLaunching"),async()=>{
            if(game.SupportedExecutable!=null) {
                var state=GameSetupState.FromReply(await Engine(new("GameState",game.SupportedExecutable,store.Receipt(id))));
                if(state.FolderExists) {
                    if(!routingReady)throw new InvalidOperationException(UiLanguage.Get("OpenGraphicsEnableGameSpecificSettings"));
                    if(!GameDriverReady)throw new InvalidOperationException(UiLanguage.Get("DriverCompatibilityNeedsReviewCheck"));
                    if(!game.Supported)throw new InvalidOperationException(UiLanguage.Get("GameExecutableChangedReturnItsPrivateSet"));
                    if(state.CompatibilityRepairRequired)throw new InvalidOperationException(UiLanguage.Get("ThisPrivateSetupNeedsACompatibility"));
                    if(!state.Configured)throw new InvalidOperationException(UiLanguage.Get("ExistingPrivateSetupIsUnverifiedImport"));
                    await Engine(new("ValidateForLaunch",ReceiptPath:store.Receipt(id)));
                    var assessment=(await Engine(new("Safety",SteamAppId:game.AppId,InstallDirectory:game.InstallDirectory))).Data;
                    if(!assessment.GetProperty("Allowed").GetBoolean()&&!await Confirm(UiLanguage.Get("ThisGameMayRejectCustomSettings"),UiLanguage.Get("ThisGameMayHaveMultiplayerOrAntiCheat"),UiLanguage.Get("LaunchAnyway"),requireRisk:true))return;
                }
            }
            GameLaunch.Start(GameLaunch.For(game));gameLoadResult=MyGamesLoadResult.Unknown;myGamesChangeStep=0;discoveryTimer.Start();Log("Launch action requested for "+game.Source+". Launching is not proof of driver loading.");RenderMyGames();
        });
    }
    async void ImportSetup(object sender,RoutedEventArgs e) {
        if(PreviewOnlyFeedback()||ScsBlocks(UiLanguage.Get("ImportASetup")))return;
        if(selected==null)return;string id=selected.Key;
        var picker=new FileOpenPicker();picker.FileTypeFilter.Add(".json");WinRT.Interop.InitializeWithWindow.Initialize(picker,WinRT.Interop.WindowNative.GetWindowHandle(this));var file=await picker.PickSingleFileAsync();if(file==null)return;
        await Run(UiLanguage.Get("VerifyingAnExistingRecoveryReceipt"),async()=>{
            await Engine(new("Import",selected!.SupportedExecutable,store.Receipt(id),Confirmed:true,SourceReceipt:file.Path,SteamAppId:selected.AppId,InstallDirectory:selected.InstallDirectory,LibrarySource:selected.Source,ExternalId:selected.ExternalId));await ShowGame();
        });
    }
    async void SourceChanged(object sender,SelectionChangedEventArgs e){if(SourceFilter==null||GamesList==null||busy)return;if(developerMyGamesPreview){PreviewOnlyFeedback();Filter();return;}Filter();var next=GamesList.SelectedItem as SteamGame??GamesList.Items.OfType<SteamGame>().FirstOrDefault();if(next?.Key==selected?.Key)return;synchronizingSelection=true;try{GamesList.SelectedItem=next;selected=next;}finally{synchronizingSelection=false;}await Run(UiLanguage.Get("ShowingThisLibrary"),ShowGame);}
    async void AddManualGame(object sender,RoutedEventArgs e){
        if(PreviewOnlyFeedback())return;
        if(busy)return;var picker=new FileOpenPicker();picker.FileTypeFilter.Add(".exe");WinRT.Interop.InitializeWithWindow.Initialize(picker,WinRT.Interop.WindowNative.GetWindowHandle(this));var file=await picker.PickSingleFileAsync();if(file==null)return;
        await Run(UiLanguage.Get("AddingYourSelectedGame"),async()=>{var added=new ManualGameStore(store.Root).Add(file.Path);await LoadLibrary();SourceFilter.SelectedItem=UiLanguage.Get("AllLibraries");Filter();GamesList.SelectedItem=games.First(g=>g.Key==added.Key);selected=GamesList.SelectedItem as SteamGame;await ShowGame();});
    }
    async void RemoveManualGame(object sender,RoutedEventArgs e){
        if(PreviewOnlyFeedback())return;
        if(busy||selected?.Source!="Manual")return;var game=selected;
        if(setupState?.FolderExists==true||File.Exists((game.ManualExecutable??"")+".local")||Directory.Exists((game.ManualExecutable??"")+".local")){GlobalNotice.Title=UiLanguage.Get("UseDefaultSettingsFirst");GlobalNotice.Message=UiLanguage.Get("RemoveThisGamesCustomSetupBeforeRemoving");GlobalNotice.IsOpen=true;return;}
        if(!await Confirm(UiLanguage.Get("RemoveThisLibraryEntry"),UiLanguage.Get("TheGameAndItsShaderCachesStayOnDiskOnly"),UiLanguage.Get("RemoveEntry")))return;
        await Run(UiLanguage.Get("RemovingTheManualEntry"),async()=>{new ManualGameStore(store.Root).Remove(game.Key);await LoadLibrary();});
    }
    async void ChooseSteamFolder(object sender,RoutedEventArgs e) {
        var picker=new FolderPicker();picker.FileTypeFilter.Add("*");WinRT.Interop.InitializeWithWindow.Initialize(picker,WinRT.Interop.WindowNative.GetWindowHandle(this));var folder=await picker.PickSingleFolderAsync();if(folder==null)return;steamRoot=folder.Path;
        await Run(UiLanguage.Get("ReadingTheSelectedSteamFolder"),LoadLibrary);
    }
    async void EnableRouting(object sender,RoutedEventArgs e) {
        if(PreviewOnlyFeedback()||busy)return;
        string what=UiLanguage.Get("WindowsNeedsThisOneTimeSetting");
        if(vanguardInstalled)what+="\n\n"+VanguardNote;
        if(!isAdministrator){await ReopenAsAdministrator(UiLanguage.Get("TurnOnGameSpecificSettings"),what);return;}
        if(!await Confirm(UiLanguage.Get("TurnOnGameSpecificSettings"),what,UiLanguage.Get("TurnOn")))return;
        await Run(UiLanguage.Get("TurningOnGameSpecificSettings"),async()=>{await Engine(new("EnableOverride",Confirmed:true));await LoadDriver(true);await InspectTrial();});
    }
    async void RestoreRouting(object sender,RoutedEventArgs e) {
        if(PreviewOnlyFeedback()||busy)return;
        await RefreshWindowsSetting();
        string? reason=TurnOffBlockedReason();if(reason!=null){await new ContentDialog{XamlRoot=Root.XamlRoot,Title=UiLanguage.Get("GameSpecificSettingsStayOn"),Content=reason,CloseButtonText=UiLanguage.Get("Close"),RequestedTheme=Root.RequestedTheme}.ShowAsync();return;}
        string what=UiLanguage.Get("ArcCachePutsBackTheValueWindowsHadBefore");
        if(!isAdministrator){await ReopenAsAdministrator(UiLanguage.Get("TurnOffGameSpecificSettings"),what);return;}
        if(!await Confirm(UiLanguage.Get("TurnOffGameSpecificSettings"),what,UiLanguage.Get("TurnOff")))return;
        await Run(UiLanguage.Get("TurningOffGameSpecificSettings"),async()=>{await Engine(new("RestoreOverride",Confirmed:true));await LoadDriver(true);await InspectTrial();});
    }
    void ApplyRoutingFacts(JsonElement d){isAdministrator=d.TryGetProperty("Administrator",out var admin)&&admin.ValueKind==JsonValueKind.True;routingTurnOffAvailable=d.TryGetProperty("TurnOffAvailable",out var turnOff)&&turnOff.ValueKind==JsonValueKind.True;routingTurnOffRestart=d.TryGetProperty("TurnOffRestartRequired",out var offRestart)&&offRestart.ValueKind==JsonValueKind.True;gamesUsingCopies=d.TryGetProperty("GamesUsingCopies",out var copies)&&copies.ValueKind==JsonValueKind.Array?copies.EnumerateArray().Select(x=>GameNameFor(x.GetString()??"")).Distinct(StringComparer.OrdinalIgnoreCase).ToArray():[];}
    // Games may have been returned to default since the last graphics check; re-read the facts the turn-off decision depends on.
    async Task RefreshWindowsSetting(){
        if(preview||developerStatePreview)return;
        try{var d=(await Engine(new("Status",ReadOnly:true))).Data;ApplyRoutingFacts(d);bool enabled=d.GetProperty("DeveloperOverride").GetBoolean(),reboot=d.GetProperty("RebootRequired").GetBoolean();graphicsWindowsState=reboot?GraphicsWindowsState.RestartRequired:enabled?GraphicsWindowsState.On:GraphicsWindowsState.Off;routingReady=enabled&&!reboot;RenderGraphicsPage();}
        catch(Exception error){Log("The Windows setting could not be checked: "+error.Message);}
    }
    // A game record names its executable (or, when unreadable, the record file); show the library name when the game is known.
    string GameNameFor(string path){
        // The set-up executable is often a shipping exe deeper in the folder than the one the library lists, so fall back to the install folder that contains it.
        var game=games.FirstOrDefault(g=>string.Equals(g.SupportedExecutable,path,StringComparison.OrdinalIgnoreCase)||string.Equals(g.ManualExecutable,path,StringComparison.OrdinalIgnoreCase))
            ??games.Where(g=>!string.IsNullOrWhiteSpace(g.InstallDirectory)&&path.StartsWith(Path.TrimEndingDirectorySeparator(g.InstallDirectory)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)).OrderByDescending(g=>g.InstallDirectory.Length).FirstOrDefault();
        return game?.Name??Path.GetFileNameWithoutExtension(path);}
    // Why turning the Windows setting off is not possible right now, or null when it is.
    string? TurnOffBlockedReason(){
        if(graphicsWindowsState!=GraphicsWindowsState.On&&graphicsWindowsState!=GraphicsWindowsState.RestartRequired)return UiLanguage.Get("GameSpecificSettingsAreAlreadyOff");
        if(!routingTurnOffAvailable)return UiLanguage.Get("ThisSettingWasAlreadyOnBeforeArcCache");
        if(gamesUsingCopies.Length>0){string names=gamesUsingCopies.Length<=3?string.Join(", ",gamesUsingCopies):string.Join(", ",gamesUsingCopies.Take(3))+UiLanguage.Format("AndMore",gamesUsingCopies.Length-3);return UiLanguage.Format("NotYetStillUseADriverCopyChooseUse",names,(gamesUsingCopies.Length==1?"s":""),(gamesUsingCopies.Length==1?"it":"each"));}
        return null;
    }
    // Windows only lets an elevated process change this setting. The user approves the Windows prompt; nothing is elevated silently.
    async Task ReopenAsAdministrator(string title,string what){
        if(ScsBlocks(UiLanguage.Get("ReopenArcCache")))return;
        if(!await Confirm(title,what+UiLanguage.Get("ChangingThisNeedsAdministratorRightsArc"),UiLanguage.Get("ReopenAsAdministrator")))return;
        try{Process.Start(new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=true,Verb="runas",Arguments="--open-graphics"});}
        catch(System.ComponentModel.Win32Exception){Log("Reopening as administrator was cancelled. Nothing was changed.");return;}
        Close();
    }
    void RenderWindowsSetting(){
        bool on=graphicsWindowsState==GraphicsWindowsState.On,restart=graphicsWindowsState==GraphicsWindowsState.RestartRequired,known=graphicsWindowsState is GraphicsWindowsState.On or GraphicsWindowsState.Off or GraphicsWindowsState.RestartRequired;
        string? blocked=on?TurnOffBlockedReason():null;
        // A disabled button gets only the one-line reason; how turning it off works is said once it can be turned off.
        string hint=blocked!=null?blocked:isAdministrator?UiLanguage.Get("RestartWindowsAfterTurningItOff"):UiLanguage.Get("NeedsAdministratorRightsArcCacheReopens");
        DisableRouteButton.Visibility=on&&!developerStatePreview?Visibility.Visible:Visibility.Collapsed;DisableRouteButton.IsEnabled=!busy&&blocked==null;
        DisableRouteReason.Text=vanguardInstalled?hint+" "+VanguardNote:hint;DisableRouteReason.Visibility=DisableRouteButton.Visibility;
        WindowsChangeLink.Content=windowsManageOpen?UiLanguage.Get("Close"):UiLanguage.Get("Change");
        SettingsWindowsStatus.Text=!known?UiLanguage.Get("CheckingTheWindowsSetting"):restart?UiLanguage.Get("OnRestartWindowsToFinish"):on?UiLanguage.Get("On"):routingTurnOffRestart?UiLanguage.Get("OffRestartWindowsToFinish"):UiLanguage.Get("Off");
        SettingsEnableRoute.Visibility=graphicsWindowsState==GraphicsWindowsState.Off&&!routingTurnOffRestart?Visibility.Visible:Visibility.Collapsed;SettingsEnableRoute.IsEnabled=!busy;
        SettingsDisableRoute.Visibility=on?Visibility.Visible:Visibility.Collapsed;SettingsDisableRoute.IsEnabled=!busy&&blocked==null;
        SettingsWindowsReason.Text=on?hint:graphicsWindowsState==GraphicsWindowsState.Off&&!routingTurnOffRestart&&!isAdministrator?UiLanguage.Get("NeedsAdministratorRightsArcCacheReopens"):"";
        if(vanguardInstalled)SettingsWindowsReason.Text=(SettingsWindowsReason.Text+" "+VanguardNote).Trim();
        SettingsWindowsReason.Visibility=SettingsWindowsReason.Text.Length>0?Visibility.Visible:Visibility.Collapsed;
    }
    async void ChooseScsCli(object sender,RoutedEventArgs e) {
        var picker=new FileOpenPicker();picker.FileTypeFilter.Add(".exe");WinRT.Interop.InitializeWithWindow.Initialize(picker,WinRT.Interop.WindowNative.GetWindowHandle(this));var file=await picker.PickSingleFileAsync();if(file==null)return;
        await Run(UiLanguage.Get("ConnectingSCSKiller"),()=>{scs!.SelectCli(file.Path);ScsPath.Text=scs.CliPath;Log("SCSKiller connected. No task has started.");return Task.CompletedTask;});
        await RefreshScsInfo();
    }
    async void ScsStatus(object sender,RoutedEventArgs e)=>await RunScs("status");
    async void ScsCompile(object sender,RoutedEventArgs e)=>await RunScs("compile");
    void CancelScs(object sender,RoutedEventArgs e)=>scsCancellation?.Cancel();
    // Shader preparation runs beside the app (it can take an hour): pages stay usable, and only actions that would touch
    // the game, its setup or its cache file while SCSKiller compiles wait for it.
    bool scsRunning,closeAfterScs,smartAppControlNoted;
    bool ScsBlocks(string action){
        if(!scsRunning)return false;
        GlobalNotice.Severity=InfoBarSeverity.Warning;GlobalNotice.Title=UiLanguage.Get("ShaderPreparationIsRunning");GlobalNotice.Message=UiLanguage.Format("WaitUntilSCSKillerHasFinishedOrChoose",action);GlobalNotice.IsOpen=true;return true;
    }
    async Task CloseDuringScs(){
        if(!await Confirm(UiLanguage.Get("StopShaderPreparation"),UiLanguage.Get("SCSKillerIsStillCompilingShadersClosing"),UiLanguage.Get("StopAndClose")))return;
        scsCancellation?.Cancel();for(int i=0;i<100&&scsRunning;i++)await Task.Delay(100);
        closeAfterScs=true;Close();
    }
    async Task RefreshScsInfo(){
        if(scs==null||scsInfoChecking)return;scsInfoChecking=true;RenderScsTool();
        try{scsInfo=await scs.InspectAsync(CancellationToken.None);}
        catch(Exception e){scsInfo=new ScsKillerInfo(scs.CliPath??"","","",false,"SCSKiller could not be checked: "+e.Message);}
        finally{scsInfoChecking=false;}
        Log(scsInfo.CliPath.Length==0?UiLanguage.Get("NoSCSKillerSelected"):UiLanguage.Format("SCSKiller",scsInfo.Origin,scsInfo.Version,scsInfo.Note));
        ScsPath.Text=scs.CliPath==null?UiLanguage.Get("ChooseTheScskillerCommandlineProgramScskillerexe"):$"{scs.CliPath}\n{scsInfo.Origin} · {scsInfo.Version} · {scsInfo.Note}";
        if(LibraryPanel?.Visibility==Visibility.Visible)RenderMyGames();else RenderScsTool();
    }
    string? ScsToolBlock(){
        if(selectedReceipt?.MiB is not >512||scsInfo==null||scsInfo.PrivateDriverSupport)return null;
        return UiLanguage.Format("TheSelectedSCSKillerCantUseThisGames",scsInfo.Origin,scsInfo.Version);
    }
    void RenderScsTool(){
        if(ScsToolText==null)return;
        ScsToolText.Text=scs?.CliPath==null?UiLanguage.Get("NoSCSKillerSelected"):scsInfoChecking||scsInfo==null?UiLanguage.Get("CheckingWhichScskillerIsSelected")
            :UiLanguage.Format("Using",scsInfo.Origin,scsInfo.Version)+(scsInfo.NeedsSignIn?UiLanguage.Get("NeedsYourPatreonSignInInSCSKiller"):scsInfo.PrivateDriverSupport?UiLanguage.Get("CanUseDriverCopies"):UiLanguage.Get("DefaultGamesOnly"));
        ToolTipService.SetToolTip(ScsToolText,scsInfo?.Note);
        var link=selected?.SupportedExecutable is string exe?cacheFiles?.For(exe):null;
        ScsToolPath.Text=(scs?.CliPath==null?"":"Program: "+scs.CliPath+(scsInfo==null?"":"\n"+scsInfo.Note))+(link==null?"":UiLanguage.Format("IntelCacheFileLinked",link.File,link.ObservedUtc.ToLocalTime(),link.Source));
        if(ScsToolBlock() is {} block)ScsSummary.Text=block;
        ScsProgressPanel.Visibility=scsProgressGameKey!=null&&scsProgressGameKey==selected?.Key?Visibility.Visible:Visibility.Collapsed;
        ScsDetails.Children.Clear();
        if(selected?.Source=="Steam")RenderScsDetails(DetailsFor(selected));
        RenderScsRecorder();
    }
    // Frame-time graph: SCSKiller's recorder (a d3d12.dll) in the game's folder, read from the folder itself. Beside a
    // driver copy (exe.local) only an "exe.local-aware" recorder runs: an older one gets itself back for Windows' d3d12.dll
    // and the game can't load DirectX (PEAK crashed on start). First match:
    //   no SCSKiller selected            -> off, disabled  "Choose SCSKiller in Settings first."
    //   not a Steam game                 -> off, disabled  "Only for Steam games."
    //   game folder unknown              -> off, disabled  "Start the game once in DirectX 12 so Arc Cache can find its folder."
    //   a step is running                -> as is, disabled "Wait for the current step to finish."
    //   game running                     -> as is, disabled "Close the game to change this."
    //   driver copy, older recorder in   -> on, enabled    "…stops the game from starting. Turn this off and on."
    //   driver copy, adapter missing    -> off, disabled  "Reinstall Arc Cache to get its local recorder adapter."
    //   driver copy, adapted recorder   -> on, enabled    "Your supplied recorder, adapted locally…"
    //   installed / not                  -> on / off       what it does
    bool scsRecorderRendering;
    static string RecorderUse=>UiLanguage.Get("ItGivesOnScreenStatsTheirFrameTimeGraph");
    static bool HasDriverCopy(string exe)=>Directory.Exists(exe+".local")||File.Exists(exe+".local");
    void RenderScsRecorder(){
        if(ScsRecorder==null)return;
        string? exe=selected?.SupportedExecutable;bool installed=ScsKillerBridge.RecorderInstalled(exe),running=exe!=null&&GameProcessRunning(exe),copy=exe!=null&&HasDriverCopy(exe);
        bool compatibleInstalled=ScsKillerBridge.InstalledRecorderDotLocalAware(exe);
        bool brokenBesideCopy=copy&&installed&&!compatibleInstalled;
        string? blocked=scs?.CliPath==null?UiLanguage.Get("ChooseSCSKillerInSettingsFirst"):selected?.Source!="Steam"?UiLanguage.Get("OnlyForSteamGames"):exe==null?UiLanguage.Get("StartTheGameOnceInDirectX12SoArcCacheCan2")
            :busy||scsRunning?UiLanguage.Get("WaitForTheCurrentStepToFinish"):running?UiLanguage.Get("CloseTheGameToChangeThis"):copy&&!installed&&!ScsKillerBridge.IsDotLocalAware(scs?.RecorderSource())&&ScsKillerBridge.RecorderLoaderSource==null?UiLanguage.Get("ReinstallArcCacheToGetItsLocalRecorder"):null;
        scsRecorderRendering=true;try{ScsRecorder.IsOn=installed;}finally{scsRecorderRendering=false;}
        ScsRecorder.IsEnabled=blocked==null&&!developerMyGamesPreview;
        ScsRecorderText.Text=blocked??(brokenBesideCopy?UiLanguage.Get("ThisRecorderIsntSetUpForThisGamesDriver")
            :installed?(exe!=null&&LocalRecorderAdapter.IsAdapted(Path.Combine(Path.GetDirectoryName(exe)!,"d3d12.dll"))?UiLanguage.Get("YourSuppliedSCSKillerRecorderIsInThis"):UiLanguage.Get("SCSKillersRecorderIsInThisGamesFolder"))+RecorderUse
            :(copy?UiLanguage.Get("SetsUpYourSelectedSCSKillersRecorderFor"):UiLanguage.Get("PutsSCSKillersRecorderAD3d12DllInThis"))+RecorderUse);
    }
    // Blocked by an older SCSKiller recorder: the selected SCSKiller replaces it with its exe.local-aware one ("record
    // install" updates an older recorder of its own), then the game is checked again.
    async void UpdateBlockingRecorder(){
        if(PreviewOnlyFeedback()||selected is not SteamGame game||scs==null||busy)return;
        if(!await Confirm(UiLanguage.Get("SetUpRecorder"),UiLanguage.Format("SetUpYourSelectedSCSKillersRecorderForS",game.Name),UiLanguage.Get("SetUp")))return;
        await Run(UiLanguage.Format("SettingUpSCSKillersRecorderFor",game.Name),async()=>{
            if(GameProcessRunning(game.SupportedExecutable))throw new InvalidOperationException(UiLanguage.Get("CloseTheGameFirst"));
            var lines=new System.Collections.Concurrent.ConcurrentQueue<string>();
            int code=await scs.RecorderAsync(game.AppId,true,line=>{lines.Enqueue(line);DispatcherQueue.TryEnqueue(()=>Log(line));},CancellationToken.None,game.SupportedExecutable);
            if(code!=0)throw new InvalidOperationException(lines.LastOrDefault(l=>l.Contains("error",StringComparison.OrdinalIgnoreCase))?.Replace("SCSKiller log: ","").Replace("SCSKiller: ","")??UiLanguage.Get("SCSKillerCouldNotReplaceTheRecorder"));
        });
        if(activeModBlocker?.Path is not string dll||!ScsKillerBridge.IsDotLocalAware(dll)){Log(UiLanguage.Get("TheRecorderIn")+game.Name+UiLanguage.Get("SFolderIsStillTheOlderOne"));return;}
        ForgetBlocker();await ShowGame();
    }
    async void ScsRecorderToggled(object sender,RoutedEventArgs e){
        if(scsRecorderRendering||selected is not SteamGame game||scs==null)return;
        bool install=ScsRecorder.IsOn;
        if(busy||scsRunning||game.SupportedExecutable==null){RenderScsRecorder();return;}
        if(install&&!await Confirm(UiLanguage.Get("FrameTimeGraph"),UiLanguage.Format("PutSCSKillersRecorderInSFolderItIsAD3d12",game.Name),UiLanguage.Get("TurnOn"))){RenderScsRecorder();return;}
        await Run(install?UiLanguage.Format("TurningOnRecordingFor",game.Name):UiLanguage.Format("TurningOffRecordingFor",game.Name),async()=>{
            if(GameProcessRunning(game.SupportedExecutable))throw new InvalidOperationException(UiLanguage.Get("CloseTheGameFirst"));
            var lines=new System.Collections.Concurrent.ConcurrentQueue<string>();
            int code=await scs.RecorderAsync(game.AppId,install,line=>{lines.Enqueue(line);DispatcherQueue.TryEnqueue(()=>Log(line));},CancellationToken.None,game.SupportedExecutable);
            if(code!=0)throw new InvalidOperationException(lines.LastOrDefault(l=>l.Contains("error",StringComparison.OrdinalIgnoreCase))?.Replace("SCSKiller log: ","").Replace("SCSKiller: ","")??UiLanguage.Get("SCSKillerCouldNotChangeTheRecorder"));
            if(ScsKillerBridge.RecorderInstalled(game.SupportedExecutable)!=install)throw new InvalidOperationException(install?UiLanguage.Get("SCSKillerDidntPutItsRecorderInTheGames"):UiLanguage.Get("SCSKillersRecorderIsStillInTheGames"));
        });
        RenderScsRecorder();
    }
    static string Size(long bytes)=>bytes>=1L<<30?UiLanguage.Format("SizeGb",(bytes/(double)(1L<<30)).ToString("0.00",System.Globalization.CultureInfo.InvariantCulture)):UiLanguage.Format("SizeMb",(bytes/(double)(1L<<20)).ToString("0",System.Globalization.CultureInfo.InvariantCulture));
    void ShowScsOptions(){
        if(scs==null)return;scsOptionsLoading=true;
        try{
            var options=scs.Options;
            ScsThreads.SelectedItem=ScsThreads.Items.OfType<ComboBoxItem>().FirstOrDefault(i=>i.Tag?.ToString()==options.Threads.ToString(System.Globalization.CultureInfo.InvariantCulture))??ScsThreads.Items[0];
            ScsBackground.IsOn=options.Background;ScsCommunity.IsOn=options.Community;
        }finally{scsOptionsLoading=false;}
    }
    void SaveScsOptions(){
        if(scs==null||scsOptionsLoading)return;
        int threads=ScsThreads.SelectedItem is ComboBoxItem item&&int.TryParse(item.Tag?.ToString(),out int t)?t:0;
        try{scs.SaveOptions(new ScsKillerOptions(threads,ScsBackground.IsOn,ScsCommunity.IsOn));}catch(Exception e){Log("SCSKiller options could not be saved: "+e.Message);}
    }
    void ScsThreadsChanged(object sender,SelectionChangedEventArgs e)=>SaveScsOptions();
    void ScsToggleChanged(object sender,RoutedEventArgs e)=>SaveScsOptions();
    // Title in bold, SCSKiller's reason under it, then a two-column table: labels muted on the left, values on the right.
    void RenderScsDetails(ScsDetailView view){
        var muted=(Style)Application.Current.Resources["Muted"];
        ScsDetails.Children.Add(new TextBlock{Text=view.Title,FontWeight=Microsoft.UI.Text.FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap});
        if(view.Reason is not null)ScsDetails.Children.Add(new TextBlock{Text=view.Reason,TextWrapping=TextWrapping.Wrap,Style=muted});
        var grid=new Grid{ColumnSpacing=16,RowSpacing=4,Margin=new Thickness(0,6,0,0)};
        grid.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
        for(int i=0;i<view.Rows.Count;i++){
            grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            var label=new TextBlock{Text=view.Rows[i].Label,Style=muted};Grid.SetRow(label,i);
            var value=new TextBlock{Text=view.Rows[i].Value,TextWrapping=TextWrapping.Wrap,IsTextSelectionEnabled=true};Grid.SetRow(value,i);Grid.SetColumn(value,1);
            grid.Children.Add(label);grid.Children.Add(value);
        }
        // the traversal stutter fix: what the recorder's scskiller.ini beside the game says; SCSKiller's own setting changes it
        if(ScsKillerBridge.TraversalOn(selected?.SupportedExecutable) is bool traversal){
            int row=grid.RowDefinitions.Count;grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            var label=new TextBlock{Text=UiLanguage.Get("TraversalStutterFix"),Style=muted};Grid.SetRow(label,row);
            var value=new TextBlock{Text=(traversal?UiLanguage.Get("On"):UiLanguage.Get("Off"))+UiLanguage.Get("ChangeItInTheSCSKillerApp"),TextWrapping=TextWrapping.Wrap};Grid.SetRow(value,row);Grid.SetColumn(value,1);
            grid.Children.Add(label);grid.Children.Add(value);
        }
        ScsDetails.Children.Add(grid);
        if(view.Warning is not null)ScsDetails.Children.Add(new TextBlock{Text=view.Warning,TextWrapping=TextWrapping.Wrap,Foreground=new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255,255,185,70)),Margin=new Thickness(0,4,0,0)});
        if(view.Footer.Length>0)ScsDetails.Children.Add(new TextBlock{Text=view.Footer,FontSize=12,Style=muted,Margin=new Thickness(0,4,0,0)});
    }
    ScsDetailView DetailsFor(SteamGame game){
        var link=game.SupportedExecutable is string exe?cacheFiles?.For(exe):null;
        int mib=game.Key==selected?.Key?selectedReceipt?.MiB??512:512;
        return ScsPresentation.DetailView(scsStatuses.GetValueOrDefault(game.Key),mib,link==null?null:CacheFileMap.CurrentBytes(link.File),link!=null);
    }
    IReadOnlyList<string> ScsDetailLines(SteamGame game)=>ScsPresentation.Lines(DetailsFor(game));
    void RememberScsStatus(SteamGame game,IEnumerable<string> lines){
        if(ScsPresentation.ParseStatus(lines,DateTime.UtcNow) is not {} status){Log(UiLanguage.Get("SCSKillersStatusFor")+game.Name+UiLanguage.Get("CouldNotBeReadSeeTheLinesAbove"));return;}
        scsStatuses[game.Key]=status;
        Log(UiLanguage.Format("SCSKillerStatusFor",game.Name)+string.Join(" | ",ScsDetailLines(game)));
        try{ScsPresentation.SaveStatuses(scsStatusPath!,scsStatuses);}catch(Exception e) when (e is IOException or UnauthorizedAccessException){Log("SCSKiller status could not be saved: "+e.Message);}
    }
    ScsPreparationState ScsPreparation()=>ScsPreparationState.From(selected?.Source=="Steam",scs?.CliPath!=null,busy||scsRunning,selectedReceipt?.MiB??512,setupState?.Configured==true&&setupState.ContentsValid&&recordValid&&receiptValid,ReceiptLoadVerified(),CreateScsPrivateWarm()!=null,scsInfo?.PrivateDriverSupport==true);
    PrivateDriverWarm? CreateScsPrivateWarm(){
        if(selected?.Source!="Steam"||selected.SupportedExecutable is not string exe||setupState?.Configured!=true||!setupState.ContentsValid||!recordValid||!receiptValid||selectedReceipt?.MiB is not >512||!ReceiptLoadVerified())return null;
        string? driver=selectedReceipt.Files.Keys.FirstOrDefault(n=>n.StartsWith("igd12um64xe",StringComparison.OrdinalIgnoreCase)&&n.EndsWith(".dll",StringComparison.OrdinalIgnoreCase));
        if(driver==null||!selectedReceipt.Files.TryGetValue(driver,out string? hash))return null;
        string local=exe+".local";if(!Directory.Exists(local)||!File.Exists(Path.Combine(local,driver)))return null;
        try{return new PrivateDriverWarm(exe,local,selectedReceipt.MiB,driver,hash);}catch(ArgumentException){return null;}
    }
    async Task RunScs(string action) {
        if(selected==null||scs==null||busy)return;
        if(selected.Source!="Steam"){Log("SCSKiller integration currently requires a Steam game.");return;}SteamGame game=selected;
        if(action=="compile"&&ScsPreparation() is {CanCompile:false} blockedPreparation){GlobalNotice.Title=UiLanguage.Get("BeforePreparingShaders");GlobalNotice.Message=blockedPreparation.Summary;GlobalNotice.IsOpen=true;return;}
        PrivateDriverWarm? privateWarm=action=="compile"?CreateScsPrivateWarm():null;
        if(action=="compile"&&selectedReceipt?.MiB>512){await RefreshScsInfo();if(ScsToolBlock() is {} block){GlobalNotice.Severity=InfoBarSeverity.Warning;GlobalNotice.Title=UiLanguage.Get("ThisSCSKillerCantUseTheDriverCopy");GlobalNotice.Message=block;GlobalNotice.IsOpen=true;return;}}
        if(action=="compile"&&setupState?.Configured==true&&selectedReceipt?.MiB>512&&privateWarm==null){GlobalNotice.Severity=InfoBarSeverity.Warning;GlobalNotice.Title=UiLanguage.Get("DriverCopyNeedsAttention");GlobalNotice.Message=UiLanguage.Get("ArcCacheCouldNotVerifyThisGamesLarger");GlobalNotice.IsOpen=true;return;}
        string message=action=="compile"&&privateWarm!=null
            ?UiLanguage.Format("PrepareShadersForWithSCSKillerCloseThe",game.Name,SetupPresentation.Limit(privateWarm.CacheMiB))
            :action=="compile"?UiLanguage.Format("PrepareShadersForWithSCSKillerCloseThe2",game.Name):UiLanguage.Get("CheckTheAvailableShadersForThisGame");
        message+=UiLanguage.Get("SCSKillerKeepsItsOwnSupportAndAntiCheat");
        if(!await Confirm(action=="compile"?privateWarm==null?UiLanguage.Get("PrepareShadersWithTheNormalDriver"):UiLanguage.Get("PrepareShadersWithThisGamesDriverCopy"):UiLanguage.Get("CheckAvailableShaders"),message,action=="compile"?UiLanguage.Get("PrepareShaders2"):UiLanguage.Get("Check"),requireRisk:privateWarm!=null))return;
        if(busy||scsRunning)return;
        string label=UiLanguage.Get("SCSKiller2")+(action=="compile"?UiLanguage.Get("PreparingShaders"):UiLanguage.Get("CheckingShaders"))+" for "+game.Name+"…";
        scsRunning=true;Log(label);footerStatusTimer.Stop();FooterStatus.Text=label;UpdateButtons();RenderMyGames();
        try{
            if(action=="compile"&&game.SupportedExecutable!=null) {
                if(GameProcessRunning(game.SupportedExecutable))throw new InvalidOperationException(UiLanguage.Get("CloseTheSelectedGameBeforeCompiling"));
            }
            scsCancellation=new CancellationTokenSource();ScsCancelButton.Visibility=Visibility.Visible;
            var cacheBefore=action=="compile"?CacheFileMap.Snapshot():null;bool driverConfirmed=false;ScsKillerProgress? lastProgress=null;var watch=System.Diagnostics.Stopwatch.StartNew();
            int cacheMiB=privateWarm?.CacheMiB??512;
            void Show(ScsProgressView view){ScsProgress.IsIndeterminate=view.Percent==null;if(view.Percent is double pct)ScsProgress.Value=pct;ScsProgressText.Text=view.Headline;ScsProgressDetail.Text=view.Detail;ScsProgressDetail.Visibility=view.Detail.Length>0?Visibility.Visible:Visibility.Collapsed;}
            string? CacheNow(){
                if(cacheBefore==null)return null;
                var grown=CacheFileMap.Snapshot().Select(p=>(p.Key,p.Value,Grew:p.Value-(cacheBefore.TryGetValue(p.Key,out long b)?b:0))).Where(x=>x.Grew>0).OrderByDescending(x=>x.Grew).FirstOrDefault();
                return grown.Key==null?null:UiLanguage.Format("CacheFileOf",Size(grown.Value),SetupPresentation.Limit(cacheMiB));
            }
            string? Confirmed()=>driverConfirmed?UiLanguage.Format("DriverCopyConfirmed",SetupPresentation.Limit(cacheMiB)):null;
            void ShowProgress()=>Show(ScsPresentation.Progress(action!="compile",lastProgress,watch.Elapsed,CacheNow(),Confirmed()));
            scsProgressGameKey=game.Key;ShowProgress();RenderScsTool();
            var ticker=new DispatcherTimer{Interval=TimeSpan.FromSeconds(3)};ticker.Tick+=(_,_)=>ShowProgress();ticker.Start();
            try {
                var logs=new System.Collections.Concurrent.ConcurrentQueue<string>();
                int code=await scs.RunAsync(action,game.AppId,line=>{logs.Enqueue(line);var parsed=ScsKillerBridge.ParseProgress(line);bool marker=line.Contains("ARC_CACHE_DRIVER_LOADED|",StringComparison.Ordinal);DispatcherQueue.TryEnqueue(()=>{Log(line);if(parsed!=null)lastProgress=parsed;if(marker)driverConfirmed=true;if(parsed!=null||marker)ShowProgress();});},scsCancellation.Token,privateWarm);
                if(code!=0)throw new InvalidOperationException(UiLanguage.Format("SCSKillerExitedWithCodeSeeActivityForIts",code));
                if(privateWarm!=null&&!ScsKillerBridge.HasVerifiedPrivateDriverEvidence(logs,privateWarm))throw new InvalidOperationException(UiLanguage.Get("SCSKillerFinishedButDidNotConfirmLoading"));
                if(action=="compile")Log(privateWarm==null?UiLanguage.Get("SCSKillerCompletedWithTheNormalIntel"):UiLanguage.Format("SCSKillerConfirmedThePrivateDriverCopy",SetupPresentation.Limit(privateWarm.CacheMiB)));
                if(cacheBefore!=null&&game.SupportedExecutable is string exe&&action=="compile"){
                    var after=CacheFileMap.Snapshot();
                    // A compile also fills the game's separate D3D11 cache file, so its size can't overrule a link that
                    // exists: the exact link comes from the running game (LinkCacheFileFromGame). It only seeds a first one.
                    if(cacheFiles?.For(exe) is {} existing&&CacheFileMap.CurrentBytes(existing.File) is not null)Log($"Kept this game's linked Intel cache file {existing.File[..8]}…; the running game confirms it.");
                    else if(CacheFileMap.Attribute(cacheBefore,after) is string file&&cacheFiles!=null){var link=cacheFiles.Remember(exe,file,after[file],"SCSKiller compile");Log($"Linked {game.Name} to Intel cache file {file[..8]}… ({Size(link.Bytes)}).");}
                    else Log("Arc Cache couldn't tell which Intel cache file belongs to this game (no single file clearly grew).");
                }
                watch.Stop();
                if(action=="status"){RememberScsStatus(game,logs);scsProgressGameKey=null;}
                else{
                    // The compile changed what status reports (last prepared, cache on disk): read it again, without a second prompt.
                    ScsProgressText.Text=UiLanguage.Get("ReadingTheResult");ScsProgress.IsIndeterminate=true;
                    var statusLogs=new System.Collections.Concurrent.ConcurrentQueue<string>();
                    try{if(await scs.RunAsync("status",game.AppId,statusLogs.Enqueue,scsCancellation.Token)==0)RememberScsStatus(game,statusLogs);}
                    catch(Exception e) when (e is not OperationCanceledException){Log("SCSKiller's result could not be read: "+e.Message);}
                }
                Show(ScsPresentation.Progress(action!="compile",lastProgress,watch.Elapsed,CacheNow(),Confirmed(),done:true));
                FooterStatus.Text=UiLanguage.Get("Complete")+label.TrimEnd('…');
            }catch(OperationCanceledException){watch.Stop();Show(ScsPresentation.Progress(action!="compile",lastProgress,watch.Elapsed,CacheNow(),null,stopped:true));throw;}
            catch{scsProgressGameKey=null;throw;}
            finally{ticker.Stop();ScsCancelButton.Visibility=Visibility.Collapsed;scsCancellation.Dispose();scsCancellation=null;RenderScsTool();}
        }catch(Exception e){
            bool stopped=e is OperationCanceledException;diagnostics?.Write("action-error",new{Action=label,Error=e.ToString()});
            Log(stopped?UiLanguage.Get("SCSKillerStoppedTheShadersCompiledSoFar"):"Stopped: "+e.Message);FooterStatus.Text=stopped?UiLanguage.Get("SCSKillerStopped"):UiLanguage.Get("SCSKillerStoppedSeeActivity");
            if(!closeAfterScs){GlobalNotice.Severity=stopped?InfoBarSeverity.Informational:InfoBarSeverity.Warning;GlobalNotice.Title=stopped?UiLanguage.Get("ShaderPreparationStopped"):UiLanguage.Get("ShaderPreparationCouldNotFinish");GlobalNotice.Message=stopped?UiLanguage.Get("TheShadersCompiledSoFarStayInTheCache"):PlainLanguage.Error(e.Message);GlobalNotice.IsOpen=true;}
        }finally{
            scsRunning=false;
            if(!closing&&!closeAfterScs){footerStatusTimer.Start();UpdateButtons();if(LibraryPanel?.Visibility==Visibility.Visible)RenderMyGames();}
        }
    }
}
