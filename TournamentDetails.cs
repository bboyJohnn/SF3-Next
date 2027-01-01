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

    string playingTour="";
    void TourSession(string name,int ft){
        T("SessionTag").Text="FT"+ft;See("SessionBadge",true);
        T("SessionRoom").Text=name;See("SessionRoom",true);
    }
    void TourTab(string tab,int pick=0){
        if(tourView=="demo"){DemoTab(tab,pick);return;}
        tourTab=tab;tourPick=pick;tourMessage="";TourRender();
    }
    static string TourName(TourEvent e,string id)=>e.players.FirstOrDefault(x=>x.id==id)?.name??"—";
    static string TourStatus(string status){
        switch(status){
            case "offline":return TT("Не в сети","Offline");
            case "called":return TT("Вызов","Called");
            case "registered":return TT("Записан","Signed up");
            case "ready":return TT("Готов","Ready");
            case "held":return TT("Ждёт эфира","On hold");
            case "playing":return TT("В бою","Playing");
            case "review":return TT("У судьи","Review");
            case "done":return TT("Завершён","Finished");
            case "waitlist":return TT("Резерв","Waitlist");
            case "dq":return "DQ";
            case "queued":return TT("В очереди","Queued");
            case "bye":return TT("Проход","Bye");
            default:return TT("Ожидание","Waiting");
        }
    }
    static string TourStage(string stage){
        switch(stage){case "upper":return TT("Верхняя сетка","Winners");case "lower":return TT("Нижняя сетка","Losers");
        case "final":return TT("Финал","Final");case "bronze":return TT("За 3-е место","Third place");case "reset":return TT("Повтор финала","Final reset");
        case "group":return TT("Группа","Pool");default:return TT("Тур","Round");}
    }
    static string TourRole(string r)=>r=="owner"?TT("Организатор","Organizer"):r=="judge"?TT("Судья","Judge"):r=="stream"?TT("Стример","Streamer"):"";
    string TourMe=>hall?.accountId??"";
    bool TourIn(TourMatch m)=>m.left==TourMe||m.right==TourMe;
    bool TourConfirm(string value)=>!Preview&&MessageBox.Show(this,value,"SF3 Next",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
    static int TourRelayMs(PresenceRow peer)=>peer?.quality?.Valid==true?peer.quality.ms:-1;
    void TourQuality(){
        if(tourReading==null)return;
        var peer=hall?.players?.FirstOrDefault(p=>p.accountId==tourEnemy);
        var ping=new PingEstimate(peer?.geoMs,TourRelayMs(peer));
        var info=ping.Ms>0?ping.Text:TT("Пинг не измерен","Ping unavailable");
        bool warning=peer?.quality?.Unstable==true;
        tourReading.Text=info+"   ·   "+TT("Стол ","Table ")+tourTable+
            (warning?"   ⚠ "+Lang.Get("Нестабильная связь через Relay"):"");
        tourReading.Foreground=BrushOf(warning?Gold54:Ice54);
        SetPingInfo(tourReading,ping,peer?.quality);
    }
    static string TourReason(string reason){
        switch(reason){
            case "game_loss":return TT("Техническое поражение в игре","Game loss");
            case "set_loss":return TT("Техническое поражение в серии","Set loss");
            case "score_conflict":return TT("Результаты игроков не совпали","Conflicting reports");
            case "timeout":return TT("Время ожидания истекло","Time expired");
            case "restart":return TT("Мастер перезапустился","Service restarted");
            case "dispute":return TT("Спор по матчу","Match dispute");
            case "dq":return TT("Дисквалификация","Disqualification");
            default:return reason;
        }
    }
    int TourReadyPing(string remote)=>TourRelayMs(hall?.players?.FirstOrDefault(p=>p.accountId==remote));
    void TourReady(TourEvent e,TourMatch m){
        var remote=m.left==TourMe?m.right:m.left;
        // A capped event requires a real probe. Only the master applies the cap.
        int ms=TourReadyPing(remote);
        if(e.maxPing>0&&ms<0){TourNotice(TourError("tour_ping"));return;}
        TourSend("ready",new{id=e.id,match=m.id,ping=ms});
    }
    FrameworkElement TourDetail(TourEvent e){
        bool overview=tourTab=="overview";
        var controls=TH();
        void Act(string caption,string action,bool hi=false)=>controls.Children.Add(TA(caption,()=>TourSend(action,new{id=e.id}),hi));
        if(e.state=="open"&&hall?.viewerOnly!=true){
            if(!e.joined)Act(e.count>=e.capacity?TT("В резерв","Join waitlist"):TT("Записаться","Register"),"join",true);
            else{
                if(TourCheckable(e))Act(TT("Я здесь","Check in"),"check",true);
                controls.Children.Add(TA(TT("Сняться","Withdraw"),()=>{if(TourConfirm(TT("Снять свою заявку?","Withdraw from this event?")))TourSend("leave",new{id=e.id});}));
            }
        }
        if(e.state=="open"&&!e.joined&&ValidAccountId(e.id)&&ValidAccountId(TourMe))controls.Children.Add(ViewerSignup(e));
        var headline=TS(TL(e.name,22,White54,true),TM(TL(TourState(e)+"    /    "+TourDate(e.start).ToString("dd.MM.yyyy   HH:mm")+"    /    "+TourKind(e.format)+"    /    "+e.count+" / "+e.capacity,14,Dim54),0,3));
        var title=TG("Auto 74 * Auto",TA("‹   "+Lang.Get("Турниры"),TourHome),TourEmblem(e.emblem,50),headline,controls);
        var tabs=new WrapPanel();
        void Tab(string key,string name)=>tabs.Children.Add(TLink(name,()=>TourTab(key),tourTab==key));
        Tab("overview",TT("Обзор","Overview"));Tab("bracket",TT("Сетка","Bracket"));Tab("players",TT("Участники","Players"));
        Tab("matches",TT("Матчи","Matches"));
        int streams=e.matches.Count(m=>m.live&&m.state=="playing");
        Tab("live",TT("Эфир","Live")+(streams>0?"  •  "+streams:""));
        Tab("chat",TT("Чат","Chat"));
        if(!string.IsNullOrEmpty(e.role))Tab("staff",TT("Управление","Manage"));
        var top=TS(title,TM(tabs,0,13,0,12));
        var my=e.matches.FirstOrDefault(m=>TourIn(m)&&m.state=="called");
        if(tourTab!="live"&&TourIsWatching(e)){
            top.Children.Add(TM(TG("* Auto Auto",TL(TT("Вы смотрите матч #","Watching match #")+hall.watch.tourMatch,14,Green54,true),
                TourSmallLink(TT("Вернуться в эфир","Back to live"),()=>TourTab("live")),
                TourSmallLink(TT("Остановить просмотр","Stop watching"),TourStopFromControl)),0,0,3,6));
        }
        if(my!=null&&e.state=="live"){
            var enemy=my.left==TourMe?my.right:my.left;
            bool ready=my.left==TourMe?my.leftReady:my.rightReady;
            tourReading=TL("",13,Ice54);
            var pingInfo=new Button{Name="TournamentPingInfo",Style=(Style)Q<Grid>("CanvasRoot").FindResource("PingInfo"),Content=tourReading};
            tourEnemy=enemy;tourTable=my.table;TourQuality();
            var launch=TA(ready?TT("Вы готовы","Ready"):TT("Готов к бою","Ready to play"),()=>TourReady(e,my),!ready);launch.IsEnabled=!ready;
            if(IsViewing){
                launch.Content=TT("Сначала выйти из просмотра","Stop watching first");
                launch.IsEnabled=false;
            }
            tourDeadline=my.until;tourRecovery=my.reason=="reconnect";
            tourTime=TL(TourClock(tourDeadline,tourRecovery),17,Gold54,true);
            if(my.reason=="reconnect")top.Children.Add(TM(TL(TT("Связь прервалась. Подтвердите готовность заново. Счёт сохранён.","Disconnected. Ready up again to resume from the confirmed score."),14,Gold54,true),0,0,0,7));
            top.Children.Add(TM(TB(TG("* 85 Auto",TS(TL("FT"+my.target+"    /    "+TT("Соперник   ","Opponent   ")+TourName(e,enemy),16,White54,true),
              pingInfo),tourTime,launch),"#1B3041",11,7,"#35577B"),0,0,0,10));
        }
        FrameworkElement content;
        switch(tourTab){
            case "bracket":content=e.state=="open"?SeedBoard(e):TournamentBracket(e,m=>TourTab("matches",m.id));break;
            case "matches":content=TourMatches(e);break;
            case "chat":content=TourChat(e);break;
            case "live":content=TourLive(e);break;
            case "players":content=TourPeople(e);break;
            case "staff":content=TourManage(e);break;
            default:content=TourOverview(e);break;
        }
        var main=TD(top,content);
        return overview?TG("* 14 272",main,null,TourRoster(e)):(FrameworkElement)main;
    }
    bool tourMoreOpen,tourCodeShown;
    string tourOverviewId="";
    ScrollViewer tourPlayersList,tourViewersList,tourRuleScroll;
    static Border TourDivider(UIElement child,double left=0,double top=1){
        return new Border{Child=child,BorderBrush=BrushOf(Line54),BorderThickness=new Thickness(left,top,0,0)};
    }
    Button TourSmallLink(string title,Action click){
        var b=TLink(title,click);
        b.FontSize=13;b.Height=27;b.Padding=new Thickness(7,1,7,1);
        b.Margin=new Thickness(0);b.Foreground=BrushOf(Ice54);
        return b;
    }
    FrameworkElement TourOverview(TourEvent e){
        if(tourOverviewId!=e.id){tourOverviewId=e.id;tourMoreOpen=false;tourCodeShown=false;}
        var area=new Grid();
        bool awards=e.state=="done"&&e.players.Any(p=>p.place==1);
        bool showGrid=!awards&&e.matches.Length!=0;
        var board=new RowDefinition{Height=showGrid||e.state=="open"?new GridLength(2.4,GridUnitType.Star):GridLength.Auto};
        area.RowDefinitions.Add(board);
        area.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        area.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star),MinHeight=132});
        if(awards){
            var stage=TournamentPodium(e);
            if(!Preview&&tourCelebrated.Add(e.id)){
                stage.Loaded+=(s,a)=>TourVictory();
                stage.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(.2,1,TimeSpan.FromMilliseconds(520)));
            }
            area.Children.Add(stage);
        }else if(showGrid){
            area.Children.Add(TournamentBracket(e,m=>TourTab("matches",m.id),true));
        }else if(e.state=="open"){
            string checkin=e.checkMinutes==0?TT("Автоматически","Automatic"):
                TourDate(e.start-e.checkMinutes*60L).ToString("dd.MM   HH:mm");
            var summary=TS(TL(TT("Регистрация","Registration")+"    ·    "+TT("Подтвердили ","Checked in ")+
                e.players.Count(p=>p.@checked&&!p.listed)+" / "+e.capacity+"    ·    "+TT("Резерв  ","Waitlist  ")+e.waiting,15,Gold54,true),
                TM(TL(TT("Подтверждение участия   ","Check-in   ")+checkin,13,Ice54),0,3));
            if(e.locked&&!string.IsNullOrEmpty(e.code)&&e.role=="owner"){
                var code=TL(tourCodeShown?e.code:"••••••••",16,Gold54,true);
                var show=TourSmallLink(tourCodeShown?TT("Скрыть","Hide"):TT("Показать","Reveal"),null);
                show.Click+=(s,k)=>{
                    tourCodeShown=!tourCodeShown;
                    code.Text=tourCodeShown?e.code:"••••••••";
                    show.Content=tourCodeShown?TT("Скрыть","Hide"):TT("Показать","Reveal");
                };
                var copy=TourSmallLink(TT("Скопировать","Copy"),()=>{
                    try{Clipboard.SetText(e.code);TourNotice(Lang.Get("Код скопирован"));}
                    catch(System.Runtime.InteropServices.COMException){TourNotice(TT("Буфер обмена занят.","Clipboard busy."));}
                });
                summary.Children.Add(TM(TH(TL(TT("Код турнира","Event code"),13,Dim54),TM(code,12,0,9),show,copy),0,6));
            }
            area.Children.Add(TD(TM(summary,0,0,0,5),SeedBoard(e,DrawView.Overview)));
        }
        var rules=TourSummary(e,awards);
        Grid.SetRow(rules,1);area.Children.Add(rules);
        var chat=TourDivider(TourChat(e));
        Grid.SetRow(chat,2);area.Children.Add(chat);
        return area;
    }
    FrameworkElement TourSummary(TourEvent e,bool awards){
        string finals=InDemo(e)?TT("Финал","Final"):TT("Финалы","Finals");
        string series="FT"+e.ft+(e.format=="rr"||e.format=="swiss"?"":"    ·    "+finals+" FT"+e.finalFt);
        string tables=e.tables==1?TT("По очереди","Sequential"):TT("Столов","Tables")+"  "+e.tables;
        var first=TL(series+"    ·    "+tables+"    ·    "+TT("Организатор","Organizer")+"  "+e.ownerName,14,White54,true);
        first.ToolTip=first.Text;
        var detail=TS();

        FrameworkElement Info(string label,string value)=>TM(TG("132 *",TL(label,13,Dim54),TL(value,13,White54,true,true)),0,2,12,3);
        var a=TS(Info(TT("Посев","Seeding"),e.manualDraw?TT("Вручную","Custom"):e.seed=="elo"?TT("По рейтингу","Elo"):TT("Случайный","Random")),
            Info(TT("Стороны","Sides"),e.sideLottery?TT("Жеребьёвка","Draw"):TT("По сетке","Bracket order")),
            Info(TT("Подтверждение","Check-in"),e.checkMinutes>0?TourDate(e.start-60*e.checkMinutes).ToString("dd.MM   HH:mm"):TT("Автоматически","Automatic")));
        var b=TS(Info(TT("Ранги","Ranks"),e.minRank+" — "+e.maxRank),
            Info(TT("Страны","Regions"),string.IsNullOrEmpty(e.region)?TT("Любые","All"):e.region),
            Info(TT("Соединение","Connection"),(e.wifi?TT("Кабель или Wi-Fi","Wired or Wi-Fi"):TT("Только кабель","Wired only"))+(e.maxPing>0?"   ≤ "+e.maxPing+" "+Lang.Get("мс"):"")));
        a.VerticalAlignment=b.VerticalAlignment=VerticalAlignment.Top;
        detail.Children.Add(TG("* *",a,b));
        if(InDemo(e))detail.Children.Add(TM(TL(TT("Вызов игрока действует 30 секунд. После обрыва есть 15 секунд на возврат, затем решение принимает судья. Матч за бронзу идёт по правилам обычных серий.",
            "Player calls last 30 seconds. On disconnect there are 15 seconds to return before referee review. Bronze uses the regular set length."),13,Dim54,false,true),0,6));
        else detail.Children.Add(TM(TL(TT("Два раунда до победы. Победитель сохраняет бойца. Оба могут менять Super Art. Elo остаётся прежним.",
            "First to two rounds. Winner keeps their fighter. Both can change Super Art. No Elo changes."),13,Dim54,false,true),0,6));
        if(e.format=="de"&&e.reset)detail.Children.Add(TM(TL(TT("Победа игрока из нижней сетки в гранд-финале даёт право на решающую серию.",
            "A win from the lower bracket resets the grand final."),13,Gold54,false,true),0,4));
        if(e.serialFinals)detail.Children.Add(TM(TL(TT("Финалы по очереди","Finals run in sequence"),13,Dim54),0,4));
        var details=tourRuleScroll=TScroll(detail);
        details.MaxHeight=awards?94:126;
        var excerpt=TL(InDemo(e)?TT("Вызов игрока   30 с     ·     Возврат после обрыва   15 с     ·     Без изменения Elo",
            "Player call   30 s     ·     Reconnect   15 s     ·     No Elo changes"):TT("Правила   ·   2 раунда до победы   ·   Победитель сохраняет бойца   ·   Без изменения Elo",
            "Rules   ·   First to two rounds   ·   Winner keeps their fighter   ·   No Elo changes"),12,Ice54);
        var description=TL(string.IsNullOrWhiteSpace(e.description)?
            TT("Подтвердили участие","Checked in")+"  "+e.players.Count(x=>x.@checked&&!x.listed)+"    ·    "+TT("Резерв","Waitlist")+"  "+e.waiting:e.description,14,White54,false,true);
        var descriptionBox=TScroll(description);descriptionBox.MaxHeight=70;
        description.ToolTip=description.Text;
        var toggle=TourSmallLink("",null);
        void Apply(){
            details.Visibility=tourMoreOpen?Visibility.Visible:Visibility.Collapsed;
            excerpt.Visibility=tourMoreOpen?Visibility.Collapsed:Visibility.Visible;
            toggle.Content=tourMoreOpen?TT("Свернуть  ↑","Less  ↑"):TT("Правила и детали  ↓","Rules and details  ↓");
        }
        toggle.Click+=(s,k)=>{tourMoreOpen=!tourMoreOpen;Apply();};Apply();
        var actions=TH();
        if(awards)actions.Children.Add(TourSmallLink(TT("Вся сетка  ↗","Full bracket  ↗"),()=>TourTab("bracket")));
        actions.Children.Add(toggle);
        return TM(TS(TG("* Auto",first,actions),descriptionBox,TM(excerpt,0,3),details),2,4,0,8);
    }
    FrameworkElement TourRoster(TourEvent e){
        var players=new StackPanel();var watchers=new StackPanel();
        var watching=e.spectators??Array.Empty<TourSpectator>();
        var total=Math.Max(e.spectatorCount,watching.Length);
        bool split=TourHasChannel(e);
        var statusByPlayer=new Dictionary<string,TourMatch>();
        foreach(var m in e.matches.Where(x=>x.state=="playing"||x.state=="called")){
            if(!string.IsNullOrEmpty(m.left))statusByPlayer[m.left]=m;
            if(!string.IsNullOrEmpty(m.right))statusByPlayer[m.right]=m;
        }
        void Row(StackPanel target,TourPlayer person,string state,string tone,int match,string tooltip){
            bool me=person.id==TourMe;
            var text=TL(person.name,14,me?Gold54:White54,true);
            var label=TL(state,12,tone);
            var avatar=TreeAvatar(person,27);
            var flag=string.IsNullOrEmpty(person.country)?null:CountryFlag(person.country,16);
            var line=TG("36 "+(flag==null?"0":"20")+" * Auto",avatar,flag,text,TM(label,6));
            line.Height=36;line.ToolTip=person.name+"   ·   "+tooltip;
            if(match>0){
                var jump=TourSmallLink("",()=>TourTab("matches",match));
                jump.Height=36;jump.Padding=new Thickness(0);jump.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                jump.ToolTip=line.ToolTip;
                System.Windows.Automation.AutomationProperties.SetName(jump,(string)line.ToolTip);
                var linked=new Grid();
                linked.Children.Add(jump);line.IsHitTestVisible=false;linked.Children.Add(line);
                target.Children.Add(linked);
            }else target.Children.Add(line);
        }
        foreach(var p in e.players.OrderBy(x=>x.listed).ThenBy(x=>x.place==0?999:x.place).ThenBy(x=>x.name)){
            statusByPlayer.TryGetValue(p.id,out var duel);
            string state=p.place>0?"#"+p.place:!p.online&&p.status!="dq"?TourStatus("offline"):p.status=="waiting"&&e.state=="open"&&p.@checked?TT("Подтверждён","Checked in"):TourStatus(p.status);
            if(duel!=null)state+="  #"+duel.id;
            string tone=p.place>=1&&p.place<=3?Gold54:!p.online?Dim54:p.status=="playing"||p.status=="ready"?Green54:p.status=="review"||p.status=="dq"?Red54:Ice54;
            Row(players,p,state,tone,duel?.id??0,state+(string.IsNullOrEmpty(p.role)?"":"   ·   "+TourRole(p.role))+(duel==null?"":"   ·   #"+duel.id));
        }
        if(e.players.Length==0)players.Children.Add(TM(TL(TT("Заявок пока нет","No entries yet"),13,Dim54),5,7));
        foreach(var s in watching){
            bool playing=s.status=="watching"&&s.match>0;
            string state=playing?TT("Матч #","Match #")+s.match:TT("В обзоре","Viewing");
            Row(watchers,new TourPlayer{id=s.id,name=s.name,country=s.country,avatar=s.avatar},state,playing?Green54:Dim54,playing?s.match:0,state);
        }
        if(watching.Length==0)watchers.Children.Add(TM(TL(split?TT("Пока нет зрителей","No spectators yet"):TT("Список недоступен","List unavailable"),13,Dim54),5,7));
        if(total>watching.Length)watchers.Children.Add(TM(TL(TT("Ещё ","More  ")+(total-watching.Length),13,Dim54),5,7));
        var head=TG("* Auto",TH(TL(TT("Участники","Players"),15,White54,true),TM(TL(e.players.Length.ToString(),14,Ice54,true),9)),
            TourSmallLink(TT("Все  ↗","All  ↗"),()=>TourTab("players")));
        var foot=TH(TL(TT("Зрители","Spectators"),15,White54,true),TM(TL(split?total.ToString():"—",14,Ice54,true),9));
        var body=new Grid();
        body.RowDefinitions.Add(new RowDefinition{Height=new GridLength(2,GridUnitType.Star)});
        body.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});
        body.Children.Add(TD(TM(head,4,0,0,6),tourPlayersList=TScroll(players)));
        var audience=TourDivider(TD(TM(foot,5,11,0,8),tourViewersList=TScroll(watchers)));
        Grid.SetRow(audience,1);body.Children.Add(audience);
        return TourDivider(TM(body,12,1,0,0),1,0);
    }
    FrameworkElement TourPeople(TourEvent e){
        var list=new StackPanel();
        foreach(var p in e.players.OrderBy(x=>x.listed).ThenBy(x=>x.place==0?999:x.place).ThenBy(x=>x.name)){
            var more=TH();
            if(TourStaff(e)&&p.id!=TourMe&&e.state!="done"&&e.state!="cancelled")
                more.Children.Add(TourSmallLink(TT("Управление","Manage"),()=>ManageParticipant(p.id)));
            var player=TL(p.name+(p.id==TourMe?" "+Lang.Get("(вы)"):""),16,White54,true);
            var tag=p.place>0?"#"+p.place:Tier(p.elo);
            list.Children.Add(TM(TB(TG("52 44 52 * 130 140 Auto",TL(tag,16,p.place>0?Gold54:Ice54,true),
               string.IsNullOrEmpty(p.country)?TL("—",14,Dim54):CountryFlag(p.country,24),
               TreeAvatar(p,38),TS(player,TL(TourRole(p.role),12,Gold54)),TL(p.online?Lang.Get("В сети"):TT("Не в сети","Offline"),13,p.online?Green54:Dim54),
               TL(TourStatus(p.status),14,p.status=="playing"?Green54:Ice54,true),more)),0,0,5,6));
        }
        if(list.Children.Count==0)list.Children.Add(TL(TT("Заявок пока нет.","No registrations yet."),15,Dim54));
        return tourScroll=TScroll(list);
    }

    FrameworkElement TourPair(TourEvent e,TourMatch m,bool compact){
        var actions=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};
        bool me=TourIn(m),admin=TourStaff(e),stream=admin||e.role=="stream";
        var desc="#"+m.id+"    "+TourStage(m.stage)+" "+m.round+"   ·   FT"+m.target+(m.table>0?"   ·   "+Lang.Get("Стол")+" "+m.table:"");
        string a=TourName(e,m.left),b=TourName(e,m.right);
        var title=TG("* Auto",TL(desc,13,Dim54,true),TL(TourStatus(m.state),14,m.state=="review"?Red54:m.state=="playing"?Green54:Ice54,true));
        var n1=TL(a+(m.leftReady&&m.state=="called"?"  ✓":""),16,m.winner==m.left&&m.winner!=""?Gold54:White54,true);
        var n2=TL((m.rightReady&&m.state=="called"?"✓  ":"")+b,16,m.winner==m.right&&m.winner!=""?Gold54:White54,true);n2.TextAlignment=TextAlignment.Right;
        var body=TS(title,TM(TG("* Auto *",n1,TM(TL(m.leftWins+"  :  "+m.rightWins,17,Ice54,true),12,0,12),n2),0,6));
        void Button54(string text,string key,bool confirm=false,string player="",bool primary=false){
            var action=TA(text,()=>{
                if(confirm&&!TourConfirm(text+"?   #"+m.id))return;
                TourSend(key,new{id=e.id,match=m.id,player,text=confirm?text:""});
            },primary);
            actions.Children.Add(TM(action,0,4,6,0));
        }
        if(!me&&m.state=="playing"&&m.live)actions.Children.Add(TM(TA(Lang.Get("Смотреть бой"),()=>TourWatch(e,m),true),0,4,6));
        if(compact)actions.Children.Add(TM(TLink(TT("Подробнее","Details"),()=>TourTab("matches",m.id)),0,4));
        else{
            if(m.state=="playing")body.Children.Add(TM(TL(TT("Зрителей   ","Spectators   ")+m.watchers,13,Dim54),0,5));
            if(m.state=="review")body.Children.Add(TM(TL(TT("Разбор   /   ","Review   /   ")+TourReason(m.reason),14,Red54,false,true),0,5));
            if((me||admin)&&(m.state=="called"||m.state=="playing"))Button54(TT("Остановить для разбора","Request review"),"dispute",true);
            if(stream){
                if(m.state=="called"||m.state=="queued")Button54(TT("Отложить для эфира","Hold for stream"),"hold");
                if(m.state=="held")Button54(TT("Снять задержку","Release"),"release");
                if(m.state=="playing"||m.state=="called"||m.state=="held")actions.Children.Add(TM(TA("OBS",()=>TourOverlay(e,m)),0,4));
            }
            if(admin&&m.state=="review"){
                Button54(TT("Переиграть бой","Replay game"),"replay",true);
                Button54(TT("Победа P1","Award P1"),"award",true,m.left);
                Button54(TT("Победа P2","Award P2"),"award",true,m.right);
            }
            if(admin&&m.state=="called")Button54(TT("Продлить","Extend"),"extend");
        }
        FrameworkElement card=compact?TG("* Auto",TM(body,0,0,10),actions):TS(body,actions);
        return TM(TB(card,m.id==tourPick?"#223247":Surface54,12,7,m.id==tourPick?Gold54:me?Ice54:Line54),0,0,5,7);
    }
    FrameworkElement TourMatches(TourEvent e){
        var rows=new StackPanel();
        foreach(var m in e.matches.OrderBy(x=>x.id==tourPick?0:x.state=="review"?1:x.state=="playing"?2:x.state=="called"?3:x.state=="held"?4:x.state=="queued"?5:x.state=="done"?6:7).ThenBy(x=>x.id))
            rows.Children.Add(TourPair(e,m,false));
        if(e.matches.Length==0)rows.Children.Add(TL(TT("Пары появятся после начала турнира.","Pairings will appear at the start."),16,Dim54));
        return tourScroll=TScroll(rows);
    }
    Window tourBroadcast;
    string tourBroadcastId;
    int tourBroadcastPair;
    void TourOverlay(TourEvent e,TourMatch m){
        if(Preview)return;
        tourBroadcastId=e.id;tourBroadcastPair=m.id;
        if(tourBroadcast==null){
            tourBroadcast=new Window{Title="SF3 Next   /   OBS",Width=780,Height=136,MinWidth=480,MinHeight=128,Background=BrushOf(Ink54),ShowActivated=false,Owner=this};
            tourBroadcast.Closed+=(s,a)=>tourBroadcast=null;
            tourBroadcast.Show();
        }
        TourOverlayTick(e);
    }
    void TourOverlayTick(TourEvent e){
        if(tourBroadcast==null||e.id!=tourBroadcastId)return;
        var m=e.matches.FirstOrDefault(x=>x.id==tourBroadcastPair);if(m==null){tourBroadcast.Close();return;}
        var right=TL(TourName(e,m.right),21,"#FF8DAD",true);right.TextAlignment=TextAlignment.Right;
        var label=TL(e.name+"    /    "+TourStage(m.stage)+"    /    FT"+m.target+"    /    "+TourStatus(m.state),14,Gold54,true);
        label.TextAlignment=TextAlignment.Center;
        tourBroadcast.Content=TM(TS(label,TM(TG("* Auto *",TL(TourName(e,m.left),21,Ice54,true),TM(TL(m.leftWins+"   :   "+m.rightWins,24,White54,true),20,0,20),right),0,4)),18,0,18);
    }
    // A chat belongs to one account, tournament and server-assigned channel.
    // Keep its actual editor alive across refreshes so a reply never overwrites
    // text entered while a previous message was being sent.
    string tourChatKey="",tourSent,tourSentKey="",tourChatStamp="",tourChatContext="",tourChannel="spectators";
    readonly Dictionary<string,string> tourDrafts=new Dictionary<string,string>();
    TextBox tourEntry;
    StackPanel tourChatPanel;
    ScrollViewer tourChatScroll;
    DockPanel tourChatBody;
    static bool TourHasChannel(TourEvent e)=>e?.chatChannel=="players"||e?.chatChannel=="spectators";
    static bool TourDual(TourEvent e)=>e.dualChat&&e.canPlayerChat&&e.chatChannel=="players";
    string TourChatTarget(TourEvent e)=>TourDual(e)?(tourTab=="live"?"spectators":tourChannel):e.chatChannel;
    string TourScope(TourEvent e)=>!TourHasChannel(e)?"":e.id+"/"+TourMe+"/"+TourChatTarget(e);
    void TourCheckChat(TourEvent e){
        // Changing event, account or membership revokes old drafts and references.
        string context=TourHasChannel(e)?e.id+"/"+TourMe+"/"+e.chatChannel+"/"+TourDual(e)+"/"+e.chatOpen:"";
        if(context!=tourChatContext){TourClearChat();tourChatContext=context;}
    }
    void TourClearChat(){
        tourSent=null;tourSentKey="";tourChatContext="";tourChannel="spectators";
        tourDrafts.Clear();TourDropEditor();
    }
    void TourDropEditor(){
        tourChatKey="";tourDraft="";tourChatStamp="";
        if(tourEntry!=null){tourEntry.IsEnabled=false;tourEntry.Clear();}
        tourChatPanel?.Children.Clear();
        tourEntry=null;tourChatPanel=null;tourChatBody=null;tourChatScroll=null;
    }
    void TourChatRefresh(TourEvent e){
        if(tourChatPanel==null||tourChatKey!=TourScope(e))return;
        var lines=(TourDual(e)&&TourChatTarget(e)=="spectators"?e.publicMessages:e.messages)??Array.Empty<ChatLine>();
        var stamp=tourJson.Serialize(lines);
        if(tourChatStamp==stamp)return;
        tourChatStamp=stamp;
        bool tail=tourChatScroll.ScrollableHeight-tourChatScroll.VerticalOffset<3;
        double offset=tourChatScroll.VerticalOffset;
        long anchor=0;
        if(!tail){
            foreach(FrameworkElement child in tourChatPanel.Children){
                if(!(child.Tag is long id))continue;
                if(offset<child.ActualHeight){anchor=id;break;}
                offset-=child.ActualHeight;
            }
        }
        tourChatPanel.Children.Clear();
        foreach(var m in lines){
            var stampText=TourDate(m.ts).ToString("HH:mm");
            var text=TL("",14,White54,false,true);
            text.Inlines.Add(new System.Windows.Documents.Run(stampText+"   "){Foreground=BrushOf(Dim54),FontSize=12});
            text.Inlines.Add(new System.Windows.Documents.Run(m.name+"   "){Foreground=BrushOf(Ice54),FontWeight=FontWeights.SemiBold});
            AppendMessage(text,m.text??"",stampText+" "+m.name+" ");
            var row=TG("31 *",TreeAvatar(new TourPlayer{avatar=m.avatar},22),TM(text,2,3,7,3));
            row.MinHeight=26;row.Tag=m.id;tourChatPanel.Children.Add(row);
        }
        if(lines.Length==0)tourChatPanel.Children.Add(TM(TL(e.chatOpen?
            TT("Здесь пока нет сообщений","No messages yet"):TT("Чат завершён","Chat closed"),13,Dim54),5,7));
        if(tail){tourChatScroll.ScrollToBottom();return;}
        var pane=tourChatPanel;var scroll=tourChatScroll;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{
            if(pane!=tourChatPanel||stamp!=tourChatStamp)return;
            double y=0;
            foreach(FrameworkElement child in pane.Children){
                if(child.Tag is long id&&id==anchor){scroll.ScrollToVerticalOffset(y+offset);return;}
                y+=child.ActualHeight;
            }
            scroll.ScrollToTop();
        }));
    }
    void TourSendChat(TextBox editor){
        var e=tourEvent;
        if(editor!=tourEntry||!editor.IsEnabled||!connected||!TourHasChannel(e)||!e.chatOpen||
            tourChatKey!=TourScope(e)||string.IsNullOrWhiteSpace(editor.Text))return;
        if(tourBusy){TourNotice(TT("Дождитесь ответа сервера.","Waiting for server."));return;}
        tourSent=editor.Text;tourSentKey=tourChatKey;
        TourSend("chat",new{id=e.id,text=tourSent.Trim(),channel=TourChatTarget(e),dualChat=e.dualChat});
    }
    FrameworkElement TourChat(TourEvent e){
        TourCheckChat(e);
        var key=TourScope(e);
        bool inLive=tourTab=="live";
        if(tourChatKey!=key||e.chatOpen!=(tourEntry!=null)||(tourChatBody?.Tag as string)!=(inLive?"live":"tabs"))TourDropEditor();
        if(inLive&&!TourDual(e)&&e.chatChannel=="players")
            return TM(TL(TT("Общий чат появится после обновления мастера.","Public chat requires the updated server."),14,Dim54,false,true),10,10,10,0);
        if(key==""){
            var unavailable=TL(TT("Для раздельных чатов требуется обновление сервера.",
                "Separate chats require an updated server."),14,Dim54,false,true);
            return TM(unavailable,5,8,5,8);
        }
        if(tourChatBody==null){
            tourChatKey=key;
            bool players=TourChatTarget(e)=="players";
            var title=players?TT("Чат участников","Player chat"):TT("Общий чат","Public chat");
            var channels=TH();
            if(TourDual(e)&&!inLive){
                void ButtonFor(string channel,string label,bool active){
                    var tab=TLink(label,()=>{
                        if(tourEvent==null||!TourDual(tourEvent)||tourChatKey!=key||channel==tourChannel)return;
                        tourChannel=channel;TourRender(true);tourEntry?.Focus();
                    },active);
                    tab.Height=28;tab.FontSize=13;tab.Padding=new Thickness(10,0,10,0);
                    System.Windows.Automation.AutomationProperties.SetAutomationId(tab,"TourChat_"+channel);
                    channels.Children.Add(tab);
                }
                ButtonFor("spectators",TT("Общий","Public"),!players);
                ButtonFor("players",TT("Участники","Players"),players);
                channels.Children.Add(TM(TL(players?TT("Только для игроков и организатора","Players and organizer only"):
                    TT("Виден всем в турнире","Visible to everyone in the event"),12,Dim54),5));
            }else channels.Children.Add(TL(title,14,players?Ice54:Gold54,true));
            var heading=TM(TG("* Auto",channels,e.chatOpen?null:TL(TT("Только чтение","Read only"),12,Dim54)),2,5,4,3);
            tourChatPanel=new StackPanel();
            tourChatScroll=TScroll(tourChatPanel);
            System.Windows.Automation.AutomationProperties.SetAutomationId(tourChatScroll,"TournamentMessages");
            FrameworkElement footer=null;
            if(e.chatOpen){
                tourDraft=tourDrafts.TryGetValue(key,out var draft)?draft:"";
                var entry=tourEntry=TourInput(tourDraft,240);
                entry.Height=34;
                System.Windows.Automation.AutomationProperties.SetAutomationId(entry,"TournamentSay");
                System.Windows.Automation.AutomationProperties.SetName(entry,title);
                entry.TextChanged+=(s,k)=>{if(entry==tourEntry&&key==tourChatKey)tourDrafts[key]=tourDraft=entry.Text;};
                entry.KeyDown+=(s,k)=>{if(k.Key==Key.Enter){TourSendChat(entry);k.Handled=true;}};
                var send=TA(inLive?"➤":TT("Отправить","Send"),()=>TourSendChat(entry),true);send.Height=34;
                send.ToolTip=TT("Отправить","Send");System.Windows.Automation.AutomationProperties.SetName(send,send.ToolTip.ToString());
                send.Margin=new Thickness(0);
                footer=TM(TG("* Auto",TM(entry,0,0,8),send),0,5);
            }
            tourChatBody=TD(heading,tourChatScroll,footer);
            tourChatBody.Tag=inLive?"live":"tabs";
        }
        TourChatRefresh(e);
        if(tourChatBody.Parent is Border previous)previous.Child=null;
        return new Border{Child=tourChatBody};
    }

}
}
