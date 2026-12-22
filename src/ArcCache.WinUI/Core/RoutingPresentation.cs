namespace ArcCache.Core;
public static class RoutingPresentation {
    public static string Status(bool enabled,bool restartRequired)=>restartRequired
        ? UiLanguage.Get("RestartWindowsToFinishApplyingThis")
        : enabled ? UiLanguage.Get("OnArcCacheCanUseSeparateGraphicsFilesFor")
        : UiLanguage.Get("OffTurnThisOnBeforeSettingUpAGame");
}
