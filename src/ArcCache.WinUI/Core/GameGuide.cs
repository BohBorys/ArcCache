namespace ArcCache.Core;
public sealed record GameGuide(string Title,string Body,string Action,string Button){
 public static GameGuide From(GameSetupState? state,bool detected,bool routing,bool compatible,bool trialAvailable){
  if(state?.FolderExists==true&&!state.Configured)return new(UiLanguage.Get("ThisSetupNeedsAttention"),UiLanguage.Get("OpenRecoveryDetailsAndImportTheSaved"),"Recover",UiLanguage.Get("OpenRecoveryDetails"));
  if(state?.Configured==true&&!compatible)return new(UiLanguage.Get("UpdateThisGamesSetup"),UiLanguage.Get("ThisGameHasOlderGraphicsFilesChooseUse"),"Restore",UiLanguage.Get("UseDefaultSettingsDetail"));
  if(!compatible&&!trialAvailable)return new(UiLanguage.Get("CheckGraphicsSupportFirst"),UiLanguage.Get("OpenGraphicsAndCheckYourIntelDriverIfA"),"Graphics",UiLanguage.Get("OpenGraphics"));
  if(!routing)return new(UiLanguage.Get("AllowGameSpecificGraphicsFiles"),UiLanguage.Get("OpenGraphicsToAllowThisOneTimeWindows"),"Graphics",UiLanguage.Get("OpenGraphics"));
  if(!detected)return new(UiLanguage.Get("StartTheGame2"),UiLanguage.Get("IfTheGameOffersDirectX12ChooseItLeaveThe"),"Launch",UiLanguage.Get("StartThroughYourLauncher"));
  if(state?.Configured!=true)return new(UiLanguage.Get("SetUpThisGame"),UiLanguage.Get("CloseTheGameFirstArcCacheWillMakeA"),"Prepare",UiLanguage.Get("SetUpThisGame"));
  if(state.Receipt!.MiB==512&&state.Receipt.Status!="original-control-loading-verified")return new(UiLanguage.Get("CheckTheGameSetup"),UiLanguage.Get("StartTheGameInDirectX12AndLeaveArcCache"),"Launch",UiLanguage.Get("StartGameAndCheckCopy"));
  if(state.Receipt.MiB==512)return new(UiLanguage.Get("ChooseACacheSize"),UiLanguage.Get("TheGameLoadedItsCopyCloseTheGameChooseA"),"Apply",UiLanguage.Get("ApplyCacheSize"));
  return new(state.Receipt.Trial?UiLanguage.Get("YourGameIsSetUpReadyToTry"):UiLanguage.Get("YourGameIsSetUpReadyToPlay"),UiLanguage.Get("StartInDirectX12ThroughYourLauncherUse"),"Launch",UiLanguage.Get("PlayThroughYourLauncher"));
 }
}
