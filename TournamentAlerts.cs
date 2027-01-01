using System;
using System.IO;
using System.Linq;
using System.Media;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media.Effects;

namespace Next {
internal sealed partial class Shell {
    // All lobby snapshots carry the same call until it is answered or withdrawn.
    // Time samples and unrelated tournament revisions must not reopen a dismissed prompt.
    TourCall tourCall;
    string tourAlertKey="",tourAlertSeen="",tourAlertDismissed="",tourAlertLanguage="";
    string tourAlertQueued="",tourAlertSending="",tourAlertError="";
    Border tourPopup;
    Button tourAlertAccept;
    TextBlock tourAlertTimer,tourAlertHint;

    static bool TourCheckHeld(TourCall c)=>c.state=="check"&&c.startHeld;
    static string TourAlertStage(TourCall c){
        string round=c.round>0?TT("Раунд ","Round ")+c.round:"";
        string stage;
        switch(c.stage){
            case "final":return TT("Гранд-финал • за 1-е место","Grand final • first place");
            case "reset":return TT("Решающий финал • за 1-е место","Grand final reset • first place");
            case "bronze":return TT("Матч за 3-е место","Third-place match");
            case "upper":stage=c.finalStage?(c.format=="de"?TT("Финал верхней сетки","Winners’ final"):
                TT("Финал • за 1-е место","Final • first place")):TourStage(c.stage);break;
            case "lower":stage=c.finalStage?TT("Финал нижней сетки","Losers’ final"):TourStage(c.stage);break;
            case "group":stage=TourStage(c.stage)+(c.group>0?" "+c.group:"");break;
            case "rr":case "swiss":stage=TourKind(c.stage);break;
            default:return round;
        }
        return stage+(round==""?"":"   ·   "+round);
    }
    static string TourAlertExplanation(TourCall c){
        if(c.state=="check")return c.listed?
            TT("Вы в резерве. Подтвердите участие, чтобы занять место, если оно освободится.",
               "You’re on the waitlist. Check in to be eligible for a free spot."):
            TT("Подтвердите участие до старта, чтобы попасть в сетку турнира.",
               "Check in before the start to enter the bracket.");
        if(c.replayGame>0)return TT("Судья назначил переигровку с игры №","The referee ordered a replay from game ")+c.replayGame+
            TT(". Подтвердите готовность заново.",". Confirm you’re ready again.");
        switch(c.reason){
            case "restart_set":return TT("По решению судьи серия начнётся заново со счёта 0 : 0. Подтвердите готовность.",
                                         "The referee restarted the set at 0–0. Confirm you’re ready.");
            case "replay":return TT("Судья назначил переигровку. Подтвердите готовность заново.",
                                    "The referee ordered a replay. Confirm you’re ready again.");
            case "reconnect":return TT("Связь прервалась. Подтвердите готовность, чтобы продолжить с сохранённым счётом.",
                                       "The connection dropped. Ready up again to resume from the confirmed score.");
            case "game_loss":return TT("Судья присудил техническое поражение в игре. Подтвердите готовность продолжить серию.",
                                       "The referee awarded a game loss. Ready up to continue the set.");
            case "extend":return TT("Время на ответ продлено. Подтвердите готовность заново.",
                                    "The deadline was extended. Confirm you’re ready again.");
            case "release":return TT("Матч снят с паузы. Подтвердите готовность к бою.",
                                     "The match is off hold. Confirm you’re ready to play.");
            default:return TT("Матч начнётся, когда оба игрока подтвердят готовность.",
                              "The match will start when both players are ready.");
        }
    }

