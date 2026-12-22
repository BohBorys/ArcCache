using ArcCache.Core;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;

namespace ArcCache;

[MarkupExtensionReturnType(ReturnType=typeof(string))]
public sealed class LocExtension : MarkupExtension {
    public string Key {get;set;}="";
    protected override object ProvideValue()=>UiLanguage.Get(Key);
}

public partial class MainWindow {
    void ConfigureLanguage(){
        var catalog=UiLanguage.Catalog;
        LanguageChoice.ItemsSource=catalog.Packs;
        LanguageChoice.SelectedItem=catalog.Active;
        LanguageChoice.SelectionChanged+=LanguageChanged;
    }
    void LanguageChanged(object sender,SelectionChangedEventArgs args){
        var catalog=UiLanguage.Catalog;
        if(LanguageChoice.SelectedItem is not LanguagePack pack||pack==catalog.Saved)return;
        bool ok=catalog.Save(pack);
        if(!ok)LanguageChoice.SelectedItem=catalog.Saved;
        LanguageNote.Text=UiLanguage.Get(ok?"Restart":"SaveError");
        LanguageNote.Visibility=ok&&pack==catalog.Active?Visibility.Collapsed:Visibility.Visible;
    }
}