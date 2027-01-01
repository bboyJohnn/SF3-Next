using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Next {
internal sealed partial class Shell {
    // This view never shares an id, command or feed with a master event.
    TournamentDemo demoCup;
    string demoPanel="bracket",demoLog="";
    long demoUpdate,demoDisplayedRevision;
    TextBlock demoClock;
    bool InDemo(TourEvent e)=>tourView=="demo"&&demoCup!=null&&ReferenceEquals(demoCup.Event,e);
    void DemoEnter(bool run,bool participant=false){
        if(tourView!="demo"&&tourBusy&&(tourCodeEntry||tourFocus!="")){
            TourNotice(TT("Дождитесь открытия турнира.","Please wait for the tournament to open."));return;
        }
        CancelTourReturn();
        tourFocus=tourPendingOpen=tourBracketId=tourMessage="";
        tourCodeEntry=false;
        // An online scoreboard would otherwise retain its last real score
        // while background tournament polling is suspended in the rehearsal.
        tourBroadcast?.Close();
        if(tourView!="demo")tourOutput?.Close();
        var setup=participant&&demoCup?.Event.state=="open"?demoCup.Event:null;
        DemoExit();
        seedPerson="";
        demoRole=participant?"player":"owner";
        demoDetail=0;tourMoreOpen=false;
        manageTree=false;directorInline=directorPick=0;directorWindow?.Close();
        demoMain=0;demoSingle=false;demoProblem=null;
        demoEpoch=NowTour;demoBorn=age.ElapsedMilliseconds;
        demoCup=new TournamentDemo(demoEpoch,DemoRecording.Duration,participant);
        if(setup!=null){
            demoCup.Configure(setup.tables,setup.ft,setup.finalFt);
            demoCup.Event.previewSeeds=setup.previewSeeds;
            demoCup.Event.manualDraw=setup.manualDraw;
            demoCup.Event.artHash=setup.artHash;
        }
        manageScope="";manageExtra=0;managePick="";
        demoLog="";demoPanel=participant?"overview":run?"bracket":"staff";tourView="demo";
        if(run)demoCup.Act("start",DemoNow);
        else if(!participant)demoCup.Act("freeze_start",DemoNow);
        TourRender();
    }
    void DemoTab(string tab,int pick=0){
        if(tourView!="demo"||demoCup==null||!DemoStaff&&(tab=="staff"||pick>0))return;
        if(tab!="sets")demoDetail=0;
        demoPanel=tab;tourMessage="";demoLog="";
        if(tab=="live")demoFailures.Clear();
        if(pick>0){
            manageTree=false;directorInline=0;manageExtraEvent=demoCup.Event.id;
            manageExtra=pick;manageRoster=false;managePage=0;manageFilter="";
            managePick="";demoPanel="staff";
        }
        TourRender();
    }
    void DemoCommand(string op,string receipt,int match=0,string player="",int game=0,string text=""){
        if(tourView!="demo"||demoCup==null)return;
        if(!DemoStaff&&op!="step"&&op!="join"&&op!="check"&&op!="leave"&&op!="ready"&&op!="dispute"&&op!="reconnect")return;
        if(!DemoStaff&&op!="step"&&demoRole!="player")return;
        if(!DemoStaff&&(op=="dispute"||op=="reconnect")&&!demoCup.Event.matches.Any(m=>m.id==match&&DemoHas(m,DemoIdentity)))return;
        var error=demoCup.Act(op,DemoNow,match,player,game,text);
        if(!string.IsNullOrEmpty(error)){
            TourRender(true);TourNotice(TourError(error));return;
        }
        demoLog=receipt;tourMessage="";
        if(op=="ready"&&DemoParticipant){demoPanel="live";demoMain=match;}
        if(match!=0&&op!="step")manageExtra=0;
        TourRender(true);
    }
    void DemoTick(){
        if(demoCup==null||page!="Tournaments"||tourView!="demo"||age.ElapsedMilliseconds<demoUpdate)return;
        demoUpdate=age.ElapsedMilliseconds+100;
        var e=demoCup.Event;
        demoCup.Tick(DemoNow);
        if(e.revision!=demoDisplayedRevision){
            if(demoLog!=""&&!e.matches.Any(m=>m.reason=="reconnect"&&m.state=="called"))demoLog="";
            TourRender(true);
        }
        else if(demoClock!=null)demoClock.Text=DemoStatus(e);
    }
    string DemoStatus(TourEvent e){
        if(e.state=="open")return e.startHeld?TT("Старт отложен","Start on hold"):TT("Старт через ","Starts in ")+DemoRemaining(e.start);
        if(e.state=="paused")return e.frozen?TT("Все бои остановлены","All sets suspended"):TT("Вызовы приостановлены","Calls paused");
        if(e.state!="live")return TourState(e);
        int played=e.matches.Count(m=>m.state=="done"||m.state=="bye");
        return TT("Сыграно ","Finished ")+played+" / "+e.matches.Length+"     ·     "+TT("За столами ","Playing ")+e.matches.Count(m=>m.state=="playing")+" / "+e.tables;
    }
    FrameworkElement DemoView(){
        var e=demoCup.Event;
        demoDisplayedRevision=e.revision;
        e.name=TT("Тестовый турнир","Demo tournament");
        e.ownerName="SF3 Next";
        e.description=TT("Одна сетка на вылет и матч за бронзу. Бои из локальных записей. Рейтинг и профиль не меняются.",
            "Single elimination plus a bronze match. Local recordings only. No ranking or profile changes.");
        bool podium=e.state=="done"&&!demoAwarded;
        if(podium){demoAwarded=true;demoPanel="overview";demoLog="";}
        if(demoPanel=="staff"&&!DemoStaff)demoPanel="overview";
        if(e.state=="cancelled"&&(demoPanel=="live"||demoPanel=="tables"))demoPanel="overview";
        demoClock=TL(DemoStatus(e),14,Green54,true);
        var back=TA("‹   "+Lang.Get("Турниры"),TourHome);
        var ops=TH();
        void Button(string caption,string name,Action fn,bool active=false){
            ops.Children.Add(DemoButton(name,caption,fn,active));
        }
        if(TourRunning(e)&&demoPanel!="staff"&&DemoStaff){
            if(e.state=="live")Button(TT("Пауза","Pause"),"pause",()=>DemoCommand("freeze",TT("Пауза","Paused")));
            else Button(TT("Продолжить","Resume"),"resume",()=>DemoCommand("resume",TT("Турнир продолжается","Resumed")),true);
        }
        if((e.state=="live"&&e.matches.Any(DemoActive))||(e.state=="open"&&!e.startHeld)){
            Button(TT("Дальше  ›","Next  ›"),"step",()=>DemoCommand("step",""));
            var step=(Button)ops.Children[ops.Children.Count-1];
            step.ToolTip=TT("Перейти к следующему событию. Если пропустить срок ответа, будет засчитана неявка.",
                "Skip to the next event. Missing a deadline counts as a no-show.");
        }
        Button(TT("С регистрации","From sign-up"),"signup",()=>DemoReset(false,true),!demoCup.Interactive);
        Button(TT("До старта","Pre-start"),"open",()=>DemoReset(false));
        Button(TT("Начать заново","Reset"),"reset",()=>DemoReset(true));
        var title=TG("Auto 12 * Auto",back,null,TS(TL(e.name,21,White54,true),demoClock),ops);
        var links=new WrapPanel();
        void Link(string key,string name)=>links.Children.Add(DemoSwitch(key,name,demoPanel==key,()=>DemoTab(key)));
        Link("overview",TT("Обзор","Overview"));
        Link("bracket",TT("Сетка","Bracket"));
        Link("players",TT("Участники","Players"));
        Link("tables",TT("Столы","Tables"));
        Link("sets",TT("Матчи","Matches"));
        Link("live",TT("Эфир","Live")+"  ·  "+e.matches.Count(m=>m.state=="playing"));
        Link("chat",TT("Чат","Chat"));
        if(DemoStaff)Link("staff",TT("Управление","Manage"));
        var head=TS(title,TM(TG("* 10 Auto",links,null,DemoRoles()),0,9,0,9));
        if(demoRole=="viewer"&&e.state=="open"){
            var label=TL(demoFollowing?TT("Вы записаны зрителем. Напомним при старте.","We will notify you when the event starts."):
                TT("Зрителям не нужно подтверждать участие.","Viewers don't need to check in."),14,demoFollowing?Green54:Dim54);
            head.Children.Add(TM(TG("* Auto",label,ViewerSignup(e)),4,0,0,6));
        }
        else if(demoRole=="player")head.Children.Add(DemoParticipantBar(e));
        else if(demoCup.Interactive&&e.joined&&TourRunning(e)){
            var me=e.players.First(p=>p.id=="demo-1");
            var auto=DemoButton("auto",demoCup.AutoReady?TT("Отвечать вручную","Confirm manually"):TT("Автоготовность","Auto-ready"),()=>{
                if(!InDemo(e)||demoRole=="player")return;
                demoCup.AutoReady=!demoCup.AutoReady;demoCup.Tick(DemoNow);TourRender(true);
            });
            var request=demoCup.Prompt();
            var state=demoCup.AutoReady?TT("Подтверждает автоматически","Auto-ready"):
                request!=null?TT("Подтвердите вызов в роли игрока","Switch to Player to accept the call"):
                TourStatus(me.online?me.status:"offline");
            var label=TL("Skyline    ·    "+state,13,request==null?Dim54:Gold54,true);
            var extra=!me.online&&demoLog.StartsWith(me.name,StringComparison.Ordinal)?"":demoLog;
            head.Children.Add(TM(TG("Auto 12 * Auto",label,null,TL(extra,13,Ice54),auto),4,0,0,5));
        }
        else if(demoPanel!="live"&&demoLog!=""&&TourRunning(e)){
            var line=TL(demoLog,13,Ice54,true);line.ToolTip=demoLog;
            head.Children.Add(TM(line,3,0,0,7));
        }
        DemoPrepareView(e);
        DemoSocialSync(e);
        FrameworkElement content;
        if(demoPanel=="staff")content=TourManage(e);
        else if(demoPanel=="overview")content=DemoOverview(e);
        else if(demoPanel=="players")content=DemoPeople(e);
        else if(demoPanel=="chat")content=TG("* 14 248",DemoChat(e),null,DemoRoster(e));
        else if(demoPanel=="live")content=DemoLive(e);
        else if(e.state=="open"&&demoPanel=="bracket")content=SeedBoard(e);
        else if(e.state=="open"||e.state=="cancelled"){
            var box=TS(TL(DemoStatus(e),22,Gold54,true),TM(TL(e.state=="open"?
                TT("Здесь появятся пары после жеребьёвки.","Matches appear here after the draw."):
                TT("Нажмите «Начать заново», чтобы повторить турнир.","Press Reset to run another tournament."),15,Dim54),0,8));
            box.HorizontalAlignment=HorizontalAlignment.Center;content=box;
        }else if(demoPanel=="tables")content=DemoTables(e);
        else if(demoPanel=="sets")content=DemoRoundLog(e);
        else{
            var draw=TournamentBracket(e,m=>DemoInspect(e,m));
            content=TD(null,draw,TM(TL(DemoStaff?
                TT("Выберите пару для судейства. В «Управлении» можно открыть бой прямо рядом с сеткой.",
                    "Select a pair to make a ruling. Open Manage to watch next to the bracket."):
                TT("Выберите пару в сетке для просмотра боя или результата.","Select a pair to watch or review the result."),13,Dim54),4,8));
        }
        if(podium&&!Preview)content.Loaded+=(s,a)=>{if(InDemo(e))TourVictory();};
        return TD(head,content);
    }
    FrameworkElement DemoTables(TourEvent e){
        var rows=TS();
        rows.VerticalAlignment=VerticalAlignment.Top;
        for(int i=1;i<=e.tables;i++){
            int seat=i;
            var m=e.matches.FirstOrDefault(x=>x.table==seat&&(x.state=="called"||x.state=="playing"));
            var table=TL(Lang.Get("Стол")+" "+i,16,Ice54,true);
            if(m==null){
                rows.Children.Add(TM(TB(TG("120 *",table,TL(TT("Свободен","Open"),16,Dim54)),Surface54,17),0,0,8,8));
                continue;
            }
            var p1=TL(TourName(e,m.left),18,White54,true);
            var p2=TL(TourName(e,m.right),18,White54,true);p2.TextAlignment=TextAlignment.Right;
            var score=TL(m.leftWins+"   :   "+m.rightWins,21,Gold54,true);score.TextAlignment=TextAlignment.Center;
            var name=TL((m.reason=="reconnect"?TT("Обрыв связи","Disconnected"):TourStatus(m.state))+"   ·   FT"+m.target,13,m.state=="playing"?Green54:Dim54,true);
            var select=DemoStaff?ManageButton(TT("Управлять","Manage"),()=>DemoTab("staff",m.id)):null;
            var watch=DemoWatchButton(m);
            var pair=TG("150 * 100 * 78 Auto Auto",TS(table,name),p1,score,p2,DirectorClock(m),watch,select);
            rows.Children.Add(TM(TB(pair,Surface54,16),0,0,8,8));
        }
        foreach(var m in e.matches.Where(x=>x.state=="held"||x.state=="review"))
            rows.Children.Add(ManageButton("#"+m.id+"    "+TourName(e,m.left)+"   /   "+TourName(e,m.right)+"    ·    "+TourStatus(m.state),()=>DemoInspect(e,m)));
        if(e.state=="done")rows.Children.Add(TournamentPodium(e));
        return tourScroll=TScroll(rows);
    }
}
}
