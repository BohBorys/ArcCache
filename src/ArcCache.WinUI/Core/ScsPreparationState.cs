namespace ArcCache.Core;

// One state for preparation's button and adjacent explanation:
// non-Steam / no CLI -> unavailable; busy -> wait;
// Default -> ready; invalid larger copy -> repair;
// valid larger copy without a saved load check -> launch once, no recording required;
// checked copy without CLI handoff -> unsupported; checked supported copy -> ready.
public sealed record ScsPreparationState(bool CanCompile,string Summary,string? BlockReason=null) {
    public static ScsPreparationState From(bool steam,bool hasCli,bool busy,int mib,bool copyValid,bool loadVerified,bool handoffReady,bool toolSupports) {
        if(!steam)return new(false,UiLanguage.Get("SCSKillerIntegrationCurrentlySupports"),UiLanguage.Get("ThisGameLibraryIsNotSupportedBySCSKiller"));
        if(!hasCli)return new(false,UiLanguage.Get("ChooseScskillerExeInSettingsBefore"),UiLanguage.Get("ChooseScskillerExeInSettingsFirst"));
        if(busy)return new(false,UiLanguage.Get("WaitForTheCurrentStepToFinish"),UiLanguage.Get("WaitForTheCurrentStepToFinish"));
        if(mib<=512)return new(true,UiLanguage.Get("PrepareShadersWithTheNormalDriverAnd"));
        if(mib==3072)return new(false,UiLanguage.Get("SCSKillerCantPrepareShadersWithA3GB"),UiLanguage.Get("ShaderPreparationDoesntSupport3GB"));
        if(!copyValid)return new(false,UiLanguage.Get("ThisGamesDriverCopyNeedsAttentionReview"),UiLanguage.Get("ReviewThisGamesDriverCopySetupFirst"));
        if(!loadVerified)return new(false,UiLanguage.Get("1LaunchTheGameWithIts")+SetupPresentation.Limit(mib)+UiLanguage.Get("DriverCopyAndLeaveItAtTheMenuUntilArc"),UiLanguage.Get("LaunchOnceToVerifyTheDriverCopyNo"));
        if(!toolSupports)return new(false,UiLanguage.Get("TheSelectedSCSKillerCannotPrepareShaders"),UiLanguage.Get("ChooseAConnectionThatSupportsDriver"));
        if(!handoffReady)return new(false,UiLanguage.Get("ArcCacheCouldNotVerifyTheDriverCopy2"),UiLanguage.Get("VerifyThisGamesDriverCopyDetailsFirst"));
        return new(true,UiLanguage.Get("ReadyToPrepareShadersWithThisGames")+SetupPresentation.Limit(mib)+UiLanguage.Get("DriverCopyCloseTheGameFirstALocal"));
    }
}
