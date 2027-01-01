using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media.Effects;

namespace Next {
internal sealed partial class Shell {
    // Following an event never registers a player, buys a seat or unlocks a
    // private room. Only public IDs are persisted, scoped to this account.
    const int ViewerLimit=32;
    readonly HashSet<string> viewerIds=new HashSet<string>();
    readonly Dictionary<string,TourEvent> viewerStarted=new Dictionary<string,TourEvent>();
    string viewerAccount="",viewerOpenId="",viewerRequestAccount="",viewerPrompt="",viewerSound="",viewerLanguage="";
    string[] viewerQuery;
    long viewerNext;
    bool demoFollowing;
    Border viewerAlert;
    string ViewerFile=>Path.Combine(Preview?profileSample:Testing?lab:Path.Combine(Session.Local,"client"),
        "viewer-"+viewerAccount+".txt");
    void ViewerProfile(){
        if(viewerAccount==TourMe)return;
        viewerAccount=TourMe;
        viewerIds.Clear();viewerStarted.Clear();viewerNext=0;viewerOpenId=viewerSound="";
        if(viewerPrompt!="local-demo")HideViewerAlert();
        if(!ValidAccountId(viewerAccount))return;
        try{
            var file=new FileInfo(ViewerFile);
            if(file.Exists&&file.Length<=2048&&(file.Attributes&FileAttributes.ReparsePoint)==0)
                foreach(var id in File.ReadAllLines(file.FullName).Where(ValidAccountId).Take(ViewerLimit))viewerIds.Add(id);
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    bool SaveViewerIds(){
        if(!ValidAccountId(viewerAccount))return false;
        string path=ViewerFile,tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(tmp,string.Join("\n",viewerIds));
            if(File.Exists(path))File.Replace(tmp,path,null);
            else File.Move(tmp,path);
            return true;
        }catch(IOException){}catch(UnauthorizedAccessException){}
        finally{try{File.Delete(tmp);}catch(IOException){}catch(UnauthorizedAccessException){}}
        return false;
    }
    bool ViewerFollowing(TourEvent e)=>e.state=="open"&&(InDemo(e)?demoFollowing:
        viewerAccount==TourMe&&!e.joined&&viewerIds.Contains(e.id));
    Button ViewerSignup(TourEvent e){
        bool local=InDemo(e);
        if(!local)ViewerProfile();
        bool signed=ViewerFollowing(e);
        string hint=TT("При старте турнира появится приглашение в эфир. Место игрока останется свободным.",
                       "Get a notification when the event starts. No player slot is reserved.");
        var button=TA(signed?TT("Отменить напоминание","Cancel reminder"):TT("Записаться зрителем","Sign up to watch"),()=>{
            if(e.state!="open"||signed!=ViewerFollowing(e))return;
            if(local){
                if(!InDemo(e)||demoRole!="viewer")return;
                demoFollowing=!signed;
            }else{
                if(tourView!="event"||tourEvent?.id!=e.id||tourEvent.state!="open"||tourEvent.joined||
                   viewerAccount!=TourMe||!ValidAccountId(e.id)||!ValidAccountId(viewerAccount))return;
                if(!signed&&viewerIds.Count>=ViewerLimit){
                    TourNotice(TT("Уже выбрано 32 турнира. Отмените одно напоминание.",
                                  "You already follow 32 events. Cancel a reminder first."));return;
                }
                if(signed)viewerIds.Remove(e.id);else viewerIds.Add(e.id);
                if(!SaveViewerIds()){
                    if(signed)viewerIds.Add(e.id);else viewerIds.Remove(e.id);
                    TourNotice(TT("Не удалось сохранить напоминание в профиле.","Could not save your reminder."));return;
                }
                viewerStarted.Remove(e.id);viewerNext=0;
            }
            tourMessage="";TourRender(true);
            TourNotice(signed?TT("Напоминание отменено.","Reminder cancelled."):hint);
        },!signed&&(local||hall?.viewerOnly==true));
        button.ToolTip=hint;
        AutomationProperties.SetAutomationId(button,"TournamentFollowViewer");
        return button;
    }

    // Consume a filtered list separately. It must not replace the browser,
    // acknowledge chat or alter event presence, revisions or OBS overlays.
    bool ViewerReply(string op,LobbyState reply){
        var requested=viewerQuery;
        if(requested!=null){viewerQuery=null;tourOverlayRequest=false;}
        ViewerProfile();
        if(requested!=null&&viewerRequestAccount!=viewerAccount)return true;
        if(reply==null||!string.IsNullOrEmpty(reply.error)){
            if(op=="get"&&viewerOpenId!="")viewerOpenId="";
            return requested!=null;
        }
        if(viewerIds.Count==0)return requested!=null;
        bool dirty=false;
        void Forget(string id){
            viewerStarted.Remove(id);
            if(viewerIds.Remove(id))dirty=true;
            if(viewerPrompt==id)HideViewerAlert();
        }
        void Update(TourEvent e){
            if(e==null||!viewerIds.Contains(e.id))return;
            if(e.joined||e.state=="done"||e.state=="cancelled")Forget(e.id);
            else if(TourRunning(e)){
                // Do not retain private chat, rosters, invite codes or artwork.
                viewerStarted[e.id]=new TourEvent{id=e.id,name=e.name,emblem=e.emblem,start=e.start,
                    format=e.format,count=e.count,ft=e.ft,state=e.state};
            }else viewerStarted.Remove(e.id);
        }
        if(op=="list"&&reply.events!=null){
            foreach(var e in reply.events)Update(e);
            // The unfiltered browser truncates at 128 and is never authoritative for absence.
            if(requested!=null&&reply.events.Length<128)
                foreach(string id in requested)if(!reply.events.Any(e=>e?.id==id))Forget(id);
            if(viewerIds.All(id=>reply.events.Any(e=>e?.id==id)))viewerNext=age.ElapsedMilliseconds+6500;
        }else Update(reply.tourney);
        if(dirty)SaveViewerIds();
        return requested!=null;
    }
    void ViewerTick(){
        bool local=tourView=="demo";
        if(!local){
            ViewerProfile();
            if(!connected||hall?.tourVersion!=1||closing||quitting){
                viewerStarted.Clear();viewerNext=0;HideViewerAlert();return;
            }
            // One filtered list for all reminders. Leave the transport free
            // during play, stream reads, calls, and foreground operations.
            if(viewerIds.Count!=0&&!Preview&&wire!=null&&!tourBusy&&pending==0&&current==null&&
               offer==null&&!IsViewing&&!changingView&&!InvitationOpen&&tourPopup==null&&
               tourReturn==""&&tourPendingOpen==""&&tourFocus==""&&tourEndToken==""&&
               age.ElapsedMilliseconds>=viewerNext){
                viewerNext=age.ElapsedMilliseconds+6500;
                viewerRequestAccount=viewerAccount;
                viewerQuery=viewerIds.ToArray();
                TourSend("list",new{following=string.Join(",",viewerQuery)},true);
            }
        }
        if(!local)ViewerPresent(); // DemoAlertTick also runs during a synchronous demo step.
    }
    bool ViewerFree()=>!closing&&!quitting&&current==null&&offer==null&&!InvitationOpen&&
        !IsBindingControl&&!IsViewing&&!changingView&&!tourLeavePending&&!SearchBusy&&!placing&&
        tourPopup==null&&demoAlert==null&&tourReturn==""&&tourPendingOpen==""&&tourFocus==""&&
        noticesShade==null&&card==null&&profileShade==null&&!SpaceFormVisible&&
        (social==null||page=="Friends")&&!Q<FrameworkElement>("EditBox").IsVisible&&
        !(page=="Tournaments"&&(tourView=="form"||tourCodeEntry));
    void ViewerPresent(){
        bool local=tourView=="demo";
        TourEvent e=local?demoCup?.Event:(viewerStarted.Count==0?null:viewerStarted.Values.OrderBy(x=>x.start).ThenBy(x=>x.id).FirstOrDefault());
        if(e==null||!TourRunning(e)||!ViewerFree()||(local?
           !demoFollowing||page!="Tournaments"||demoRole=="player":!connected||viewerAccount!=TourMe)){
            HideViewerAlert();return;
        }
        if(viewerPrompt==e.id&&viewerLanguage==Lang.Code)return;
        HideViewerAlert();
        viewerPrompt=e.id;viewerLanguage=Lang.Code;
        string title=TT("Турнир начался","The tournament has started");
        var heading=TM(TS(TL(title,20,Green54,true),TM(TL(e.name,18,White54,true,true),0,4)),12);
        var body=TS(TG("48 *",TourEmblem(e.emblem,44),heading));
        var info=TourKind(e.format)+"    ·    FT"+e.ft+"    ·    "+TT("Игроков ","Players ")+e.count;
        body.Children.Add(TM(TL(info,14,Ice54,true,true),0,15));
        body.Children.Add(TM(TL(TT("Откройте эфир и выберите стол для просмотра.",
            "Open the live desk and choose a table to watch."),15,White54,false,true),0,9));
        var popup=TB(body,Surface54,22,12,Green54);
        var later=TA(TT("Скрыть","Dismiss"),()=>{if(viewerAlert==popup)DismissViewerAlert();});
        var watch=TA(TT("Открыть эфир","Watch live"),()=>{
            if(viewerAlert!=popup||!ViewerFree())return;
            if(local){
                if(!InDemo(e)||!TourRunning(e))return;
                DismissViewerAlert();
                if(demoRole!="viewer")DemoPerspective("viewer");
                DemoTab("live");
            }else{
                if(!connected||viewerAccount!=TourMe||!viewerStarted.ContainsKey(e.id)||tourView=="demo")return;
                DismissViewerAlert();
                CloseEmotes();
                tourView="list";tourBracketId="";viewerOpenId=e.id;tourNext=age.ElapsedMilliseconds+2500;
                ShowPage("Tournaments");TourOpen(e.id);
            }
        },true);
        later.Height=watch.Height=41;
        AutomationProperties.SetAutomationId(later,"TournamentViewerDismiss");
        AutomationProperties.SetAutomationId(watch,"TournamentViewerWatch");
        body.Children.Add(TM(TG("Auto 12 *",later,null,watch),0,18));
        viewerAlert=popup;
        popup.Width=474;popup.HorizontalAlignment=HorizontalAlignment.Center;popup.VerticalAlignment=VerticalAlignment.Center;
        popup.Effect=new DropShadowEffect{BlurRadius=36,ShadowDepth=8,Opacity=.65};
        AutomationProperties.SetAutomationId(popup,"TournamentViewerAlert");
        AutomationProperties.SetName(popup,title+" · "+e.name);
        Grid.SetRowSpan(popup,3);Panel.SetZIndex(popup,507);
        Q<Grid>("CanvasRoot").Children.Add(popup);
        if(!Preview&&!Testing&&viewerSound!=e.id)System.Media.SystemSounds.Asterisk.Play();
        viewerSound=e.id;
    }
    void HideViewerAlert(){
        if(viewerAlert!=null)Q<Grid>("CanvasRoot").Children.Remove(viewerAlert);
        viewerAlert=null;viewerPrompt="";
    }
    void DismissViewerAlert(){
        if(viewerPrompt=="local-demo")demoFollowing=false;
        else if(viewerAccount==TourMe){
            viewerStarted.Remove(viewerPrompt);
            if(viewerIds.Remove(viewerPrompt))SaveViewerIds();
        }
        HideViewerAlert();
    }

    void CheckViewerSignup(){
        if(!Preview||wire!=null||demoCup!=null)throw new InvalidOperationException("Local preview only");
        var old=tourEvent;
        var list=tourList;
        string who=hall.accountId,view=tourView,tab=tourTab,previous=page,message=tourMessage;
        bool only=hall.viewerOnly;
        void Require(bool ok,string name){
            if(!ok||wire!=null||tourBusy)throw new InvalidDataException("Viewer reminder: "+name);
        }
        void Click(string id){
            ui.UpdateLayout();
            var b=FindControl(Q<Grid>("CanvasRoot"),id) as Button;
            Require(b!=null&&b.IsEnabled&&b.IsVisible,id);
            b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        try{
            hall.accountId="000000000000001a";hall.viewerOnly=true;
            var e=new TourEvent{id="00000000000000ff",name="Super Arts League",format="se",state="open",
                count=8,capacity=8,ft=2,emblem=3,start=NowTour+900,locked=true};
            tourEvent=e;tourView="event";tourTab="overview";ShowPage("Tournaments");
            Click("TournamentFollowViewer");
            Require(ViewerFollowing(e)&&!e.joined&&File.ReadAllText(ViewerFile)==e.id,"follow without player slot");
            Click("TournamentFollowViewer");Require(!ViewerFollowing(e),"unsubscribe");
            Click("TournamentFollowViewer");
            Capture("viewer-signed");
            hall.accountId="000000000000001b";ViewerProfile();
            Require(!ViewerFollowing(e),"other account");
            hall.accountId="000000000000001a";ViewerProfile();
            Require(ViewerFollowing(e),"reload");
            void Poll(params TourEvent[] rows){
                viewerQuery=viewerIds.ToArray();viewerRequestAccount=viewerAccount;
                TourReply("list",new LobbyState{events=rows});
                ViewerTick();
                Require(tourList==list&&viewerQuery==null,"background isolation");
            }
            Poll();Require(!ViewerFollowing(e),"access revoked");
            TourRender();Click("TournamentFollowViewer");
            e.startHeld=true;Poll(e);Require(viewerAlert==null,"postponed");
            ShowPage("Hall");e.startHeld=false;e.state="live";
            Poll(e);ui.UpdateLayout();
            var notice=viewerAlert;
            Require(notice!=null&&notice.IsVisible&&NavScope()==notice,"viewer-only start outside tournament page");
            Poll(e);Require(viewerAlert==notice,"one prompt per event");
            Capture("viewer-start");
            hall.viewerOnly=false;
            TourAlert(new TourCall{id="event-check",name="Rival",state="check",until=NowTour+80});
            ViewerTick();Require(viewerAlert==null&&tourPopup!=null,"real check-in takes priority");
            TourAlert(null);hall.viewerOnly=true;ViewerTick();Require(viewerAlert!=null,"resume notification");
            Click("TournamentViewerDismiss");Poll(e);Require(viewerAlert==null,"dismissal");
            tourView="list";ShowPage("Tournaments");
            e.state="open";tourView="event";tourEvent=e;TourRender();Click("TournamentFollowViewer");
            e.state="live";Poll(e);
            tourList=new[]{e};Click("TournamentViewerWatch");
            Require(viewerAlert==null&&tourTab=="live"&&tourEvent?.id==e.id&&viewerIds.Count==0,"open live tab");
            Capture("viewer-live");
            tourList=list;
            DemoEnter(false,true);DemoPerspective("viewer");Click("TournamentFollowViewer");
            Require(demoFollowing&&viewerIds.Count==0,"demo isolation");
            DemoCommand("step","");ViewerTick();
            Require(viewerAlert!=null,"demo started");
            Capture("viewer-demo");
            Click("TournamentViewerWatch");
            Require(viewerAlert==null&&demoPanel=="live"&&demoRole=="viewer"&&!demoFollowing,"open live");
            DemoEnter(false);DemoPerspective("viewer");Click("TournamentFollowViewer");
            ViewerTick();Require(viewerAlert==null&&demoFollowing,"demo held");
            DemoPerspective("owner");DemoCommand("start","");ViewerTick();
            Require(viewerAlert!=null,"manual organizer start");
            Click("TournamentViewerWatch");
            Require(demoRole=="viewer"&&demoPanel=="live"&&!demoFollowing,"roles and live view");
        }finally{
            DemoExit();HideViewerAlert();
            hall.accountId=who;hall.viewerOnly=only;ViewerProfile();
            tourList=list;tourEvent=old;tourView=view;tourTab=tab;tourMessage=message;
            ShowPage(previous);
        }
    }
}
}
