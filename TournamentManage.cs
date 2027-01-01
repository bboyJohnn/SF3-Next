using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Next {
internal sealed partial class Shell {
    // Limit WPF work on a refresh even with a full 128-player bracket.
    const int ManagePageSize=12;
    string manageScope="", manageFilter="", managePending="", managePendingId="", manageReceipt="";
    bool manageRoster;
    string managePick="",managePickEvent="";
    void ManageParticipant(string id){
        managePick=id;managePickEvent=tourEvent.id;TourTab("staff");
    }
    int managePage;
    readonly List<KeyValuePair<TourMatch,TextBlock>> manageTimers=new List<KeyValuePair<TourMatch,TextBlock>>();

    void TourManageClearTimers(){manageTimers.Clear();DirectorResetView();}
    void TourManageTick(){
        DirectorTick();
        if(page!="Tournaments")return;
        if(tourView=="demo"){
            if(demoPanel!="staff"||demoCup?.Event.state!="live")return;
        }else if(tourTab!="staff"||tourView!="event"||tourEvent?.state!="live")return;
        foreach(var timer in manageTimers){
            var value=tourView=="demo"?DemoRemaining(timer.Key.until):TourClock(timer.Key.until,timer.Key.reason=="reconnect");
            if(timer.Value.Text!=value)timer.Value.Text=value;
        }
    }
    void TourManageReply(string op,LobbyState reply){
        if(op!=managePending)return;
        managePending="";
        if(reply?.tourney?.id==managePendingId&&tourEvent?.id==managePendingId&&
            string.IsNullOrEmpty(reply.error)&&tourView=="event"&&tourTab=="staff")TourNotice(manageReceipt);
    }

    // A native confirmation runs a nested message loop. While it is open the
    // master may advance a match or another official may already have acted.
    void ManageCommand(TourEvent e,string op,string receipt,string ask="",int match=0,string player="",string text="",int game=0,bool cascade=false){
        if(InDemo(e)){
            if(DemoStaff&&demoPanel=="staff")DemoCommand(op,receipt,match,player,game,text);
            return;
        }
        if(e.id=="local-demo")return;
        if(ask!=""&&!TourConfirm(ask))return;
        if(tourView!="event"||tourTab!="staff"||tourEvent?.id!=e.id||tourEvent.role!=e.role||tourEvent.revision!=e.revision){
            TourNotice(TT("Турнир изменился. Проверьте данные и повторите действие.","The event changed. Check the latest details and try again."));
            return;
        }
        if(tourBusy){TourNotice(TT("Дождитесь ответа сервера.","Waiting for server."));return;}
        managePending=op;managePendingId=e.id;manageReceipt=receipt;
        if(e.controlVersion>=2)TourSend(op,new{id=e.id,match,player,text,rev=e.revision,game,cascade});
        else TourSend(op,new{id=e.id,match,player,text});
        if(tourBusy)TourNotice(TT("Ожидаем подтверждения…","Waiting for confirmation…"));
        else managePending="";
    }
    Button ManageButton(string label,Action action,bool primary=false,bool caution=false){
        var b=TA(label,action,primary);
        b.FontSize=13;b.Height=31;b.Padding=new Thickness(9,1,9,1);
        b.Margin=new Thickness(0,2,5,2);
        if(caution)b.Foreground=BrushOf(Red54);
        return b;
    }
    void ManageSelect(bool roster,string filter="",int pageNumber=0){
        managePick="";manageExtra=0;manageExtraTab="";
        manageTree=false;directorInline=0;manageRoster=roster;manageFilter=filter;managePage=pageNumber;
        TourRender();
    }
    FrameworkElement TourManage(TourEvent e){
        if(!TourStaff(e)&&e.role!="stream")return TL(TT("Доступ к управлению закрыт.","You no longer have management access."),15,Dim54);
        bool open=e.state=="open",running=TourRunning(e),closed=!open&&!running;
        string scope=e.id+"/"+TourMe+"/"+e.role+"/"+(open?"open":closed?"closed":"live");
        if(manageExtraEvent!=e.id||closed)manageExtra=0;
        if(manageScope!=scope){
            manageScope=scope;manageExtraTab="";manageTree=false;directorInline=directorPick=0;manageRoster=open;manageFilter="";managePage=0;
        }
        if(managePick!=""&&(managePickEvent!=e.id||!e.players.Any(p=>p.id==managePick))){managePick="";manageFilter="";}
        if(managePick!=""){
            manageExtraTab="";manageTree=false;manageRoster=true;manageFilter="selected";managePage=0;
        }
        int checkedMain=e.players.Count(p=>p.@checked&&!p.listed);
        int checkedWait=e.players.Count(p=>p.@checked&&p.listed);
        int signed=Math.Min(e.capacity,checkedMain+checkedWait);
        int active=e.matches.Count(m=>m.state=="playing");
        int review=e.matches.Count(m=>m.state=="review");
        var commands=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};
        string guidance;
        if(open){
            string when=e.checkMinutes==0?TT("Автоподтверждение","Automatic check-in"):
                TT("Подтверждение с ","Check-in from ")+TourDate(e.start-e.checkMinutes*60L).ToString("dd.MM  HH:mm");
            guidance=when+"    ·    "+TT("Подтвердили ","Checked in ")+checkedMain+"/"+e.count+
                TT("   +   резерв ","   +   waitlist ")+checkedWait+"/"+e.waiting;
            if(e.role=="owner"){
                string explain=TT("В сетку попадут только подтвердившие участие, свободные от других турниров. Свободные места займёт резерв.",
                    "Only checked-in players available for this event can enter. The waitlist fills vacancies.");
                var start=ManageButton(TT("Начать сейчас","Start now"),()=>ManageCommand(e,"start",TT("Турнир начался.","Event started."),
                    TT("Начать турнир и закрыть регистрацию?","Start the event and close registration?")+"\n\n"+explain),true);
                start.IsEnabled=signed>=2;start.ToolTip=explain;
                AutomationProperties.SetAutomationId(start,"TournamentStartNow");
                commands.Children.Add(start);
                if(e.controlVersion>=2){
                    if(e.startHeld)guidance=TT("Автостарт отложен. ","Auto-start on hold. ")+guidance;
                    var postpone=e.startHeld?
                        ManageButton(TT("Вернуть автостарт","Restore auto-start"),()=>ManageCommand(e,"unfreeze_start",TT("Автостарт включён","Auto-start enabled"),
                            TT("Вернуть запуск по расписанию? Если время уже наступило, турнир начнётся сразу.","Enable auto-start? If the start time has passed the tournament will begin now."))):
                        ManageButton(TT("Отложить старт","Hold start"),()=>ManageCommand(e,"freeze_start",TT("Старт отложен","Start held")));
                    AutomationProperties.SetAutomationId(postpone,"TourHoldStart");
                    commands.Children.Add(postpone);
                }
            }
        }else if(running){
            bool paused=e.state=="paused";
            guidance=TT("Играют ","Playing ")+active+"/"+e.tables+"    ·    "+TT("Ждут вызова ","Queued ")+e.matches.Count(m=>m.state=="queued")+
                "    ·    "+TT("У судьи ","In review ")+review;
            if(TourStaff(e))commands.Children.Add(paused?
                ManageButton(TT("Продолжить","Resume"),()=>ManageCommand(e,"resume",TT("Турнир возобновлён.","Event resumed.")),true):
                ManageButton(TT("Пауза вызовов","Pause calls"),()=>ManageCommand(e,"pause",TT("Вызовы приостановлены.","Calls paused."),
                    TT("Приостановить вызовы и таймеры? Начатые бои продолжатся.","Pause calls and countdowns? Matches in progress will continue."))));
            if(TourStaff(e)&&e.controlVersion>=2&&!e.frozen){
                var freeze=ManageButton(TT("Остановить все бои","Pause all matches"),()=>ManageCommand(e,"freeze",
                    TT("Турнир на паузе","Tournament paused"),TT("Остановить все игры? Сыгранные игры сохранятся. После продолжения игроки снова подтвердят готовность и начнут текущую игру с начала.",
                    "Stop all active games? Confirmed scores stay. On resume players ready up again and restart the interrupted game.")),false,true);
                AutomationProperties.SetAutomationId(freeze,"TourPauseAll");commands.Children.Add(freeze);
            }
            if(e.frozen)guidance=TT("Игры остановлены. Подтверждённый счёт сохранён.","Games suspended. Confirmed scores are preserved.");
        }else guidance=TourState(e)+"    ·    "+TT("Только просмотр","Read only");
        if(!closed&&e.role=="owner")commands.Children.Add(ManageButton(TT("Отменить турнир","Cancel event"),()=>ManageCommand(e,"cancel",
            TT("Турнир отменён.","Event cancelled."),TT("Отменить турнир «","Cancel “")+e.name+TT("»? Все бои остановятся. Это действие необратимо.",
                "”? This ends every match and cannot be undone.")),false,true));
        var heading=TS(TL(TourRole(e.role)+"    /    "+(open?TT("Регистрация","Registration"):TourState(e)),16,Ice54,true),
            TM(TL(guidance,13,Dim54,false,true),0,3));
        if(open&&signed<2)heading.Children.Add(TL(TT("Для старта нужны минимум два подтверждения.","At least two check-ins are required to start."),13,Gold54));
        var headRow=TG("* Auto",TM(heading,0,0,10),commands);
        var header=TB(InDemo(e)&&open?(FrameworkElement)TS(headRow,DemoSettings(e)):headRow,Ink54,10);
        var tabs=TH(TLink(TT("Участники","Players")+"  "+e.players.Length,()=>ManageSelect(true),manageRoster),
            TLink(TT("Матчи","Matches")+"  "+e.matches.Length,()=>ManageSelect(false),!manageRoster&&!manageTree&&manageExtraTab==""));
        void ExtraTab(string id,string title){
            var tab=TLink(title,()=>{manageExtraTab=id;manageRoster=manageTree=false;managePick="";directorInline=manageExtra=0;TourRender();},manageExtraTab==id);
            AutomationProperties.SetAutomationId(tab,"Manage_"+id);
            tabs.Children.Add(tab);
        }
        if(DrawOwner(e))ExtraTab("draw",TT("Расстановка","Draw"));
        if(!closed&&e.role=="owner"&&(InDemo(e)||e.artVersion==1))ExtraTab("art",TT("Оформление","Artwork"));
        if(e.matches.Length>0){
            var branch=TLink(TT("Сетка","Bracket"),()=>DirectorTree(e),manageTree);
            AutomationProperties.SetAutomationId(branch,"DirectorTree");
            tabs.Children.Add(branch);
        }
        if(running&&review>0&&TourStaff(e)){
            var disputes=ManageButton(TT("На разборе","Review cases")+"  "+review,()=>ManageSelect(false,"review"),false,true);
            tabs.Children.Add(disputes);
        }
        if(!manageTree&&!manageRoster&&manageExtraTab!=""&&!closed&&e.role=="owner")
            return TD(TS(header,TM(tabs,0,8,0,7)),manageExtraTab=="draw"?SeedBoard(e,DrawView.Manage):ArtEditor(e));
        if(manageTree&&e.matches.Length>0)
            return TD(TS(header,TM(tabs,0,8,0,7)),DirectorPanel(e,closed));
        var filters=new WrapPanel();
        var rows=new StackPanel();
        int count;
        void Filter(string key,string name,int n){
            var b=TLink(name+"  "+n,()=>ManageSelect(manageRoster,key),manageFilter==key);
            b.Height=29;b.FontSize=13;b.Padding=new Thickness(8,1,8,1);b.Margin=new Thickness(0,0,5,3);
            AutomationProperties.SetAutomationId(b,"TournamentFilter"+(manageRoster?"Player":"Match")+(key==""?"All":key));
            filters.Children.Add(b);
        }
        if(manageRoster){
            var roster=e.players.OrderBy(p=>p.listed).ThenBy(p=>p.name).ToArray();
            Func<TourPlayer,bool> include=p=>true;
            void People(string key,string name,Func<TourPlayer,bool> accept){
                Filter(key,name,roster.Count(accept));if(manageFilter==key)include=accept;
            }
            People("",TT("Все","All"),p=>true);
            if(open){
                People("pending",TT("Не подтвердили","Not checked in"),p=>!p.@checked);
                People("confirmed",TT("Подтвердили","Checked in"),p=>p.@checked&&!p.listed);
                People("wait",TT("Резерв","Waitlist"),p=>p.listed);
            }else People("dq","DQ",p=>p.status=="dq");
            People("staff",TT("Команда","Staff"),p=>p.role!="");
            People("offline",TT("Не в сети","Offline"),p=>!p.online);
            if(managePick!=""){
                include=p=>p.id==managePick;
                filters.Children.Add(ManageButton(TT("Снять выбор","Clear selection"),()=>ManageSelect(true)));
            }
            var results=roster.Where(include).ToArray();
            count=results.Length;
            foreach(var p in ManageSlice(results))rows.Children.Add(ManagePlayer(e,p,closed));
        }else{
            var matches=e.matches.OrderBy(m=>m.state=="review"?0:m.state=="called"?1:m.state=="playing"?2:
                m.state=="held"?3:m.state=="queued"?4:m.state=="waiting"?5:6).ThenBy(m=>m.id).ToArray();
            Func<TourMatch,bool> include=m=>true;
            void Matches(string key,string name,Func<TourMatch,bool> accept){
                Filter(key,name,matches.Count(accept));if(manageFilter==key)include=accept;
            }
            Matches("",TT("Все","All"),m=>true);
            Matches("review",TT("Споры","Review"),m=>m.state=="review");
            Matches("called",TT("Вызов","Called"),m=>m.state=="called");
            Matches("playing",TT("В бою","Playing"),m=>m.state=="playing");
            Matches("held",TT("Отложены","On hold"),m=>m.state=="held");
            Matches("queued",TT("Очередь","Queued"),m=>m.state=="queued");
            Matches("done",TT("Сыграны","Finished"),m=>m.state=="done"||m.state=="bye");
            if(manageExtra>0){
                if(matches.Any(m=>m.id==manageExtra)){
                    include=m=>m.id==manageExtra;
                    filters.Children.Add(ManageButton(TT("Все матчи","All sets"),()=>ManageSelect(false)));
                }else manageExtra=0;
            }
            var results=matches.Where(include).ToArray();
            count=results.Length;
            foreach(var m in ManageSlice(results))rows.Children.Add(ManagePair(e,m,closed));
        }
        if(count==0)rows.Children.Add(TM(TL(open&&!manageRoster?
            TT("Пары появятся после жеребьёвки.","Matches appear after seeding."):
            TT("По этому фильтру записей нет.","No results for this filter."),14,Dim54),5,14));
        var pages=TH();
        if(count>ManagePageSize){
            int last=(count-1)/ManagePageSize;
            var back=ManageButton("‹",()=>ManageSelect(manageRoster,manageFilter,managePage-1));back.IsEnabled=managePage>0;
            var next=ManageButton("›",()=>ManageSelect(manageRoster,manageFilter,managePage+1));next.IsEnabled=managePage<last;
            pages.Children.Add(back);
            pages.Children.Add(TM(TL((managePage+1)+" / "+(last+1),14,Dim54),5,0,9));
            pages.Children.Add(next);
        }
        return TD(TS(header,TM(TG("* Auto",tabs,pages),0,8,0,6),TM(filters,0,0,0,5)),tourScroll=TScroll(rows));
    }
    IEnumerable<T> ManageSlice<T>(T[] items){
        managePage=Math.Max(0,Math.Min(managePage,(items.Length-1)/ManagePageSize));
        return items.Skip(managePage*ManagePageSize).Take(ManagePageSize);
    }
    FrameworkElement ManagePlayer(TourEvent e,TourPlayer p,bool closed){
        var actions=TH();
        bool open=e.state=="open",outOfPlay=p.status=="dq",self=p.id==TourMe;
        if(!closed&&!self&&p.id!=e.owner&&e.role=="owner"){
            void Role(string key){
                string title=key==""?TT("Снять роль","Remove role"):TourRole(key);
                string question=key==""?TT("Снять роль у игрока ","Remove role from ")+p.name+"?":
                    TT("Назначить игроку ","Give ")+p.name+TT(" роль «"," the role “")+title+TT("»?","”?");
                var role=ManageButton(title,()=>ManageCommand(e,"role",p.name+"   ·   "+(key==""?
                    TT("Роль снята","Role removed"):title),question,player:p.id,text:key));
                if(InDemo(e))AutomationProperties.SetAutomationId(role,"DemoRole_"+p.id+"_"+key);
                actions.Children.Add(role);
            }
            if(!outOfPlay&&p.role!="judge")Role("judge");
            if(!outOfPlay&&p.role!="stream")Role("stream");
            if(!string.IsNullOrEmpty(p.role))Role("");
        }
        if(!closed&&!self&&!outOfPlay&&TourStaff(e)){
            var question=open?TT("Снять заявку игрока ","Withdraw entry for ")+p.name+"?":
                TT("Дисквалифицировать игрока ","Disqualify ")+p.name+TT("? Его текущий бой будет остановлен.","? Their current match will stop.");
            actions.Children.Add(ManageButton(open?TT("Снять заявку","Withdraw entry"):"DQ",()=>ManageCommand(e,"dq",
                p.name+"   ·   "+(open?TT("Заявка снята","Entry removed"):"DQ"),question,player:p.id),false,true));
        }
        var name=TL(p.name+(self?" "+Lang.Get("(вы)"):""),15,White54,true);
        name.ToolTip=p.name+"   ·   ID "+p.id;
        var identity=TS(name,TL(p.online?Lang.Get("В сети"):TT("Не в сети","Offline"),12,p.online?Green54:Dim54));
        string state=outOfPlay?"DQ":open?(p.@checked?TT("Подтверждён","Checked in"):TT("Не подтвердил","Not checked in")):
            p.place>0?"#"+p.place:TourStatus(p.status);
        var status=TS(TL(state,13,outOfPlay?Red54:open?(p.@checked?Green54:Gold54):Ice54,true));
        if(p.listed)status.Children.Add(TL(TT("Резерв","Waitlist"),12,Dim54));
        actions.HorizontalAlignment=HorizontalAlignment.Right;
        var row=TG("45 * 136 119 "+(closed?"0":e.role=="owner"?"310":e.role=="judge"?"130":"0"),TreeAvatar(p,34),TM(identity,0,0,8),status,TL(TourRole(p.role),13,Gold54),actions);
        return TM(TB(row,Surface54,9),0,0,5,5);
    }
    int manageExtra;
    string manageExtraEvent="";
    void ToggleRuling(TourEvent e,TourMatch m){
        manageExtra=manageExtra==m.id&&manageExtraEvent==e.id?0:m.id;
        manageExtraEvent=e.id;
        managePick="";manageFilter="";managePage=0;manageRoster=false;
        TourRender();
    }
    FrameworkElement RulingPanel(TourEvent e,TourMatch m){
        string a=TourName(e,m.left),b=TourName(e,m.right);
        bool done=m.state=="done";
        var pane=TS();
        var commands=new WrapPanel();
        string pair="#"+m.id+"    "+a+"   "+m.leftWins+" : "+m.rightWins+"   "+b;
        string consequence=done?TT("Результат изменится. Зависимые бои будут остановлены, их результаты отменятся, а пары сформируются заново.",
            "Dependent matches will stop. Their results will be cleared and the affected pairings rebuilt."):
            m.state=="playing"?TT("Текущая игра остановится.","The current game will stop."):"";
        if(consequence!="")pane.Children.Add(TM(TL(consequence,13,Gold54,true,true),2,3,5,7));
        void Add(Panel to,string caption,string op,string question,string player="",int game=0,bool warn=false){
            var action=ManageButton(caption,()=>ManageCommand(e,op,"#"+m.id+"  ·  "+caption+
                (player==""?"":"   /   "+TourName(e,player)),pair+"\n\n"+question+(consequence==""?"":"\n\n"+consequence),
                m.id,player,"",game,done),false,warn);
            string suffix=game>0?"_g"+game:player==m.left?"_p1":player==m.right?"_p2":"";
            AutomationProperties.SetAutomationId(action,"TourRuling_"+m.id+"_"+op+suffix);
            to.Children.Add(action);
        }
        if(!done&&(m.state=="playing"||m.state=="review"||m.state=="called"))
            Add(commands,TT("Переиграть текущую игру","Replay current game"),"replay",
                TT("Вызвать пару заново с последним подтверждённым счётом?","Recall both players with their confirmed score?"));
        Add(commands,TT("Серия с 0:0","Restart from 0:0"),"restart_set",TT("Обнулить серию и вызвать пару заново?","Restart this entire set at 0:0?"));
        if(InDemo(e)&&m.state=="playing")DemoDisconnectControls(e,m,commands);
        pane.Children.Add(commands);
        if(e.role=="owner"&&m.gameWinners?.Length>0){
            var games=new WrapPanel();
            for(int i=0;i<m.gameWinners.Length;i++){
                int n=i+1,seat=m.gameWinners[i];
                if(seat!=1&&seat!=2)continue;
                int left=m.gameWinners.Take(i).Count(x=>x==1);
                string mark=left+":"+(i-left);
                string title=TT("Игра ","Game ")+n+"  ·  P"+seat+"  ↺";
                Add(games,title,"replay",TT("Переиграть с игры ","Replay from game ")+n+
                    TT("? Счёт вернётся к ","? The score will revert to ")+mark+
                    TT(". Эту и последующие игры серии придётся сыграть заново.",". This game and the rest of the set will be voided."),"",n);
            }
            pane.Children.Add(TM(TL(TT("Переиграть с выбранной игры. P1 или P2 обозначает победителя.","Replay from a game. P1 or P2 indicates its winner."),13,Dim54,false,true),2,6));
            pane.Children.Add(games);
        }
        void Penalty(string id,string name,string seat,string color){
            if(id==""||e.players.Any(p=>p.id==id&&p.status=="dq")||(done&&m.winner!=id))return;
            var options=new WrapPanel();
            string who=seat+"   "+name;
            if(!done)Add(options,TT("Поражение в игре","Game loss"),"game_loss",
                TT("Записать поражение в одной игре для ","Charge one game loss to ")+who+"?",id);
            Add(options,TT("Поражение в серии","Set loss"),"set_loss",
                TT("Назначить техническое поражение в серии для ","Award a set loss to ")+who+"?",id,0,true);
            Add(options,TT("Дисквалификация","Disqualify"),"dq",
                TT("Исключить из турнира и засчитать поражение в этой серии для ","Disqualify and award a set loss to ")+who+"?",id,0,true);
            var label=TL(who,14,color,true);
            label.ToolTip=who;
            pane.Children.Add(TM(TG("0.32* *",label,options),2,5));
        }
        Penalty(m.left,a,"P1",Ice54);
        Penalty(m.right,b,"P2","#FF99AA");
        return TM(TB(pane,Ink54,10),0,8);
    }
    FrameworkElement ManagePair(TourEvent e,TourMatch m,bool closed,bool narrow=false){
        bool called=m.state=="called",playing=m.state=="playing",review=m.state=="review",held=m.state=="held";
        bool admin=TourStaff(e);
        string label="#"+m.id+"    ·    "+TourStage(m.stage)+(m.group>0?" "+m.group+" /":"")+" "+m.round+
            "    ·    FT"+m.target+(m.table>0?"    ·    "+Lang.Get("Стол")+" "+m.table:"");
        if(narrow)label=(m.table>0?Lang.Get("Стол")+" "+m.table+"    ·    ":"")+"FT"+m.target;
        string state=called&&m.reason=="reconnect"?TT("Восстановление","Reconnecting"):TourStatus(m.state);
        string a=TourName(e,m.left),b=TourName(e,m.right);
        var status=TH(TL(state,13,review?Red54:playing?Green54:held||called?Gold54:Dim54,true));
        if(called&&!closed){
            bool paused=e.state=="paused";
            var clock=TL(paused?TT("Пауза","Paused"):InDemo(e)?DemoRemaining(m.until):TourClock(m.until,m.reason=="reconnect"),14,Gold54,true);
            if(!paused)manageTimers.Add(new KeyValuePair<TourMatch,TextBlock>(m,clock));
            status.Children.Add(TM(clock,9));
        }else if(playing)status.Children.Add(TM(TL(TT("Зрителей  ","Viewers  ")+m.watchers,13,Dim54),9));
        var meta=TG("* Auto",TL(label,13,Dim54,true),status);
        TextBlock Seat(string id,string name,bool ready){
            var player=e.players.FirstOrDefault(p=>p.id==id);
            string suffix=!called?"":ready?"  ✓":player?.online==true?"  …":TT("  ·  не в сети","  ·  offline");
            var seat=TL("",15,called&&ready?Green54:m.winner!=""&&m.winner==id?Gold54:White54,true);
            if(id!="")seat.Inlines.Add(new System.Windows.Documents.Run(id==m.left?"P1  ":"P2  "){Foreground=BrushOf(Dim54),FontSize=12});
            seat.Inlines.Add(new System.Windows.Documents.Run(name+suffix));
            seat.ToolTip=seat.Text;return seat;
        }
        var right=Seat(m.right,b,m.rightReady);right.TextAlignment=TextAlignment.Right;
        var score=TL(m.leftWins+"  :  "+m.rightWins,17,Ice54,true);
        var body=TS(meta,TM(TG("* Auto *",Seat(m.left,a,m.leftReady),TM(score,10,0,10),right),0,5));
        if(review)body.Children.Add(TM(TL(TourReason(m.reason),13,Red54,false,true),0,4));
        var actions=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};
        string pair="#"+m.id+"   ·   "+a+"   "+score.Text+"   "+b;
        void Command(string title,string op,string result,string question="",string winner=""){
            actions.Children.Add(ManageButton(title,()=>ManageCommand(e,op,"#"+m.id+"   ·   "+result,
                question==""?"":pair+"\n\n"+question,m.id,winner),op=="replay",op=="dispute"));
        }
        if(!closed){
            if(!narrow&&DirectorCanWatch(e,m))DirectorButtons(actions,e,m);
            if(called||m.state=="queued"||(playing&&admin&&e.controlVersion>=2))Command(TT("Придержать","Hold match"),"hold",TT("Вызов отложен","On hold"),
                playing?TT("Остановить игру и отложить вызов? Подтверждённый счёт сохранится.","Stop the game and hold this match? Confirmed scores stay."):
                called?TT("Отложить матч и сбросить готовность игроков?","Hold this set and clear both ready states?"):"");
            if(held)Command(TT("Вернуть в очередь","Release"),"release",TT("Задержка снята","Hold released"));
            if(!InDemo(e)&&(called||held||playing))actions.Children.Add(ManageButton("OBS",()=>TourOverlay(e,m)));
            if(InDemo(e)&&called&&m.reason=="reconnect")DemoDisconnectControls(e,m,actions);
            if(admin&&called)Command(TT("Продлить","Extend"),"extend",TT("Повторный вызов назначен","New call requested"),
                TT("Вызвать пару заново? Оба игрока должны будут подтвердить готовность.","Call the pair again? Both players will need to ready up."));
            if(admin&&(called||playing))Command(TT("На разбор","Request review"),"dispute",TT("Передан судье","Sent for review"),
                TT("Остановить матч и передать его на разбор?","Stop this set and send it for review?"));
            if(admin&&review){
                Command(TT("Переиграть","Replay game"),"replay",TT("Назначена переигровка","Replay requested"),
                    TT("Вызвать игроков заново с подтверждённым счётом?","Call both players again at the confirmed score?"));
                void Winner(string seat,string id,string name){
                    if(string.IsNullOrEmpty(id)||e.players.Any(p=>p.id==id&&p.status=="dq"))return;
                    Command(TT("Победа ","Award ")+seat,"award",TT("Победитель   ","Winner   ")+name,
                        TT("Присудить победу в серии игроку ","Award this set to ")+name+" ("+seat+")?",id);
                }
                Winner("P1",m.left,a);Winner("P2",m.right,b);
            }
        }
        bool available=!closed&&admin&&e.controlVersion>=2&&m.state!="waiting"&&m.state!="bye"&&
            !e.players.Any(p=>p.status=="dq"&&(p.id==m.left||p.id==m.right))&&
            !string.IsNullOrEmpty(m.left)&&!string.IsNullOrEmpty(m.right);
        if(available){
            var pick=ManageButton(manageExtra==m.id?TT("Свернуть","Close"):TT("Решение по матчу","Match ruling"),
                ()=>ToggleRuling(e,m),manageExtra==m.id);
            AutomationProperties.SetAutomationId(pick,"TourRuling_"+m.id);
            actions.Children.Add(pick);
        }
        FrameworkElement card=closed?(FrameworkElement)body:narrow?TS(body,TM(actions,0,8)):TG("* 16 377",body,null,actions);
        if(available&&manageExtra==m.id)card=TS(card,RulingPanel(e,m));
        return TM(TB(card,Surface54,10,7,review?Red54:Line54),0,0,5,6);
    }
}
}
