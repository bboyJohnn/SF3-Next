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
    internal bool Valid=>ms>=1&&ms<=2000&&jitter_us>=0&&sent>=7&&sent<=512&&received>=7&&received<=sent&&route=="relay";
    internal double Loss=>100.0*(sent-received)/sent;
    internal int Grade=>!Valid?0:ms>140||jitter_us>30000||Loss>=10?1:ms>80||jitter_us>12000||Loss>0?2:3;
    // A long but consistent relay detour is not evidence of instability.
    // These are pre-match relay probe replies, not the actual game path.
    internal bool Unstable=>Valid&&(jitter_us>=30000||Loss>=10);
    internal string Warning=>!Unstable?"":"⚠ "+Lang.Get("Нестабильная связь через Relay")+"\n"+
        Lang.Get("Джиттер")+" "+(jitter_us/1000.0).ToString("0.0")+Lang.Get(" мс")+
        "   ·   "+Lang.Get("Потери")+" "+Loss.ToString("0.#")+" %";
    internal string ProbeStats()=>Lang.Get("Джиттер")+" "+(jitter_us/1000.0).ToString("0.0")+Lang.Get(" мс")+
        "   ·   "+Lang.Get("Потери")+" "+Loss.ToString("0.#")+" %\n"+
        Lang.Get("Получено ответов")+" "+received+" / "+sent;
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
            "Время ответа служб включает TLS. Наведите курсор на игрока, чтобы увидеть джиттер и потери.":
            "Service times include TLS. Hover over a player to see jitter and missed probe replies."};
        tip.SetResourceReference(TextBlock.ForegroundProperty,"PaletteMuted");
        body.Children.Add(tip);
        foreach(var text in new[]{Lang.Get("Лобби, просмотр и передача повторов — через Relay. После принятия матча возможно прямое соединение (P2P)."),PingGuide,GeoCredit}){
            var info=new TextBlock{Text=text,FontSize=12,TextWrapping=TextWrapping.Wrap};
            info.SetResourceReference(TextBlock.ForegroundProperty,"PaletteMuted");
            body.Children.Add(info);
        }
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
    const string GeoCredit="IP Geolocation by DB-IP · db-ip.com";
    static string PingGuide=>Lang.Get("~ — оценка по региону или через Relay. В бою пинг может отличаться.");
    static string RegionPingHint=>Lang.Get("~ — оценка по региону. В бою пинг может отличаться.")+"\n"+GeoCredit;
    static string RelayPingHint=>Lang.Get("~ — оценка пинга через Relay. В бою пинг может отличаться.");
    // Ranked ping may be the slower of the two reports. Keep that value even
    // when the detailed local reading is absent, but reject other routes.
    static int RelayMs(int? ms,PeerReading reading)=>
        ms>=1&&ms<=2000&&(reading==null||reading.route=="relay")?ms.Value:0;
    // The master supplies the regional estimate. Never derive it from a profile
    // flag or use it in place of a probe result in gameplay or outgoing messages.
    readonly struct PingEstimate {
        internal readonly int Ms,Relay;
        internal readonly bool Regional;
        internal PingEstimate(int? geoMs,int relayMs){
            Regional=geoMs>=1&&geoMs<=500;
            Relay=relayMs>=1&&relayMs<=2000?relayMs:0;
            Ms=Regional?geoMs.Value:Relay;
        }
        internal string Text=>Ms>0?"~"+Ms+Lang.Get(" мс"):"—";
        internal string Source=>Regional?Lang.Get("Регион"):"Relay";
        internal string Hint=>Regional?RegionPingHint:Ms>0?RelayPingHint:PingGuide;
        internal string Details(PeerReading reading)=>
            (Relay>0?"Relay  ·  "+Relay+Lang.Get(" мс")+"\n":"")+
            (reading?.Valid==true?reading.ProbeStats()+"\n":"")+Hint;
    }
    // One focus target for both the value and the information icon. The client's
    // keyboard and controller navigation activates buttons, not plain text.
    static void SetPingInfo(TextBlock value,PingEstimate ping,PeerReading reading){
        var button=(Button)value.Parent;
        var tip=button.ToolTip as ToolTip;
        if(tip==null){
            tip=new ToolTip{PlacementTarget=button,Placement=System.Windows.Controls.Primitives.PlacementMode.Top,
                Content=new TextBlock{MaxWidth=390,TextWrapping=TextWrapping.Wrap}};
            button.ToolTip=tip;
            AutomationProperties.SetAutomationId(button,button.Name);
            button.Click+=(s,e)=>tip.IsOpen=!tip.IsOpen;
            button.LostKeyboardFocus+=(s,e)=>tip.IsOpen=false;
            button.IsVisibleChanged+=(s,e)=>{if(!button.IsVisible)tip.IsOpen=false;};
        }
        string details=ping.Details(reading);
        ((TextBlock)tip.Content).Text=details;
        AutomationProperties.SetName(button,Lang.Get("Пинг")+" "+value.Text);
        AutomationProperties.SetHelpText(button,details);
    }
    static PingEstimate LobbyPing(PresenceRow row)=>new PingEstimate(row?.geoMs,RelayMs(row?.lobbyMs,row?.quality));
    static PingEstimate OfferPing(MatchOffer duel,PresenceRow peer)=>new PingEstimate(duel.geoMs??peer?.geoMs,
        duel.matched?RelayMs(duel.ping,duel.quality):RelayMs(peer?.lobbyMs,peer?.quality));
    static string PingText(PresenceRow row)=>LobbyPing(row).Text;
    static string ConnectionSummary(PresenceRow row,bool self){
        var ping=LobbyPing(row);
        return LinkName(row)+(self?"":"   ·   "+Lang.Get("Пинг")+"   "+ping.Text)
            +(ValidAccountId(row.accountId)?"\nID  "+row.accountId:"")
            +(!self&&ping.Ms>0?"\n"+ping.Details(row.quality):"");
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
        var ping=LobbyPing(row);
        int ms=ping.Ms;
        if(self||ms==0)return 0;
        int bars=ms<=60?4:ms<=100?3:ms<=150?2:1;
        if(!ping.Regional&&row.quality?.Valid==true)bars=Math.Min(bars,row.quality.Grade==3?4:row.quality.Grade);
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
        var ink=SignalInk(strength);
        var icon=RosterSignal(row.link,strength,ink);
        if(icon!=null)line.Children.Add(icon);
        if(strength>0)line.Children.Add(new TextBlock{Text=PingText(row)+(profile?"  ·  "+LobbyPing(row).Source:""),FontSize=profile?14:12,
            VerticalAlignment=VerticalAlignment.Center,Foreground=ink,Margin=new Thickness(5,0,0,0)});

        // Profile headers size to content. A SizeChanged width cap there
        // would shrink on every measurement until the entire label vanished.
        if(profile){
            if(!self&&row.quality?.Unstable==true){
                var alert=new TextBlock{Text="⚠ Relay",FontSize=12,Foreground=BrushOf("#F3CB62"),
                    VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(7,0,0,0),ToolTip=row.quality.Warning};
                AutomationProperties.SetName(alert,row.quality.Warning);
                line.Children.Add(alert);
            }
            return line;
        }
        // Long localized status text gives way to the indicator and the entire RTT.
        line.SizeChanged+=ResizePresence;
        return line;
    }
    static void ResizePresence(object sender,SizeChangedEventArgs e){
        FitPresence((DockPanel)sender,e.NewSize.Width);
    }
    static void FitPresence(DockPanel line,double width){
        double reserved=2;
        for(int i=0;i<line.Children.Count;i++)
            if(i!=1)reserved+=NaturalWidth((FrameworkElement)line.Children[i]);
        ((TextBlock)line.Children[1]).MaxWidth=Math.Max(0,width-reserved);
    }
    static Brush SignalInk(int strength)=>BrushOf(strength==0?Primer.Muted:strength>=3?"#7EE787":strength==2?"#EAC54F":"#FF8981");
    void RefreshSignal(RosterSlot slot,PresenceRow row,bool me){
        var line=slot.Line;
        int strength=RosterStrength(row,me);
        if(strength==0&&slot.Strength==0)return;
        bool changed=slot.Strength!=strength;
        if(changed){
            var ink=SignalInk(strength);
            if(line.Children.Count>2&&line.Children[2] is Grid)line.Children.RemoveAt(2);
            var icon=RosterSignal(row.link,strength,ink);
            if(icon!=null)line.Children.Insert(2,icon);
            if(strength==0)line.Children.RemoveAt(line.Children.Count-1);
            else if(slot.Strength==0)line.Children.Add(new TextBlock{FontSize=12,Foreground=ink,
                VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(5,0,0,0)});
            else ((TextBlock)line.Children[line.Children.Count-1]).Foreground=ink;
            slot.Strength=strength;
        }
        if(strength>0){
            var text=(TextBlock)line.Children[line.Children.Count-1];
            string value=PingText(row);
            if(text.Text!=value){text.Text=value;changed=true;}
        }
        if(changed&&line.ActualWidth>0)FitPresence(line,line.ActualWidth);
    }
}
}
