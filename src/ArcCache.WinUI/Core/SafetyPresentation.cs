using System.Text.Json;
namespace ArcCache.Core;
public sealed record SafetyPresentation(string Title,string Message,bool Warn) {
    public static bool RequiresPerGameAcknowledgement(JsonElement assessment,string source,int mib,bool trialMode,bool assessmentAvailable=true) =>
        trialMode || !assessmentAvailable || assessment.ValueKind!=JsonValueKind.Object || !assessment.GetProperty("Allowed").GetBoolean() ||
        ((source is "HoYoPlay" or "Kuro") && mib>512);
    public static SafetyPresentation From(JsonElement assessment,string source) {
        if(source is "HoYoPlay" or "Kuro")return new(UiLanguage.Get("LikelyKernelAntiCheat"),UiLanguage.Format("GamesMayUseKernelAntiCheatAModifiedIntel",source),true);
        return From(assessment);
    }
    public static SafetyPresentation From(JsonElement assessment) {
        if(assessment.GetProperty("Allowed").GetBoolean())return new("","",false);
        string reason=assessment.GetProperty("Message").GetString()??"";
        bool antiCheat=assessment.GetProperty("Marker").ValueKind==JsonValueKind.String||reason.Contains("Valve Anti-Cheat",StringComparison.OrdinalIgnoreCase);
        bool multiplayer=(assessment.GetProperty("Multiplayer").GetString()??"").Contains("multiplayer/co-op",StringComparison.OrdinalIgnoreCase);
        return antiCheat
            ? new(UiLanguage.Get("ThisGameUsesAntiCheat"),UiLanguage.Get("AModifiedDriverMayStopTheGameFrom"),true)
            : multiplayer
                ? new(UiLanguage.Get("OnlineOrCoOpPlayMayBeAffected"),UiLanguage.Get("AModifiedDriverMayStopTheGameFrom2"),true)
                : new(UiLanguage.Get("GameSafetyIsUnknown"),UiLanguage.Get("ArcCacheCouldNotConfirmWhetherThisGame"),true);
    }
}
