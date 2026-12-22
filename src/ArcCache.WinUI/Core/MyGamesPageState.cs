namespace ArcCache.Core;

public enum MyGamesLoadResult { Unknown, Checking, DriverCopyLoaded, NormalDriverLoaded, Failed }
public enum MyGamesAction { None, AddGame, ChooseGame, ChooseAnotherGame, OpenGraphics, OpenGameFolder, UpdateRecorder, LaunchForDiscovery, SetUp, Launch, LaunchAgain, ApplySize, RestoreGame, ReviewSetup, ReviewSavedSetup }

public sealed record LocalModBlocker(string Path, bool IsDirectory = false, string? ProductName = null, string? FileDescription = null, string? CompanyName = null) {
    public string DisplayName { get { string value=string.Join(" · ",new[]{ProductName,FileDescription,CompanyName}.Where(s=>!string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.OrdinalIgnoreCase));return value.Length>0?value:IsDirectory?"an existing .local folder":"an existing mod"; } }
}

public sealed record MyGamesPageInputs(
    bool GraphicsReady = true,
    bool HasGames = true,
    bool HasSelection = true,
    bool GameInstalled = true,
    bool ProfileFound = true,
    bool Dx12Unavailable = false,
    bool SetupExists = false,
    bool SetupValid = true,
    bool SetupRunning = false,
    bool ControlVerified = false,
    bool SizeApplyRunning = false,
    bool AppliedDefault = true,
    bool ChosenDefault = true,
    MyGamesLoadResult LoadResult = MyGamesLoadResult.Unknown,
    string LaunchLabel = "Launch through Steam",
    string CacheSize = "1 GB",
    string AvailableSizes = "Default, 1 GB",
    bool AppliedChoiceMatches = true,
    bool TrialNeedsRetest = false,
    string? DiscoveryMessage = null,
    bool SizeVerified = false,
    LocalModBlocker? ModBlocker = null,
    bool RecorderUpdate = false,
    bool RequiresTrialProfile = false,
    bool TrialProfileFound = true,
    AntiCheatSighting? AntiCheatSeen = null,
    AntiCheatHint? AntiCheatFiles = null,
    DateTime? AntiCheatOverride = null);

public sealed record MyGamesPageState(
    string Key, string HeaderStatus, string ListBadge, bool ShowGameFlow, bool ShowEmptyLibrary,
    bool ShowNoSelection, bool ShowGraphicsGate, string Step1Result, string Step1Body, bool Step1Complete,
    string Step2Result, string Step2Body, bool Step2Complete, string Step3Result, string Step3Body,
    bool Step3Complete, int ExpandedStep, bool ShowSizeChoices, bool ShowSizeApply, bool ShowSetupAction,
    bool ShowStep2Launch, bool ShowStep3Launch, bool ShowProgress, bool ShowStop, string ProgressText,
    string AccentButton, MyGamesAction AccentAction, string? Warning);

public static class MyGamesPageStates {
    public static MyGamesLoadResult EffectiveLoadResult(MyGamesLoadResult liveResult, bool configured, int? receiptMiB, string? receiptStatus) {
        if (liveResult != MyGamesLoadResult.Unknown || !configured || receiptMiB is null) return liveResult;
        bool verified = receiptMiB.Value <= 512
            ? receiptStatus == "original-control-loading-verified"
            : receiptStatus == "size-loading-verified";
        return verified ? MyGamesLoadResult.DriverCopyLoaded : liveResult;
    }

    static MyGamesPageState Make(MyGamesPageInputs i, string key, string header, string badge,
        bool flow, bool empty, bool noSelection, bool gate,
        string s1, string b1, bool c1, string s2, string b2, bool c2, string s3, string b3, bool c3,
        int expanded, bool sizes, bool setup, bool launch2, bool launch3, bool progress, bool stop,
        string progressText, MyGamesAction action, string? warning = null) =>
        new(key, header, badge, flow, empty, noSelection, gate, s1, b1, c1, s2, b2, c2, s3, b3, c3,
            expanded, sizes, action == MyGamesAction.ApplySize, setup, launch2, launch3, progress, stop,
            progressText, Button(i, action), action, warning);

