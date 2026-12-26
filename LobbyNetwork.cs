using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Automation;

namespace Next {
internal sealed class PeerReading {
    public int ms {get;set;}
    public int jitter_us {get;set;}
    public int sent {get;set;}
    public int received {get;set;}
    public string route {get;set;}
    internal string Stamp=>ms+"/"+jitter_us+"/"+sent+"/"+received+"/"+route;
    internal bool Valid=>ms>=1&&ms<=2000&&jitter_us>=0&&sent>=7&&sent<=512&&received>=7&&received<=sent&&(route=="direct"||route=="relay");
    internal double Loss=>100.0*(sent-received)/sent;
    internal int Grade=>!Valid?0:ms>140||jitter_us>30000||Loss>=10?1:ms>80||jitter_us>12000||Loss>0?2:3;
    internal string Describe(bool details){
        bool ru=Lang.Code=="ru";
        if(!Valid)return ru?"Нет замера с соперником":"No peer measurement";
        string label=Grade==3?(ru?"Хорошая связь":"Good connection"):Grade==2?(ru?"Возможны задержки":"Possible lag"):(ru?"Нестабильная связь":"Unstable connection");
        string path=route=="direct"?"P2P":"Relay";
        return label+"  ·  "+path+"\n"+(ru?"Джиттер ":"Jitter ")+(jitter_us/1000.0).ToString("0.0")+Lang.Get(" мс")+
            (ru?"   ·   Потери ":"   ·   Loss ")+Loss.ToString("0.#")+" %"+
            (details?"\n"+(ru?"Получено ответов ":"Probe replies ")+received+" / "+sent:"");
    }
}
internal sealed class ServiceCheck {
    public long? master {get;set;}
    public long? nat {get;set;}
    public long? relay {get;set;}
    internal static ServiceCheck Run(){
        string root=UpdateInstall.SystemDir(UpdateInstall.InstallRoot);
        var cfg=new ProcessStartInfo(Path.Combine(root,"sf3-net.exe"),"diagnostics"){
            WorkingDirectory=root,UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true
        };
        try{
            using(var process=Process.Start(cfg)){
                if(process==null)return null;
                if(!process.WaitForExit(8500)){process.Kill();return null;}
                if(process.ExitCode!=0)return null;
                return new JavaScriptSerializer{MaxJsonLength=512}.Deserialize<ServiceCheck>(process.StandardOutput.ReadToEnd());
            }
        }catch(Exception e)when(e is InvalidOperationException||e is System.ComponentModel.Win32Exception||
            e is IOException||e is ArgumentException||e is UnauthorizedAccessException){return null;}
    }
}

internal sealed partial class Shell {
    FrameworkElement BuildNetworkDiagnostics(){
        bool ru=Lang.Code=="ru";
        var body=new StackPanel{Margin=new Thickness(0,12,0,10)};
        var header=new DockPanel{LastChildFill=true};
        var test=new Button{Content=ru?"Проверить сеть":"Check network",MinWidth=146,Height=34,Padding=new Thickness(12,0,12,0),IsEnabled=!Preview};
        AutomationProperties.SetAutomationId(test,"CheckNetwork");
        DockPanel.SetDock(test,Dock.Right);
        header.Children.Add(test);
        var label=new TextBlock{Text=ru?"Диагностика сети":"Network diagnostics",FontWeight=FontWeights.SemiBold,FontSize=16,VerticalAlignment=VerticalAlignment.Center};
        label.SetResourceReference(TextBlock.ForegroundProperty,"PaletteHeading");
        header.Children.Add(label);
        body.Children.Add(header);
        var result=new TextBlock{Text=ru?"Проверка HTTPS без входа в аккаунт":"HTTPS checks without account login",
            FontSize=14,Margin=new Thickness(0,10,0,3),TextWrapping=TextWrapping.Wrap};
        result.SetResourceReference(TextBlock.ForegroundProperty,"PaletteText");
        AutomationProperties.SetAutomationId(result,"ServiceHealth");
        body.Children.Add(result);
        var tip=new TextBlock{FontSize=12,TextWrapping=TextWrapping.Wrap,Text=ru?
            "Время ответа служб включает TLS. Пинг, джиттер и доля пропущенных ответов измеряются между игроками перед матчем. Подробности доступны при наведении на игрока.":
            "Service times include TLS. Hover over a player to see peer ping, jitter and missed probe replies. The ranked queue measures the connection before each match."};
        tip.SetResourceReference(TextBlock.ForegroundProperty,"PaletteMuted");
        body.Children.Add(tip);
        string Time(long? ms)=>ms>0?ms+Lang.Get(" мс"):(ru?"нет ответа":"no reply");
        test.Click+=async(s,e)=>{
            if(!test.IsEnabled)return;
            test.IsEnabled=false;
            result.Text=ru?"Проверяем службы…":"Checking services…";
            try{
                var service=await Task.Run(ServiceCheck.Run);
                if(closing)return;
                result.Text=service==null?(ru?"Не удалось запустить проверку":"Network check unavailable"):
                    (ru?"Мастер  ":"Master  ")+Time(service.master)+"     ·     NAT  "+Time(service.nat)+"     ·     Relay  "+Time(service.relay);
            }finally{test.IsEnabled=true;}
        };
        return body;
    }

