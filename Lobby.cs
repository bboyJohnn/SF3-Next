using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Automation;
using System.Text.RegularExpressions;

namespace Next {
internal sealed partial class Shell {
    int account,pending;
    string profileFailure;
    bool editFirstName;
    bool connected,quitting,posting,announced,placing;
    long nextPoll,infoUntil;
    string nickname,rosterStamp="",feedStamp="",matchId="",lastFinished="",lastNotice="";
    MatchOffer offer,tournamentDuel;
    bool tournamentExit;
    string tourEndToken="",tourEndReason="";
    long tourEndUntil,tourEndRetry;
    LobbyState hall;
    LobbyWire wire;
    readonly LobbyRecovery recovery=new LobbyRecovery();
    Mutex seatLock;
    readonly SemaphoreSlim job=new SemaphoreSlim(1);
    TextBox Talk=>Q<TextBox>("Say");
    TextBox Nick=>Q<TextBox>("Nickname");
    bool FromHall=>matchId.Length>0;
    string NickPath=>Path.Combine(Session.Local,"client","profile-"+account+".txt");
    void InitLobby() {
        On("Friends",()=>{
            if(current!=null&&!FromHall)return;
            ShowPage("Friends");
        });
        On("EditSave",()=>{
            string clean=Nick.Text.Trim();
            if(TextPolicy.Blocked(clean)){T("EditError").Text=Lang.Get("Уберите запрещённые слова из ника.");return;}
            if(!Regex.IsMatch(clean,@"\A[A-Za-zА-Яа-яЁё0-9_-]{2,20}\z")) {
                T("EditError").Text=Lang.Get("Проверьте длину и символы имени.");return;
            }
            if(wire!=null)Post("hello",clean);
        });
        On("EditCancel",()=>See("EditBox",false));
        Nick.KeyDown+=(s,e)=>{if(e.Key==Key.Enter){Press("EditSave");e.Handled=true;}};
        On("Accept",()=>AnswerInvitation(true));
        On("Reject",()=>{
            if(InvitationOpen){AnswerInvitation(false);return;}
            if(current!=null&&FromHall){Press("Stop");return;}
            var d=offer;
            if(d!=null)Post(d.phase=="incoming"?"decline":d.phase=="outgoing"?"cancel":"end","",d.id);
        });
        On("Send",()=>{
            var message=Talk.Text.Trim();
            if(!connected||posting||message.Length==0||matchesSelected&&Normal)return;
            if(TextPolicy.Blocked(message)){Info(Lang.Get("Сообщение не отправлено. Уберите запрещённые слова."));Talk.Focus();return;}
            posting=true;SendFlag();Post("chat",message);
        });
        Talk.TextChanged+=(s,e)=>{See("SayPrompt",Talk.Text.Length==0);SendFlag();};
        Talk.KeyDown+=(s,e)=>{if(e.Key==Key.Enter){Press("Send");e.Handled=true;}};
        SendFlag();
    }
    void SendFlag(){
        B("RoomSend").IsEnabled=AtSpace&&connected&&!roomPosting&&!string.IsNullOrWhiteSpace(RoomTalk.Text);
        B("Send").IsEnabled=connected&&!posting&&!string.IsNullOrWhiteSpace(Talk.Text);
    }
    void StartLobby() {
        if(wire!=null||quitting||Preview||(Testing&&!hallTest))return;
        if(profileFailure!=null){Info(profileFailure,true);return;}
        int first=mode=="--viewer"?9:FourTest?testSeat:Testing&&mode=="--test-join"?2:1;
        if(Normal&&startupProfile!=null){
            profileFailure=startupProfile.Failure;
            account=startupProfile.Number;
            seatLock=startupProfile.Seat;
            startupProfile.Seat=null;
            startupProfile=null;
        }else foreach(var n in Enumerable.Range(first,10-first)){
            if(Testing&&n!=first)break;
            if(!File.Exists(ProfileKeys.Key(Session.Local,n)))continue;
            var slot=new Mutex(false,StartupProfile.Slot(n));
            bool mine=false;
            try{mine=slot.WaitOne(0);}catch(AbandonedMutexException){mine=true;}
            if(mine){account=n;seatLock=slot;break;}
            slot.Dispose();
        }
        if(account==0){
            T("Presence").Text=Lang.Get("Нет свободного профиля");
            T("OnlineCount").Text="—";
            Info(Lang.Get("Этот профиль занят в другом окне."),true);
            return;
        }
        nickname=Testing?(FourTest?TestPlayer(account):account==1?"P1_"+TestSuffix:TestPlayer(account)):account==9?"Зритель_9":"Player_"+account;
        if(!Testing)try{
            if(File.Exists(NickPath)){
                var saved=File.ReadAllText(NickPath).Trim();
                if(GameSetup.ValidNick(saved))nickname=saved;
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
        LoadProfile();
        Title="SF3 Next   /   "+nickname;
        T("Presence").Text=Lang.Get("Подключение…");T("MyName").Text=nickname;
        if(!Testing&&account==2) {
            Left=Math.Min(SystemParameters.WorkArea.Right-Width,Left+70);
            Top=Math.Min(SystemParameters.WorkArea.Bottom-Height,Top+38);
        }
        if(profileFailure!=null){T("Presence").Text=Lang.Get("Локальный сеанс");T("OnlineCount").Text="—";Info(profileFailure,true);return;}
        wire=new LobbyWire(account);
        Post("hello",nickname);
    }
    void UpdateFriendBadge(bool clear=false){
        var rows=connected&&!clear&&hall?.contacts!=null?hall.contacts:Array.Empty<ContactRow>();
        int messages=rows.Sum(c=>c.unread);
        int requests=rows.Count(c=>c.relation=="incoming");
        T("UnreadCount").Text=messages>99?"99+":messages.ToString();
        T("FriendCount").Text=requests>99?"99+":requests.ToString();
        See("UnreadAlert",messages>0);
        See("FriendAlert",requests>0);
        var label=Lang.Get("Друзья и личные сообщения");
        if(messages>0)label+=Lang.Get(", непрочитанных ")+messages;
        if(requests>0)label+="   ·   "+Lang.Get("Заявки в друзья")+" "+requests;
        var tab=B("Friends");
        if(tab.ToolTip as string!=label){
            tab.ToolTip=label;
            System.Windows.Automation.AutomationProperties.SetName(tab,label);
        }
    }
    void SuspendLobby(){
        CloseSocial();ClosePlayerCard();B("Friends").IsEnabled=false;UpdateFriendBadge(true);
        B("Hall").IsEnabled=false;
        if(wire==null)return;
        // A private or offline session must never be interrupted by a public challenge.
        connected=false;TourAlertTick();UpdateOwnTier();RefreshProfileAvatars();offer=null;rosterStamp="";feedStamp="";
        Q<StackPanel>("Roster").Children.Clear();T("OnlineCount").Text="—";SendFlag();
        T("Presence").Text=Lang.Get("Локальный сеанс");Post("leave");
    }
    async Task LeaveHall() {
        quitting=true;
        if(wire!=null){
            await job.WaitAsync();
            try{
                var client=wire;
                await Task.Run(()=>{if(connected)client.Send("leave","","");client.Dispose();});
                wire=null;
            }finally{job.Release();}
        }
        if(seatLock!=null){seatLock.ReleaseMutex();seatLock.Dispose();seatLock=null;}
    }
    void Info(string text,bool persistent=false){
        T("SearchNotice").Text=T("Notice").Text=T("SpaceNotice").Text=text;See("SpaceNotice",matchesSelected&&text.Length>0);infoUntil=persistent?long.MaxValue:age.ElapsedMilliseconds+5400;
    }
    static string Reason(string reason) {
        switch(reason){
            case "invalid_space_name":return Lang.Get("Название комнаты должно содержать от 1 до 32 символов.");
            case "space_not_found":return Lang.Get("Комната закрылась или указан неверный код.");
            case "space_required":return Lang.Get("Сначала войдите в комнату.");
            case "already_in_space":return Lang.Get("Сначала выйдите из текущей комнаты.");
            case "space_forbidden":return Lang.Get("Администратор исключил вас из этой комнаты.");
            case "owner_required":return Lang.Get("Управлять комнатой может только администратор.");
            case "invalid_member":return Lang.Get("Участник уже покинул комнату.");
            case "seat_taken":return Lang.Get("Место уже занято. Выберите другое.");
            case "search_expired":return Lang.Get("За две минуты соперник не нашёлся. Можно запустить поиск снова.");
            case "chat_spam":return Lang.Get("Уберите длинный ряд одинаковых символов или подождите 8 секунд.");
            case "kicked":return Lang.Get("Администратор исключил вас из комнаты.");
            case "space_owner":return Lang.Get("Теперь вы администратор комнаты.");
            case "invalid_request":return Lang.Get("Проверьте данные и повторите попытку.");
            case "incompatible":return Lang.Get("Для игры нужна одинаковая версия SF3 Next.");
            case "score_pending":return Lang.Get("Ждём подтверждения результата от обоих игроков.");
            case "score_conflict":return Lang.Get("Игроки сообщили разные результаты. Бой не засчитан.");
            case "round_mismatch":return Lang.Get("Этот бой уже завершён.");
            case "viewer_only":return Lang.Get("Этот профиль доступен только для просмотра.");
            case "watch_full":return Lang.Get("Нет мест для зрителей");
            case "not_live":return Lang.Get("Трансляция ещё не началась или бой завершён.");
            case "invalid_stream":return Lang.Get("Трансляция изменилась.");
            case "tables_full":return Lang.Get("Нет свободного стола. Встаньте в очередь.");
            case "invalid_table":return Lang.Get("Стол недоступен.");
            case "not_seated":return Lang.Get("Сначала займите место.");
            case "declined":return Lang.Get("Соперник отклонил вызов.");
            case "cancelled":return Lang.Get("Соперник отозвал вызов.");
            case "expired":return Lang.Get("Время приглашения истекло.");
            case "left":return Lang.Get("Соперник покинул лобби.");
            case "ended":return Lang.Get("Матч завершён.");
            case "name_taken":return Lang.Get("Это имя уже занято.");
            case "blocked_name":return Lang.Get("Уберите запрещённые слова из ника.");
            case "blocked_room":return Lang.Get("Уберите запрещённые слова из названия комнаты.");
            case "blocked_message":return Lang.Get("Сообщение не отправлено. Уберите запрещённые слова.");
            case "invalid_name":return Lang.Get("Используйте буквы, цифры, дефис или подчёркивание.");
            case "invalid_message":return Lang.Get("Проверьте сообщение. Максимум 240 символов.");
            case "player_busy":return Lang.Get("Игрок уже занят.");
            case "session_busy":return Lang.Get("Профиль занят. Повторный вход через несколько секунд.");
            case "player_offline":return Lang.Get("Игрок уже вышел.");
            case "duel_not_found":case "invalid_action":return Lang.Get("Этот вызов уже закрыт.");
            case "invalid_room":return Lang.Get("Не удалось связать игроков. Повторите вызов.");
            case "banned":return TT("Доступ к сетевой игре заблокирован администратором.","Online access blocked by an administrator.");
            case "muted":return TT("Вам временно ограничили отправку сообщений.","Your chat privileges are temporarily suspended.");
            case "rate_limited":return Lang.Get("Подождите секунду и попробуйте ещё раз.");
            case "missing_profile":case "unauthorized":return Lang.Get("Проверьте допуск профиля на сервер.");
            case "registration_rate_limited":return Lang.Get("Слишком много регистраций. Попробуйте через час.");
            case "registration_paused":case "registration_full":case "accounts_unavailable":case "identity_conflict":return Lang.Get("Регистрация временно закрыта. Попробуйте позже.");
            case "stale_request":return Lang.Get("Проверьте время Windows.");
            case "session_expired":return Lang.Get("Восстанавливаем подключение…");
            default:return Lang.Get("Нет связи с лобби. Пробуем подключиться снова…");
        }
    }
    async void Post(string action,string value="",string reference="",LiveMatch watchAfterJoin=null){
        if(wire==null||quitting||closing&&action!="end"&&action!="forfeit"&&action!="score")return;
        string protocol=Testing?"test":"v9";
        if(action=="hello")reference=profileFace>=0&&profileFace<Fighters.Length?
            protocol+":"+profileFace.ToString(System.Globalization.CultureInfo.InvariantCulture):protocol;
        string withoutCountry=reference;
        if(action=="hello"&&Countries.Valid(profileCountry))reference+=":"+profileCountry;
        string withoutLink=reference;
        if(action=="hello"){
            localLink=NetworkLink.Current();
            nextLinkCheck=age.ElapsedMilliseconds+12000;
            reference+=":net:"+(localLink.Length==0?"unknown":localLink);
        }
        LobbyState tourAnswer=null;
        bool direct=action=="friend"||action=="dm"||action=="thread";
        string extraError="network";
        Conversation conversation=null;
        bool replayRequest=action=="replay"||action=="replay_next";
        var transfer=replayRequest?download:null;
        RemoteReplay remoteReplay=null;
        int revision=cardRevision;
        int requestedOffset=0;
        if(action=="profile")int.TryParse(value,out requestedOffset);
        PlayerPage receivedPage=null;
        string profileError="network";
        bool poll=action=="poll";
        if(poll&&pending!=0)return;
        if(action=="challenge"){
            if(placing||!CanChallenge(reference))return;
            placing=true;
            DrawPlayers();
        }
        pending++;
        await job.WaitAsync();
        try{
            if(quitting&&action!="forfeit"&&action!="end"||wire==null)return;
            // A failed command can leave other UI actions queued behind it.
            // Reauthenticate first. Never send queued chat or consent on a stale snapshot.
            if(recovery.Attempts!=0 && action!="hello" && action!="leave" && action!="end" &&
               action!="forfeit" && action!="lost" && action!="score")return;
            if(action=="watchpush"&&(current?.Running!=true||matchId!=reference||offer?.id!=reference))return;
            if(replayRequest&&(transfer==null||transfer!=download||revision!=cardRevision||!CanWatch()))return;
            // A poll ahead of us may have seated either player while the click waited.
            if(action=="challenge"&&!CanChallenge(reference)){
                nextPoll=0;
                return;
            }
            var reply=await Task.Run(()=>wire.Send(action,value,reference));
            if(action=="end"&&reference==tourEndToken&&reply.error!="network"&&reply.error!="session_expired")
                tourEndToken="";
            if(quitting||action=="leave"||current!=null&&!FromHall)return;
            if(action=="hello"&&reply.error=="invalid_request"){
                reference=withoutLink;
                reply=await Task.Run(()=>wire.Send(action,value,reference));
                if(quitting||current!=null&&!FromHall)return;
            }
            // Older masters still support the avatar even if they reject the country.
            if(action=="hello"&&reference!=withoutCountry&&reply.error=="invalid_request"){
                reference=withoutCountry;
                reply=await Task.Run(()=>wire.Send(action,value,reference));
                if(quitting||current!=null&&!FromHall)return;
            }
            // Hosts before 0.9.2 accept the same lobby protocol without the portrait suffix.
            bool legacy=action=="hello"&&reference!=protocol&&reply.error=="invalid_request";
            if(legacy){
                reply=await Task.Run(()=>wire.Send(action,value,protocol));
                if(quitting||current!=null&&!FromHall)return;
            }
            bool reconnect=LobbyRecovery.NeedsHello(reply.error);
            if(action=="tournament"){
                tourAnswer=reply;
                if(!string.IsNullOrEmpty(reply.error)&&!reconnect)return;
            }
            if(IsSpaceOp(action))extraError=reply.error;
            if(direct||replayRequest){
                extraError=reply.error;
                if(!string.IsNullOrEmpty(extraError)&&!reconnect){nextPoll=0;return;}
                conversation=reply.conversation;remoteReplay=reply.peerChunk;
                reply.conversation=null;reply.peerChunk=null;
            }
            if(action=="profile"){
                if(!string.IsNullOrEmpty(reply.error)&&!reconnect){profileError=reply.error=="invalid_request"?"unsupported":reply.error;return;}
                receivedPage=reply.profile;profileError=reconnect?reply.error:receivedPage==null?"unsupported":null;
            }
            nextPoll=age.ElapsedMilliseconds+(action=="fight"||action=="lost"?80:action=="read"||action=="watchpush"?280:800);
            if(!string.IsNullOrEmpty(reply.error)){
                if(!reconnect&&(action=="read"||action=="watchpush"||action=="rematch"||action=="watch"||action=="score")){
                    if(Testing)Note("REPLY "+action+" "+reply.error);
                    nextPoll=age.ElapsedMilliseconds+250;forceRefresh=true;
                    if(reply.error!="network"&&reply.error!="duel_not_found"&&action!="watchpush")Info(Reason(reply.error));
                    return;
                }
                if((action=="fight"||action=="lost"||action=="forfeit")&&
                    (reply.error=="round_mismatch"||reply.error=="duel_not_found"||reply.error=="invalid_action")){
                    nextPoll=0;return;
                }
                var error=reply.error;
                if(action=="challenge"&&(error=="player_busy"||error=="player_offline"))nextPoll=0;
                if(action=="hello"&&!connected&&Normal&&profileShade==null&&
                   (error=="name_taken"||error=="blocked_name"||error=="invalid_name")&&!editFirstName){
                    editFirstName=true;
                    Nick.Text=value;See("EditBox",true);Nick.Focus();Nick.SelectAll();
                }
                if(action=="hello")ProfileReply(value,Reason(error));
                if(action=="end"&&error=="duel_not_found"){nextPoll=0;return;}
                if(action=="hello"&&Q<Grid>("EditBox").IsVisible)T("EditError").Text=Reason(error);
                if(LobbyRecovery.NeedsHello(error)||!connected) {
                    bool refresh=connected||recovery.Attempts==0;
                    connected=false;
                    if(refresh){
                        UpdateOwnTier();RefreshProfileAvatars();ClosePlayerCard();
                        if(LobbyRecovery.Transient(error))RefreshSocial();else CloseSocial();
                        UpdateFriendBadge();RefreshRanking();
                        rosterStamp=lastTables="";
                        Q<StackPanel>("Roster").Children.Clear();Q<StackPanel>("Tables").Children.Clear();
                        LayoutUpdate();SendFlag();
                    }
                    T("Presence").Text=error=="banned"?TT("Доступ заблокирован","Access blocked"):Lang.Get("Переподключение…");
                    T("OnlineCount").Text="—";T("TableCount").Text=Lang.Get("Восстанавливаем связь…");
                    bool playing=FromHall&&current!=null&&!current.Stopping;
                    nextPoll=age.ElapsedMilliseconds+recovery.Delay(error,playing,age.ElapsedMilliseconds);
                    if(hall?.watch!=null)DrawOffer();
                    B("Accept").IsEnabled=false;B("InvitationYes").IsEnabled=false;
                }
                if(action=="ready"&&matchId==reference&&!LobbyRecovery.Transient(error))current?.Stop(Reason(error),true);
                Info(Reason(error),!connected);return;
            }
            if(action=="chat"&&Talk.Text.Trim()==value)Talk.Clear();
            if(action=="space_chat"&&hall?.space?.id==reference&&RoomTalk.Text.Trim()==value)RoomTalk.Clear();
            if(action=="ready"&&matchId==reference)announced=true;
            if(action=="hello") {
                editFirstName=false;
                if(Normal)StartupProfile.Record(account,reply.accountId);
                if(value!=nickname&&Normal)try{
                    Directory.CreateDirectory(Path.GetDirectoryName(NickPath));File.WriteAllText(NickPath,value);
                }catch(IOException){Info(Lang.Get("Имя сохранено до выхода."));}catch(UnauthorizedAccessException){Info(Lang.Get("Имя сохранено до выхода."));}
                nickname=value;T("MyName").Text=nickname;Title="SF3 Next   /   "+nickname;See("EditBox",false);ProfileReply(value,null);
            }
            if(!connected){
                if(recovery.Attempts!=0 && action!="hello"){nextPoll=0;return;}
                recovery.Restored(age.ElapsedMilliseconds);
                Info("");connected=true;
            }
            T("Presence").Text=reply.viewerOnly?Lang.Get("В сети   ·   Зритель"):Lang.Get("В сети   ·   Профиль ")+account;
            // During a tournament publish the confirmed cursor on the next
            // 200 ms tick. Reduce viewer polling again after the first packet.
            if(action=="watchpush"&&!string.IsNullOrEmpty(offer?.tournament)||
               action=="read"&&viewSession?.TournamentScreen==true&&received==viewBase)
                nextPoll=age.ElapsedMilliseconds+70;
            ApplyLobby(reply);
            if(legacy)Info(Lang.Get("Этот мастер пока не передаёт выбранный аватар."));
        }catch(Exception ex){
            if(action=="hello")ProfileReply(value,Lang.Get("Не удалось изменить имя. Повторите попытку."));
            ClientDiagnostics.Record(Incident.LobbyUpdate,ex);
            if(Testing)Note("ERROR lobby "+ex.GetType().Name);
            Info(Lang.Get("Не удалось обновить лобби. Повторяем подключение…"));nextPoll=age.ElapsedMilliseconds+2500;
        }finally{
            if(action=="accept"&&invitationId==reference)directAnswerPending=false;
            if(action=="watch"||action=="unwatch"){
                changingView=leavingView=false;lastTables="";
                if(!closing&&!quitting&&hall?.watch!=null)DrawOffer();
            }
            if(action=="rematch")voting=false;
            if(action=="challenge"){placing=false;rosterStamp="";nextPoll=0;}
            if(action=="sit"||action=="stand"||action=="confirm")tablePending=false;
            if(action=="chat"){posting=false;SendFlag();}
            if(action=="space_chat"){roomPosting=false;SendFlag();}
            if(action=="search"||action=="cancel_search"){searchPending=false;rosterStamp="";if(!closing)LayoutUpdate();}
            pending--;job.Release();
            if(action=="tournament"){
                // Updating tournament chat/standings must not delay the next stream read.
                if(hall?.watch!=null && connected)nextPoll=0;
                TourReply(reference,tourAnswer);
                // Start the first local stream read on the accepted desk now,
                // after releasing the command lock. Retries stay on HallTick.
                if(reference=="watch"&&tourAnswer==hall&&TourEmbedded(hall?.watch)&&
                   string.IsNullOrEmpty(hall.error)&&connected&&pending==0&&wire!=null&&
                   !closing&&!quitting&&!tourLeavePending&&!forceRefresh&&
                   viewSession?.TournamentScreen==true&&viewSession.Running&&!viewSession.Stopping&&
                   viewStream==hall.watch.stream&&received==viewBase)
                    PumpStream();
            }
            if(!closing&&!quitting&&(action=="sit"||action=="stand"||action=="confirm"||action=="watch"||action=="unwatch"))LayoutUpdate();
            if(IsSpaceOp(action)){
                SpaceReply(action,extraError);
                if(watchAfterJoin!=null&&action=="join_space"&&string.IsNullOrEmpty(extraError)&&!closing&&!quitting)
                    WatchJoinedMatch(watchAfterJoin);
            }
            if(direct)SocialReply(action,reference,value,conversation,extraError);
            if(replayRequest&&transfer==download&&!closing&&!quitting&&revision==cardRevision)
                ReplayPart(reference,remoteReplay,extraError);
            if(action=="profile"&&!quitting&&!closing&&revision==cardRevision)
                PlayerCardReply(reference,requestedOffset,receivedPage,profileError);
        }
    }
    void HallTick() {
        if(wire==null||closing||quitting||current!=null&&!FromHall)return;
        TickInvitation();
        if(infoUntil!=0&&age.ElapsedMilliseconds>=infoUntil){infoUntil=0;T("SearchNotice").Text=T("Notice").Text=T("SpaceNotice").Text="";See("SpaceNotice",false);}
        if(pending!=0)return;
        if(TryTournamentEnd())return;
        if(connected&&current==null&&offer==null&&!SearchBusy&&!IsViewing&&age.ElapsedMilliseconds>=nextLinkCheck){
            nextLinkCheck=age.ElapsedMilliseconds+12000;
            if(NetworkLink.Current()!=localLink){Post("hello",nickname);return;}
        }
        if(connected&&FromHall&&!announced&&current!=null&&current.Code.Length==8&&offer?.phase=="host"&&age.ElapsedMilliseconds>=nextReady){
            nextReady=age.ElapsedMilliseconds+2600;Post("ready",current.Code,matchId);return;
        }
        if(!connected&&editFirstName&&Q<Grid>("EditBox").IsVisible)return;
        if(age.ElapsedMilliseconds>=nextPoll){
            if(connected){if(!PumpStream())Post("poll");}else Post("hello",nickname);
        }
    }
    long nextReady;
    void ApplyLobby(LobbyState reply){
        var prior=offer;
        var priorWatch=hall?.watch;
        bool changed=hall?.space?.id!=reply.space?.id;
        hall=reply;offer=reply.duel;UpdateOwnTier();RefreshProfileAvatars();
        // Room shutdown can remove duel from the snapshot before FBNeo exits.
        if(tournamentDuel!=null&&offer?.id==tournamentDuel.id)
            tournamentDuel.setDone|=offer.setDone;
        if(changed){
            lastTables=rosterStamp=spaceListStamp="";myTable=null;ClearRoomChat();
            Q<TextBox>("PlayerSearch").Clear();Q<ScrollViewer>("TableScroll").ScrollToTop();
        }
        // A ping update changes neither portraits nor ranking. Invalidate seat
        // tooltips only for players currently shown at the active tables.
        var appearance=string.Join("|",reply.players.Select(p=>p.id+"/"+p.avatar+"/"+p.name+"/"+p.elo+"/"+p.country));
        if(appearance!=portraitStamp){portraitStamp=appearance;lastTables="";rankKey=null;}
        var seats=reply.tables??Array.Empty<ArcadeTable>();
        string seatNetwork=seats.Length==0?"":string.Join("|",reply.players
            .Where(p=>seats.Any(t=>t.seats.Any(m=>m.id==p.id)))
            .Select(p=>p.id+"/"+p.accountId+"/"+p.link+"/"+p.lobbyMs+"/"+p.geoMs+"/"+p.quality?.Stamp));
        if(seatNetwork!=seatNetworkStamp){seatNetworkStamp=seatNetwork;lastTables="";}
        ObserveTechnical(reply);
        if(offer!=null&&(offer.id==lastFinished||offer.technical!=0&&current==null))offer=null;
        if(!string.IsNullOrEmpty(reply.notice)){lastNotice=reply.notice;Info(Reason(lastNotice));}
        if(offer!=null&&offer.id!=prior?.id){Info("");lastNotice="";}
        if(offer==null&&FromHall&&current!=null&&!current.Stopping)
            current.Stop(prior?.setDone==true?SetResult(prior):
                current.Ranked&&liveFight&&winningSide==0?Lang.Get("Бой прерван без изменения рейтинга"):Lang.Get("Соперник покинул матч."));
        if(FromHall&&offer!=null&&offer.id!=matchId)current?.Stop(Lang.Get("Сессия на столе сменилась."));
        RefreshRanking();
        
        SyncView(tourLeavePending&&TourEmbedded(reply.watch)?null:reply.watch);
        TourStreamChanged(priorWatch,reply.watch);
        TourAlert(reply.tourCall);
        SendFlag();
        DrawTables();DrawChat();DrawPlayers();DrawOffer();LayoutUpdate();
        B("Friends").IsEnabled=true;
        UpdateFriendBadge();RefreshSocial();RefreshPlayerCard();
        if(!UpdateInvitation()||offer==null)return;
        if(current==null&&!FromHall&&!IsViewing&&(offer.phase=="host"||offer.phase=="guest"&&Session.Valid(offer.code??""))){
            tournamentDuel=string.IsNullOrEmpty(offer.tournament)?null:offer;
            tournamentExit=false;
            CloseSocial();ClosePlayerCard();CloseProfile();matchId=offer.id;announced=false;nextReady=0;autoVoteSent=false;winnerAt=0;previousRoute="";
            SelectMatches(true);
            Begin(offer.phase=="host"?1:2,offer.code??"");
        }
    }
    string portraitStamp="";
    // The presence record may briefly lag behind table/room membership.
    bool FreeOpponent(PresenceRow row){
        if(row?.status!="online"||string.IsNullOrEmpty(row.id))return false;
        if(hall.liveMatches?.Any(m=>m!=null&&!m.finished&&(m.left==row.id||m.right==row.id))==true)return false;
        return hall.spaces?.Any(r=>r.members?.Contains(row.id)==true)!=true&&
               hall.tables?.Any(t=>t.seats?.Any(m=>m.id==row.id)==true||t.queue?.Any(m=>m.id==row.id)==true)!=true;
    }
    bool FreeToChallenge()=>connected&&!closing&&!quitting&&hall?.players!=null&&!hall.viewerOnly&&
        !SearchBusy&&!AtSpace&&!IsViewing&&!changingView&&!FromHall&&current==null&&offer==null&&
        hall.duel==null&&myTable==null&&!spacePending&&!tablePending&&
        FreeOpponent(hall.players.FirstOrDefault(p=>p.id==hall.self));
    bool CanChallenge(string alias)=>FreeToChallenge()&&alias!=hall.self&&
        FreeOpponent(hall.players.FirstOrDefault(p=>p.id==alias));
    string RosterStatus(PresenceRow row,bool inside,bool inRoom){
        switch(row.status){
            case "playing":return Lang.Get("В бою");
            case "watching":return Lang.Get("Смотрит");
            case "viewer":return Lang.Get("Зритель");
            case "searching":return Lang.Get("В поиске");
            case "busy":return Lang.Get("Занят");
            case "seated":return Lang.Get("За столом");
            case "queued":return Lang.Get("В очереди");
            case "pending":return Lang.Get("Вызов");
            case "online":
                if(!inside&&inRoom)return Lang.Get("В комнате");
                if(inside&&hall.space?.owner==row.id)return Lang.Get("Администратор");
                return Lang.Get("В сети");
            default:return Lang.Get("Занят");
        }
    }
    // A row owns only its controls and immutable display values. Detaching it
    // also discards its cache. Never retain a server snapshot in click handlers.
    sealed class RosterSlot:Border {
        internal string Alias;
        internal object Identity,Network;
        internal Button Inspect;
        internal DockPanel Line;
        internal int Strength;
    }
    string seatNetworkStamp="";
    void InspectRosterPlayer(object sender,RoutedEventArgs e){
        if(connected&&profileShade==null)OpenPlayerCard((string)((Button)sender).Tag);
    }
    void ModerateRosterPlayer(object sender,RoutedEventArgs e){
        if(!connected||!matchesSelected||!AtSpace||!RoomOwner)return;
        var id=(string)((Button)sender).CommandParameter;
        if(hall.space.members.Contains(id))Moderate(id);
    }
    RosterSlot MakeRosterSlot(PresenceRow row,bool me,bool moderation,int? rating,string label,object identity){
        var item=new Grid{Height=46};
        var avatar=RoundHead(row.name,33);avatar.HorizontalAlignment=HorizontalAlignment.Left;item.Children.Add(avatar);
        var text=new StackPanel{VerticalAlignment=VerticalAlignment.Center,ClipToBounds=true,Margin=new Thickness(40,0,moderation?50:0,0)};
        var handle=new DockPanel{LastChildFill=false};
        if(rating.HasValue){
            var badge=NameTier(rating.Value);
            var rank=Lang.Get("Ранг ")+Tier(rating.Value);
            badge.ToolTip=rank;
            System.Windows.Automation.AutomationProperties.SetName(badge,rank);
            handle.Children.Add(badge);
        }
        AddFlag(handle,row.country);
        var nick=new TextBlock{Text=row.name+(me?Lang.Get("  (вы)"):""),ToolTip=row.name,FontWeight=FontWeights.SemiBold,FontSize=14,
            VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
        handle.Children.Add(nick);
        text.Children.Add(handle);
        var line=PresenceLine(row,me,label);
        text.Children.Add(line);item.Children.Add(text);
        var inspect=new Button{Tag=row.id,Background=Brushes.Transparent,BorderThickness=new Thickness(0),Cursor=Cursors.Hand};
        inspect.Click+=InspectRosterPlayer;
        item.Children.Add(inspect);
        if(moderation){
            inspect.Margin=new Thickness(0,0,50,0);
            var menu=new Button{Content="•••",CommandParameter=row.id,Width=43,Height=32,FontSize=15,HorizontalAlignment=HorizontalAlignment.Right,
                Foreground=BrushOf(ProfileAccent),ToolTip=Lang.Get("Передать права или исключить игрока")};
            menu.Click+=ModerateRosterPlayer;
            item.Children.Add(menu);
        }
        return new RosterSlot{Alias=row.id,Identity=identity,Inspect=inspect,Line=line,
            Strength=RosterStrength(row,me),BorderBrush=BrushOf(Primer.Raised),BorderThickness=new Thickness(0,0,0,1),Child=item};
    }
    void RefreshRosterSlot(RosterSlot slot,PresenceRow row,bool me,int? rating,string label){
        var q=row.quality;
        var network=new {row.lobbyMs,row.geoMs,ms=q?.ms,jitter=q?.jitter_us,sent=q?.sent,received=q?.received,route=q?.route};
        if(Equals(slot.Network,network))return;
        if(slot.Network!=null)RefreshSignal(slot,row,me);
        slot.Network=network;
        string summary=ConnectionSummary(row,me);
        var inspect=slot.Inspect;
        inspect.ToolTip=row.name+(rating.HasValue?Lang.Get("   ·   Ранг ")+Tier(rating.Value):Lang.Get("   ·   Зритель"))+"\n"+
            label+"   ·   "+summary+"\n"+Lang.Get("Профиль игрока");
        AutomationProperties.SetName(inspect,Lang.Get("Профиль ")+row.name+(rating.HasValue?Lang.Get(", ранг ")+Tier(rating.Value):"")+", "+label+", "+summary);
        AutomationProperties.SetName(slot.Line,label+", "+summary);
    }
    void DrawPlayers(){
        bool inside=AtSpace&&matchesSelected;
        var inRoom=new HashSet<string>((hall.spaces??Array.Empty<Space>()).SelectMany(r=>r.members??Array.Empty<string>()));
        var members=inside?new HashSet<string>(hall.space.members):null;
        var filter=PlayerFilter;
        var box=Q<StackPanel>("Roster").Children;
        var count=hall.players.Length.ToString();
        if(count!=rosterStamp){rosterStamp=count;T("OnlineCount").Text=count;}
        var visible=hall.players.Where(x=>(!inside||members.Contains(x.id))&&
            (!freeOnly||x.status=="online"&&x.id!=hall.self&&(inside||!inRoom.Contains(x.id)))&&
            x.name.IndexOf(filter,StringComparison.OrdinalIgnoreCase)>=0)
            .OrderBy(p=>p.status=="online"?0:1).ThenBy(p=>p.id==hall.self?1:0).ThenBy(p=>p.name);
        int index=0;
        Dictionary<string,RosterSlot> tail=null;
        foreach(var row in visible){
            bool me=row.id==hall.self,moderation=inside&&RoomOwner&&!me;
            int? rating=PlayerElo(row);
            string label=RosterStatus(row,inside,inRoom.Contains(row.id));
            var identity=new {row.name,row.accountId,row.country,row.status,row.avatar,row.link,me,moderation,rating,label,
                local=row.name==nickname?LocalPortrait(row.name):ServerPortrait(row.avatar),rosterBars,Lang.Code,Palette.Current};
            var slot=index<box.Count?box[index] as RosterSlot:null;
            if(slot!=null&&slot.Alias!=row.id){
                // Only allocate a lookup when membership or order changed.
                if(tail==null){
                    tail=new Dictionary<string,RosterSlot>(StringComparer.Ordinal);
                    for(int i=index;i<box.Count;i++)if(box[i] is RosterSlot s)tail[s.Alias]=s;
                }
                slot=null;
                if(row.id!=null&&tail.TryGetValue(row.id,out var moved)&&moved.Parent!=null){
                    box.Remove(moved);slot=moved;
                }
                if(slot==null||!Equals(slot.Identity,identity))slot=MakeRosterSlot(row,me,moderation,rating,label,identity);
                box.Insert(index,slot);
            }else if(slot==null||!Equals(slot.Identity,identity)){
                slot=MakeRosterSlot(row,me,moderation,rating,label,identity);
                if(index<box.Count)box.RemoveAt(index);box.Insert(index,slot);
            }
            RefreshRosterSlot(slot,row,me,rating,label);
            index++;
        }
        if(index<box.Count)box.RemoveRange(index,box.Count-index);
    }
    // A public challenge and a ranked set also reserve internal routing tables.
    // Only a named room has a table number meaningful to the player.
    static string SessionMode(bool ranked,Space room)=>ranked?Lang.Get("Рейтинговый бой"):
        room!=null?Lang.Get("Бой в лобби"):Lang.Get("Прямой вызов");

    LiveMatch SessionPair(string p1,string p2,int number){
        var m=MatchFor(p1);
        return m!=null&&m.left==p1&&m.right==p2&&m.table==number&&InMatchRoom(m)?m:null;
    }
    void SessionHeader(string title,bool ranked,Space room,int table,bool watching){
        See("SessionStrip",true);
        See("OfferBox",!watching);See("WatchBox",watching);
        T("OfferTitle").Text=title;
        string badge=ranked?"FT2":room!=null&&table>0?Lang.Get("Стол")+" "+table:"";
        T("SessionTag").Text=badge;See("SessionBadge",badge.Length>0);
        string roomName=room?.name??"";
        T("SessionRoom").Text=roomName;See("SessionRoom",roomName.Length!=0);
    }
    void SessionPlayers(string left,string right,int? a,int? b){
        See("Opponent",false);
        bool paired=left!=null&&right!=null;
        See("SessionSides",paired);
        T("SessionName1").Text=left??"";T("SessionName2").Text=right??"";
        T("SessionWins1").Text=a?.ToString()??"";
        T("SessionWins2").Text=b?.ToString()??"";
    }
    void DrawOffer(){
        See("MatchHealth",lastHealth!=null&&!healthDismissed&&current==null&&offer==null&&hall?.watch==null);
        var d=offer;
        if(d?.phase!="incoming")Title="SF3 Next   /   "+nickname;
        if(d==null){
            if(hall?.watch!=null)DrawWatching(hall.watch);
            else {See("SessionStrip",false);See("OfferBox",false);See("WatchBox",false);}
            return;
        }
        bool same=current!=null&&matchId==d.id;
        DrawDuel(d,same&&current.Running,current!=null&&(!same||current.Stopping),same?current.Details:"");
    }
    void DrawDuel(MatchOffer d,bool running,bool stopping,string network){
        bool incoming=d.phase=="incoming",outgoing=d.phase=="outgoing";
        bool pendingReply=incoming||outgoing;
        var room=d.matched?null:hall?.space;
        bool tournament=!string.IsNullOrEmpty(d.tournament);
        string mode=tournament?Lang.Get("Турниры")+"  /  #"+d.tourMatch:SessionMode(d.matched,room);
        SessionHeader(pendingReply&&!d.matched?(incoming?Lang.Get("Вызов на бой"):Lang.Get("Вызов отправлен")):mode,
            d.matched,room,d.table,false);
        if(tournament)TourSession(d.tourName,d.target);
        See("Accept",incoming);B("Accept").IsEnabled=connected&&!stopping;
        B("Reject").IsEnabled=!stopping;
        B("Reject").Content=incoming?Lang.Get("Отклонить"):outgoing?Lang.Get("Отозвать вызов"):
            running?Lang.Get("Завершить игру"):Lang.Get("Отменить");
        if(pendingReply){
            SessionPlayers(null,null,null,null);
            See("Opponent",true);T("Opponent").Text=d.name;
            T("OfferInfo").Text=(incoming?Lang.Get("Ответьте за "):Lang.Get("Ожидаем ответ · "))+d.seconds+Lang.Get(" с");
            return;
        }
        // Keep arcade order for both seats. Scores belong to P1/P2, never to the local player first.
        bool host=d.phase=="host";
        string own=(hall?.players?.FirstOrDefault(p=>p.id==hall.self)?.name??nickname??"")+" "+Lang.Get("(вы)");
        var pair=d.matched?null:SessionPair(host?hall.self:d.peer,host?d.peer:hall.self,d.table);
        SessionPlayers(host?own:d.name,host?d.name:own,
            d.matched||tournament?(int?)d.setLeft:pair?.leftWins,d.matched||tournament?(int?)d.setRight:pair?.rightWins);

        string info;
        if(d.technical!=0)info=technicalText;
        else if(d.setDone)info=SetResult(d);
        else if(stopping)info=Lang.Get("Завершение…");
        else if(d.matched&&d.grace>0)info=Lang.Get("Восстановление связи")+"   ·   "+d.grace+Lang.Get(" с");
        else if(!connected)info=Lang.Get("Переподключение…");
        else if(!running)info=Lang.Get("Подключаем игроков…");
        else if(d.joined&&d.ownScore!=0&&d.peerScore!=0&&d.peerScore!=d.ownScore)info=Lang.Get("Результаты не совпали");
        else{
            info=Lang.Get("Бой")+" "+Math.Max(1,d.round+d.baseLeft+d.baseRight);
            if(d.joined&&d.scored)info+="  ·  "+Lang.Get("Победа P")+d.winner;
            if(!string.IsNullOrEmpty(network))info+="  ·  "+network;
        }
        T("OfferInfo").Text=info;
    }
    static string TournamentEndReason(MatchOffer duel,bool closed,bool failed){
        if(duel?.endReason!=true||string.IsNullOrEmpty(duel.tournament))return "";
        return closed?"window_closed":failed?"network":"";
    }
    bool TryTournamentEnd(){
        if(tourEndToken=="")return false;
        long now=age.ElapsedMilliseconds;
        // A receipt belongs to the old duel only. Never reuse a new match's token.
        if(now>=tourEndUntil||FromHall||offer!=null&&offer.id!=tourEndToken){
            tourEndToken="";return false;
        }
        if(!connected||wire==null||now<tourEndRetry)return false;
        tourEndRetry=now+1200;
        if(Testing)Note("TOUR_END "+tourEndReason);
        Post("end",tourEndReason,tourEndToken);
        return true;
    }
    void FinishMatch(Session completed){
        var previous=matchId;
        var duel=tournamentDuel?.id==previous?tournamentDuel:null;
        tournamentDuel=null;
        var returnEvent=duel?.tournament??playingTour;playingTour="";
        bool tournament=!string.IsNullOrEmpty(returnEvent);
        bool closed=tournamentExit||completed.WindowClosed;tournamentExit=false;
        bool interrupted=completed.Ranked&&liveFight&&winningSide==0&&technicalId!=previous;
        if(interrupted&&completed.WindowClosed&&!conceding&&offer?.id==previous&&!offer.scored&&offer.round==nativeRound){
            conceding=true;
            if(Testing)Note("FORFEIT "+nativeRound);
            Post("forfeit",nativeRound.ToString(),previous);
        }
        bool active=offer?.id==previous&&!offer.setDone;
        lastFinished=previous;matchId="";offer=null;HideInvitation();announced=false;
        if(tournament){
            nextPoll=0;
            if(duel?.endReason==true&&!duel.setDone){
                // The bridge may already have left. A lost reply can be retried
                // after hello within the master's short receipt window.
                tourEndToken=previous;
                tourEndReason=TournamentEndReason(duel,closed,completed.Failed);
                tourEndUntil=age.ElapsedMilliseconds+30000;tourEndRetry=0;
                TryTournamentEnd();
            }else if(active&&connected)Post("end","",previous);
        }
        if(!closing&&!quitting) {
            // Hall hosts both the global chat and the room. Restore the room explicitly.
            if(AtSpace)SelectMatches(true);
            DrawOffer();ShowPage("Hall");Info(technicalId==previous?technicalText:completed.Result);
            if(tournament)ReturnToTournament(returnEvent);
            else if(connected&&!conceding&&technicalId!=previous){
                if(interrupted&&completed.Failed)Post("lost",nativeRound.ToString(),previous);
                else Post("end","",previous);
            }
        }
    }
}
}