    static string Button(MyGamesPageInputs i, MyGamesAction action) => action switch {
        MyGamesAction.AddGame => UiLanguage.Get("AddAGame"),
        MyGamesAction.ChooseGame => UiLanguage.Get("ChooseAGame"),
        MyGamesAction.ChooseAnotherGame => UiLanguage.Get("ChooseAnotherGame"),
        MyGamesAction.OpenGraphics => UiLanguage.Get("OpenGraphics"),
        MyGamesAction.LaunchForDiscovery or MyGamesAction.Launch => i.LaunchLabel,
        MyGamesAction.LaunchAgain => UiLanguage.Get("LaunchAgain"),
        MyGamesAction.SetUp => UiLanguage.Get("SetUpThisGame"),
        MyGamesAction.ApplySize => UiLanguage.Get("Apply") + i.CacheSize,
        MyGamesAction.RestoreGame => UiLanguage.Get("UseDefaultSettingsDetail"),
        MyGamesAction.ReviewSetup => UiLanguage.Get("ReviewSetup"),
        MyGamesAction.ReviewSavedSetup => UiLanguage.Get("ReviewSavedSetup"),
        MyGamesAction.OpenGameFolder => UiLanguage.Get("OpenGameFolder"),
        MyGamesAction.UpdateRecorder => UiLanguage.Get("SetUpRecorder"),
        _ => string.Empty
    };

