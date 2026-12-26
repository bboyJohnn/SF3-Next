using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Next {
internal sealed partial class Shell {
    // All images and localized names are embedded. The signed lobby preferences
    // contain just the user's selected two-letter code, never a location lookup.
    static class Countries {
        internal static readonly Dictionary<string,string> Names=new Dictionary<string,string>(StringComparer.Ordinal);
        static readonly Dictionary<string,string> Icons=new Dictionary<string,string>(StringComparer.Ordinal);
        static readonly Dictionary<string,BitmapImage> LoadedFlags=new Dictionary<string,BitmapImage>();
        internal static string Caption,Hidden;
        static Countries(){Reload();}
        internal static void Reload(){
            using(var file=typeof(Countries).Assembly.GetManifestResourceStream("countries.tsv"))
            using(var reader=new StreamReader(file,Encoding.UTF8)){
                var keys=reader.ReadLine().Split('\t');
                int column=Array.IndexOf(keys,Lang.Code);
                if(column<2)throw new InvalidDataException("Country language");
                Caption=reader.ReadLine().Split('\t')[column];
                Hidden=reader.ReadLine().Split('\t')[column];
                string line;
                while((line=reader.ReadLine())!=null){
                    var data=line.Split('\t');
                    if(data.Length!=keys.Length||data[0].Length!=2)throw new InvalidDataException("Country data");
                    Names[data[0]]=data[column];if(!Icons.ContainsKey(data[0]))Icons.Add(data[0],data[1]);
                }
            }
        }
        internal static bool Valid(string code)=>code!=null&&Names.ContainsKey(code);
        internal static BitmapImage Load(string code){
            if(!LoadedFlags.TryGetValue(code,out var source)){
                using(var input=new MemoryStream(Convert.FromBase64String(Icons[code]))){
                    source=new BitmapImage();
                    source.BeginInit();source.CacheOption=BitmapCacheOption.OnLoad;
                    source.StreamSource=input;source.EndInit();source.Freeze();
                }
                LoadedFlags.Add(code,source);
            }
            return source;
        }
    }
    string profileCountry="";
    ComboBox countryChoice;
    static Image CountryFlag(string code,int width=19){
        if(!Countries.Valid(code))return null;
        var image=new Image{Source=Countries.Load(code),Width=width,Height=width*.75,Stretch=Stretch.Uniform,
            VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,6,0),ToolTip=Countries.Names[code]};
        AutomationProperties.SetName(image,Countries.Names[code]);
        RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
        return image;
    }
    static void AddFlag(Panel parent,string code){
        var icon=CountryFlag(code);
        if(icon!=null)parent.Children.Add(icon);
    }
    void AddCountryPicker(DockPanel parent){
        var box=new StackPanel{Width=280,Margin=new Thickness(18,0,0,0),VerticalAlignment=VerticalAlignment.Center};
        DockPanel.SetDock(box,Dock.Right);
        box.Children.Add(ProfileText(Countries.Caption,14,ProfileDim,true));
        countryChoice=new ComboBox{Style=(Style)XamlReader.Parse(PracticePanel.ChoiceTemplate),
            Height=41,FontSize=15,Margin=new Thickness(0,6,0,0),MaxDropDownHeight=282,
            SelectedValuePath="Tag",IsTextSearchEnabled=true};
        AutomationProperties.SetAutomationId(countryChoice,"ProfileCountry");
        AutomationProperties.SetName(countryChoice,Countries.Caption);
        countryChoice.Items.Add(new ComboBoxItem{Content=Countries.Hidden,Tag=""});
        foreach(var pair in Countries.Names.OrderBy(p=>p.Value,StringComparer.CurrentCultureIgnoreCase)){
            var line=new DockPanel();
            AddFlag(line,pair.Key);
            line.Children.Add(new TextBlock{Text=pair.Value,VerticalAlignment=VerticalAlignment.Center,MaxWidth=203,
                TextTrimming=TextTrimming.CharacterEllipsis});
            var option=new ComboBoxItem{Content=line,Tag=pair.Key,ToolTip=pair.Value};
            TextSearch.SetText(option,pair.Value);
            AutomationProperties.SetName(option,pair.Value);
            countryChoice.Items.Add(option);
        }
        countryChoice.SelectedValue=profileCountry;
        if(countryChoice.SelectedIndex<0)countryChoice.SelectedIndex=0;
        box.Children.Add(countryChoice);
        parent.Children.Add(box);
    }
}
}
