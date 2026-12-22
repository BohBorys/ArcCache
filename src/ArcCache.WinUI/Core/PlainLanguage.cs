namespace ArcCache.Core;
public static class PlainLanguage {
    public static string Progress(string message) {
        if(message.StartsWith("Checking the source",StringComparison.OrdinalIgnoreCase))return UiLanguage.Get("CheckingTheSelectedIntelGraphicsFiles");
        if(message.StartsWith("Saving backup",StringComparison.OrdinalIgnoreCase))return UiLanguage.Get("SavingASafeBackup");
        if(message.StartsWith("Copying ",StringComparison.OrdinalIgnoreCase))return UiLanguage.Get("MakingASeparateTestCopy");
        if(message.StartsWith("Test files and backup checked",StringComparison.OrdinalIgnoreCase))return UiLanguage.Get("TestCopyIsReady");
        if(message.StartsWith("Starting the separate graphics check",StringComparison.OrdinalIgnoreCase))return UiLanguage.Get("StartingTheGraphicsTest");
        if(message.StartsWith("Waiting for the graphics check",StringComparison.OrdinalIgnoreCase))return UiLanguage.Get("RunningTheGraphicsTest");
        if(message.StartsWith("Graphics result saved",StringComparison.OrdinalIgnoreCase))return UiLanguage.Get("GraphicsTestFinishedRealGameCacheUseIs");
        return UiLanguage.Get("Working");
    }
    public static string Error(string message) {
        if(message.Contains("administrator",StringComparison.OrdinalIgnoreCase))return message.Contains("normally",StringComparison.OrdinalIgnoreCase)||message.Contains("without",StringComparison.OrdinalIgnoreCase)?UiLanguage.Get("OpenArcCacheNormallyForThisCheck"):UiLanguage.Get("ForThisWindowsSettingOnlyCloseArcCache");
        if(message.Contains("Enable game-specific settings",StringComparison.OrdinalIgnoreCase))return UiLanguage.Get("OpenGraphicsAllowGameSpecificGraphics");
        if(message.Contains("not enough free",StringComparison.OrdinalIgnoreCase)||message.Contains("free disk space",StringComparison.OrdinalIgnoreCase))return UiLanguage.Get("ThereIsNotEnoughFreeDiskSpaceForThisStep");
        if(message.Contains("Close ",StringComparison.OrdinalIgnoreCase))return UiLanguage.Get("CloseTheGameThenTryThisStepAgain");
        if(message.Contains("risk acknowledgment",StringComparison.OrdinalIgnoreCase)||message.Contains("confirmation",StringComparison.OrdinalIgnoreCase))return UiLanguage.Get("ReadTheWarningAndConfirmBeforeContinuing");
        if(message.Contains("hash",StringComparison.OrdinalIgnoreCase)||message.Contains("cohort",StringComparison.OrdinalIgnoreCase)||message.Contains("receipt",StringComparison.OrdinalIgnoreCase)||message.Contains("ACL",StringComparison.OrdinalIgnoreCase))return UiLanguage.Get("SomeSetupFilesOrTheirSavedRecordCouldNot");
        if(message.Contains("restart",StringComparison.OrdinalIgnoreCase)||message.Contains("Reboot",StringComparison.OrdinalIgnoreCase))return UiLanguage.Get("RestartWindowsBeforeTryingThisStepAgain");
        if(message.Contains("not supported",StringComparison.OrdinalIgnoreCase)||message.Contains("Unknown",StringComparison.OrdinalIgnoreCase)||message.Contains("Unsupported",StringComparison.OrdinalIgnoreCase)||message.Contains("Unqualified",StringComparison.OrdinalIgnoreCase))return UiLanguage.Get("ThisDriverOrGameVersionIsNotSupportedYet");
        return UiLanguage.Get("ThisStepCouldNotBeCompletedNoFurther");
    }
    public static string GameCheck(string report,string executable) {
        if(report.Contains("not running",StringComparison.OrdinalIgnoreCase))return UiLanguage.Get("StartThisGameThenChooseCheckGameSetup");
        if(report.Contains(executable+".local\\",StringComparison.OrdinalIgnoreCase))return UiLanguage.Get("TheGameLoadedItsOwnGraphicsFilesCache");
        if(report.Contains("Disk SHA-256",StringComparison.OrdinalIgnoreCase))return UiLanguage.Get("TheGameLoadedGraphicsFilesOutsideItsArc");
        return UiLanguage.Get("ArcCacheCouldNotConfirmWhichDriverThe");
    }
}