    public static MyGamesPageState Resolve(MyGamesPageInputs i) {
        if (!i.HasGames)
            return Make(i,"empty-library",UiLanguage.Get("NoGamesYet"),"",false,true,false,false,"","",false,"","",false,"","",false,0,false,false,false,false,false,false,"",MyGamesAction.AddGame);
        if (!i.HasSelection)
            return Make(i,"no-selection",UiLanguage.Get("ChooseAGame"),"",false,false,true,false,"","",false,"","",false,"","",false,0,false,false,false,false,false,false,"",MyGamesAction.None);
        if (!i.GameInstalled)
            return Make(i,"game-uninstalled",UiLanguage.Get("GameNotFound"),UiLanguage.Get("NotInstalled"),false,false,false,false,"","",false,"","",false,"","",false,0,false,false,false,false,false,false,"",MyGamesAction.ReviewSavedSetup,UiLanguage.Get("TheGameIsNoLongerInstalledItsSaved"));
        // Recorder state table: incompatible installed recorder + local adaptation available -> Blocked / Set up recorder.
        // The next action uses the selected recorder; it never substitutes unpublished bundled functionality.
        if (i.ModBlocker is { } old && i.RecorderUpdate)
            return Make(i,"blocked-by-old-recorder",UiLanguage.Get("RecorderNeedsSetup"),UiLanguage.Get("Blocked"),false,false,false,false,"","",false,"","",false,"","",false,0,false,false,false,false,false,false,"",MyGamesAction.UpdateRecorder,$"Found {old.DisplayName}. This version can't run beside a driver copy without a local adapter. Set up the recorder from your selected SCSKiller.\nFile: {old.Path}");
        if (i.ModBlocker is { } blocker)
            return Make(i,"blocked-by-another-mod",UiLanguage.Get("BlockedByAnotherMod"),UiLanguage.Get("Blocked"),false,false,false,false,"","",false,"","",false,"","",false,0,false,false,false,false,false,false,"",MyGamesAction.OpenGameFolder,$"Found {blocker.DisplayName}. A mod such as OptiScaler or ReShade also hooks into DirectX, and combining both can crash the game.\nFile: {blocker.Path}\nRemove or disable the mod, then check again.");
        // An anti-cheat that runs next to the game sees the changed driver file, whatever mode the game is in.
        // The user can still choose to go ahead (AntiCheatOverride) after a full warning; then the normal flow continues.
        if (i.AntiCheatSeen is null && i.AntiCheatFiles is { AlwaysOn: true } files && i.AntiCheatOverride is null)
            return Make(i,"anticheat-files",UiLanguage.Get("ThisGameUsesAnAntiCheat"),"Anti-cheat",false,false,false,false,"","",false,"","",false,"","",false,0,false,false,false,false,false,false,"",i.SetupExists?MyGamesAction.RestoreGame:MyGamesAction.None,
                $"{files.Name} runs whenever this game starts. It would see the changed Intel driver file, even in single-player, and could block the game or get your account banned. Arc Cache doesn't set this game up unless you accept that risk.");
        if (i.AntiCheatSeen is { } seen && i.AntiCheatOverride is null)
            return i.SetupExists
                ? Make(i,"anticheat-with-copy",UiLanguage.Get("AntiCheatRanWithTheDriverCopy"),"Anti-cheat",false,false,false,false,"","",false,"","",false,"","",false,0,false,false,false,false,false,false,"",MyGamesAction.RestoreGame,
                    $"{seen.Name} was running while this game ran with its driver copy ({seen.When}). The anti-cheat can see the changed Intel driver file and may block the game or flag your account. Choose Use default settings. Set it up again only if the game can start without {seen.Name}.")
                : Make(i,"anticheat-running",UiLanguage.Get("AntiCheatRunsWithThisGame"),"Anti-cheat",false,false,false,false,"","",false,"","",false,"","",false,0,false,false,false,false,false,false,"",MyGamesAction.None,
                    $"{seen.Name} was running while this game ran ({seen.When}). It would see the changed driver file, even in single-player, and could block the game or flag your account, so Arc Cache doesn't set this game up.\nIf the game can start without it (like Halo MCC's \"anti-cheat disabled\" mode), start it that way and leave it running for 30 seconds; Arc Cache checks automatically. If another game with anti-cheat was open at the same time, close that one first.");
        if (i.SetupExists && !i.ProfileFound)
            return Make(i,"setup-needs-attention",UiLanguage.Get("SetupNeedsAttention"),UiLanguage.Get("NeedsAttention"),false,false,false,false,"","",false,"","",false,"","",false,0,false,false,false,false,false,false,"",MyGamesAction.RestoreGame,
                "This game's saved driver copy doesn't match the current game files (for example after a game update). Use default settings first, then start the game once so Arc Cache can find it again.");
        if (i.Dx12Unavailable)
            return Make(i,"dx12-unavailable",UiLanguage.Get("Directx12Unavailable"),UiLanguage.Get("NoDirectx12"),false,false,false,false,"","",false,"","",false,"","",false,0,false,false,false,false,false,false,"",MyGamesAction.None,UiLanguage.Get("ThisGameDoesNotProvideAUsableDirectx"));
        if (i.SetupExists && !i.SetupValid)
            return Make(i,"problem-recovery",UiLanguage.Get("NeedsAttention"),UiLanguage.Get("NeedsAttention"),false,false,false,false,"","",false,"","",false,"","",false,0,false,false,false,false,false,false,"",MyGamesAction.ReviewSetup,UiLanguage.Get("TheSavedSetupRecordDoesNotMatchThe"));
        if (i.SetupExists && i.TrialNeedsRetest)
            return Make(i,"size-retest-required",UiLanguage.Get("RetestThisSize"),UiLanguage.Get("RetestNeeded"),false,false,false,false,"","",false,"","",false,"","",false,0,false,false,false,false,false,false,"",MyGamesAction.OpenGraphics,UiLanguage.Get("TheSaved")+i.CacheSize+" test is from an older app version. Run a new Graphics test for this size, or use default settings under Advanced.");
        if (!i.GraphicsReady)
            return Make(i,"graphics-not-ready",UiLanguage.Get("FinishGraphicsSetupFirst"),"",false,false,false,true,"","",false,"","",false,"","",false,0,false,false,false,false,false,false,"",MyGamesAction.OpenGraphics);
        if (i.SetupRunning)
            return Make(i,"setup-running",UiLanguage.Get("SettingUp"),"",true,false,false,false,UiLanguage.Get("SettingUpDetail"),UiLanguage.Get("CreatingTheUnchangedDefaultSizeDriverCopy"),false,UiLanguage.Get("WaitingForStep1"),"",false,UiLanguage.Get("WaitingForStep2"),"",false,1,false,false,false,false,true,false,UiLanguage.Get("Step1Of3CreatingTheDefaultDriver"),MyGamesAction.None);
        if (i.RequiresTrialProfile && !i.TrialProfileFound && !i.SetupExists)
            return Make(i,"trial-profile-not-found",UiLanguage.Get("GameCheckNeeded"),"",true,false,false,false,UiLanguage.Get("GameCheckNeeded"),UiLanguage.Get("StartTheGameOnceInDirectx12With"),false,UiLanguage.Get("WaitingForStep1"),"",false,UiLanguage.Get("WaitingForStep2"),"",false,1,false,false,false,false,false,false,"",MyGamesAction.LaunchForDiscovery);
        if (!i.ProfileFound && !i.SetupExists)
            return Make(i,"profile-not-found",UiLanguage.Get("GameNotDetectedYet"),"",true,false,false,false,UiLanguage.Get("GameNotDetectedYet"),UiLanguage.Get("StartTheGameOnceInDirectx12So"),false,UiLanguage.Get("WaitingForStep1"),"",false,UiLanguage.Get("WaitingForStep2"),"",false,1,false,false,false,false,false,false,"",MyGamesAction.LaunchForDiscovery);
        if (!i.SetupExists)
            return Make(i,"not-set-up",UiLanguage.Get("NotSetUp"),"",true,false,false,false,UiLanguage.Get("ReadyToSetUp"),UiLanguage.Get("ThisCreatesAnUnchangedDefaultSizeDriverCopy"),false,UiLanguage.Get("WaitingForStep1"),"",false,UiLanguage.Get("WaitingForStep2"),"",false,1,false,false,true,false,false,false,"",MyGamesAction.SetUp);

        if (!i.ControlVerified && i.AppliedDefault) {
            if (i.LoadResult == MyGamesLoadResult.Checking)
                return Make(i,"first-check-running",UiLanguage.Get("SetUpCheckingLaunch"),UiLanguage.Get("SetUp"),true,false,false,false,UiLanguage.Get("DefaultDriverCopyCreated"),"",true,UiLanguage.Get("CheckingWhatLoaded"),UiLanguage.Get("KeepTheGameOpenWhileArcCacheChecks"),false,UiLanguage.Get("WaitingForStep2"),"",false,2,false,false,false,false,true,true,UiLanguage.Get("Step2Of3CheckingTheLoadedDriver"),MyGamesAction.None);
            if (i.LoadResult == MyGamesLoadResult.NormalDriverLoaded)
                return NormalDriver(i, true);
            if (i.LoadResult == MyGamesLoadResult.Failed)
                return Make(i,"problem-check-failed",UiLanguage.Get("NeedsAttention"),UiLanguage.Get("NeedsAttention"),true,false,false,false,UiLanguage.Get("DefaultDriverCopyCreated"),"",true,UiLanguage.Get("CheckCouldNotFinish"),UiLanguage.Get("CloseTheGameAndTryTheCheckAgain"),false,UiLanguage.Get("WaitingForStep2"),"",false,2,false,false,false,false,false,false,"",MyGamesAction.LaunchAgain,UiLanguage.Get("ArcCacheCouldNotConfirmWhichDriverLoaded"));
            return Make(i,"first-launch-waiting",UiLanguage.Get("SetUpLaunchToCheck"),UiLanguage.Get("SetUp"),true,false,false,false,UiLanguage.Get("DefaultDriverCopyCreated"),"",true,UiLanguage.Get("LaunchAndCheck"),UiLanguage.Get("StartInDirectx12ArcCacheChecksThe"),false,UiLanguage.Get("WaitingForStep2"),"",false,2,false,false,false,true,false,false,"",MyGamesAction.Launch);
        }
        if (i.SizeApplyRunning)
            return Make(i,"size-apply-running",UiLanguage.Get("ApplyingCacheSize"),UiLanguage.Get("SetUp"),true,false,false,false,UiLanguage.Get("DefaultDriverCopyCreated"),"",true,UiLanguage.Get("FirstLaunchChecked"),"",true,UiLanguage.Get("Applying") + i.CacheSize + "…","",false,3,false,false,false,true,false,true,UiLanguage.Get("Step3Of3Applying") + i.CacheSize,MyGamesAction.None);
        if (i.AppliedDefault) {
            if (i.LoadResult == MyGamesLoadResult.NormalDriverLoaded) return NormalDriver(i, false);
            if (i.LoadResult == MyGamesLoadResult.Checking)
                return Make(i,"first-check-running",UiLanguage.Get("SetUpCheckingLaunch"),UiLanguage.Get("SetUp"),true,false,false,false,UiLanguage.Get("DefaultDriverCopyCreated"),"",true,UiLanguage.Get("CheckingWhatLoaded"),UiLanguage.Get("KeepTheGameOpenWhileArcCacheChecks"),false,UiLanguage.Get("WaitingForStep2"),"",false,2,false,false,false,false,true,true,UiLanguage.Get("Step2Of3CheckingTheLoadedDriver"),MyGamesAction.None);
            if (i.LoadResult == MyGamesLoadResult.Failed)
                return Make(i,"problem-check-failed",UiLanguage.Get("NeedsAttention"),UiLanguage.Get("NeedsAttention"),true,false,false,false,UiLanguage.Get("DefaultDriverCopyCreated"),"",true,UiLanguage.Get("CheckCouldNotFinish"),UiLanguage.Get("CloseTheGameAndTryTheCheckAgain"),false,UiLanguage.Get("WaitingForStep2"),"",false,2,false,false,false,false,false,false,"",MyGamesAction.LaunchAgain,UiLanguage.Get("ArcCacheCouldNotConfirmWhichDriverLoaded"));
            if (i.ChosenDefault && i.LoadResult == MyGamesLoadResult.DriverCopyLoaded)
                return Make(i,"default-verified",UiLanguage.Get("ReadyToPlayDefault"),"Ready",true,false,false,false,UiLanguage.Get("DefaultDriverCopyCreated"),"",true,UiLanguage.Get("DriverCopyLoaded"),UiLanguage.Get("ArcCacheSawThisGameSPrivateDriver"),true,UiLanguage.Get("DefaultCacheSize"),UiLanguage.Get("TheUnchangedDefaultSizeCopyIsReadyFor"),true,3,true,false,false,false,false,false,"",MyGamesAction.Launch);
            if (!i.ChosenDefault)
                return Make(i,"size-apply-pending",UiLanguage.Get("SetUpChooseACacheSize"),UiLanguage.Get("SetUp"),true,false,false,false,UiLanguage.Get("DefaultDriverCopyCreated"),"",true,UiLanguage.Get("DriverCopyLoaded"),"",true,UiLanguage.Get("ChooseACacheSize"),UiLanguage.Get("OnlySizesSupportedByThisDriverAreShown"),false,3,true,false,false,false,false,false,"",MyGamesAction.ApplySize);
            return Make(i,"default-verified",UiLanguage.Get("ReadyToPlayDefault"),"Ready",true,false,false,false,UiLanguage.Get("DefaultDriverCopyCreated"),"",true,UiLanguage.Get("DriverCopyLoaded"),"",true,UiLanguage.Get("DefaultCacheSize"),UiLanguage.Get("TheUnchangedDefaultSizeCopyIsReadyFor"),true,3,true,false,false,false,false,false,"",MyGamesAction.Launch);
        }
        if (!i.AppliedChoiceMatches)
            return Make(i,i.AppliedDefault?"size-apply-pending":"size-change-pending",UiLanguage.Get("SetUpChooseACacheSize"),UiLanguage.Get("SetUp"),true,false,false,false,UiLanguage.Get("DefaultDriverCopyCreated"),"",true,UiLanguage.Get("FirstLaunchChecked"),"",true,UiLanguage.Get("ChooseACacheSize"),UiLanguage.Get("OnlySizesSupportedByThisDriverAreShown"),false,3,true,false,false,false,false,false,"",MyGamesAction.ApplySize);
        if (i.LoadResult == MyGamesLoadResult.NormalDriverLoaded) return NormalDriver(i, false);
        if (i.LoadResult == MyGamesLoadResult.Checking)
            return Make(i,"size-check-running",UiLanguage.Get("CheckingCacheSize"),UiLanguage.Get("SetUp"),true,false,false,false,UiLanguage.Get("DefaultDriverCopyCreated"),"",true,UiLanguage.Get("FirstLaunchChecked"),"",true,UiLanguage.Get("CheckingWhatLoaded"),UiLanguage.Get("KeepTheGameOpenWhileArcCacheChecksDetail"),false,3,true,false,false,false,true,true,UiLanguage.Get("Step3Of3CheckingTheLoadedDriver"),MyGamesAction.None);
        if (i.LoadResult == MyGamesLoadResult.Failed)
            return Make(i,"problem-check-failed",UiLanguage.Get("NeedsAttention"),UiLanguage.Get("NeedsAttention"),true,false,false,false,UiLanguage.Get("DefaultDriverCopyCreated"),"",true,UiLanguage.Get("FirstLaunchChecked"),"",true,UiLanguage.Get("CheckCouldNotFinish"),UiLanguage.Get("CloseTheGameAndLaunchAgainToCheck"),false,3,true,false,false,false,false,false,"",MyGamesAction.LaunchAgain,UiLanguage.Get("ArcCacheCouldNotConfirmWhichDriverLoaded"));
        if (i.LoadResult == MyGamesLoadResult.DriverCopyLoaded)
            return Make(i,i.SizeVerified?"size-verified-after-close":"size-verified",UiLanguage.Get("ReadyToPlay") + i.CacheSize,"Ready",true,false,false,false,UiLanguage.Get("DefaultDriverCopyCreated"),"",true,UiLanguage.Get("FirstLaunchChecked"),"",true,i.CacheSize + " driver copy loaded",UiLanguage.Get("ArcCacheSawThisGameSPrivateDriver"),true,3,true,false,false,false,false,false,"",MyGamesAction.Launch);
        return Make(i,"size-launch-waiting",i.CacheSize + " set · launch to check",UiLanguage.Get("SetUp"),true,false,false,false,UiLanguage.Get("DefaultDriverCopyCreated"),"",true,UiLanguage.Get("FirstLaunchChecked"),"",true,UiLanguage.Get("LaunchOnceMoreToConfirm"),UiLanguage.Get("StartInDirectx12SoArcCacheCan"),false,3,true,false,false,true,false,false,"",MyGamesAction.Launch);
    }