    string localLink="";
    long nextLinkCheck;

    static string LinkName(PresenceRow row){
        return row.link=="cable"?Lang.Get("Кабель"):row.link=="wifi"?"Wi-Fi":Lang.Get("Тип подключения неизвестен");
    }
    static string PingText(PresenceRow row){
        return row.lobbyMs>=1&&row.lobbyMs<=2000?row.lobbyMs+" "+Lang.Get("мс"):"—";
    }
    static string ConnectionSummary(PresenceRow row,bool self){
        return LinkName(row)+(self?"":"   ·   "+Lang.Get("Пинг между вами")+"   "+PingText(row))
            +(!self&&row.quality?.Valid==true?"\n"+row.quality.Describe(true):"")
            +(ValidAccountId(row.accountId)?"\nID  "+row.accountId:"");
    }
    static double NaturalWidth(FrameworkElement element){
        element.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
        return Math.Ceiling(element.DesiredSize.Width);
    }

    FrameworkElement PresenceMark(string status){
        if(status=="playing")return new System.Windows.Shapes.Path{
            Data=(Geometry)Q<Grid>("CanvasRoot").FindResource("Ph_gamepad"),Stretch=Stretch.Uniform,
            Fill=BrushOf(Primer.MenuActive),Width=15,Height=13,VerticalAlignment=VerticalAlignment.Center};
        if(status=="watching")return new System.Windows.Shapes.Path{
            Data=Geometry.Parse("M1,7 Q8,-2 15,7 Q8,16 1,7 Z M10,7 A2,2 0 1 1 6,7 A2,2 0 1 1 10,7"),
            Stroke=BrushOf(Primer.Blue),StrokeThickness=1.3,Width=16,Height=14,VerticalAlignment=VerticalAlignment.Center};
        return new System.Windows.Shapes.Ellipse{Width=7,Height=7,VerticalAlignment=VerticalAlignment.Center,
            Fill=BrushOf(status=="online"?"#7EE787":status=="busy"?Primer.Subtle:Primer.Blue)};
    }

    static int RosterStrength(PresenceRow row,bool self){
        int ms=row.lobbyMs.GetValueOrDefault();
        if(self||ms<1||ms>2000)return 0;
        int bars=ms<=60?4:ms<=100?3:ms<=150?2:1;
        if(row.quality?.Valid==true)bars=Math.Min(bars,row.quality.Grade==3?4:row.quality.Grade);
        return bars;
    }

