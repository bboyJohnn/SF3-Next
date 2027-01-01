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

    void CheckTournamentDemoUi(){
        if(!Preview||wire!=null||demoCup!=null)throw new InvalidOperationException("Offline preview required");
        TournamentDemo.SelfTest();
        var original=tourEvent;
        var tree=fullTree;
        string view=tourView,focus=tourFocus,opening=tourPendingOpen,bracket=tourBracketId,
            message=tourMessage,returnTo=tourReturn,scope=manageScope,filter=manageFilter,
            pick=managePick,pickEvent=managePickEvent,extraEvent=manageExtraEvent;
        int extra=manageExtra,offset=managePage;
        bool code=tourCodeEntry,roster=manageRoster;
        var root=Q<Border>("TournamentsPage");
        void Require(bool ok,string name){
            if(!ok||wire!=null||tourEvent!=original||tourBusy)
                throw new InvalidDataException("Local tournament preview: "+name);
        }
        Button Control(string id){
            ui.UpdateLayout();
            var b=FindControl(root,id) as Button;
            Require(b!=null&&b.IsEnabled&&b.IsVisible&&b.ActualWidth>0&&b.ActualHeight>0,id);
            return b;
        }
        void Click(string id)=>Control(id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void Ready(){
            for(int i=0;i<4&&demoCup.Event.matches.Count(m=>m.state=="playing")!=4;i++)
                DemoCommand("step","");
            Require(demoCup.Event.matches.Count(m=>m.state=="playing"&&m.leftReady&&m.rightReady)==4,"four playing");
        }
        try{
            tourView="list"; TourRender();
            Click("TournamentDemo"); // The browser button calls DemoEnter(true).
            var e=demoCup?.Event;
            Require(e!=null&&InDemo(e)&&demoPanel=="bracket"&&e.state=="live"&&e.matches.Length==8&&
                e.matches.Count(m=>m.state=="called")==4&&e.players.Length==8,"automatic start");
            // The third tape must also be present for a nominal 2-0 slot.
            // A technical loss may split that set into a deciding game.
            foreach(var pair in e.matches){
                var sample=new TourMatch{id=pair.id};
                for(int game=0;game<3;game++){
                    sample.gameWinners=new int[game];
                    int winner=TournamentDemo.WinnerFor(sample);
                    var replay=DemoRecording.For(sample,winner);
                    Require(replay!=null&&replay.Seconds>1&&replay.Frame(replay.Seconds,0)==replay.Frames-1&&
                        DemoRecording.For(sample,3-winner)==null,"recording "+pair.id+"/"+game);
                }
                sample.gameWinners=new int[3];
                Require(DemoRecording.For(sample,1)==null,"completed set");
            }
            Control("Demo_step");
            Capture("demo-bracket");
            Ready();
            DemoTab("tables");
            Require(demoPanel=="tables"&&e.matches.Take(4).Select(m=>m.table).Distinct().Count()==4,"table view");
            Capture("demo-tables");
            Click("DemoWatch_1");
            Require(demoPanel=="live"&&demoMain==1,"demo live");
            Click("DemoSelect_4");
            Require(demoMain==4,"switch replay table");
            Control("DemoObs");Click("Demo_tables");
            Click("Demo_bracket"); Click("TournamentMatch1");
            Require(demoPanel=="staff"&&manageExtra==1&&manageExtraEvent==e.id&&!manageRoster,"match 1 expanded");
            Control("TourRuling_1_restart_set");
            Control("TourRuling_1_game_loss_p1");
            Capture("demo-staff-1");
            DemoCommand("hold","",1);
            Require(e.matches[0].state=="held"&&e.matches[0].table==0,"active hold");
            DemoTab("tables"); Capture("demo-held");
            DemoCommand("release","",1);
            Require(e.matches[0].state=="called","release");
            DemoTab("staff",1);
            Click("TourRuling_1_game_loss_p1");
            Require(e.matches[0].rightWins==1&&e.matches[0].leftWins==0,"penalty goes to opponent");
            DemoTab("staff",1);
            Control("TourRuling_1_replay_g1");
            Capture("demo-game-loss");
            Click("TourRuling_1_replay_g1");
            Require(e.matches[0].gameWinners.Length==0&&e.matches[0].rightWins==0,"replay from first game");
            Click("TourPauseAll");
            Require(e.frozen&&e.state=="paused"&&e.matches.All(m=>m.table==0),"freeze");
            Capture("demo-frozen");
            DemoCommand("resume","");
            Require(!e.frozen&&e.state=="live","resume");

            DemoEnter(false);
            var fresh=demoCup.Event;
            Require(fresh!=e&&fresh.state=="open"&&fresh.startHeld&&fresh.matches.Length==0&&
                demoPanel=="staff"&&manageExtra==0,"pre-start");
            Control("TournamentStartNow"); Capture("demo-open");
            Click("Manage_draw");Click("DrawSeed_0");Click("DrawSeed_2");
            Require(fresh.manualDraw&&fresh.previewSeeds[0]=="demo-3","owner swaps seats");
            var staleReset=Control("DrawReset");
            Click("DrawSeed_0");
            Require(seedPerson=="demo-3","selection in management");
            Capture("owner-draw");
            foreach(string panel in new[]{"overview","bracket"}){
                DemoTab(panel);ui.UpdateLayout();
                Require(FindControl(root,"DrawPlayer_0") is Border&&FindControl(root,"DrawSeed_0")==null&&
                    FindControl(root,"DrawReset")==null&&seedPerson=="","view-only "+panel);
                staleReset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Require(fresh.manualDraw&&fresh.previewSeeds[0]=="demo-3","stale reset outside management");
            }
            DemoTab("staff");Click("Manage_draw");Click("DrawReset");
            Require(!fresh.manualDraw&&seedPerson=="","owner reset");
            ManageSelect(true);
            Click("TourHoldStart");
            Require(!fresh.startHeld,"restore automatic start");
            Click("TournamentStartNow");
            Require(fresh.state=="live"&&fresh.matches.Length==8,"manual start");
            Ready();
            var first=fresh.matches[0];
            var second=fresh.matches[1];
            DemoTab("staff",1);
            Click("TourRuling_1_dq_p1");
            Require(first.winner==first.right&&fresh.players.Single(p=>p.id==first.left).status=="dq","DQ");
            DemoTab("staff",2);
            Click("TourRuling_2_set_loss_p2");
            Require(second.winner==second.left&&second.leftWins==2&&fresh.matches[4].state=="called","set loss");
            DemoTab("bracket");
            var semi=System.Windows.Automation.AutomationProperties.GetName(Control("TournamentMatch5"));
            Require(semi.Contains(TourName(fresh,first.winner))&&semi.Contains(TourName(fresh,second.winner)),"semifinal labels");
            // Preview runs in one dispatcher tick. A fresh tree gives the settled
            // rows without waiting for the real, 610 ms advancement animation.
            fullTree=null; TourRender(); Capture("demo-advance");
            for(int i=0;i<32&&fresh.matches[3].state!="done";i++)DemoCommand("step","");
            var fourth=fresh.matches[3];
            Require(fourth.state=="done"&&fourth.leftWins==2&&fourth.gameWinners.Length==2,"finished games");
            DemoTab("staff",4);
            Control("TourRuling_4_replay_g2");
            Capture("demo-correction");
            Click("TourRuling_4_set_loss_p1");
            Require(fourth.winner==fourth.right&&fourth.gameWinners.Length==0,"correct previous winner");
            DemoTab("staff",4);
            Click("TourRuling_4_dq_p2");
            Require(fourth.winner==fourth.left&&fresh.players.Single(p=>p.id==fourth.right).status=="dq","DQ after correction");
            demoCup.Tick(fresh.now+3600);
            fullTree=null;
            DemoTab("bracket");
            Require(fresh.state=="done"&&fresh.players.Count(p=>p.place>=1&&p.place<=3)==3&&
                fresh.players.Single(p=>p.place==1).id==fresh.matches[6].winner&&
                fresh.players.Single(p=>p.place==3).id==fresh.matches[7].winner&&
                fresh.players.Single(p=>p.id==first.left).place==0,"podium");
            Capture("demo-podium");
            Click("Demo_reset");
            var autoCup=demoCup.Event;
            demoCup.Tick(autoCup.now+3600);
            TourRender();
            Click("Demo_as_player");
            Require(DemoParticipant&&(FindControl(root,"DemoSeatStatus") as TextBlock)?.Text.Contains("#1")==true,"late winner perspective");
            Click("Demo_open");Click("Demo_seats3");Click("Demo_final1");Click("Demo_signup");
            Require(demoCup.Event.tables==3&&demoCup.Event.finalFt==1,"registration preserves custom settings");
            // Exercise the same commands as the local user, including
            // transitions between roles and expiry of the current call.
            void Prompt(string name){
                ui.UpdateLayout();
                var button=demoAlert==null?null:FindControl(demoAlert,"Demo_"+name) as Button;
                Require(button?.IsVisible==true&&NavScope()==demoAlert,"local popup "+name);
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            Click("Demo_signup");
            var cup=demoCup.Event;
            Require(demoRole=="player"&&!cup.joined&&cup.count==7&&demoAlert==null,"registration");
            Capture("practice-register");
            Click("Demo_register");Capture("practice-check");
            Prompt("dismiss");TourRender(true);
            Require(demoAlert==null&&cup.joined&&!cup.@checked,"dismiss is not check-in");
            Click("Demo_withdraw");Click("Demo_register");Prompt("confirm");
            Require(cup.joined&&cup.@checked&&demoAlert==null&&demoCup.Prompt()==null,"confirmed");
            Click("DemoChat_players");
            demoChatEntry.Text="Meet at the table";Click("DemoChatSend");
            Require(demoSocial.Players.Last().text=="Meet at the table"&&!demoSocial.Public.Any(v=>v.text=="Meet at the table"),"private message");
            demoChatEntry.Text="draft 123";
            Click("Demo_as_viewer");
            Require(!DemoStaff&&!DemoParticipant&&FindControl(root,"Demo_staff")==null&&
                FindControl(root,"DemoChat_players")==null&&demoChatEntry.Text=="","isolated spectator");
            demoChatEntry.Text="Nice match";Click("DemoChatSend");
            Click("Demo_as_owner");Click("DemoChat_players");
            Require(demoSocial.Public.Last().text=="Nice match"&&demoChatEntry.Text=="","role messages");
            Click("Demo_staff");
            Click("Demo_seats2");Click("Demo_ft1");Click("Demo_final3");Click("DemoRole_demo-2_judge");
            Require(cup.tables==2&&cup.finalFt==3&&cup.ft==1&&cup.players.Single(x=>x.id=="demo-2").role=="judge","settings");
            Click("Demo_as_player");Click("DemoChat_players");
            Require(demoChatEntry.Text=="draft 123","return to draft");
            Click("Demo_step");
            Require(cup.state=="live"&&cup.matches.Count(x=>x.state=="called")==2&&demoCup.Prompt()?.match==1,"player call");
            Capture("practice-call");Prompt("confirm");
            Require(demoPanel=="live"&&demoMain==1&&demoAlert==null,"private confirm");
            for(int i=0;i<4&&cup.matches[0].state!="playing";i++)Click("Demo_step");
            Require(cup.matches[0].state=="playing","match running");
            Click("Demo_as_owner");Click("Demo_staff");Click("TourRuling_1");
            Click("Demo_disconnect_1_P1");
            Require(!cup.players.First(p=>p.id=="demo-1").online&&cup.matches[0].reason=="reconnect","drop P1");
            Capture("practice-drop");Click("Demo_reconnect_1_P1");Click("Demo_as_player");
            Require(demoCup.Prompt()?.reason=="reconnect","rejoin call");Prompt("confirm");
            Require(cup.matches[0].state=="playing","return to match");
            Click("Demo_protest");
            Require(cup.matches[0].state=="review","protest stops match");
            Click("Demo_as_owner");Click("Demo_staff");Click("TourRuling_1");Click("TourRuling_1_replay");
            Click("Demo_as_player");
            Require(cup.matches[0].state=="queued"&&cup.matches[0].reason=="replay"&&demoAlert==null,"replay waits for an available table");
            for(int i=0;i<20&&cup.matches[0].state=="queued";i++)Click("Demo_step");
            Require(demoCup.Prompt()?.replayGame==1,"decision explanation");
            Capture("practice-replay");Prompt("confirm");
            Click("Demo_overview");Capture("practice-overview");Click("Demo_players");Capture("practice-people");
            Click("Demo_chat");Click("DemoChat_players");Capture("practice-chat");
            Click("Demo_sets");Capture("practice-sets");
            // Reach game 5 in an FT3 final. Playing through the UI must
            // not expose a simulated confirmation to the real master.
            int cups=0;bool fifth=false;
            while(cup.state=="live"&&cups++<96){
                if(demoAlert!=null){Prompt("confirm");continue;}
                var championship=cup.matches[6];
                if(championship.state=="playing"){
                    var tape=DemoRecording.For(championship,TournamentDemo.WinnerFor(championship));
                    Require(tape!=null&&tape.Winner==TournamentDemo.WinnerFor(championship),"final recording");
                    if(championship.gameWinners.Length==4)fifth=true;
                }
                Click("Demo_step");
            }
            Require(cup.state=="done"&&cup.players.Single(p=>p.place==1).id=="demo-1"&&
                fifth&&demoPanel=="overview"&&demoAlert==null&&demoAwarded&&tourCall==null,"player champion");
            Capture("practice-awards");
            Click("Demo_open");Click("Demo_seats1");Click("TournamentStartNow");
            var single=demoCup.Event;
            Require(single.matches.Count(DemoActive)==1,"one active table");
            for(int i=0;i<4&&single.matches[0].state!="playing";i++)Click("Demo_step");
            Click("TourRuling_1");Click("Demo_disconnect_1_P2");Click("Demo_step");
            Require(single.matches[0].state=="review"&&single.matches[0].reason=="timeout","late return");
            Click("Demo_as_viewer");Click("Demo_tables");Capture("practice-viewer");
            Click("Demo_as_owner");Click("Demo_reset");
            Require(demoSocial.Players.All(x=>x.text!="Meet at the table")&&demoSocial.Public.All(x=>x.text!="Nice match")&&
                demoAlert==null&&demoCup.Event.tables==4&&demoCup.Event.ft==2,"no previous data");

        }finally{
            DemoExit();demoLog="";demoPanel="bracket";demoUpdate=demoDisplayedRevision=0;
            manageExtra=extra;manageExtraEvent=extraEvent;manageRoster=roster;managePage=offset;
            manageScope=scope;manageFilter=filter;managePick=pick;managePickEvent=pickEvent;
            tourView=view;tourFocus=focus;tourPendingOpen=opening;tourBracketId=bracket;
            tourMessage=message;tourReturn=returnTo;tourCodeEntry=code;fullTree=tree;
            TourRender();
        }
    }

    void CheckCreateArtwork(){
        if(!Preview||wire!=null)throw new InvalidOperationException("Local preview only");
        var root=Q<Border>("TournamentsPage");
        var payload=ArtEncode(ArtDecode(File.ReadAllBytes(Path.Combine(PreviewDir,"new-event.png")),false));
        byte[] choice=payload;
        root.Child=TM(TourForm(()=>choice),18,14,18,14);
        ui.UpdateLayout();
        var title=FindControl(root,"TourTitle") as TextBox;
        var pick=FindControl(root,"TourArtPick") as Button;
        var reset=FindControl(root,"TourArtReset") as Button;
        var first=FindControl(root,"TableTransition");
        if(title==null||pick==null||!pick.IsVisible||reset==null||reset.IsEnabled||first==null)
            throw new InvalidDataException("Missing artwork draft");
        title.Text="Midnight Arcade Cup";
        ui.UpdateLayout();
        if(first==FindControl(root,"TableTransition"))throw new InvalidDataException("Stale artwork preview");
        void Press(Button b){
            b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ui.UpdateLayout();
        }
        Press(pick);
        var chosen=FindControl(root,"TableTransition");
        if(chosen==null||!reset.IsEnabled||createArtwork!=null||artPending!="")throw new InvalidDataException("Premature upload");
        Capture("new-event-art");
        choice=null;Press(pick);
        if(!reset.IsEnabled||chosen!=FindControl(root,"TableTransition"))throw new InvalidDataException("Picker cancelled");
        Press(FindControl(root,"TourCreate") as Button); // Preview refuses the sharing confirmation.
        if(createArtwork!=null||tourBusy||!reset.IsEnabled)throw new InvalidDataException("Cancelled sharing");
        Press(reset);
        if(reset.IsEnabled||chosen==FindControl(root,"TableTransition"))throw new InvalidDataException("Artwork reset");
        choice=payload;Press(pick);
        var owned=new TourEvent{id="created",state="open",name=title.Text,owner=hall.accountId,
            role="owner",capacity=8,format="se",artVersion=1,start=NowTour+900,ft=2,finalFt=3};
        createArtwork=payload;
        TourReply("create",new LobbyState{error="tour_duplicate"});
        if(createArtwork!=null||artPending!=""||tourView!="form"||title.Text!=owned.name)
            throw new InvalidDataException("Draft after failed create");
        TourReply("create",new LobbyState{tourney=owned});
        if(artPending!="")throw new InvalidDataException("Leaked draft on default creation");
        createArtwork=payload;
        TourReply("create",new LobbyState{tourney=owned});
        if(createArtwork!=null||!artFromCreate||artOwner!=owned.id||artPending!="put"||
           artPayload!=Convert.ToBase64String(payload)||artCandidate==null||owned.artHash!="")
            throw new InvalidDataException("Artwork upload before acknowledgment");
        int parts=0;
        while(artPending!=""){
            if(++parts>22)throw new InvalidDataException("Artwork upload stalled");
            artRequest="put";artExpected=Math.Min(artOffset+ArtPart,artPayload.Length);
            TourReply("get",new LobbyState{artNext=artExpected,artHash=artExpected==artPayload.Length?artWant:""});
        }
        if(ArtImage(owned)==null||owned.artHash!=ArtDigest(payload)||artFromCreate||artPayload!="")
            throw new InvalidDataException("Missing artwork after upload");
        var other=new TourEvent{id="unrelated",state="open",role="owner",artVersion=1};
        ArtCreated(owned,payload);
        tourEvent=other;
        artRequest="put";artExpected=artPayload.Length;
        TourReply("get",new LobbyState{artNext=artExpected,artHash=artWant});
        if(other.artHash!=""||artFromCreate||artPending!="")throw new InvalidDataException("Updated wrong event");
        other.role="judge";ArtCreated(other,payload);
        if(artPending!="")throw new InvalidDataException("Non-owner artwork");
        tourEvent=owned;
        ArtCreated(owned,payload);artRequest="put";artExpected=ArtPart;
        TourReply("get",new LobbyState{artNext=1});
        if(artFromCreate||artPending!=""||owned.artHash!=ArtDigest(payload))throw new InvalidDataException("Artwork retry");
        artTexture=null;artDigest=artFailed="";tourMessage="";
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
            CheckTournamentAlerts(e);
            ShowPage("Tournaments");Capture("tournaments");
            tourCalendar=true;TourRender();Capture("calendar");tourCalendar=false;
            foreach(var kind in new[]{"se","rr","swiss","groups","de"}){
                e.format=kind;
                if(TourOverview(e)==null)throw new InvalidDataException("Overview "+kind);
            }
            tourView="form";TourRender();Capture("new-event");
            CheckCreateArtwork();
            var beforeDraw=new TourEvent{id="open-draw",state="open",players=people,count=8,capacity=8,
                start=NowTour+300,owner="id6",role="owner",drawVersion=1,manualDraw=true,format="se",ft=2,finalFt=3};
            tourEvent=beforeDraw;tourView="event";
            var drawRoot=Q<Border>("TournamentsPage");
            foreach(string panel in new[]{"overview","bracket"}){
                TourTab(panel);ui.UpdateLayout();
                if(!(FindControl(drawRoot,"DrawPlayer_0") is Border)||FindControl(drawRoot,"DrawSeed_0")!=null||
                    FindControl(drawRoot,"DrawReset")!=null)throw new InvalidDataException("Editable draw in "+panel);
            }
            TourTab("staff");ui.UpdateLayout();
            var drawButton=FindControl(drawRoot,"Manage_draw") as Button;
            if(drawButton==null)throw new InvalidDataException("Missing draw management");
            drawButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));ui.UpdateLayout();
            if(!(FindControl(drawRoot,"DrawSeed_0") is Button)||FindControl(drawRoot,"DrawReset")==null)
                throw new InvalidDataException("Missing owner controls");
            foreach(var role in new[]{"judge","stream",""}){
                beforeDraw.role=role;TourRender();ui.UpdateLayout();
                if(FindControl(drawRoot,"Manage_draw")!=null||FindControl(drawRoot,"DrawSeed_0")!=null||
                    FindControl(drawRoot,"DrawReset")!=null)throw new InvalidDataException("Draw access for "+role);
            }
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
            e.chatChannel="players";e.dualChat=true;e.canPlayerChat=true;
            e.publicMessages=new[]{new ChatLine{id=1,ts=NowTour-10,name="Vinyl",avatar=11,text=TT("Какой стол сейчас в эфире?","Which table is on air?")},
                new ChatLine{id=2,ts=NowTour-5,name="Arcade",avatar=3,text=TT("Сейчас первый, скоро финал!","Table 1 now, finals coming up!")}};
            e.messages=new[]{new ChatLine{id=1,ts=NowTour,name="Arcade",avatar=3,text=TT("Подтвердите готовность на столе 2.","Check in at table 2.")}};
            TourTab("overview");Capture("cup-two-chats");
            if(tourChatPanel.Children.Count!=2||TourChatTarget(e)!="spectators")throw new InvalidDataException("Public chat");
            tourEntry.Text="Public";
            tourChannel="players";TourRender();
            if(tourEntry.Text!=""||tourChatPanel.Children.Count!=1)throw new InvalidDataException("Private channel isolation");
            tourEntry.Text="Private";Capture("cup-private");
            tourSentKey=tourChatKey;tourSent="Private";tourEntry.Text="Private edits";
            var keep=e.matches;
            e.matches=Enumerable.Range(1,4).Select(n=>Pair(n,"upper",1,n,2*n-2,2*n-1,"playing",n%2,0)).ToArray();
            foreach(var m in e.matches){m.table=m.id;m.watchers=m.id+1;m.liveSince=NowTour-75*m.id;}
            TourTab("live");Capture("cup-live");
            if(directorClocks.Count!=4||directorClocks.Any(c=>c.Value.Text=="—"||c.Value.Text=="00:00"))
                throw new InvalidDataException("Elapsed table clocks");
            if(tourEntry.Text!="Public"||TourChatTarget(e)!="spectators"||tourChatPanel.Children.Count!=2)
                throw new InvalidDataException("Live public chat");
            if(WatchClosedByUser(true,"A","A")||WatchClosedByUser(false,"B","A")||!WatchClosedByUser(false,"A","A"))
                throw new InvalidDataException("Stale unsubscribe on table change");
            tourOverlayRequest=true;TourReply("get",new LobbyState{error="tour_access"});
            if(tourEntry?.Text!="Public"||!e.canPlayerChat)throw new InvalidDataException("Background OBS cleared current chat");
            connected=false;tourDesk=e.id;TourStopFromControl();
            DirectorOpen();TourShowOutput();
            if(directorWindow!=null||tourOutput!=null||TourIsWatching(e))throw new InvalidDataException("Stopped feed reopened while offline");
            if(!tourLeavePending||tourDesk!=e.id)throw new InvalidDataException("Disconnected leave lost");
            connected=true;TourStreamChanged(null,null);
            if(tourLeavePending||tourDesk!="")throw new InvalidDataException("Unconfirmed exit after reconnect");
            TourReply("chat",new LobbyState{tourney=e});
            if(tourEntry.Text!="Public")throw new InvalidDataException("Cross-channel acknowledgement");
            TourTab("overview");
            if(tourEntry.Text!="Private edits")throw new InvalidDataException("Late send clobbered draft");
            tourSentKey=tourChatKey;tourSent=tourEntry.Text;
            TourTab("live");TourReply("chat",new LobbyState{tourney=e});TourTab("overview");
            if(tourEntry.Text!="")throw new InvalidDataException("Stale draft after acknowledged send");
            tourEntry.Text="Not for spectators";var removed=tourEntry;
            var other=tourJson.Deserialize<TourEvent>(tourJson.Serialize(e));
            other.role="";other.canPlayerChat=false;other.chatChannel="spectators";
            other.messages=e.publicMessages;other.publicMessages=Array.Empty<ChatLine>();
            TourReply("get",new LobbyState{tourney=other});
            if(removed.IsEnabled||tourEntry.Text!=""||tourDrafts.Count!=0||tourChatPanel.Children.Count!=2)
                throw new InvalidDataException("Private text survived removal");
            tourEvent=e;e.matches=keep;e.dualChat=e.canPlayerChat=false;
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
            CheckTournamentDemoUi();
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