    void TourAlert(TourCall c){
        SyncTourTime(c?.now??0);
        if(c!=null&&(c.ready||string.IsNullOrEmpty(c.id)||c.state!="check"&&(c.state!="called"||c.match<=0)))c=null;
        // An older master can supply a plain call. Only borrow details from the
        // exact same pairing and deadline, never from a previous round.
        var e=tourEvent;
        if(c!=null&&c.state=="called"&&string.IsNullOrEmpty(c.stage)&&e?.id==c.id){
            var m=e.matches.FirstOrDefault(x=>x.id==c.match&&x.state=="called"&&x.until==c.until&&TourIn(x)&&
                (x.left==TourMe?x.right:x.left)==c.opponentId);
            if(m!=null){
                c.stage=m.stage;c.group=m.group;c.round=m.round;c.format=e.format;c.table=m.table;c.maxPing=e.maxPing;
                c.finalStage=(m.stage=="upper"||m.stage=="lower")&&!e.matches.Any(x=>x.stage==m.stage&&x.round>m.round);
                c.reason=m.reason;c.myWins=m.left==TourMe?m.leftWins:m.rightWins;c.otherWins=m.left==TourMe?m.rightWins:m.leftWins;
            }
        }
        string key=c==null?"":string.Join("/",TourMe,c.id,c.state,c.match,c.opponentId,c.until,c.reason,
            c.replayGame,c.myWins,c.otherWins,c.table,c.listed,c.startHeld,c.stage,c.round,c.group,c.finalStage);
        if(key!=tourAlertKey){
            RemoveTourPopup();tourAlertKey=key;tourAlertError="";
            if(c==null)tourAlertSeen=tourAlertDismissed="";
        }
        tourCall=c;
        TourAlertTick();
    }
    void RemoveTourPopup(){
        tourAlertQueued="";
        if(tourPopup!=null)Q<Grid>("CanvasRoot").Children.Remove(tourPopup);
        tourPopup=null;tourAlertTimer=tourAlertHint=null;tourAlertAccept=null;
    }
    void DismissTourAlert(){
        tourAlertDismissed=tourAlertKey;
        RemoveTourPopup();
    }
    bool TourCanPrompt(TourCall c)=>c!=null&&connected&&hall?.tourVersion==1&&!hall.viewerOnly&&
        !closing&&!quitting&&current==null&&offer==null&&!InvitationOpen&&!IsBindingControl&&
        (c.until>NowTour||TourCheckHeld(c));
    string TourAlertBlock(TourCall c){
        if(c.state=="check")return "";
        if(IsViewing||changingView||tourLeavePending)return TT("Сначала завершите просмотр матча.","Stop spectating before you ready up.");
        if(AtSpace||spacePending||SearchBusy||myTable!=null||tablePending||placing)return TourError("tour_busy");
        if(c.maxPing>0&&TourReadyPing(c.opponentId)<0)return TT("Измеряем пинг до соперника…","Measuring ping to your opponent…");
        return "";
    }
    void TourAlertTick(){
        if(!connected)tourCall=null;
        var c=tourCall;
        if(!TourCanPrompt(c)||tourAlertKey==tourAlertDismissed){RemoveTourPopup();return;}
        if(viewerAlert!=null)HideViewerAlert();
        if(tourPopup==null||tourAlertLanguage!=Lang.Code){
            RemoveTourPopup();BuildTourPopup(c);
            if(tourAlertSeen!=tourAlertKey){
                tourAlertSeen=tourAlertKey;
                if(!Preview&&!Testing)SystemSounds.Asterisk.Play();
            }
        }
        if(!TourCheckHeld(c))tourAlertTimer.Text=TourClock(c.until,c.reason=="reconnect");
        string block=TourAlertBlock(c);
        if(block!="")tourAlertQueued="";
        bool submitting=tourAlertQueued!=""||tourAlertSending==tourAlertKey;
        tourAlertAccept.IsEnabled=!submitting&&block=="";
        string hint=submitting?TT("Отправляем подтверждение…","Sending confirmation…"):block!=""?block:tourAlertError;
        tourAlertHint.Text=hint;
        tourAlertHint.Visibility=hint==""?Visibility.Collapsed:Visibility.Visible;
        // Let any in-flight poll finish first. A replacement call or an expired
        // deadline cancels this click instead of accepting a new opponent.
        if(tourAlertQueued!=tourAlertKey||tourBusy||pending!=0||wire==null||Preview)return;
        tourAlertQueued="";tourAlertSending=tourAlertKey;
        if(c.state=="check")TourSend("check",new{id=c.id});
        else TourSend("ready",new{id=c.id,match=c.match,ping=TourReadyPing(c.opponentId)});
    }
    bool TourAlertReply(LobbyState reply){
        if(tourAlertSending=="")return false;
        string key=tourAlertSending;tourAlertSending="";
        if(reply!=null&&string.IsNullOrEmpty(reply.error))return false;
        if(tourAlertKey==key){
            tourAlertError=TourError(reply?.error??"network");
            TourAlertTick();
        }
        nextPoll=0;
        return true;
    }