    // One glyph per player. Only the color of the Ethernet jack varies.
    static Geometry SignalPart(string path){
        var part=Geometry.Parse(path);part.Freeze();return part;
    }
    static readonly Geometry[] WirelessLevels={
        SignalPart("M9,12 L9,12.4"), SignalPart("M6.5,9 Q9,6.8 11.5,9"),
        SignalPart("M4,6.6 Q9,2.4 14,6.6"), SignalPart("M1.5,4.2 Q9,-2 16.5,4.2")
    };
    static readonly Geometry CableJack=SignalPart("M1,2 H15 V10 H11 V12 H5 V10 H1 Z M5,2 V5 M8,2 V5 M11,2 V5");
    Grid RosterSignal(string link,int strength,Brush ink){
        bool bars=rosterBars||(link!="wifi"&&link!="cable");
        if(bars&&strength==0)return null;
        var icon=new Grid{Width=bars?12:link=="cable"?16:18,Height=bars?11:14,
            Margin=new Thickness(9,0,0,0),VerticalAlignment=VerticalAlignment.Center};
        void Stroke(Geometry part,Brush brush,double weight){
            icon.Children.Add(new System.Windows.Shapes.Path{
                Data=part,Stroke=brush,StrokeThickness=weight,StrokeLineJoin=PenLineJoin.Round,
                StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round});
        }
        if(bars){
            var dim=BrushOf(Primer.Subtle);
            for(int i=0;i<4;i++)icon.Children.Add(new Border{
                Width=2,Height=2+i*3,HorizontalAlignment=HorizontalAlignment.Left,
                VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(3*i,0,0,0),
                Background=i<strength?ink:dim});
        }else if(link=="cable"){
            Stroke(CableJack,ink,1.3);
        }else{
            var dim=BrushOf(Primer.Subtle);
            for(int i=0;i<WirelessLevels.Length;i++)
                Stroke(WirelessLevels[i],strength==0||i<strength?ink:dim,i==0?2.45:1.55);
        }
        return icon;
    }

    // Shared by the profile and both rosters. A spectator account
    // ("viewer") is distinct from someone currently watching a live game.
    DockPanel PresenceLine(PresenceRow row,bool self,string label,bool profile=false){
        var line=new DockPanel{LastChildFill=false,Margin=new Thickness(0,1,0,0)};
        AutomationProperties.SetName(line,label+", "+ConnectionSummary(row,self));
        AutomationProperties.SetAutomationId(line,profile?"ProfilePresence":"Link-"+row.id);
        var mark=PresenceMark(row.status);
        mark.Margin=new Thickness(0,0,5,0);
        line.Children.Add(mark);
        var state=new TextBlock{Text=label,FontSize=profile?14:12,VerticalAlignment=VerticalAlignment.Center,
            Foreground=BrushOf(row.status=="playing"?Primer.MenuActive:row.status=="watching"?Primer.Blue:Primer.Muted),
            TextTrimming=TextTrimming.CharacterEllipsis};
        line.Children.Add(state);
        int strength=RosterStrength(row,self);
        var ink=BrushOf(strength==0?Primer.Muted:strength>=3?"#7EE787":strength==2?"#EAC54F":"#FF8981");
        var icon=RosterSignal(row.link,strength,ink);
        if(icon!=null)line.Children.Add(icon);
        if(strength>0)line.Children.Add(new TextBlock{Text=PingText(row),FontSize=profile?14:12,
            VerticalAlignment=VerticalAlignment.Center,Foreground=ink,Margin=new Thickness(5,0,0,0)});

        // Profile headers size to content. A SizeChanged width cap there
        // would shrink on every measurement until the entire label vanished.
        if(profile)return line;
        // Long localized status text gives way to the indicator and the entire RTT.
        double reserved=NaturalWidth(line)-NaturalWidth(state)+2;
        line.SizeChanged+=(sender,e)=>state.MaxWidth=Math.Max(0,e.NewSize.Width-reserved);
        return line;
    }
}
}