    // A size can only change while the game is closed (MatchedSet.Change checks this).
    // While it runs, hide the size picker and Apply instead of offering a change that must fail.
    public static MyGamesPageState WhileGameRunning(MyGamesPageState s) =>
        !s.ShowSizeChoices && s.AccentAction != MyGamesAction.ApplySize ? s :
        s with { ShowSizeChoices = false, ShowSizeApply = false, ShowStep3Launch = false, AccentAction = MyGamesAction.None, AccentButton = string.Empty,
                 Warning = UiLanguage.Get("TheGameIsRunningCloseItToChange") };

    static MyGamesPageState NormalDriver(MyGamesPageInputs i, bool firstCheck) => Make(i,firstCheck?"problem-normal-driver":"problem-size-normal-driver",UiLanguage.Get("NeedsAttention"),UiLanguage.Get("NeedsAttention"),true,false,false,false,
        UiLanguage.Get("DefaultDriverCopyCreated"),"",true,firstCheck?"! Normal driver loaded":UiLanguage.Get("FirstLaunchChecked"),firstCheck?UiLanguage.Get("TheGameUsedTheNormalIntelDriverNot"):"",!firstCheck,
        firstCheck?UiLanguage.Get("WaitingForStep2"):"! Normal driver loaded",firstCheck?"":UiLanguage.Get("TheGameUsedTheNormalDriverInsteadOf"),false,
        firstCheck?2:3,false,false,false,false,false,false,"",MyGamesAction.LaunchAgain,UiLanguage.Get("MakeSureTheGameStartsInDirectx12"));