    StackPanel TourAlertBody(TourCall c,out string title,bool demo=false){
        bool check=c.state=="check";
        title=check?(c.listed?TT("Подтвердите место в резерве","Waitlist check-in"):TT("Подтвердите участие","Tournament check-in")):
            c.reason=="replay"||c.reason=="restart_set"||c.replayGame>0?TT("Переигровка","Tournament replay"):
            c.reason=="reconnect"?TT("Вернитесь в матч","Resume your match"):TT("Вызов на турнирный матч","Tournament match call");
        var name=TL(demo?TT("Тестовый турнир   ·   Skyline","Demo tournament   ·   Skyline"):c.name,17,White54,true,true);
        var heading=TM(TS(TL(title,21,Gold54,true,true),TM(name,0,4)),12);
        var body=TS(TG("48 *",TourEmblem(0,44),heading));
        if(!check){
            string stage=TourAlertStage(c);
            var pair=TS();
            if(stage!="")pair.Children.Add(TL(stage,16,Ice54,true,true));
            pair.Children.Add(TM(TL(TT("Соперник   ","Opponent   ")+c.opponent,20,White54,true,true),0,3));
            string meta=TT("Матч №","Match #")+c.match+(c.table>0?TT("   ·   Стол ","   ·   Table ")+c.table:"")+
                (c.target>0?"   ·   FT"+c.target:"");
            pair.Children.Add(TM(TL(meta,14,Dim54),0,4));
            if(c.myWins+c.otherWins>0||c.reason=="reconnect"||c.replayGame>0)
                pair.Children.Add(TM(TL(TT("Счёт (вы — соперник)    ","Score (you – opponent)    ")+c.myWins+" : "+c.otherWins,14,White54,true),0,5));
            body.Children.Add(TM(TB(pair,Ink54,14),0,16));
        }
        body.Children.Add(TM(TL(TourAlertExplanation(c),16,White54,false,true),0,15));
        return body;
    }
    void BuildTourPopup(TourCall c){
        string key=tourAlertKey;
        bool check=c.state=="check",held=TourCheckHeld(c);
        var body=TourAlertBody(c,out var title);
        tourAlertTimer=TL("",19,Gold54,true);
        AutomationProperties.SetAutomationId(tourAlertTimer,"TournamentAlertTimer");
        string deadline=held?TT("Организатор отложил старт","The organizer postponed the start"):
            TT("Ответ до ","Respond by ")+TourDate(c.until).ToString("HH:mm:ss")+TT(" по местному времени"," local time");
        body.Children.Add(TM(TG("* Auto",TL(deadline,14,Ice54,true,true),tourAlertTimer),0,12));
        tourAlertHint=TM(TL("",14,Gold54,false,true),0,8);
        body.Children.Add(tourAlertHint);
        // Keep the existing page and keyboard focus until the player chooses an action.
        bool Active()=>key==tourAlertKey&&tourPopup!=null&&TourCanPrompt(tourCall);
        var later=TA(TT("Скрыть","Dismiss"),()=>{if(Active())DismissTourAlert();});
        var open=TA(TT("К турниру","Open event"),()=>{
            if(!Active())return;
            DismissTourAlert();
            CloseSocial();ClosePlayerCard();CloseProfile();CloseEmotes();
            tourView="list";tourBracketId="";tourNext=age.ElapsedMilliseconds+2500;
            ShowPage("Tournaments");TourOpen(c.id);
        });
        tourAlertAccept=TA(check?TT("Подтвердить","Check in"):TT("Готов к бою","Ready to play"),()=>{
            if(!Active()||!tourAlertAccept.IsEnabled||tourAlertSending==key)return;
            tourAlertQueued=key;tourAlertError="";TourAlertTick();
        },true);
        tourAlertAccept.Margin=new Thickness(10,0,0,0);
        later.Height=open.Height=tourAlertAccept.Height=41;
        AutomationProperties.SetAutomationId(later,"TournamentAlertLater");
        AutomationProperties.SetAutomationId(open,"TournamentAlertOpen");
        AutomationProperties.SetAutomationId(tourAlertAccept,"TournamentAlertConfirm");
        body.Children.Add(TM(TG("Auto Auto *",later,open,tourAlertAccept),0,18));
        tourPopup=TB(body,Surface54,22,12,Gold54);
        tourPopup.Width=504;tourPopup.HorizontalAlignment=HorizontalAlignment.Center;tourPopup.VerticalAlignment=VerticalAlignment.Center;
        tourPopup.Effect=new DropShadowEffect{BlurRadius=36,ShadowDepth=8,Opacity=.65};
        tourAlertLanguage=Lang.Code;
        AutomationProperties.SetAutomationId(tourPopup,"TournamentAlert");
        AutomationProperties.SetName(tourPopup,title+" · "+c.name);
        Grid.SetRowSpan(tourPopup,3);Panel.SetZIndex(tourPopup,515);
        Q<Grid>("CanvasRoot").Children.Add(tourPopup);
    }

