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
    string tourView="list",tourTab="overview",tourMessage="",tourFocus="",tourAccount="",tourLoaded="",tourDraft="";
    long tourNext,tourLastSound,tourOverlayNext;
    int tourFilter,tourSort,tourPick;
    bool tourBusy,tourCalendar,tourCodeEntry,tourCheckShown;
    string tourPendingOpen="",tourBracketId="";
    long tourDeadline,tourServerTime,tourServerAt;
    bool tourRecovery;
    string tourReturn="";
    DateTime tourMonth=new DateTime(DateTime.Today.Year,DateTime.Today.Month,1);
    DateTime? tourDay;
    TourEvent[] tourList=Array.Empty<TourEvent>();
    TourEvent tourEvent;
    TourHistory[] tourRows=Array.Empty<TourHistory>();
    TextBlock tourTime,tourBanner,tourReading;
    string tourEnemy="";
    int tourTable;
    readonly HashSet<string> tourCelebrated=new HashSet<string>();
    readonly JavaScriptSerializer tourJson=new JavaScriptSerializer{MaxJsonLength=420000};
    const string Gold54="#FFCF61", Ice54="#8FCAFF", Green54="#69DBAF", Red54="#FF8E94", Dim54="#A9B6C8", White54="#F2F6FC",Ink54=Primer.Canvas,Surface54=Primer.Surface,Line54="#30363D";
    // Older masters have no clock sample. Once available, use only server
    // seconds plus the elapsed stopwatch, independent of the Windows clock.
    long NowTour=>tourServerTime>0?tourServerTime+(age.ElapsedMilliseconds-tourServerAt)/1000:DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    void SyncTourTime(long server){
        if(server<=0||server>253402214400L)return;
        long estimate=NowTour;
        if(tourServerTime>0&&server<=estimate&&estimate-server<=1)return;
        tourServerTime=server;tourServerAt=age.ElapsedMilliseconds;
    }
    static DateTime TourDate(long value)=>DateTimeOffset.FromUnixTimeSeconds(Math.Max(0,Math.Min(253402214400L,value))).LocalDateTime;
    static string TourKind(string value){
        switch(value){case "de":return TT("Две сетки","Double elimination");case "se":return TT("На вылет","Single elimination");
        case "rr":return TT("Круговой","Round robin");case "swiss":return TT("Швейцарская","Swiss");
        case "groups":return TT("Группы и плей-офф","Groups + playoffs");default:return value;}
    }
    static string TourState(TourEvent e)=>e.state=="done"?TT("Завершён","Finished"):e.state=="cancelled"?TT("Отменён","Cancelled"):
        e.state=="live"?TT("Идёт","Live"):e.state=="paused"?TT("Пауза","Paused"):e.listed?(e.@checked?TT("Резерв подтверждён","Waitlist confirmed"):TT("В резерве","Waitlist")):
        e.@checked?TT("Участие подтверждено","Checked in"):e.joined?TT("Вы участвуете","Registered"):e.locked?TT("По коду","Private"):TT("Регистрация","Open");
    static bool TourRunning(TourEvent e)=>e.state=="live"||e.state=="paused";
    static bool TourStaff(TourEvent e)=>e.role=="owner"||e.role=="judge";
    bool TourCheckable(TourEvent e)=>e.state=="open"&&e.joined&&!e.@checked&&NowTour>=e.start-e.checkMinutes*60;
    string TourClock(long value,bool recovery){
        long now=NowTour;
        long left=value>now?Math.Min(value-now,recovery?60L:86400L):0;
        return (left/60).ToString("00")+":"+(left%60).ToString("00");
    }
    static TextBlock TL(string text,double size=14,string tone=White54,bool bold=false,bool wrap=false){
        var b=new TextBlock{Text=text,Foreground=BrushOf(tone),FontSize=size,FontWeight=bold?FontWeights.Bold:FontWeights.Normal,
            TextTrimming=wrap?TextTrimming.None:TextTrimming.CharacterEllipsis,TextWrapping=wrap?TextWrapping.Wrap:TextWrapping.NoWrap,VerticalAlignment=VerticalAlignment.Center};
        return b;
    }
    static StackPanel TS(params UIElement[] items){var p=new StackPanel{VerticalAlignment=VerticalAlignment.Center};foreach(var item in items)if(item!=null)p.Children.Add(item);return p;}
    static StackPanel TH(params UIElement[] items){var p=TS(items);p.Orientation=Orientation.Horizontal;return p;}
    static Grid TG(string columns,params UIElement[] items){
        var g=new Grid();var fmt=new GridLengthConverter();
        foreach(var n in columns.Split(' '))g.ColumnDefinitions.Add(new ColumnDefinition{Width=(GridLength)fmt.ConvertFromInvariantString(n)});
        for(int i=0;i<items.Length;i++){var x=items[i];if(x==null)continue;Grid.SetColumn(x,i);g.Children.Add(x);}
        return g;
    }
    static Border TB(UIElement child,string color=Surface54,int pad=12,int radius=7,string border=Line54){
        return new Border{Child=child,Background=BrushOf(color),Padding=new Thickness(pad),CornerRadius=new CornerRadius(radius),
            BorderBrush=BrushOf(border),BorderThickness=new Thickness(1),SnapsToDevicePixels=true};
    }
    static T TM<T>(T el,double left=0,double top=0,double right=0,double bottom=0) where T:FrameworkElement {
        el.Margin=new Thickness(left,top,right,bottom);return el;
    }
    static ScrollViewer TScroll(FrameworkElement child)=>new ScrollViewer{Content=child,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,CanContentScroll=false};
    static DockPanel TD(FrameworkElement top,FrameworkElement center,FrameworkElement bottom=null){
        var p=new DockPanel();if(top!=null){DockPanel.SetDock(top,Dock.Top);p.Children.Add(top);}
        if(bottom!=null){DockPanel.SetDock(bottom,Dock.Bottom);p.Children.Add(bottom);}
        p.Children.Add(center);return p;
    }
    Button TA(string text,Action call,bool primary=false,int width=0){
        var b=new Button{Content=text,Style=(Style)B("Hall").FindResource(primary?"Primary":"Secondary"),Height=35,FontSize=14,Padding=new Thickness(12,2,12,2),
            MinWidth=32,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,6,0)};
        if(width>0)b.Width=width;
        b.Click+=(s,e)=>{if(call!=null)call();};return b;
    }
    Button TLink(string text,Action go,bool active=false){
        var b=TA(text,go);b.Background=active?BrushOf("#293D53"):Brushes.Transparent;b.BorderBrush=active?BrushOf("#456586"):Brushes.Transparent;
        b.Foreground=BrushOf(active?Gold54:Dim54);return b;
    }
    void TourRender(bool keepScroll=false){
        if(page!="Tournaments")return;
        if(tourView!="demo"&&demoCup!=null){DemoExit();}
        TourManageClearTimers();
        CastDetach(ref castCover);castScreen=null;artProgress=null;
        tourPicture=null;tourBuffer=tourScore=null;
        var container=Q<Border>("TournamentsPage");
        var focused=demoChatEntry?.IsKeyboardFocusWithin==true?demoChatEntry:tourEntry!=null&&tourEntry.IsKeyboardFocusWithin?tourEntry:null;
        int caret=focused?.SelectionStart??0,selection=focused?.SelectionLength??0;
        double py=tourPlayersList?.VerticalOffset??0,vy=tourViewersList?.VerticalOffset??0,ry=tourRuleScroll?.VerticalOffset??0;
        tourPlayersList=null;tourViewersList=null;tourRuleScroll=null;
        var old=tourScroll;
        double y=keepScroll&&old!=null?old.VerticalOffset:0;
        tourScroll=null;tourTime=null;tourReading=null;
        if(tourView=="event"&&tourEvent!=null){
            tourCheckShown=TourCheckable(tourEvent);
        }
        FrameworkElement content;
        if(tourView=="demo"&&demoCup!=null)content=DemoView();
        else if(tourView=="form")content=TourForm(ArtPick);
        else if(tourView=="history")content=TourHistoryPage();
        else if(tourView=="event"&&tourEvent!=null)content=TourDetail(tourEvent);
        else content=TourBrowser();
        tourBanner=TL("",14,Gold54,true,true);TourNotice(tourMessage);
        var host=TD(null,content,tourBanner);
        container.Child=TM(host,18,14,18,14);
        if(!DrawEditing(CastCurrent))seedPerson="";
        CastRefresh();
        if(tourView=="demo")DemoAlertTick();
        if(tourScroll!=null&&y>0)tourScroll.ScrollToVerticalOffset(y);
        if(keepScroll){
            if(py>0)tourPlayersList?.ScrollToVerticalOffset(py);
            if(vy>0)tourViewersList?.ScrollToVerticalOffset(vy);
            if(ry>0)tourRuleScroll?.ScrollToVerticalOffset(ry);
        }
        if(focused!=null&&(focused==tourEntry||focused==demoChatEntry)&&container.IsAncestorOf(focused)){
            focused.Focus();
            focused.Select(caret,selection);
        }
    }
    ScrollViewer tourScroll;
    void TourNotice(string message){
        tourMessage=message??"";if(tourBanner==null)return;
        tourBanner.Text=tourMessage;tourBanner.Visibility=string.IsNullOrEmpty(message)?Visibility.Collapsed:Visibility.Visible;
        TM(tourBanner,3,7,3,0);
    }
    void ReturnToTournament(string id){
        // FinishMatch can precede the next successful hello by many seconds.
        // Keep this separate from an ordinary click queued behind a list request.
        tourEvent=null;tourFocus="";tourPendingOpen="";tourBracketId="";tourCodeEntry=false;
        tourView="list";tourMessage="";tourReturn=id;tourNext=0;
        ShowPage("Tournaments");
        if(!connected)TourNotice(Lang.Get("Восстанавливаем подключение…"));
    }
    void CancelTourReturn(){
        if(tourReturn=="")return;
        if(tourFocus==tourReturn)tourFocus="";
        tourReturn="";tourNext=0;tourMessage="";
    }
    void TourPage(string next){
        if(next!="Tournaments"){seedPerson="";CastClose();CastStop();}
        if(next!="Tournaments"&&tourView=="demo"){DemoExit();tourView="list";tourMessage="";}
        if(next!="Tournaments"&&tourDesk!="")TourStopWatch();
        if(next!="Tournaments"){CancelTourReturn();tourPendingOpen="";tourBracketId="";tourBanner=null;tourTime=null;tourReading=null;return;}
        TourRender();
        if(!Preview&&tourReturn==""&&tourView!="form"&&tourNext<=age.ElapsedMilliseconds)TourRefresh();
    }
    void TourHome(){
        if(tourDesk!="")TourStopWatch();
        DemoExit();manageExtra=0;
        CancelTourReturn();TourClearChat();
        tourView="list";tourEvent=null;tourFocus="";tourPendingOpen="";tourBracketId="";tourPick=0;tourDay=null;tourDraft="";tourMessage="";tourCodeEntry=false;
        TourRender();TourRefresh();
    }
    void TourRefresh(){
        if(Preview||tourBusy||!connected||hall?.tourVersion<1||closing||quitting)return;
        if(tourView=="event"&&tourEvent!=null)TourSend("get",new{id=tourEvent.id});
        else if(tourView=="list")TourSend("list",new{});
        else if(tourView=="history"){tourRequestAccount=tourAccount;TourSend("history",new{player=tourAccount});}
    }
    void TourOpen(string id){
        if(viewerOpenId!=id)viewerOpenId="";
        CancelTourReturn();
        if(Preview){
            tourEvent=tourList.FirstOrDefault(e=>e.id==id);tourView="event";
            tourTab=viewerOpenId==id&&tourEvent!=null&&TourRunning(tourEvent)?"live":tourBracketId==id?"bracket":"overview";
            tourBracketId=viewerOpenId="";TourRender();return;
        }
        if(tourBusy){tourPendingOpen=id;return;}
        tourPendingOpen="";
        if(tourDesk!=""&&tourDesk!=id)TourStopWatch();
        if(tourEvent?.id!=id)TourClearChat();
        tourFocus=id;tourMessage="";tourPick=0;tourTab="overview";tourDraft="";
        TourSend("get",new{id});
    }
    bool tourOverlayRequest;
    void TourSend(string op,object body,bool overlay=false,byte[] artwork=null){
        bool alert=tourAlertSending!=""&&(op=="check"||op=="ready");
        if(tourView=="demo"&&!overlay&&op!="history"&&!alert)return;
        if(tourBusy){TourNotice(TT("Дождитесь ответа сервера.","Waiting for server."));return;}
        if(!connected||wire==null||hall?.tourVersion!=1){TourNotice(TT("Турниры доступны после подключения к мастеру 0.9.55.","Connect to a 0.9.55 master to use tournaments."));return;}
        if(op=="create"){
            if(artwork!=null&&artPending!=""){TourNotice(TT("Дождитесь загрузки фона.","Wait for the artwork upload."));return;}
            createArtwork=artwork;
        }
        tourBusy=true;tourOverlayRequest=overlay;
        if(!overlay&&!alert)tourNext=age.ElapsedMilliseconds+2500;
        if(!alert&&op!="list"&&op!="get"&&op!="history")TourNotice("");
        Post("tournament",tourJson.Serialize(body),op);
    }
    static string TourError(string key){
        switch(key){
            case "muted":return TT("Вам временно ограничили отправку сообщений.","Your chat privileges are temporarily suspended.");
            case "tour_channel":return TT("Канал изменился. Проверьте адресатов перед отправкой.","Channel changed. Check the recipients before sending.");

            case "tour_cascade":return TT("Результат влияет на следующие матчи. Откройте решение ещё раз.","Later sets depend on this result. Review the decision again.");
            case "tour_stale":return TT("Сетка уже изменилась. Выберите матч заново.","Bracket changed. Select the match again.");
            case "tour_missing":return TT("Турнир не найден. Проверьте код.","Tournament not found. Check the code.");
            case "tour_access":return TT("Нет доступа к турниру или действию.","No access to this event or action.");
            case "tour_settings":return TT("Проверьте параметры турнира и время начала.","Check tournament settings and start time.");
            case "tour_small":return TT("Недостаточно подтвердивших участие игроков.","Not enough checked-in players.");
            case "tour_closed":return TT("Регистрация закрыта.","Registration closed.");
            case "tour_duplicate":return TT("Такой турнир уже создан.","This tournament already exists.");
            case "tour_rank":return TT("Ваш ранг не входит в диапазон турнира.","Your rank is outside the tournament limits.");
            case "tour_region":return TT("Проверьте страну в профиле. Действует ограничение по региону.","Check your profile country. Region restrictions apply.");
            case "tour_wifi":return TT("Для участия требуется кабельное подключение.","A wired link is required.");
            case "tour_ping":return TT("Пинг не измерен или превышает лимит.","Ping unavailable or above the limit.");
            case "tour_full":return TT("Нет свободных мест.","This event is full.");
            case "tour_check":return TT("Подтверждение участия сейчас недоступно.","Check-in unavailable.");
            case "tour_live":return TT("Действие недоступно во время боя.","Not available while playing.");
            case "tour_storage":return TT("Не удалось сохранить турнир. Повторите позже.","Unable to save tournament. Try later.");
            case "too_large":return TT("Сообщение слишком большое. Сократите текст.","Message too long. Shorten the text.");
            case "tour_match":return TT("Статус пары изменился. Обновите сетку.","The match state changed. Refresh the bracket.");
            case "tour_busy":case "player_busy":return TT("Сначала выйдите из комнаты, поиска или просмотра.","Leave rooms, queues and spectating first.");
            default:return Reason(key);
        }
    }
    void TourReply(string op,LobbyState r){
        var artwork=op=="create"?createArtwork:null;
        if(op=="create")createArtwork=null;
        tourBusy=false;if(closing||quitting)return;
        if(ArtReply(op,r))return;
        if(ViewerReply(op,r))return;
        if(TourAlertReply(r))return;
        // Background OBS polls must never change the active event, its chat or its refresh deadline.
        if(tourOverlayRequest){
            tourOverlayRequest=false;
            if(r?.tourney!=null&&string.IsNullOrEmpty(r.error))TourOverlayTick(r.tourney);
            else if(r?.error=="tour_missing"||r?.error=="tour_access")tourBroadcast?.Close();
            return;
        }
        TourManageReply(op,r);
        if(op=="watch"&&tourWatchRequest!=""){
            bool ok=r?.watch!=null&&string.IsNullOrEmpty(r.error);
            TourWatchReply(ok);
            if(ok)return;
        }
        if(r==null||!string.IsNullOrEmpty(r.error)){
            if(op=="get"&&tourReturn!=""&&tourFocus==tourReturn){
                if(r==null||r.error=="network"||r.error=="session_expired"||r.error=="rate_limited")tourNext=age.ElapsedMilliseconds+1200;
                else CancelTourReturn();
            }
            if(op=="chat")tourSent=null;
            if((op=="chat"||op=="get")&&(r?.error=="tour_channel"||r?.error=="tour_access"||r?.error=="tour_missing")){
                TourClearChat();
                if(op=="get"&&r.error!="tour_channel"&&tourEvent!=null&&
                    (tourFocus==""||tourFocus==tourEvent.id)){
                    if(tourBroadcastId==tourEvent.id)tourBroadcast?.Close();
                    CastClose();
                    if(tourDesk==tourEvent.id)TourStopWatch();
                }
                if(tourEvent!=null){
                    tourEvent.chatChannel="";tourEvent.chatOpen=false;tourEvent.messages=tourEvent.publicMessages=Array.Empty<ChatLine>();
                    tourEvent.canPlayerChat=tourEvent.dualChat=false;
                    tourEvent.spectators=Array.Empty<TourSpectator>();tourEvent.spectatorCount=0;
                    if(tourView=="event")TourRender(true);
                }
                if(r.error=="tour_channel")tourNext=0;
            }
            tourBracketId="";if(op=="history"&&tourMini!=null)tourMiniStatus.Text=TourError(r?.error??"network");
            TourNotice(TourError(r?.error??"network"));tourFocus="";return;
        }
        if(op=="history"||op=="feature"){
            tourRows=r.tourHistory??Array.Empty<TourHistory>();
            if(tourRequestAccount==miniAccount)TourMiniFill();
            if(tourView=="history"&&tourAccount==tourRequestAccount)TourRender(true);
            return;
        }

        if(op=="list"){
            if(r.events==null)return;
            bool different=tourJson.Serialize(r.events)!=tourJson.Serialize(tourList);
            tourList=r.events;
            if(tourView=="list"&&!tourCodeEntry&&(different||tourLoaded!="list"||tourList.Length==0)){tourLoaded="list";TourRender(true);}
            return;
        }
        if(op=="watch"&&r.watch!=null){ShowPage("Hall");return;}
        var e=r.tourney;
        if(e==null){tourNext=0;if(op=="leave")TourHome();return;}
        SyncTourTime(e.now);
        if(tourEvent?.id==e.id)tourEvent.now=e.now; // Clock samples alone do not change the view.
        if(op=="get"&&tourReturn!=""&&tourReturn==e.id&&tourFocus==e.id){
            if(Testing)Note("TOUR_RETURN "+e.id);
            tourReturn="";
        }
        TourOverlayTick(e);
        bool opening=tourFocus==e.id||op=="create"||op=="join";
        if(!opening&&(tourView!="event"||tourEvent?.id!=e.id))return;
        bool switched=tourEvent?.id!=e.id;
        // The editor and video stay mounted when the only change is chat.
        // Old snapshots are local to this view and are replaced below.
        if(!switched&&tourEvent!=null){
            tourEvent.messages=e.messages;tourEvent.publicMessages=e.publicMessages;
        }
        bool changed=switched||tourEvent==null||tourEvent.revision!=e.revision||tourJson.Serialize(e)!=tourJson.Serialize(tourEvent);
        TourCheckChat(e);
        if(op=="chat"){
            if(tourEntry!=null&&tourSentKey==tourChatKey&&tourSent==tourEntry.Text)tourEntry.Clear();
            if(tourDrafts.TryGetValue(tourSentKey,out var acknowledged)&&acknowledged==tourSent)tourDrafts.Remove(tourSentKey);
            tourSent=null;tourSentKey="";
        }
        if(opening){tourFocus="";tourTab=tourBracketId==e.id?"bracket":"overview";tourBracketId="";tourView="event";tourMessage="";tourCodeEntry=false;tourPick=0;}
        if(opening&&viewerOpenId==e.id){viewerOpenId="";if(TourRunning(e))tourTab="live";}
        bool ended=e.state=="done"&&tourEvent?.state!="done";
        if(ended){tourTab="overview";tourPick=0;}
        tourEvent=e;
        
        if(tourView=="event"&&page=="Tournaments"){
            if(changed||opening||(op!="get"&&op!="chat"))TourRender(!opening&&!ended);
            else if(tourTab=="chat"||tourTab=="overview"||tourTab=="live")TourChatRefresh(e);
        }
        if(artwork!=null)ArtCreated(e,artwork);
    }
    SoundPlayer tourSound;
    void TourVictory(){
        if(Preview||age.ElapsedMilliseconds-tourLastSound<1500&&tourLastSound>0)return;
        tourLastSound=age.ElapsedMilliseconds;
        try{
            if(tourSound==null)tourSound=new SoundPlayer(typeof(Shell).Assembly.GetManifestResourceStream("arcade.Podium.wav"));
            tourSound.Play();
        }catch(Exception){SystemSounds.Asterisk.Play();}
    }
    void TourTick(){
        DemoTick();
        TourManageTick();
        TourCheckLeave();
        if(tourMiniPending)TourRequestHistory();
        if(tourTime!=null){tourTime.Text=TourClock(tourDeadline,tourRecovery);TourQuality();}
        TourAlertTick();
        if(tourView=="demo")DemoAlertTick();
        ViewerTick();
        ArtPump();
        if(tourReturn!=""){
            if(page!="Tournaments"||tourView!="list"||tourCodeEntry||current!=null||IsViewing)CancelTourReturn();
            else{
                // Let HallTick flush the previous duel's receipt before get.
                if(connected&&wire!=null&&hall?.tourVersion==1&&!tourBusy&&pending==0&&tourEndToken==""&&age.ElapsedMilliseconds>=tourNext){
                    tourFocus=tourReturn;tourTab="overview";tourPick=0;tourDraft="";
                    TourSend("get",new{id=tourReturn});
                }
                return;
            }
        }
        if(tourView=="demo")return;
        if(!tourBusy&&tourPendingOpen!=""&&page=="Tournaments"&&connected&&tourView!="form"){
            TourOpen(tourPendingOpen);return;
        }
        if(page=="Tournaments"&&tourView=="event"&&tourEvent!=null&&tourCheckShown!=TourCheckable(tourEvent))TourRender(true);
        if(tourBroadcast!=null&&connected&&!tourBusy&&pending==0&&age.ElapsedMilliseconds>=tourOverlayNext&&(page!="Tournaments"||tourEvent?.id!=tourBroadcastId)){tourOverlayNext=age.ElapsedMilliseconds+2500;TourSend("get",new{id=tourBroadcastId},true);return;}
        if(page!="Tournaments"||!connected||hall?.tourVersion!=1||tourBusy||pending>0||age.ElapsedMilliseconds<tourNext||current!=null)return;
        tourNext=age.ElapsedMilliseconds+(tourView=="event"?1800:5500);
        if(tourView=="list"&&!tourCodeEntry||tourView=="event")TourRefresh();
    }
    FrameworkElement TourBrowser(){
        var title=TH(ArcadeTitle(Lang.Get("Турниры"),23),TM(TL(TT("Время на этом ПК","Local time"),13,Dim54),16));
        var buttons=TH(TLink(TT("Список","List"),()=>{CancelTourReturn();tourCalendar=false;tourDay=null;TourRender();},!tourCalendar),
            TLink(TT("Календарь","Calendar"),()=>{CancelTourReturn();tourCalendar=true;tourDay=null;TourRender();},tourCalendar));
        var demoTab=TLink(TT("Тестовый турнир","Demo tournament"),()=>DemoEnter(true),false);
        System.Windows.Automation.AutomationProperties.SetAutomationId(demoTab,"TournamentDemo");
        buttons.Children.Add(demoTab);
        if(hall?.viewerOnly!=true){
            buttons.Children.Add(TA(TT("По коду","Join by code"),()=>{CancelTourReturn();tourCodeEntry=!tourCodeEntry;TourRender();}));
            buttons.Children.Add(TA(TT("+   Создать турнир","+   New tournament"),()=>{CancelTourReturn();tourMessage="";tourView="form";TourRender();},true));
        }else tourCodeEntry=false;
        var top=TS(TG("* Auto",title,buttons));
        if(tourCodeEntry){
            var edit=TourInput("",32);Action join=()=>{if(edit.Text.Trim().Length>0)TourSend("join",new{code=edit.Text.Trim().ToUpperInvariant()});};
            edit.KeyDown+=(s,k)=>{if(k.Key==Key.Enter)join();};
            top.Children.Add(TM(TG("* 230 Auto",TL(TT("Введите код закрытого турнира","Enter a private tournament code")),TM(edit,0,0,8),TA(TT("Войти","Join"),join,true)),0,10));
        }
        var tabs=new StackPanel{Orientation=Orientation.Horizontal};
        int i=0;
        foreach(string name in new[]{TT("Все","All"),TT("Предстоящие","Upcoming"),TT("Активные","Live"),TT("Мои турниры","My events"),TT("Завершённые","Finished")}){
            int n=i++;tabs.Children.Add(TLink(name,()=>{CancelTourReturn();tourFilter=n;tourDay=null;TourRender();},tourFilter==n));
        }
        var ordering=TourCombo(new[]{TT("Сначала текущие","Live first"),TT("Ближайшие по дате","Earliest first"),TT("Новые по дате","Latest first"),TT("По участникам","Most players")},tourSort);
        ordering.SelectionChanged+=(s,e)=>{CancelTourReturn();tourSort=ordering.SelectedIndex;TourRender();};
        top.Children.Add(TM(TG("* 205",tabs,ordering),0,13,6,14));
        var rows=tourList.Where(t=>tourFilter==0||tourFilter==1&&t.state=="open"||tourFilter==2&&TourRunning(t)||
                       tourFilter==3&&(ViewerFollowing(t)||t.joined||t.listed||!string.IsNullOrEmpty(t.role)||t.owner==hall?.accountId)||tourFilter==4&&t.state=="done");
        rows=tourSort==1?rows.OrderBy(t=>t.start):tourSort==2?rows.OrderByDescending(t=>t.start):tourSort==3?rows.OrderByDescending(t=>t.count):
            rows.OrderBy(t=>TourRunning(t)?0:t.state=="open"?1:2).ThenBy(t=>t.state=="done"||t.state=="cancelled"?-t.start:t.start);
        var events=rows.ToArray();
        if(tourCalendar)return TD(top,TourCalendar(events));
        return TD(top,TourEventList(events,false));
    }
    FrameworkElement TourEventList(TourEvent[] rows,bool compact){
        var box=new StackPanel();
        if(rows.Length==0){
            string msg=!connected?TT("Подключитесь к лобби, чтобы увидеть турниры.","Connect to the lobby to view events."):
              hall?.tourVersion!=1?TT("Турниры появятся после обновления мастера.","Waiting for a tournament-enabled server."):
              tourBusy?TT("Обновляем расписание…","Checking schedule…"):TT("Турниров пока нет","No events here yet");
            var help=TL(msg,17,Dim54,true,true);help.TextAlignment=TextAlignment.Center;
            box.Children.Add(TM(TS(TourEmblem(0,70),TM(help,0,15)),5,85,5));
        }
        foreach(var e in rows){
            string when=TourDate(e.start).ToString("dd.MM.yyyy   HH:mm");
            var name=TL(e.name,17,White54,true);name.ToolTip=e.name;
            var state=TL(ViewerFollowing(e)?TT("Вы зритель","Following"):TourState(e),13,TourRunning(e)?Green54:e.state=="open"?Gold54:Dim54,true);
            var left=TS(name,TM(TL(e.ownerName+"   /   "+TourKind(e.format)+"   ·   FT"+e.ft,13,Dim54),0,5));
            var slot=TS(state,TM(TL(when,13,Dim54),0,5));
            var size=TS(TL(e.count+" / "+e.capacity,16,White54,true),TM(TL(TT("игроков","players"),12,Dim54),0,4));
            var open=TA(e.state=="done"?TT("Результаты","Results"):TourRunning(e)?TT("Обзор","Overview"):TT("Открыть","Details"),()=>TourOpen(e.id),TourRunning(e),124);
            FrameworkElement row;
            if(compact)row=TG("58 *",TourEmblem(e.emblem,42),TS(left,TM(TG("* Auto",slot,open),0,7)));
            else row=TG("80 * 135 202 140",TourEmblem(e.emblem,53),TM(left,4,0,12),size,slot,open);
            var card=TM(TB(row,TourRunning(e)?"#192D34":Surface54,11,7,TourRunning(e)?"#36665E":Line54),0,0,5,8);
            card.Cursor=Cursors.Hand;card.MouseLeftButtonUp+=(s,k)=>{if(!k.Handled)TourOpen(e.id);};box.Children.Add(card);
        }
        return tourScroll=TScroll(box);
    }
    FrameworkElement TourCalendar(TourEvent[] events){
        var culture=CultureInfo.GetCultureInfo(TT("ru-RU","en-US"));
        var nav=TG("Auto * Auto Auto",TA("‹",()=>{tourMonth=tourMonth.AddMonths(-1);tourDay=null;TourRender();}),
             TL(tourMonth.ToString("MMMM yyyy",culture),18,White54,true),TLink(TT("Сегодня","Today"),()=>{tourDay=DateTime.Today;tourMonth=tourDay.Value.AddDays(1-tourDay.Value.Day);TourRender();}),
             TA("›",()=>{tourMonth=tourMonth.AddMonths(1);tourDay=null;TourRender();}));
        var days=new UniformGrid{Rows=6,Columns=7};
        var dayTemplate=(ControlTemplate)System.Windows.Markup.XamlReader.Parse(@"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'>
            <Border Name='outline' BorderThickness='1' BorderBrush='Transparent' CornerRadius='6'><ContentPresenter HorizontalAlignment='Stretch' VerticalAlignment='Stretch'/></Border>
            <ControlTemplate.Triggers>
                <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='outline' Property='BorderBrush' Value='#82C8FF'/></Trigger>
                <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='outline' Property='BorderBrush' Value='#FFD16D'/></Trigger>
            </ControlTemplate.Triggers></ControlTemplate>");
        int skip=((int)tourMonth.DayOfWeek+6)%7;
        var week=new UniformGrid{Rows=1,Columns=7,Height=30};
        for(int i=0;i<7;i++)week.Children.Add(TM(TL(culture.DateTimeFormat.AbbreviatedDayNames[(i+1)%7],13,Dim54,true),10));
        for(int i=0;i<42;i++){
            var day=tourMonth.AddDays(i-skip);bool chosen=tourDay==day;
            var hits=events.Where(x=>TourDate(x.start).Date==day).ToArray();
            var stamp=TL(day.Day.ToString(),15,day==DateTime.Today?Gold54:day.Month!=tourMonth.Month?"#657384":White54,true);
            var marks=TH();
            foreach(var e in hits.Take(3))marks.Children.Add(TM(TourEmblem(e.emblem,18),0,0,2));
            if(hits.Length>3)marks.Children.Add(TL("+"+(hits.Length-3),11,Ice54));
            var cell=TB(TS(stamp,TM(marks,0,3)),chosen?"#264567":hits.Length>0?"#1D303F":Ink54,5,5,chosen?Ice54:day==DateTime.Today?Gold54:Line54);
            var key=new Button{Template=dayTemplate,Content=cell,Margin=new Thickness(2),Cursor=Cursors.Hand,HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch,BorderThickness=new Thickness(0),Padding=new Thickness(0),Background=Brushes.Transparent};
            key.Click+=(s,k)=>{tourDay=chosen?(DateTime?)null:day;TourRender();};
            key.ToolTip=hits.Length==0?day.ToString("d"):string.Join("\n",hits.Select(e=>TourDate(e.start).ToString("HH:mm")+"   "+e.name));days.Children.Add(key);
        }
        var chosenEvents=events.Where(e=>tourDay.HasValue?TourDate(e.start).Date==tourDay.Value:
            TourDate(e.start).Month==tourMonth.Month&&TourDate(e.start).Year==tourMonth.Year).OrderBy(e=>e.start).ToArray();
        var side=TD(TM(TL((tourDay??tourMonth).ToString(tourDay.HasValue?"dd MMMM":"MMMM",culture)+"   ·   "+chosenEvents.Length,18,Ice54,true),4,7,0,16),TourEventList(chosenEvents,true));
        return TG("1.45* *",TM(TD(TS(nav,week),days),0,0,16),side);
    }
}
}