    public static IReadOnlyList<(string Key,string Name,MyGamesPageInputs Input,MyGamesAction Accent)> StateTable { get; } = [
        ("empty-library","empty library",new(HasGames:false,HasSelection:false),MyGamesAction.AddGame),
        ("no-selection","no game selected",new(HasSelection:false),MyGamesAction.None),
        ("graphics-not-ready","Graphics setup not ready",new(GraphicsReady:false),MyGamesAction.OpenGraphics),
        ("profile-not-found","game profile not found",new(ProfileFound:false),MyGamesAction.LaunchForDiscovery),
        ("trial-profile-not-found","game not observed with the tested driver copy",new(RequiresTrialProfile:true,TrialProfileFound:false,ProfileFound:true),MyGamesAction.LaunchForDiscovery),
        ("blocked-by-another-mod","blocked by local d3d12.dll",new(ModBlocker:new LocalModBlocker(@"D:\SteamLibrary\steamapps\common\Palworld\Pal\Binaries\Win64\d3d12.dll",ProductName:"OptiScaler",FileDescription:"OptiScaler DirectX proxy",CompanyName:"OptiScaler")),MyGamesAction.OpenGameFolder),
        ("anticheat-running","anti-cheat seen running before setup",new(AntiCheatSeen:new("Easy Anti-Cheat",new DateTime(2026,10,17,9,50,0,DateTimeKind.Utc),false)),MyGamesAction.None),
        ("anticheat-files","always-on anti-cheat files found",new(AntiCheatFiles:new(AntiCheatLevel.AlwaysOn,"Riot Vanguard")),MyGamesAction.None),
        ("anticheat-with-copy","anti-cheat seen running with the driver copy",new(SetupExists:true,ControlVerified:true,AntiCheatSeen:new("BattlEye",new DateTime(2026,10,17,9,50,0,DateTimeKind.Utc),true)),MyGamesAction.RestoreGame),
        ("dx12-unavailable","DirectX 12 unavailable",new(Dx12Unavailable:true),MyGamesAction.None),
        ("not-set-up","not set up",new(),MyGamesAction.SetUp),
        ("setup-running","setup running",new(SetupRunning:true),MyGamesAction.None),
        ("first-launch-waiting","first launch waiting",new(SetupExists:true,ControlVerified:false,AppliedDefault:true),MyGamesAction.Launch),
        ("first-check-running","first launch check running",new(SetupExists:true,ControlVerified:false,AppliedDefault:true,LoadResult:MyGamesLoadResult.Checking),MyGamesAction.None),
        ("problem-normal-driver","normal driver loaded",new(SetupExists:true,ControlVerified:false,AppliedDefault:true,LoadResult:MyGamesLoadResult.NormalDriverLoaded),MyGamesAction.LaunchAgain),
        ("default-verified","Default size verified",new(SetupExists:true,ControlVerified:true,AppliedDefault:true,ChosenDefault:true,LoadResult:MyGamesLoadResult.DriverCopyLoaded,CacheSize:"Default"),MyGamesAction.Launch),
        ("size-apply-pending","selected size ready to apply",new(SetupExists:true,ControlVerified:true,AppliedDefault:true,ChosenDefault:false,CacheSize:"1 GB",AppliedChoiceMatches:false),MyGamesAction.ApplySize),
        ("size-change-pending","change from the currently applied size",new(SetupExists:true,ControlVerified:true,AppliedDefault:false,ChosenDefault:false,AppliedChoiceMatches:false,CacheSize:"2 GB",AvailableSizes:"Default, 1 GB, 2 GB"),MyGamesAction.ApplySize),
        ("size-apply-running","size apply running",new(SetupExists:true,ControlVerified:true,AppliedDefault:false,ChosenDefault:false,SizeApplyRunning:true,CacheSize:"1 GB"),MyGamesAction.None),
        ("size-launch-waiting","selected size waiting for launch",new(SetupExists:true,ControlVerified:true,AppliedDefault:false,ChosenDefault:false,CacheSize:"1 GB"),MyGamesAction.Launch),
        ("size-check-running","selected size check running",new(SetupExists:true,ControlVerified:true,AppliedDefault:false,ChosenDefault:false,LoadResult:MyGamesLoadResult.Checking,CacheSize:"1 GB"),MyGamesAction.None),
        ("size-verified","selected size verified",new(SetupExists:true,ControlVerified:true,AppliedDefault:false,ChosenDefault:false,LoadResult:MyGamesLoadResult.DriverCopyLoaded,CacheSize:"1 GB"),MyGamesAction.Launch),
        ("size-verified-after-close","verified size remains ready after game closes or app restarts",new(SetupExists:true,ControlVerified:true,AppliedDefault:false,ChosenDefault:false,SizeVerified:true,LoadResult:MyGamesLoadResult.DriverCopyLoaded,CacheSize:"16 GB"),MyGamesAction.Launch),
        ("problem-size-normal-driver","normal driver loaded after size change",new(SetupExists:true,ControlVerified:true,AppliedDefault:false,ChosenDefault:false,LoadResult:MyGamesLoadResult.NormalDriverLoaded,CacheSize:"1 GB"),MyGamesAction.LaunchAgain),
        ("problem-recovery","setup needs recovery",new(SetupExists:true,SetupValid:false),MyGamesAction.ReviewSetup),
        ("setup-needs-attention","saved setup but game profile no longer matches (Ready or Not)",new(ProfileFound:false,SetupExists:true,SetupValid:true,ControlVerified:true,AppliedDefault:false,ChosenDefault:false,CacheSize:"16 GB",AvailableSizes:"Default, 1 GB, 2 GB, 4 GB, 8 GB, 16 GB",DiscoveryMessage:"Game executable changed. Return its private set to stock before setting this game up again."),MyGamesAction.RestoreGame),
        ("size-retest-required","older large-size test needs rechecking while Graphics is pending",new(GraphicsReady:false,SetupExists:true,TrialNeedsRetest:true,CacheSize:"16 GB"),MyGamesAction.OpenGraphics),
        ("game-uninstalled","game uninstalled",new(GameInstalled:false,SetupExists:true),MyGamesAction.ReviewSavedSetup)
    ];
}