    void CheckTournamentAlerts(TourEvent e){
        if(!Preview||wire!=null||tourCall!=null)throw new InvalidOperationException("Local preview only");
        var previous=tourEvent;
        string view=tourView,prior=page;
        long server=tourServerTime,at=tourServerAt;
        const long now=1700000000;
        void Require(bool ok,string test){
            if(!ok||wire!=null)throw new InvalidDataException("Tournament alert: "+test);
        }
        try{
            tourEvent=e;tourView="event";ShowPage("Tournaments");
            var check=new TourCall{id=e.id,name=e.name,state="check",now=now,until=now+120,listed=true};
            TourAlert(check);ui.UpdateLayout();
            Require(tourPopup?.IsVisible==true&&tourAlertTimer.Text=="02:00"&&tourAlertAccept.IsEnabled,"check-in inside event");
            Capture("tournament-check-in");
            var popup=tourPopup;
            TourRender(true);TourAlert(check);
            Require(tourPopup==popup&&NavScope()==tourPopup,"duplicate while viewing event");
            (FindControl(tourPopup,"TournamentAlertLater") as Button).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            TourAlert(check);
            Require(tourPopup==null,"dismissal");
            check.until=now-60;TourAlert(check);Require(tourPopup==null,"expired check-in");
            check.startHeld=true;TourAlert(check);
            Require(tourPopup!=null&&tourAlertTimer.Text==""&&tourAlertAccept.IsEnabled,"postponed start");
            var call=new TourCall{id=e.id,name=e.name,state="called",now=now,until=now+300,match=6,table=2,
                opponent="Onyx",opponentId="id5",target=3,stage="upper",round=2,format="de"};
            TourAlert(call);
            Require(tourPopup!=null&&TourAlertStage(call).Contains("2"),"round");
            var oldButton=tourAlertAccept;
            oldButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Require(tourAlertQueued!=""&&!tourAlertAccept.IsEnabled,"single decision");
            call.reason="replay";call.replayGame=2;call.myWins=1;call.stage="bronze";TourAlert(call);
            oldButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Require(tourAlertQueued==""&&tourAlertAccept.IsEnabled&&TourAlertExplanation(call).Contains("2")&&
                TourAlertStage(call)==TT("Матч за 3-е место","Third-place match"),"replacement and ruling");
            Capture("tournament-replay");
            call.replayGame=0;call.myWins=0;call.reason="restart_set";call.stage="final";TourAlert(call);
            Require(TourAlertExplanation(call).Contains("0")&&TourAlertStage(call).Contains(TT("Гранд","Grand")),"new set in final");
            call.reason="reconnect";call.until=now+60;call.stage="reset";tourServerAt=age.ElapsedMilliseconds;TourAlert(call);
            Require(tourAlertTimer.Text=="01:00"&&TourAlertStage(call).Contains(TT("Решающий","reset")),"final reset");
            call.ready=true;TourAlert(call);Require(tourPopup==null,"already ready");
            call.ready=false;call.maxPing=100;TourAlert(call);
            Require(tourPopup!=null&&!tourAlertAccept.IsEnabled,"missing ping");
            tourServerAt-=61000;TourAlertTick();Require(tourPopup==null,"expired");
            TourAlert(null);
        }finally{
            TourAlert(null);tourServerTime=server;tourServerAt=at;
            tourView=view;tourEvent=previous;ShowPage(prior);
        }
        CheckViewerSignup();
    }
}
}
