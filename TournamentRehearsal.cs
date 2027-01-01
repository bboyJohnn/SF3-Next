using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace Next {
internal sealed partial class Shell {
    // All three perspectives share one local bracket. The identity here
    // must never replace TourMe or be used in a real lobby request.
    string demoRole="owner";
    void DemoReset(bool run,bool participant=false){
        var e=demoCup?.Event;
        if(e==null||!InDemo(e))return;
        if(!Preview&&TourRunning(e)&&(e.matches.Any(m=>m.gameWinners.Length!=0||m.state=="done")||e.joined)&&
            (!TourConfirm(TT("Начать новый тестовый турнир? Текущая сетка и оба тестовых чата будут очищены.",
                "Start a new demo? The current bracket and both local chats will be cleared."))||!InDemo(e)))return;
        DemoEnter(run,participant);
    }
    bool demoAwarded;
    bool DemoStaff=>demoRole=="owner";
    bool DemoParticipant=>demoRole=="player"&&demoCup!=null&&
        demoCup.Event.players.Any(p=>p.id=="demo-1"&&p.status!="dq"&&(demoCup.Event.joined||p.place>0));
    string DemoIdentity=>DemoStaff?"demo-owner":demoRole=="player"?"demo-1":"demo-viewer";
    void DemoExit(){
        demoFollowing=false;
        if(viewerPrompt=="local-demo")HideViewerAlert();
        if(viewerSound=="local-demo")viewerSound="";
        DemoAlertClear();
        DemoSocialClear();
        DemoStopPlayback(true);
        if(directorWindowId=="local-demo")directorWindow?.Close();
        if(castCoverEvent?.id=="local-demo")CastStop();
        demoCup=null;demoClock=null;demoAwarded=false;demoSoundKey="";demoRole="owner";demoDismissedKey="";
        if(fullTree?.EventId=="local-demo")fullTree=null;
        if(overviewTree?.EventId=="local-demo")overviewTree=null;
        if(directorTree?.EventId=="local-demo")directorTree=null;
    }
    void DemoPerspective(string role){
        if(tourView!="demo"||demoCup==null||demoRole==role)return;
        demoRole=role;
        if(role=="player"){
            if(!demoCup.Interactive)demoCup.TakeSeat();
            demoCup.AutoReady=false;
        }
        DemoAlertClear();demoDismissedKey="";
        manageExtra=0;manageTree=false;directorInline=0;managePick="";manageScope="";
        demoLog="";tourMessage="";
        if(demoPanel=="staff"||role=="player")demoPanel="overview";
        // A dismissed or pending check-in stays on the participant's
        // timeline. Changing perspective does not accept a ruling or a call.
        TourRender();
    }
    Button DemoButton(string id,string label,Action act,bool primary=false,bool caution=false){
        var b=ManageButton(label,act,primary,caution);
        AutomationProperties.SetAutomationId(b,"Demo_"+id);
        return b;
    }
    Button DemoSwitch(string id,string label,bool active,Action act){
        var b=TLink(label,act,active);
        b.Height=30;b.FontSize=13;b.Padding=new Thickness(9,1,9,1);
        b.Margin=new Thickness(0,0,3,0);
        AutomationProperties.SetAutomationId(b,"Demo_"+id);
        return b;
    }
    FrameworkElement DemoRoles(){
        var roles=TH();
        void Role(string key,string label){
            roles.Children.Add(DemoSwitch("as_"+key,label,demoRole==key,()=>DemoPerspective(key)));
        }
        Role("owner",TT("Организатор","Organizer"));
        Role("player",TT("Игрок","Player"));
        Role("viewer",TT("Зритель","Viewer"));
        return TB(roles,Ink54,2);
    }
    FrameworkElement DemoSettings(TourEvent e){
        var options=new WrapPanel();
        void Choose(string label,string id,int count,int selected,Action<int> update){
            var group=TH(TM(TL(label,13,Dim54,true),0,0,8));
            for(int i=1;i<=count;i++){
                int n=i;
                group.Children.Add(DemoSwitch(id+i,(id=="seats"?"":"FT")+n,n==selected,()=>update(n)));
            }
            options.Children.Add(TM(group,0,4,20));
        }
        void Apply(int seats,int ft,int final){
            if(!InDemo(e)||!DemoStaff||e.state!="open")return;
            string error=demoCup.Configure(seats,ft,final);
            if(!string.IsNullOrEmpty(error)){TourNotice(TourError(error));return;}
            demoLog="";TourRender(true);
        }
        Choose(TT("Столов","Tables"),"seats",4,e.tables,n=>Apply(n,e.ft,e.finalFt));
        Choose(TT("Серии","Sets"),"ft",3,e.ft,n=>Apply(e.tables,n,e.finalFt));
        Choose(TT("Финал","Final"),"final",3,e.finalFt,n=>Apply(e.tables,e.ft,n));
        return TM(options,0,5);
    }
    static string DemoStage(TourMatch m)=>m.stage=="bronze"?TT("За 3-е место","Third place"):
        m.round==3?TT("Финал","Final"):m.round==2?TT("Полуфинал","Semifinal"):TT("Четвертьфинал","Quarterfinal");
    static bool DemoHas(TourMatch m,string id)=>m.left==id||m.right==id;
    void DemoInspect(TourEvent e,TourMatch m){
        if(!InDemo(e))return;
        if(DemoStaff)DemoTab("staff",m.id);
        else if(DemoActive(m))DemoChoose(m);
        else {demoDetail=m.id;DemoTab("sets");}
    }
    int demoDetail;
    FrameworkElement DemoOverview(TourEvent e){
        var body=new Grid();
        bool done=e.state=="done",show=e.matches.Length>0&&e.state!="cancelled";
        body.RowDefinitions.Add(new RowDefinition{Height=show||e.state=="open"?new GridLength(1.9,GridUnitType.Star):GridLength.Auto});
        body.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        body.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star),MinHeight=134});
        FrameworkElement stage;
        if(done)stage=TournamentPodium(e);
        else if(e.state=="open")stage=SeedBoard(e,DrawView.Overview);
        else if(show)stage=TournamentBracket(e,m=>DemoInspect(e,m),true);
        else{
            var title=TL(e.state=="open"?TT("Регистрация","Registration"):TourState(e),18,Gold54,true);
            var description=TL(e.state=="open"?TT("Подтвердили участие   ","Checked in   ")+
                e.players.Count(p=>p.@checked&&!p.listed)+" / "+e.capacity+
                TT("     ·     Сетка появится после старта","     ·     Seeding starts when registration closes"):
                TT("Турнир остановлен организатором. Места не присуждены.","Cancelled by the organizer. No placements awarded."),14,Dim54,false,true);
            stage=TB(TS(title,TM(description,0,6)),Ink54,16);
        }
        body.Children.Add(stage);
        var rules=TourSummary(e,done);
        Grid.SetRow(rules,1);body.Children.Add(rules);
        var chat=TourDivider(DemoChat(e));
        Grid.SetRow(chat,2);body.Children.Add(chat);
        return TG("* 14 248",body,null,DemoRoster(e));
    }
    FrameworkElement DemoParticipantBar(TourEvent e){
        var player=e.players.FirstOrDefault(p=>p.id=="demo-1");
        string info="Skyline",tone=Ice54;
        var actions=TH();
        void ActionButton(string id,string title,Action act,bool strong=true){
            actions.Children.Add(DemoButton(id,title,act,strong));
        }
        if(e.state=="cancelled")info+="    ·    "+TourState(e);
        else if(player?.status=="dq"){info+="    ·    "+TourStatus("dq");tone=Red54;}
        else if(e.state=="open"){
            info+="    ·    "+(e.@checked?TT("Вы в составе","You're checked in"):e.joined?
                TT("Подтвердите участие до старта","Check in before the start"):
                TT("Осталось одно место. Запишитесь и подтвердите участие.","One spot left. Sign up and check in."));
            if(!e.joined)ActionButton("register",TT("Записаться","Register"),()=>DemoCommand("join",""));
            else{
                ActionButton("withdraw",TT("Снять заявку","Withdraw"),()=>DemoCommand("leave",""),false);
                if(!e.@checked)ActionButton("check",TT("Я здесь","Check in"),()=>DemoAccept(demoCup.Prompt()));
            }
        }else if(player==null){
            info+=TT("    ·    Место занял запасной игрок","    ·    A substitute took this spot");
            tone=Gold54;
        }else if(e.state=="done"){
            info+=TT("    ·    Ваше место   #","    ·    Your placement   #")+player.place;
            tone=Gold54;
        }else{
            var pair=e.matches.FirstOrDefault(m=>DemoHas(m,player.id)&&m.state!="done"&&m.state!="bye"&&m.state!="waiting");
            var last=e.matches.LastOrDefault(m=>DemoHas(m,player.id)&&(m.state=="done"||m.state=="bye"));
            if(pair==null){
                bool eliminated=last!=null&&last.winner!=player.id&&last.id<=4;
                info+="    ·    "+(last?.reason=="timeout"&&last.winner!=player.id?TT("Неявка. Техническое поражение","No-show. Set lost"):
                    eliminated?TT("Вы выбыли. Можно смотреть другие матчи.","Eliminated. You can watch the other matches."):
                    last?.id>=7?TT("Ваша серия завершена","Your set is over"):TT("Ожидайте следующего соперника","Waiting for the next opponent"));
            }else{
                string enemy=player.id==pair.left?pair.right:pair.left;
                bool ready=player.id==pair.left?pair.leftReady:pair.rightReady;
                info+="   vs   "+TourName(e,enemy)+"     ·     "+DemoStage(pair)+"     ·     "+
                    (e.frozen?TourState(e):pair.state=="called"&&ready?TourStatus("ready"):TourStatus(pair.state));
                var request=demoCup.Prompt();
                if(request!=null)ActionButton("ready",TT("Готов к бою","Ready to play"),()=>DemoAccept(request));
                if(pair.state=="playing"){
                    ActionButton("protest",TT("Позвать судью","Request review"),()=>DemoCommand("dispute","",pair.id),false);
                    if(demoPanel!="live"||demoMain!=pair.id)ActionButton("mine",TT("Мой бой","My match"),()=>DemoChoose(pair));
                }
                if(!player.online&&pair.reason=="reconnect")
                    ActionButton("return",TT("Вернуться","Reconnect"),()=>DemoCommand("reconnect","",pair.id,player.id));
            }
        }
        var label=TL(info,14,tone,true);label.ToolTip=info;
        AutomationProperties.SetAutomationId(label,"DemoSeatStatus");
        return TM(TB(TG("* Auto",TM(label,6,0,5),actions),Ink54,5),0,0,0,7);
    }

    // Demo calls have their own dismissal and lifetime. Even when the real
    // master is polling, no confirmation or time sample crosses between them.
    Border demoAlert;
    TextBlock demoAlertTimer;
    string demoDismissedKey="",demoVisibleKey="",demoSoundKey="";
    static string DemoCallKey(TourCall c)=>c==null?"":string.Join("/",c.state,c.match,c.opponentId,c.until,
        c.myWins,c.otherWins,c.reason,c.table,c.replayGame,c.startHeld);
    void DemoAlertClear(){
        if(demoAlert!=null)Q<Grid>("CanvasRoot").Children.Remove(demoAlert);
        demoAlert=null;demoAlertTimer=null;demoVisibleKey="";
    }
    void DemoDismiss(){
        demoDismissedKey=demoVisibleKey;DemoAlertClear();
    }
    void DemoAccept(TourCall expected){
        if(expected==null||demoRole!="player"||tourView!="demo"||demoCup==null||tourPopup!=null)return;
        demoCup.Tick(DemoNow);
        if(DemoCallKey(demoCup.Prompt())!=DemoCallKey(expected)){TourRender(true);return;}
        bool check=expected.state=="check";
        DemoAlertClear();
        if(!check)demoMain=expected.match;
        DemoCommand(check?"check":"ready","",expected.match);
    }
    void DemoAlertTick(){
        ViewerPresent();
        var e=demoCup?.Event;
        var c=demoRole=="player"&&tourView=="demo"&&page=="Tournaments"&&tourPopup==null&&
            !InvitationOpen&&!closing&&!quitting&&current==null?demoCup?.Prompt():null;
        string key=DemoCallKey(c);
        if(c==null||key==demoDismissedKey||(!c.startHeld&&c.until<=e.now)){
            if(demoAlert!=null)DemoAlertClear();
            if(c==null){demoDismissedKey="";demoSoundKey="";}
            return;
        }
        if(demoAlert==null||demoVisibleKey!=key){
            DemoAlertClear();demoVisibleKey=key;
            var body=TourAlertBody(c,out var title,true);
            demoAlertTimer=TL("",18,Gold54,true);
            var prompt=c.startHeld?TT("Старт отложен","Start on hold"):
                c.state=="check"?TT("До закрытия регистрации","Registration closes in"):TT("Время на ответ","Time to respond");
            body.Children.Add(TM(TG("* Auto",TL(prompt,14,Ice54),demoAlertTimer),0,13));
            var later=DemoButton("dismiss",TT("Скрыть","Dismiss"),()=>{if(InDemo(e)&&demoVisibleKey==key)DemoDismiss();});
            var accept=DemoButton("confirm",c.state=="check"?TT("Я здесь","Check in"):TT("Готов к бою","Ready to play"),
                ()=>{if(InDemo(e)&&demoVisibleKey==key)DemoAccept(c);},true);
            later.Height=accept.Height=39;
            body.Children.Add(TM(TG("Auto 12 *",later,null,accept),0,16));
            demoAlert=TB(body,Surface54,20,12,Gold54);
            demoAlert.Width=478;
            demoAlert.HorizontalAlignment=HorizontalAlignment.Center;demoAlert.VerticalAlignment=VerticalAlignment.Center;
            demoAlert.Effect=new DropShadowEffect{BlurRadius=36,ShadowDepth=8,Opacity=.65};
            AutomationProperties.SetAutomationId(demoAlert,"DemoAlert");
            AutomationProperties.SetName(demoAlert,title);
            Grid.SetRowSpan(demoAlert,3);Panel.SetZIndex(demoAlert,510);
            Q<Grid>("CanvasRoot").Children.Add(demoAlert);
            if(!Preview&&!Testing&&demoSoundKey!=key)System.Media.SystemSounds.Asterisk.Play();
            demoSoundKey=key;
        }
        demoAlertTimer.Text=c.startHeld?"":DemoRemaining(c.until);
    }
    string DemoRemaining(long deadline){
        long left=Math.Max(0,deadline-(demoCup?.Event.now??DemoNow));
        return (left/60).ToString("00")+":"+(left%60).ToString("00");
    }
    void DemoDisconnectControls(TourEvent e,TourMatch m,Panel actions){
        if(!InDemo(e)||!DemoStaff||e.state!="live")return;
        void Simulate(bool lost,string player,string tag){
            string op=lost?"disconnect":"reconnect";
            string caption=(lost?TT("Обрыв  ","Drop  "):TT("Вернуть  ","Restore  "))+tag;
            string result=TourName(e,player)+(lost?TT("    ·    Нет связи. На возврат 15 секунд.","    ·    Disconnected. 15 seconds to rejoin."):
                TT("    ·    Связь восстановлена.","    ·    Reconnected."));
            var button=DemoButton(op+"_"+m.id+"_"+tag,caption,()=>{
                if(InDemo(e)&&DemoStaff&&demoPanel=="staff")DemoCommand(op,result,m.id,player);
            });
            button.ToolTip=TT("Имитация в тестовом турнире. Подключение ПК не меняется.","Local simulation only. The PC stays online.");
            actions.Children.Add(button);
        }
        if(m.state=="playing"){
            Simulate(true,m.left,"P1");Simulate(true,m.right,"P2");
        }else if(m.state=="called"&&m.reason=="reconnect"){
            foreach(var p in e.players.Where(p=>!p.online&&DemoHas(m,p.id)))Simulate(false,p.id,p.id==m.left?"P1":"P2");
        }
    }
    FrameworkElement DemoRoundLog(TourEvent e){
        var column=new StackPanel();
        foreach(var m in e.matches.OrderByDescending(x=>x.id==demoDetail).ThenBy(x=>x.id)){
            bool done=m.state=="done"||m.state=="bye";
            string games=string.Join("    ",m.gameWinners.Select((side,n)=>(n+1)+". "+TourName(e,side==1?m.left:m.right)));
            var sub=games==""?TT("Игры ещё не сыграны","No games recorded"):games;
            if(m.reason=="dq"||m.reason=="timeout"||m.reason=="dispute"||m.reason=="game_loss"||m.reason=="set_loss")
                sub=TourReason(m.reason);
            if(m.reason=="replay"||m.reason=="restart_set")sub=TT("Переигровка","Replay");
            else if(m.reason=="reconnect")sub=TT("Ожидаем восстановления связи","Waiting for reconnection");
            else if(m.reason=="award")sub=TT("Победителя определил судья","Winner decided by the referee");
            var note=TL(sub,13,Dim54,false,true);
            var names=TG("* Auto *",TL(TourName(e,m.left),16,m.winner==m.left&&done?Gold54:White54,true),
                TM(TL(m.leftWins+"   :   "+m.rightWins,17,Ice54,true),8,0,20),
                TL(TourName(e,m.right),16,m.winner==m.right&&done?Gold54:White54,true));
            var actions=TH();
            if(DemoActive(m))actions.Children.Add(DemoWatchButton(m));
            if(DemoStaff)actions.Children.Add(DemoButton("inspect_"+m.id,TT("Управлять","Manage"),()=>DemoTab("staff",m.id)));
            var label=TS(TL("#"+m.id+"     "+DemoStage(m),14,Ice54,true),TM(TL(TourStatus(m.state)+"   ·   FT"+m.target,13,Dim54),0,3));
            column.Children.Add(TM(TB(TG("184 * 10 Auto",label,TS(names,TM(note,0,4)),null,actions),
                m.id==demoDetail?"#162E3E":Surface54,13,7,m.id==demoDetail?Ice54:Line54),0,0,5,7));
        }
        return tourScroll=TScroll(column);
    }
}
}
