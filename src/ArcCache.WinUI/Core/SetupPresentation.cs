namespace ArcCache.Core;

// Disk installation and runtime observation are independent states.
public sealed record SetupPresentation(string Installed, string Title, string Next, bool WaitingForControl) {
    public static string Limit(int mib) => mib >= 1024 ? UiLanguage.Format("SizeGb", mib / 1024) : UiLanguage.Format("SizeMb", mib);
    public static SetupPresentation From(GameSetupState? state, bool detected,bool routingReady=true,bool driverCompatible=true) {
        if(state?.CompatibilityRepairRequired==true)
            return new(UiLanguage.Format("SetSetupNeedsUpdating",Limit(state.Receipt!.MiB)), UiLanguage.Get("SetUpThisGameAgain"), UiLanguage.Get("CloseTheGameChooseUseDefaultSettingsThen"), false);
        if (state?.Error != null || state?.FolderExists == true && !state.Configured)
            return new(UiLanguage.Get("SetupNeedsAttention"), UiLanguage.Get("FixThisSetup"), UiLanguage.Get("OpenFixASetupOrViewDetailsBelowUseThe"), false);
        if (state?.Configured == true && state.Receipt is { } receipt) {
            string installed = UiLanguage.Format("SetSetupFilesChecked",Limit(receipt.MiB));
            if(!driverCompatible)return new(UiLanguage.Format("SavedGraphicsDriverNeedsChecking",Limit(receipt.MiB)),UiLanguage.Get("CheckYourUpdatedGraphicsDriver"),UiLanguage.Get("ChooseCheckSupportOnTheGraphicsPageOrUse"),false);
            if(!routingReady)return new(UiLanguage.Format("SavedWindowsSettingIsOff",Limit(receipt.MiB)),UiLanguage.Get("EnableGameSpecificSettings"),UiLanguage.Get("OpenGraphicsAndChooseAllowGameSpecific"),false);
            if (!detected) return new(installed, UiLanguage.Get("GameUpdateNeedsAttention"), UiLanguage.Get("UseDefaultSettingsThenStartTheUpdated"), false);
            bool control = receipt.MiB == 512 && receipt.Status != "original-control-loading-verified";
            if (control) return new(installed, UiLanguage.Get("CheckTheGameSetup"), UiLanguage.Get("StartTheGameInDirectX12AndKeepArcCache"), true);
            if (receipt.MiB == 512) return new(installed, UiLanguage.Get("ApplyYourCacheSize"), UiLanguage.Get("TheFirstSetupLoadedSuccessfullyCloseThe"), false);
            if(receipt.MiB>=8192)return new(installed,UiLanguage.Get("ReadyToTryThisSetting"),UiLanguage.Get("StartTheGameInDirectX12VeryLargeCaches"),false);
            if(receipt.Trial)return new(installed,UiLanguage.Get("ReadyToTryThisGame"),UiLanguage.Get("StartTheGameInDirectX12ThroughItsUsual"),false);
            return new(installed, UiLanguage.Get("ReadyToPlay2"), UiLanguage.Get("StartTheGameInDirectX12ThroughItsUsual2"), false);
        }
        return detected
            ? new(UiLanguage.Get("DefaultSettingsNotSetUp"), UiLanguage.Get("SetUpThisGame"), UiLanguage.Get("ArcCacheFirstMakesASeparateCopyOfThe"), false)
            : new(UiLanguage.Get("DefaultSettingsNotSetUp"), UiLanguage.Get("StartThisGame"), UiLanguage.Get("IfTheGameOffersADirectX12OptionChooseIt"), false);
    }
}
