using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Media;

namespace Next {
internal sealed partial class Shell {
    // All color choices are local to the launcher. No image, ROM palette,
    // emulator setting or player data is used to calculate them.
    static class Palette {
        internal sealed class Set {
            public readonly string Id,Name;
            public readonly Color Base,Surface,Action,Accent,Highlight;
            public Set(string id,string name,string colors){
                Id=id;Name=name;
                string[] c=colors.Split(' ');
                Base=Parse(c[0]);Surface=Parse(c[1]);Action=Parse(c[2]);
                Accent=Parse(c[3]);Highlight=Parse(c[4]);
            }
        }
        internal static readonly Set[] All={
            new Set("github","GitHub Dark","0D1117 161B22 79C0FF EAC54F F78166"),
            new Set("ggpo","GGPO","190F28 261437 50C2F6 66D9FF C397FF"),
            new Set("violet","Violet","160F26 251A39 BD9CFF D5B8FF AFCCFF"),
            new Set("legacy","Legacy","1A0E1A 32182B FF76AF 3DF3D6 FF83B3"),
            new Set("forest","Forest","0B1815 132A22 65DEA1 B4ED7A 69E2CB"),
            new Set("sunset","Sunset","201226 382036 FF9876 FFCE72 FF80AB"),
            new Set("neon","Neon","090B18 151632 37F1DF FC84EA 45F6DF"),
            new Set("crimson","Crimson","1C0C12 321720 FF717C FFADB1 FF947B"),
            new Set("synthwave","Synthwave","140D30 291349 FB83DF 6DE5FF F688FB"),
            new Set("tokyo","Tokyo","141725 20243A 82ACFF B9A0FF 77DEDB"),
            new Set("topaz","Topaz","1B160D 2E2619 F5B956 FFE290 F6BF7B"),
            new Set("carbon","Carbon","101112 202123 BCC6D1 FFB574 D3D9E1"),
            new Set("classic","Classic","111D32 1C2C47 8DBBFF FFE176 7CDCEA"),
            new Set("arcade","Arcade","11112A 201E40 FFD655 FF797B 8DDFFF"),
            new Set("ocean","Ocean","071923 0E2A3D 47CDF3 79F2E3 80BEFF"),
            new Set("sakura","Sakura","210F20 391E30 FFA8CA FFCEDF D3AAF3"),
            new Set("mono","Mono","0F0F0F 202020 CDCDCD FFFFFF C0C0C0"),
            new Set("ice","Ice","0E1B29 1C3042 B3E8FF D8FDFF 93CDFF"),
            new Set("blossom","Cherry Blossom","22151F 3A202B F8ABAB FFD0A0 FF9DCA")
        };
        // Keys also cover brushes created by code after the window opens.
        static readonly Dictionary<string,string> Roles=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){
            {"0D1117","Canvas"},
            {"161B22","Surface"},
            {"1B2028","Panel"},
            {"21262D","Control"},
            {"2A313B","Raised"},
            {"3D4652","Border"},
            {"596474","Subtle"},
            {"E6EDF3","Text"},
            {"B2BDCD","Muted"},
            {"79C0FF","Blue"},
            {"F0F6FC","Heading"},
            {"F78166","Line"},
            {"EAC54F","Menu"},
            {"30363D","Hover"},
            {"262F39","Track"},
            {"303842","Selected"},
            {"48515E","Outline"},
            {"0B1018","Chat"},
            {"080612","Dim"},
            {"050912","Shade"},
            {"090514","Modal"},
            {"718198","Disabled"},
            {"A1B2C7","Soft"},
        };
        static readonly Dictionary<string,SolidColorBrush> Live=new Dictionary<string,SolidColorBrush>(StringComparer.OrdinalIgnoreCase);
        static ResourceDictionary styles;
        internal static int Current {get; private set;}
        static Color Parse(string rgb)=>(Color)ColorConverter.ConvertFromString("#"+rgb);
        internal static Color Mix(Color a,Color b,double t)=>Color.FromRgb(
            (byte)Math.Round(a.R+(b.R-a.R)*t),(byte)Math.Round(a.G+(b.G-a.G)*t),(byte)Math.Round(a.B+(b.B-a.B)*t));
        static Color Tone(string role,string rgb){
            var p=All[Current];
            if(Current==0)return Parse(rgb);
            switch(role){
                case "Canvas":case "Dim":case "Modal":case "Shade":case "Chat":return p.Base;
                case "Surface":return p.Surface;
                case "Panel":return Mix(p.Surface,Colors.White,.027);
                case "Control":return Mix(p.Surface,Colors.White,.052);
                case "Track":return Mix(p.Surface,Colors.White,.07);
                case "Raised":return Mix(p.Surface,Colors.White,.09);
                case "Hover":case "Selected":return Mix(p.Surface,p.Action,.19);
                case "Border":return Mix(p.Surface,Colors.White,.195);
                case "Outline":return Mix(p.Surface,Colors.White,.27);
                case "Subtle":return Mix(p.Surface,Colors.White,.34);
                case "Text":return Mix(p.Surface,Colors.White,.93);
                case "Muted":return Mix(p.Surface,Colors.White,.74);
                case "Disabled":return Mix(p.Surface,Colors.White,.55);
                case "Soft":return Mix(p.Surface,Colors.White,.68);
                case "Blue":return p.Action;
                case "Menu":return p.Accent;
                case "Line":return p.Highlight;
                default:return Mix(p.Surface,Colors.White,.98);
            }
        }
        static Color WithAlpha(Color c,string alpha){
            if(alpha.Length==2)c.A=Convert.ToByte(alpha,16);
            return c;
        }
        internal static Brush Paint(string value){
            if(Live.TryGetValue(value,out var paint))return paint;
            if(value.Length==7||value.Length==9){
                string rgb=value.Substring(value.Length-6);
                if(Roles.TryGetValue(rgb,out var role)){
                    var b=new SolidColorBrush(WithAlpha(Tone(role,rgb),value.Substring(1,value.Length-7)));
                    Live.Add(value,b);return b;
                }
            }
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
        }
        internal static void Apply(Shell window,int index){
            Current=index;
            var dict=new ResourceDictionary();
            foreach(var pair in Roles){
                var tone=Tone(pair.Value,pair.Key);
                string key="Palette"+pair.Value;
                void Add(string opacity,bool color){
                    Color c=WithAlpha(tone,opacity);
                    if(color)dict[key+"Color"+opacity]=c;
                    else{
                        var b=new SolidColorBrush(c);b.Freeze();
                        dict[key+opacity]=b;
                    }
                }
                Add("",false);
                switch(pair.Value){
                    case "Canvas":foreach(var a in new[]{"","30","74","F0"})Add(a,true);break;
                    case "Control":Add("",true);foreach(var a in new[]{"F0","F4","FF"})Add(a,false);break;
                    case "Panel":foreach(var a in new[]{"12","18","DB","FF"})Add(a,true);Add("EE",false);Add("F2",false);break;
                    case "Surface":Add("",true);Add("FF",true);foreach(var a in new[]{"CD","D8","EB","F5"})Add(a,false);break;
                    case "Chat":Add("53",false);break;
                    case "Dim":Add("B9",false);break;
                    case "Shade":Add("BD",false);break;
                    case "Modal":Add("C0",false);break;
                }
            }
            var merged=window.Resources.MergedDictionaries;
            if(styles==null||!merged.Contains(styles))merged.Add(dict);else merged[merged.IndexOf(styles)]=dict;
            styles=dict;
            foreach(var pair in Live){
                string rgb=pair.Key.Substring(pair.Key.Length-6);
                if(!pair.Value.IsFrozen)pair.Value.Color=WithAlpha(Tone(Roles[rgb],rgb),pair.Key.Substring(1,pair.Key.Length-7));
            }
        }
        internal static int Read(string path){
            try{
                var f=new FileInfo(path);
                if(f.Exists&&f.Length<=32&&(f.Attributes&FileAttributes.ReparsePoint)==0){
                    string key=File.ReadAllText(path).Trim();
                    return Math.Max(0,Array.FindIndex(All,p=>p.Id==key));
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}
            return 0;
        }
        internal static void Write(string path,int i){
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            if(File.Exists(path)&&(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException();
            File.WriteAllText(path,All[i].Id);
        }
    }

    static string PaletteFile=>Path.Combine(Session.Local,"client","palette.txt");
    readonly List<Button> colors=new List<Button>();
    void ColorChoices(){
        var row=Q<System.Windows.Controls.Primitives.UniformGrid>("Colors");
        for(int i=0;i<Palette.All.Length;i++){
            int id=i;
            var p=Palette.All[i];
            var swatch=new LinearGradientBrush{StartPoint=new Point(.05,1),EndPoint=new Point(.95,0)};
            swatch.GradientStops.Add(new GradientStop(p.Surface,0));
            swatch.GradientStops.Add(new GradientStop(p.Surface,.42));
            swatch.GradientStops.Add(new GradientStop(p.Action,.42));
            swatch.GradientStops.Add(new GradientStop(p.Action,.72));
            swatch.GradientStops.Add(new GradientStop(p.Accent,.72));
            swatch.GradientStops.Add(new GradientStop(p.Accent,1));swatch.Freeze();
            var tile=new Border{Background=swatch,CornerRadius=new CornerRadius(3),Height=24,
                HorizontalAlignment=HorizontalAlignment.Stretch,VerticalAlignment=VerticalAlignment.Center};
            var button=new Button{ToolTip=p.Name,Padding=new Thickness(2),Height=34,Margin=new Thickness(1,0,1,0),
                BorderThickness=new Thickness(2),Content=tile,HorizontalContentAlignment=HorizontalAlignment.Stretch};
            tile.SetBinding(FrameworkElement.WidthProperty,new System.Windows.Data.Binding("ActualWidth"){
                Source=button,Converter=new TileWidth()});
            AutomationProperties.SetAutomationId(button,"Palette_"+p.Id);
            AutomationProperties.SetName(button,p.Name);
            button.Click+=(s,e)=>SelectPalette(id);
            row.Children.Add(button);colors.Add(button);
        }
        UpdateSwatches();
    }
    sealed class TileWidth:System.Windows.Data.IValueConverter {
        public object Convert(object value,Type t,object param,System.Globalization.CultureInfo culture)=>Math.Max(1,(double)value-10);
        public object ConvertBack(object value,Type t,object param,System.Globalization.CultureInfo culture)=>System.Windows.Data.Binding.DoNothing;
    }
    void UpdateSwatches(){
        T("PaletteName").Text=Palette.All[Palette.Current].Name;
        for(int i=0;i<colors.Count;i++)colors[i].BorderBrush=i==Palette.Current?BrushOf(Primer.Heading):Brushes.Transparent;
    }
    void SelectPalette(int id){
        if(Palette.Current==id)return;
        if(Normal)try{Palette.Write(PaletteFile,id);}
        catch(Exception ex) when(ex is IOException||ex is UnauthorizedAccessException){
            T("PaletteName").Text=Lang.Get("Не удалось сохранить настройки. Проверьте права доступа.");return;
        }
        Palette.Apply(this,id);
        if(wallKeys.Count>0&&wallKeys[0]=="gradient"){
            wallImages[0]=PaletteGradient();
            if(WallpaperList.SelectedIndex==0)
                Q<Image>("WallpaperPreview").Source=Q<Image>("Wall").Source=wallImages[0];
        }
        UpdateSwatches();
    }
    ImageSource PaletteGradient(){
        if(Palette.Current==0)return ClientTheme.Wallpaper(0);
        var p=Palette.All[Palette.Current];
        var brush=new LinearGradientBrush{StartPoint=new Point(0,.1),EndPoint=new Point(1,.8)};
        brush.GradientStops.Add(new GradientStop(Palette.Mix(p.Surface,p.Action,.12),0));
        brush.GradientStops.Add(new GradientStop(p.Surface,.51));
        brush.GradientStops.Add(new GradientStop(Palette.Mix(p.Base,p.Highlight,.065),1));
        var image=new DrawingImage(new GeometryDrawing(brush,null,new RectangleGeometry(new Rect(0,0,1600,900))));
        image.Freeze();return image;
    }
    void CheckColors(){
        string file=Path.Combine(PreviewDir,"test-palette-"+Guid.NewGuid().ToString("N")+".txt");
        try{
            for(int i=0;i<Palette.All.Length;i++){
                var target=Palette.All[i];Palette.Write(file,i);
                colors[i].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));ui.UpdateLayout();
                if(Palette.Read(file)!=i||Palette.Current!=i||T("PaletteName").Text!=target.Name||
                    !(Q<Border>("Top").Background is SolidColorBrush canvas)||canvas.Color!=target.Base||
                    !(MenuAccent is SolidColorBrush gold)||gold.Color!=target.Accent||
                    !(B("OpenNotices").Background is SolidColorBrush secondary)||
                    secondary.Color==canvas.Color||colors[i].ActualWidth<20||colors[i].ActualHeight<24)
                    throw new InvalidDataException("Color scheme "+target.Name);
                if(i==1||i==4||i==7||i==14||i==16||i==18){
                    Capture("colors-"+target.Id+"-0929");
                    Press("MainChat");Capture("home-"+target.Id+"-0929");Press("Settings");
                }
            }
            File.WriteAllText(file,"unknown-palette");
            if(Palette.Read(file)!=0)throw new InvalidDataException("Palette fallback");
        }finally{
            SelectPalette(0);if(File.Exists(file))File.Delete(file);
        }
        ui.UpdateLayout();Capture("colors-github-0929");
    }
}
}
