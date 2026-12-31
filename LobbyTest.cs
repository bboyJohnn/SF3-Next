using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Next {
internal sealed partial class Shell {
    int hallStep;
    long sentAt;
    bool waitingReturn,renamed,back;
    string TestSuffix=>Path.GetFileName(runDir).Substring("sf3client-".Length,4).ToUpperInvariant();
    bool Heard(string text,int number)=>hall.messages.Any(line=>line.name==TestPlayer(number)&&line.text==text);
    string TestPlayer(int n)=>FourTest?"Игрок_"+n:"Тест_"+n+"_"+TestSuffix;
    void SendSample(string message) {
        Talk.Text=message;Press("Send");sentAt=age.ElapsedMilliseconds;
    }
    string FirstOpponent=>hall?.players?.FirstOrDefault(p=>CanChallenge(p.id))?.id;
    void ChallengeSample(){
        var alias=FirstOpponent;
        if(alias==null)throw new InvalidOperationException("No available opponent");
        InspectPeer(alias);
        if(!card.Challenge.IsEnabled||!card.Challenge.IsVisible)throw new InvalidDataException("challenge not available");
        card.Challenge.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(card!=null)throw new InvalidDataException("profile left open");
    }
    // Only the offline --preview runner enters this fixture. Exercise the real
    // splitter and the same controls that provide profile and challenge actions.
    void CaptureEnglishMatch(){
        if(!Preview||wire!=null||current!=null)throw new InvalidOperationException("offline fixtures only");
        long ts=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        hall=new LobbyState{self="p2",avatarWins=new int[Fighters.Length],messages=new[]{
            new ChatLine{id=1,elo=10500,avatar=3,country="JP",name="CrossCounter",text="Anyone up for a first to three? 👊",ts=ts-80},
            new ChatLine{id=2,elo=1500,avatar=11,country="BR",name="Parry",text="Count me in! 👍",ts=ts}}};
        hall.players=hall.messages.Select((m,i)=>new PresenceRow{
            id="p"+(i+1),name=m.name,avatar=m.avatar,country=m.country,link=i==0?"wifi":"cable",
            lobbyMs=i==0?(int?)48:null,status="online",elo=m.elo.Value}).ToArray();
        connected=true;DrawPlayers();DrawChat();
        T("MainCount").Text=Lang.Get("Предпросмотр  ·  2 игрока");
        T("Presence").Text=Lang.Get("Предпросмотр");
        System.Windows.Input.Keyboard.ClearFocus();ui.UpdateLayout();Capture("home-en");
        PreviewQuality();
    }

    void PreviewQuality(){
        var sample=new MatchHealth{PeakRollback=3,Delay=1};
        foreach(int rtt in new[]{37200,39200,34200,36700})sample.Samples.Observe("direct",rtt);
        for(int frame=60;frame<=60*87;frame+=60){
            sample.Sync.Add(true,frame,5);sample.Sync.Add(false,frame,5);
        }
        lastHealth=sample;healthDismissed=false;ShowHealth();ui.UpdateLayout();
        if(!B("SaveHealth").IsVisible||!T("MatchQuality").Text.Contains("87"))
            throw new InvalidDataException("Match summary");
        Capture("match-quality");
        Press("HealthClose");ui.UpdateLayout();
        if(B("SaveHealth").IsVisible||!T("LastQuality").Text.Contains("87"))
            throw new InvalidDataException("Summary dismissed");
    }

    void CheckSessionStrip(){
        if(!Preview||wire!=null||current!=null||viewSession!=null||offer!=null)
            throw new InvalidOperationException("offline session preview only");
        var saved=hall;
        var title=Title;
        var side=Q<ComboBox>("RosterSide");
        var slider=D("RosterWidth");
        int oldSide=side.SelectedIndex;double oldWidth=slider.Value;
        var a=new PresenceRow{id="a",name="CrossCounter",status="playing",country="BR",avatar=11,elo=5200};
        var b=new PresenceRow{id="b",name="Parry",status="playing",country="JP",avatar=3,elo=7710};
        var viewer=new PresenceRow{id="c",name="Arcade",status="watching",avatar=1,elo=2400};
        var match=new LiveMatch{id="example",left=a.id,right=b.id,table=1,space="",matched=true,live=true,leftWins=1};
        var table=new ArcadeTable{number=1,seats=new[]{new TableMember{id=b.id,name=b.name,side=2},
            new TableMember{id=a.id,name=a.name,side=1}},queue=Array.Empty<TableMember>()};
        var d=new MatchOffer{id="duel",phase="guest",matched=true,joined=true,table=1,peer=a.id,name=a.name,round=2,setLeft=1};
        hall=new LobbyState{self=b.id,players=new[]{a,b,viewer},tables=new[]{table},liveMatches=new[]{match},
            spaces=Array.Empty<Space>(),messages=saved.messages};
        void Require(bool ok,string msg){if(!ok)throw new InvalidDataException("Session strip "+msg);}
        void Verify(string shot,bool watch,string tag){
            ui.UpdateLayout();
            Require(T("SessionTag").Text==tag&&T("SessionTag").IsVisible==(tag.Length>0),"badge "+shot);
            Require(B("Unwatch").IsVisible==watch&&B("Reject").IsVisible!=watch,"controls "+shot);
            Require(!B("Accept").IsVisible&&T("SessionName1").IsVisible&&T("SessionName2").IsVisible,"players "+shot);
            var strip=Q<StackPanel>("SessionStrip");
            foreach(string key in new[]{"OfferTitle","SessionRoom","SessionName1","SessionName2","SessionWins1","SessionWins2","OfferInfo"}){
                var label=T(key);
                if(label.IsVisible)Require(label.TranslatePoint(new Point(label.ActualWidth,0),strip).X<=strip.ActualWidth+1&&
                    label.ActualHeight>=12,"layout "+key+" "+shot);
            }
            Require(strip.ActualHeight<350,"height "+shot);
            Capture("session-"+shot+"-0953");
        }
        try{
            side.SelectedIndex=0;slider.Value=RosterMin;
            DrawPlayers();LayoutUpdate();DrawDuel(d,true,false,"Relay  ·  106 "+Lang.Get("мс"));
            Verify("ranked",false,"FT2");
            Require(T("OfferInfo").Text.Contains("Relay  ·  106 "+Lang.Get("мс"))&&!T("OfferInfo").Text.Contains("~"),"live relay RTT");
            Require(T("SessionName1").Text==a.name&&T("SessionName2").Text.Contains(Lang.Get("(вы)"))&&
                T("SessionWins1").Text=="1"&&T("SessionWins2").Text=="0"&&
                T("OfferTitle").Text==Lang.Get("Рейтинговый бой")&&!T("SessionRoom").IsVisible,"rank and opponent");
            d.setRight=1;d.round=3;d.grace=12;DrawDuel(d,true,false,"Relay");
            Require(T("SessionWins2").Text=="1"&&T("OfferInfo").Text.Contains("12")&&!T("OfferInfo").Text.Contains("Relay"),"recovery");
            d.grace=0;d.setLeft=2;d.setDone=true;d.winner=1;DrawDuel(d,true,false,"Relay");
            Require(T("OfferInfo").Text==SetResult(d),"finished set");
            d.setDone=false;d.matched=match.matched=false;d.phase="host";d.name=b.name;d.peer=b.id;
            hall.self=a.id;match.rightWins=1;DrawPlayers();DrawDuel(d,true,false,"P2P  ·  36 "+Lang.Get("мс"));
            Verify("challenge",false,"");
            Require(T("OfferInfo").Text.Contains("P2P  ·  36 "+Lang.Get("мс"))&&!T("OfferInfo").Text.Contains("~"),"live P2P RTT");
            Require(T("SessionName2").Text==b.name&&T("SessionWins1").Text=="1"&&
                T("OfferTitle").Text==Lang.Get("Прямой вызов"),"direct opponent");
            hall.space=new Space{id="room",name="Tokyo Arcade",members=new[]{"a","b","c"},locked=true,code="PRIVATE"};
            match.space="room";d.table=table.number=match.table=8;
            DrawDuel(d,true,false,"P2P  ·  36 "+Lang.Get("мс"));
            Verify("room",false,Lang.Get("Стол")+" 8");
            Require(T("SessionRoom").Text=="Tokyo Arcade"&&T("OfferTitle").Text==Lang.Get("Бой в лобби"),"room");
            hall.self=viewer.id;DrawPlayers();
            var v=hall.watch=new BroadcastState{stream="preview",table=8,frames=9500,gameNumber=3};
            RenderWatching(v,3500,2,1,0);
            Verify("watch",true,Lang.Get("Стол")+" 8");
            Require(T("SessionName1").Text==a.name&&T("SessionName2").Text==b.name&&T("SessionWins2").Text=="0"&&
                T("OfferInfo").Text.Contains("00:00:58"),"watch frame");
            leavingView=changingView=true;
            try{
                DrawOffer();
                Require(T("OfferInfo").Text==Lang.Get("Завершение…")&&!B("Unwatch").IsEnabled&&
                    T("SessionName1").Text==""&&T("SessionWins2").Text=="","leaving stream");
            }finally{leavingView=changingView=false;}
            DrawOffer();Require(B("Unwatch").IsEnabled,"view actions restored");
            hall.tables=Array.Empty<ArcadeTable>();DrawOffer();
            Require(T("SessionName1").Text==""&&T("SessionName2").Text=="","missing table");
            hall.space=null;hall.watch=null;hall.self=a.id;
            d.phase="incoming";DrawDuel(d,false,false,"");ui.UpdateLayout();
            Require(B("Accept").IsVisible&&T("Opponent").Text==b.name&&!T("SessionName1").IsVisible,"invitation");
            d.phase="host";d.matched=true;d.name=new string('Ж',20);
            a.name=new string('W',20);
            DrawDuel(d,true,false,"Relay  ·  1345 "+Lang.Get("мс")+Lang.Get("  ·  Дублирование"));
            Verify("long",false,"FT2");
            DrawOffer();ui.UpdateLayout();
            Require(!Q<StackPanel>("SessionStrip").IsVisible,"cleanup");
            b.name="Parry";a.name="CrossCounter";a.status=b.status=viewer.status="online";
            hall.liveMatches=Array.Empty<LiveMatch>();rosterStamp="";DrawPlayers();
            side.SelectedIndex=1;slider.Value=312;
            PreviewQuality();
        }finally{
            lastHealth=null;healthDismissed=false;ShowHealth();
            hall=saved;side.SelectedIndex=oldSide;slider.Value=oldWidth;
            rosterStamp="";DrawPlayers();DrawOffer();LayoutUpdate();Title=title;ui.UpdateLayout();
        }
    }

    void CheckCompactRoster(){
        if(!Preview||wire!=null)throw new InvalidOperationException("offline fixtures only");
        var saved=hall.players;
        var language=Lang.Code;
        var side=Q<ComboBox>("RosterSide");
        var slider=D("RosterWidth");
        var indicator=Q<ComboBox>("RosterIndicator");
        int oldMode=indicator.SelectedIndex;
        int oldSide=side.SelectedIndex;double oldWidth=slider.Value;
        try{
            PresenceRow Peer(string id,string name,string status,int elo,string country,int avatar,string link,int? ping){
                return new PresenceRow{id=id,name=name,status=status,elo=elo,country=country,avatar=avatar,link=link,lobbyMs=ping};
            }
            var check=new PresenceRow{link="wifi",lobbyMs=48};
            if(RosterStrength(check,true)!=0||RosterStrength(check,false)!=4)
                throw new InvalidDataException("Local or measured ping");
            check.quality=new PeerReading{ms=48,sent=10,received=8,route="relay"};
            if(RosterStrength(check,false)!=1)throw new InvalidDataException("Loss ignored");
            var summary=ConnectionSummary(check,false);
            if(!PresenceLine(check,false,"",true).Children.OfType<TextBlock>().Any(x=>x.Text=="⚠ Relay" && (string)x.ToolTip==check.quality.Warning)
               ||PresenceLine(check,true,"",true).Children.OfType<TextBlock>().Any(x=>x.Text=="⚠ Relay"))
                throw new InvalidDataException("Relay loss warning absent or shown on self");
            var profilePing=PresenceLine(check,false,"",true).Children.OfType<TextBlock>().Single(x=>x.Text.StartsWith("~",StringComparison.Ordinal)).Text;
            if(PingText(check)!="~48"+Lang.Get(" мс")||!summary.Contains(RelayPingHint)||!summary.Contains("Relay")||
               !profilePing.Contains("~48")||!profilePing.Contains("Relay")||ConnectionSummary(check,true).Contains("~48"))
                throw new InvalidDataException("Relay estimate or local profile");
            foreach(int value in new[]{1,500}){
                check.geoMs=value;
                if(LobbyPing(check).Ms!=value||RosterStrength(check,true)!=0)throw new InvalidDataException("Regional bounds");
            }
            check.geoMs=32;check.country="JP";
            summary=ConnectionSummary(check,false);
            profilePing=PresenceLine(check,false,"",true).Children.OfType<TextBlock>().Single(x=>x.Text.StartsWith("~",StringComparison.Ordinal)).Text;
            if(PingText(check)!="~32"+Lang.Get(" мс")||!summary.EndsWith(RegionPingHint,StringComparison.Ordinal)||
               !summary.Contains("Relay  ·  48"+Lang.Get(" мс"))||!profilePing.Contains(Lang.Get("Регион"))||
               profilePing.Contains("Relay")||ConnectionSummary(check,true).Contains(GeoCredit))
                throw new InvalidDataException("Regional profile and separate relay measurement");
            foreach(int? invalid in new int?[]{null,-1,0,501}){
                check.geoMs=invalid;
                if(PingText(check)!="~48"+Lang.Get(" мс")||ConnectionSummary(check,false).Contains(GeoCredit))
                    throw new InvalidDataException("Regional fallback must ignore profile country");
            }
            check.geoMs=null;
            foreach(string route in new[]{"direct","unknown",null}){
                check.quality.route=route;
                if(check.quality.Valid||PingText(check)!="—"||RosterStrength(check,false)!=0||
                   ConnectionSummary(check,false).Contains("P2P"))throw new InvalidDataException("Unexpected lobby route");
            }
            check.quality.route="relay";
            check.lobbyMs=2001;
            if(RosterStrength(check,false)!=0)throw new InvalidDataException("Invalid RTT");
            hall.players=saved.Concat(new[]{
                Peer("r1","CrossCounter","playing",9030,"GB",5,"cable",34),
                Peer("r2","Yun","playing",3240,"CN",19,"wifi",86),
                Peer("r3","Parry","watching",6890,"FR",1,"cable",114),
                Peer("r4","Remy","searching",1880,"PL",14,"wifi",158),
                Peer("r5","Arcade","busy",4420,"IT",2,null,null),
                Peer("r6","Neko","online",6020,"JP",10,"cable",29),
                Peer("r7","StreetFighterIII2026","online",10740,"US",0,"wifi",128),
                Peer("r8","Stream","viewer",0,"DE",-1,"cable",null),
                Peer("r9","Kara","online",3160,"KR",6,null,80)
            }).ToArray();
            hall.players.Single(p=>p.id=="r5").geoMs=42;
            DrawPlayers();LayoutUpdate();
            void Verify(int column,int width,string shot){
                side.SelectedIndex=column;slider.Value=width;ui.UpdateLayout();
                foreach(var p in hall.players){
                    var cell=RosterCell(p.id);
                    var info=cell.Children.OfType<StackPanel>().Single();
                    var line=(DockPanel)info.Children[1];
                    var fields=line.Children.OfType<TextBlock>().ToArray();
                    var state=fields[0];
                    var header=(DockPanel)info.Children[0];
                    var icon=line.Children.OfType<Grid>().SingleOrDefault();
                    bool measured=p.id!=hall.self&&(p.geoMs>=1&&p.geoMs<=500||p.lobbyMs>=1&&p.lobbyMs<=2000);
                    bool bars=indicator.SelectedIndex==1||(p.link!="wifi"&&p.link!="cable");
                    bool hasIcon=measured||!bars;
                    bool jack=!bars&&p.link=="cable";
                    if(header.Children.OfType<TextBlock>().Count()!=1||fields.Length!=(measured?2:1)||
                       line.Children.Count!=2+(measured?1:0)+(hasIcon?1:0)||
                       (icon!=null)!=hasIcon||icon!=null&&(!icon.IsVisible||icon.ActualWidth<(bars?12:jack?16:18)||
                       icon.Children.Count!=(jack?1:4)||
                       icon.TranslatePoint(new Point(icon.ActualWidth,0),line).X>line.ActualWidth+1))
                        throw new InvalidDataException("Roster indicator "+p.name+" "+width);
                    if(jack){
                        var glyph=icon.Children.OfType<System.Windows.Shapes.Path>().Single();
                        if(glyph.Data!=CableJack||measured&&glyph.Stroke!=fields.Last().Foreground)
                            throw new InvalidDataException("Wired glyph or color "+p.id);
                    }
                    if(bars&&measured){
                        var levels=icon.Children.OfType<Border>().ToArray();
                        if(levels.Length!=4||levels.Count(x=>x.Background==fields.Last().Foreground)!=RosterStrength(p,false))
                            throw new InvalidDataException("Signal bars "+p.id);
                    }
                    var profile=cell.Children.OfType<Button>().Single(b=>b.Tag as string==p.id);
                    var challenge=cell.Children.OfType<Button>().SingleOrDefault(b=>b!=profile);
                    if(!line.IsVisible||info.Children.Count!=2||cell.ActualHeight>47||info.ActualHeight>cell.ActualHeight+1||
                       challenge!=null||info.TranslatePoint(new Point(info.ActualWidth,0),cell).X>profile.ActualWidth+1)
                        throw new InvalidDataException("Player row "+p.name+" "+width);
                    if(p.status=="playing"&&state.Text!=Lang.Get("В бою")||
                       p.status=="watching"&&state.Text!=Lang.Get("Смотрит")||
                       p.status=="viewer"&&state.Text!=Lang.Get("Зритель")||
                       p.status=="busy"&&state.Text!=Lang.Get("Занят"))
                        throw new InvalidDataException("Player state "+p.status);
                    if(measured){
                        var ping=fields.Last();
                        var probe=new TextBlock{Text=PingText(p),FontFamily=ping.FontFamily,FontSize=ping.FontSize};
                        if(ping.Text!=PingText(p)||!ping.IsVisible||ping.ActualWidth+1<NaturalWidth(probe)||
                           ping.TranslatePoint(new Point(ping.ActualWidth,0),line).X>line.ActualWidth+1)
                            throw new InvalidDataException("Clipped ping "+Lang.Code+" "+p.name+" "+width+" "+line.ActualWidth+" "+ping.ActualWidth+" need "+NaturalWidth(probe));
                    }
                }
                if(shot!=null)Capture(shot);
            }
            if(oldMode!=0)throw new InvalidDataException("Default network indicator");
            Verify(0,RosterDefault,"roster-icons-0951");
            indicator.SelectedIndex=1;
            Verify(0,RosterDefault,"roster-bars-0951");
            // Exercise the same atomic replacement and parser as normal startup, on an isolated file.
            var prefs=Path.Combine(PreviewDir,"roster-"+Guid.NewGuid().ToString("N")+".txt");
            try{
                WriteRosterPreferences(prefs);
                indicator.SelectedIndex=0;
                side.SelectedIndex=1;slider.Value=RosterMin;
                ReadRosterPreferences(prefs);
                if(!rosterBars||rosterRight||preferredRosterWidth!=RosterDefault)
                    throw new InvalidDataException("Reload signal bars");
                rosterBars=false;
                WriteRosterPreferences(prefs);
                if(File.ReadAllText(prefs)!="left "+RosterDefault)throw new InvalidDataException("Roster legacy format");
                rosterBars=true;
                ReadRosterPreferences(prefs);
                if(rosterBars||rosterRight||preferredRosterWidth!=RosterDefault)
                    throw new InvalidDataException("Reload legacy icons");
            }finally{if(File.Exists(prefs))File.Delete(prefs);}
            Verify(0,RosterDefault,"roster-left-0949");
            Verify(0,RosterMin,"roster-narrow-0949");
            Verify(1,RosterMax,"roster-wide-0949");
            Verify(1,RosterDefault,"roster-right-0949");

            // Scrollbar, four-digit RTT and long translations compete for the last pixels.
            hall.players=hall.players.Concat(Enumerable.Range(1,9).Select(i=>
                Peer("x"+i,"LongPlayerName2026_"+i,"online",10000+i,"JP",0,"cable",2000))).ToArray();
            LayoutUpdate();
            foreach(string code in Lang.Names.Keys){
                Lang.Change(code,false);
                var tooltip=new PingEstimate(24,245).Details(new PeerReading{ms=245,route="relay",sent=10,received=7});
                if(!tooltip.Contains(Lang.Get("Джиттер"))||!tooltip.Contains(Lang.Get("Потери"))||
                   !tooltip.Contains(Lang.Get("Получено ответов"))||!tooltip.EndsWith(RegionPingHint,StringComparison.Ordinal)||
                   code!="ru"&&(tooltip.Contains("Джиттер")||Lang.Get("Оценка пинга")=="Оценка пинга"))
                    throw new InvalidDataException("Localized ping details "+code);
                rosterStamp="";DrawPlayers();
                Verify(0,RosterMin,code=="ru"?"roster-scroll-0949":null);
                indicator.SelectedIndex=1;
                Verify(0,RosterMin,null);
                indicator.SelectedIndex=0;
                if(Q<ScrollViewer>("PlayerScroll").ComputedVerticalScrollBarVisibility!=Visibility.Visible)
                    throw new InvalidDataException("Roster scrollbar missing "+code);
            }
        }finally{
            Lang.Change(language,false);
            DrawRosterPreview();
            hall.players=saved;indicator.SelectedIndex=oldMode;side.SelectedIndex=oldSide;slider.Value=oldWidth;
            rosterStamp="";DrawPlayers();LayoutUpdate();ui.UpdateLayout();
        }
    }

    // Exercise obsolete button references without a live client or network request.
    void CheckChallengeAvailability(){
        if(!Preview||wire!=null)throw new InvalidOperationException("offline fixtures only");
        var other=hall.players.Single(p=>p.id!=hall.self);
        var self=hall.players.Single(p=>p.id==hall.self);
        var original=other.accountId;
        var contacts=hall.contacts;
        int version=hall.tourVersion;
        string lang=Lang.Code;
        try{
            other.accountId="0123456789abcdef";
            hall.tourVersion=1;
            var contact=new ContactRow{alias=other.id,relation="none",id="sample"};
            hall.contacts=new[]{contact};
            InspectPeer(other.id);
            void Expect(bool available){
                RefreshPlayerCard();ui.UpdateLayout();
                var label=(card?.Presence.Content as DockPanel)?.Children.OfType<TextBlock>().FirstOrDefault();
                if(label==null||label.ActualWidth<10||card.Challenge.IsVisible!=available||card.Challenge.IsEnabled!=available||
                   card.Message.IsVisible!=true||card.Friend.IsVisible!=true||CanChallenge(other.id)!=available)
                    throw new InvalidDataException("challenge availability "+self.status+"/"+other.status);
            }
            Expect(true);
            Capture("profile-challenge-0957");
            var id=card.AccountId.View;
            if(!id.IsVisible||!System.Windows.Automation.AutomationProperties.GetName(id).EndsWith(other.accountId,StringComparison.Ordinal))
                throw new InvalidDataException("Missing public ID");
            other.accountId=other.id;Expect(true);
            if(id.IsVisible)throw new InvalidDataException("Wrong profile ID");
            other.accountId="0123456789abcdef";
            string oldName=other.name;
            other.name=new string('W',20);
            foreach(string code in Lang.Names.Keys){
                ClosePlayerCard();Lang.Change(code,false);OpenPlayerCard(other.id);
                contact.relation="outgoing";Expect(true);
                if(card.Presence.TranslatePoint(new Point(card.Presence.ActualWidth,0),card.Panel).X>
                   card.Close.TranslatePoint(new Point(0,0),card.Panel).X+1)
                    throw new InvalidDataException("profile header overflow "+code);
                var actions=card.Friend.Parent as DockPanel;
                var buttons=actions.Children.OfType<Button>().ToArray();
                if(buttons.Length!=4||buttons.Any(b=>b.ActualWidth+1<b.MinWidth)||
                    buttons.Sum(b=>b.ActualWidth+b.Margin.Left)>actions.ActualWidth+1)
                    throw new InvalidDataException("profile action overflow "+code);
            }
            other.name=oldName;Lang.Change(lang,false);contact.relation="none";ClosePlayerCard();OpenPlayerCard(other.id);Expect(true);
            void Blocked(){
                var stale=card.Challenge;
                if(!stale.IsEnabled||CanChallenge(other.id))throw new InvalidDataException("busy target "+self.status+"/"+other.status);
                stale.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(placing||card==null||stale.IsEnabled)throw new InvalidDataException("obsolete challenge");
                Expect(false);
            }
            foreach(string status in new[]{"playing","busy","pending","searching","seated","queued","watching","viewer"}){
                other.status=status;Blocked();
                other.status="online";Expect(true);
                self.status=status;Blocked();
                self.status="online";Expect(true);
            }
            hall.tables=new[]{new ArcadeTable{number=1,state="playing",live=true,
                seats=new[]{new TableMember{id=other.id,side=1}},queue=Array.Empty<TableMember>()}};
            Blocked();hall.tables=null;Expect(true);
            hall.spaces=new[]{new Space{members=new[]{other.id}}};
            Blocked();hall.spaces=null;Expect(true);
            hall.liveMatches=new[]{new LiveMatch{left=other.id,right="third"}};
            Blocked();hall.liveMatches=null;Expect(true);
            var prior=card.Challenge;
            OpenPlayerCard(hall.self);
            prior.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(card?.Challenge.IsEnabled!=false||cardAlias!=hall.self||placing||CanChallenge(hall.self)||CanChallenge("gone"))
                throw new InvalidDataException("obsolete challenge after profile change");
        }finally{
            ClosePlayerCard();Lang.Change(lang,false);
            other.accountId=original;hall.contacts=contacts;hall.tourVersion=version;
            DrawPlayers();
        }
        CheckLiveCard();
        Info("");
    }
    // Both UI windows use the same public button handlers as a manual invitation.
    // The test runner only signals stop. The two players coordinate through the lobby.
    void CheckDirectPrompt(){
        if(!InvitationOpen||!B("InvitationYes").IsEnabled||!B("InvitationNo").IsEnabled||
            invitationCount!=1||autoInvitation||current!=null||!HudOptions.AutoAccept(lab,account)||
            T("InvitationName").Text!=offer.name||T("InvitationPing").Text=="—")
            throw new InvalidDataException("manual challenge gate");
        Note("MANUAL_ONLY "+T("InvitationPing").Text+" "+T("InvitationLink").Text);
    }
    void TestHallStep(){
        if(waitingReturn){
            if(!connected||pending!=0||hall==null||current!=null||offer!=null||page!="Hall")return;
            if(!back&&hall.players.Length==2&&hall.players.All(p=>p.status=="online")&&FirstOpponent!=null){
                Note("RETURN");back=true;
                File.WriteAllText(Path.Combine(lab,"returned"),"ok");
            }
            if(back&&account==2&&File.Exists(Path.Combine(runDir,"P1","returned")))Close();
            if(back&&account==1&&hall.players.Length==1&&FirstOpponent==null){
                Note("OTHER LEFT");Close();
            }
            return;
        }
        if(File.Exists(Path.Combine(runDir,"end"))||age.Elapsed.TotalSeconds>95){
            if(current!=null){if(!current.Stopping)Press("Stop");}
            else{Environment.ExitCode=1;Close();}
            return;
        }
        if(current!=null&&current.Running&&!passed){
            if(T("Invite").Text.Length>0||Input.Text.Length>0||Q<StackPanel>("InvitePanel").Visibility==Visibility.Visible){
                Note("ERROR manual invite shown");current.Stop("Открыт код",true);return;
            }
            Note("HIDDEN");Note("GAME "+current.Details);passed=true;
            if(account==1)Capture("lobby-match");
        }
        if(!connected||hall==null||pending!=0)return;
        if(account==1&&!renamed){
            if(nickname!=TestPlayer(1)){
                See("EditBox",true);Nick.Text=TestPlayer(1);Press("EditSave");return;
            }
            Note("RENAMED");renamed=true;
        }
        if(hall.players.Length!=2||!hall.players.Any(p=>p.name==TestPlayer(3-account)))return;
        const string first="Сыграем до двух побед?";
        const string reply="Да! Давай я сам отправлю вызов.";
        const string final="Хорошо, жду вызов.";
        if(hallStep==0){
            var other=hall.players.Single(p=>p.id!=hall.self);
            if(!other.lobbyMs.HasValue)return;
            if(other.lobbyMs<1||other.lobbyMs>2000||!PingText(other).StartsWith("~",StringComparison.Ordinal)||
               other.link!=(localLink==""?null:localLink))
                throw new InvalidDataException("Lobby ping or local link");
            HudOptions.SaveAutoAccept(lab,true,account);
            Note("PEER_RTT "+other.lobbyMs+" link="+(other.link??"unknown"));
            if(account==1)Capture("lobby-ping-0919");
            Note("ONLINE");hallStep=1;
        }
        if(account==1){
            if(hallStep==1){SendSample(first);hallStep=2;}
            else if(hallStep==2&&Heard(first,1)&&Heard(reply,2)&&FirstOpponent!=null){
                Note("CHAT SENT");Note("CHAT RECEIVED");Capture("lobby");
                ChallengeSample();hallStep=3;
            }else if(hallStep==3&&lastNotice=="declined"&&age.ElapsedMilliseconds-sentAt>1200){
                Note("DECLINE");SendSample(final);hallStep=4;
            }else if(hallStep==4&&offer?.phase=="incoming"){
                CheckDirectPrompt();Capture("lobby-invite");Note("ACCEPT");Press("InvitationYes");hallStep=5;
            }
        }else{
            if(hallStep==1&&Heard(first,1)){Note("CHAT RECEIVED");SendSample(reply);hallStep=2;}
            else if(hallStep==2&&Heard(reply,2)&&offer?.phase=="incoming"){
                CheckDirectPrompt();Note("CHAT SENT");Note("DECLINE");Press("InvitationNo");hallStep=3;
            }else if(hallStep==3&&Heard(final,1)&&FirstOpponent!=null){
                ChallengeSample();hallStep=4;
            }else if(hallStep==4&&offer?.phase=="host"){Note("ACCEPT");hallStep=5;}
        }
    }
}
}
