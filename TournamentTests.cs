using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Media;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
namespace Next {
internal sealed partial class Shell {

    void CheckTournamentRecovery(TourEvent e){
        if(!Preview||wire!=null)throw new InvalidOperationException("Local preview only");
        var duel=tourJson.Deserialize<MatchOffer>("{\"id\":\"old\",\"tournament\":\"local\",\"endReason\":true}");
        if(TournamentEndReason(duel,true,false)!="window_closed"||TournamentEndReason(duel,false,true)!="network"||
           TournamentEndReason(duel,false,false)!=""||TournamentEndReason(new MatchOffer{tournament="local"},true,false)!=""||
           TournamentEndReason(new MatchOffer{endReason=true},true,false)!=""||Reason("banned")==Reason("network"))
            throw new InvalidDataException("Tournament end protocol");
        const long sample=1700000000;
        var call=new TourCall{now=sample,id=e.id,match=6,until=sample+60,ready=true,state="called"};
        TourAlert(call);
        if(TourClock(call.until,true)!="01:00"||TourClock(sample+300,false)!="05:00"||TourClock(sample+300,true)!="01:00")
            throw new InvalidDataException("Tournament server clock");
        tourServerAt-=17000;
        if(TourClock(call.until,true)!="00:43")throw new InvalidDataException("Monotonic tournament countdown");
        tourServerAt-=44000;
        if(TourClock(call.until,true)!="00:00")throw new InvalidDataException("Expired tournament countdown");
        TourAlert(null);
        connected=false;
        ReturnToTournament(e.id);TourTick();
        if(tourView!="list"||tourReturn!=e.id)throw new InvalidDataException("Tournament offline return");
        tourFocus=e.id;TourReply("get",new LobbyState{error="network"});
        if(tourReturn!=e.id)throw new InvalidDataException("Tournament return retry");
        connected=true;
        tourFocus=e.id;e.now=sample+100;
        TourReply("get",new LobbyState{tourney=e});
        if(tourView!="event"||tourReturn!=""||tourEvent!=e||tourServerTime!=e.now)
            throw new InvalidDataException("Tournament view after reconnect");
        ReturnToTournament(e.id);tourFocus=e.id;ShowPage("Hall");
        TourReply("get",new LobbyState{tourney=e});
        if(tourReturn!=""||tourFocus!=""||tourView!="list"||page!="Hall")throw new InvalidDataException("Late tournament reply");
        tourServerTime=tourServerAt=e.now=0;
        TourClearChat();
    }
    void CheckTournamentUi(){
        if(!Preview||wire!=null)throw new InvalidOperationException("Local preview only");
        var save=hall;bool on=connected;int slot=account;
        try{
            string[] names={"CrossCounter","Parry","Skyline","Arcade","Mistral","Onyx","Twelve","Maru"};
            var people=names.Select((x,i)=>new TourPlayer{name=x,id="id"+i,avatar=i,country=new[]{"JP","BR","CA","KR","FR","MX","US","RU"}[i],
                elo=4200+i*500,online=true,@checked=true,status=i<=1?"playing":"waiting"}).ToArray();
            connected=true;account=1;
            hall=new LobbyState{self="a",accountId="id6",tourVersion=1,players=new[]{new PresenceRow{id="a",accountId="id6",name="Twelve",elo=7200,status="online"}},meStats=new Standing{elo=7200},spaces=Array.Empty<Space>(),tables=Array.Empty<ArcadeTable>(),messages=Array.Empty<ChatLine>()};
            var e=new TourEvent{id="local",name="Midnight Arcade Cup",ownerName="Arcade",owner="id6",role="owner",ft=2,finalFt=3,format="de",start=NowTour,
                state="live",minRank="D",maxRank="S",seed="elo",serialFinals=true,tables=4,wifi=true,emblem=1,count=8,capacity=8,joined=true,@checked=true,
                description=TT("Вечерний турнир по 3rd Strike. Финалы показываем в прямом эфире.","Evening 3rd Strike tournament. The finals are streamed live."),players=people,reset=true};
            TourMatch Pair(int id,string stage,int round,int index,int p,int q,string state,int a=0,int b=0,int f=0,int g=0)=>new TourMatch{
                id=id,stage=stage,round=round,index=index,left=p<0?"":people[p].id,right=q<0?"":people[q].id,leftWins=a,rightWins=b,
                fromLeft=f,fromRight=g,target=id>=12?3:2,state=state,winner=state=="done"?people[a>b?p:q].id:"",live=state=="playing",table=state=="playing"?1:0};
            e.chatChannel="players";e.chatOpen=true;
            e.spectators=new[]{
                new TourSpectator{id="w1",name="Vinyl",avatar=11,country="JP",status="watching",match=5},
                new TourSpectator{id="w2",name="Tora",avatar=13,country="BR",status="viewing"}};
            e.spectatorCount=e.spectators.Length;
            e.messages=new[]{
                new ChatLine{id=1,ts=NowTour-125,name="Mistral",avatar=4,text=TT("Во сколько начнётся финал?","When does the final start?")},
                new ChatLine{id=2,ts=NowTour-52,name="Arcade",avatar=3,text=TT("Сразу после финала нижней сетки.","Right after the lower bracket final.")}};
            e.matches=new[]{Pair(1,"upper",1,1,0,1,"done",2,1),Pair(2,"upper",1,2,2,3,"done",0,2),
                Pair(3,"upper",1,3,4,5,"done",1,2),Pair(4,"upper",1,4,6,7,"done",2,0),Pair(5,"upper",2,1,0,3,"playing",1,1,1,2),
                Pair(6,"upper",2,2,5,6,"held",0,0,3,4),Pair(7,"lower",1,1,1,2,"called",0,0,1,2),Pair(8,"lower",1,2,4,7,"done",2,1,3,4),
                Pair(9,"lower",2,1,-1,-1,"waiting",0,0,7,6),Pair(10,"lower",2,2,4,-1,"waiting",0,0,8,5),
                Pair(11,"lower",3,1,-1,-1,"waiting",0,0,9,10),Pair(12,"upper",3,1,-1,-1,"waiting",0,0,5,6),Pair(13,"lower",4,1,-1,-1,"waiting",0,0,11,12),
                Pair(14,"final",1,1,-1,-1,"waiting",0,0,12,13)};
            people[0].status=people[3].status="playing";
            people[1].status=people[2].status="called";
            people[5].status=people[6].status="held";
            string[] titles={"Midnight Arcade Cup","East Coast Weekly","Tokyo 3S Open","Parry Masters","Arcade Sessions","Northern Cup","Summer Strike","Super Arts League"};
            tourList=titles.Select((x,i)=>i==0?e:new TourEvent{id="cup"+i,name=x,format=i%3==0?"rr":"de",count=i+2,capacity=16,ft=i%2==0?2:3,
                ownerName=people[i].name,emblem=(i+1)%8,state=i==6?"done":"open",start=NowTour+(i==6?-1:i)*86400L,locked=i==2}).ToArray();
            var waiter=new TourEvent{state="open",joined=true,listed=true,start=NowTour+90,checkMinutes=15};
            if(!TourCheckable(waiter))throw new InvalidDataException("Waitlist check-in");
            waiter.@checked=true;
            if(TourCheckable(waiter))throw new InvalidDataException("Repeated check-in");
            CheckTournamentRecovery(e);
            ShowPage("Tournaments");Capture("tournaments");
            tourCalendar=true;TourRender();Capture("calendar");tourCalendar=false;
            foreach(var kind in new[]{"se","rr","swiss","groups","de"}){
                e.format=kind;
                if(TourOverview(e)==null)throw new InvalidDataException("Overview "+kind);
            }
            tourView="form";TourRender();Capture("new-event");
            tourEvent=e;tourView="event";
            var initialPlayers=hall.players;
            var rival=new PresenceRow{id="opponent",accountId="id5",name=people[5].name,geoMs=34,
                quality=new PeerReading{route="relay",ms=215,sent=10,received=10}};
            hall.players=initialPlayers.Concat(new[]{rival}).ToArray();
            e.matches[5].state="called";TourTab("overview");
            if(tourReading==null||!tourReading.Text.Contains("~34")||TourRelayMs(rival)!=215||
               tourReading.Text.Contains("Relay")||tourReading.Text.Contains(Lang.Get("Регион"))||
               !CheckPingTip(tourReading).Contains("Relay  ·  215"+Lang.Get(" мс"))||
               !CheckPingTip(tourReading).EndsWith(RegionPingHint,StringComparison.Ordinal))
                throw new InvalidDataException("Tournament estimate must stay separate from the probe");
            rival.quality=null;TourQuality();
            if(TourRelayMs(rival)!=-1||!tourReading.Text.Contains("~34")||CheckPingTip(tourReading)!=RegionPingHint)
                throw new InvalidDataException("Regional estimate cannot replace a required tournament probe");
            hall.players=initialPlayers;e.matches[5].state="held";
            foreach(var t in new[]{"overview","players","matches","staff","chat","bracket"}){TourTab(t);Capture("cup-"+t);}
            TourTab("overview");
            var editor=tourEntry;editor.Text="draft 123";editor.Select(2,3);
            e.messages=e.messages.Concat(new[]{new ChatLine{id=3,ts=NowTour,name="Twelve",avatar=6,text="GG"}}).ToArray();
            TourRender(true);ui.UpdateLayout();
            if(tourChatPanel.Children.Count!=3||tourEntry!=editor||tourEntry.Text!="draft 123"||tourEntry.SelectionStart!=2||tourEntry.SelectionLength!=3)
                throw new InvalidDataException("Chat draft on refresh");
            e.chatChannel="spectators";e.messages=new[]{new ChatLine{id=1,name="Vinyl",avatar=11,ts=NowTour-29,text=TT("Отличный матч!","Great match!")}};
            TourRender(true);Capture("cup-spectators");
            if(tourEntry==editor||editor.IsEnabled||tourEntry.Text!=""||tourChatPanel.Children.Count!=1)
                throw new InvalidDataException("Private channel switch");
            e.chatChannel="";TourRender(true);Capture("cup-no-channel");
            if(tourEntry!=null||tourChatPanel!=null)throw new InvalidDataException("Legacy chat exposed");
            e.chatChannel="players";e.messages=Array.Empty<ChatLine>();TourTab("bracket");
            e.matches[4].state="done";e.matches[4].winner="id0";e.matches[4].leftWins=2;e.matches[11].left="id0";
            TourRender();Capture("advance");
            e.matches[13]=Pair(14,"final",1,1,0,3,"done",3,2,12,13);
            e.matches[12]=Pair(13,"lower",4,1,3,5,"done",3,1,11,12);
            e.matches[11]=Pair(12,"upper",3,1,0,5,"done",3,1,5,6);
            e.state="done";
            foreach(var m in e.matches.Where(x=>x.state!="done"))m.state="done";
            int finish=1;
            foreach(int i in new[]{0,3,5,6,1,2,4,7}){
                e.players[i].status="done";e.players[i].place=finish++;
            }
            e.spectators[0].status="viewing";e.spectators[0].match=0;
            TourTab("overview");Capture("podium");
            e.chatOpen=false;TourRender(true);Capture("cup-finished");
            if(tourEntry!=null)throw new InvalidDataException("Post-event chat still editable");
            tourAccount="id6";tourView="history";tourRows=Enumerable.Range(1,5).Select(i=>new TourHistory{place=i,emblem=i,name=titles[i],start=NowTour-i*86400,count=16,featured=i==2}).ToArray();
            TourRender();Capture("cup-history");
            OpenProfile();Capture("cup-profile");CloseProfile();
            using(var cue=typeof(Shell).Assembly.GetManifestResourceStream("arcade.Podium.wav")){
                if(cue==null||cue.Length!=518444)throw new InvalidDataException("Podium audio");
                using(var sound=new SoundPlayer(cue))sound.Load();
            }
        }finally{
            TourClearChat();
            tourView="list";tourList=Array.Empty<TourEvent>();tourEvent=null;tourTab="overview";tourAccount="";
            tourRows=Array.Empty<TourHistory>();tourMini=null;tourMessage="";tourCalendar=false;
            hall=save;account=slot;connected=on;Press("MainChat");
        }
    }

}
}
