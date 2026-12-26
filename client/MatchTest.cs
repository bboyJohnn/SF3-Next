using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Next {
internal sealed partial class Shell {
    void CheckInvitationPreview(){
        if(!Preview||wire!=null||current!=null)throw new InvalidOperationException("preview only");
        var oldHall=hall;var oldOffer=offer;bool online=connected;
        string oldTitle=Title;
        try{
            var rival=new PresenceRow{id="rival",name="Rival_20",country="JP",elo=7560,status="playing",link="wifi",lobbyMs=48};
            connected=true;hall=new LobbyState{players=new[]{rival},avatarWins=new int[Fighters.Length]};
            offer=new MatchOffer{id="one",name=rival.name,peer=rival.id,phase="incoming",seconds=15};
            if(UpdateInvitation()||UpdateInvitation()||!InvitationOpen||invitationCount!=1||T("InvitationLink").Text!="Wi-Fi"||
                T("InvitationPing").Text!="48"+Lang.Get(" мс"))throw new InvalidDataException("invitation");
            ui.UpdateLayout();
            if(!B("InvitationYes").IsVisible||!B("InvitationNo").IsVisible||TierCount(Q<StackPanel>("InvitationMeta"))!=1)
                throw new InvalidDataException("invitation layout");
            Capture("locale-"+Lang.Code+"-Challenge");
            invitationEnd=age.ElapsedMilliseconds;
            TickInvitation();
            if(!invitationDeclined||UpdateInvitation()||B("InvitationYes").IsEnabled)throw new InvalidDataException("timeout");
            offer=null;UpdateInvitation();
            if(InvitationOpen)throw new InvalidDataException("stuck invitation");
            rival.lobbyMs=null;rival.link=null;
            offer=new MatchOffer{id="two",name=rival.name,peer=rival.id,phase="guest",matched=true,seconds=60,ping=87};
            if(UpdateInvitation()||T("InvitationLink").Text!=Lang.Get("Неизвестно")||T("InvitationPing").Text!="87"+Lang.Get(" мс"))
                throw new InvalidDataException("ranked ping");
            Press("InvitationYes");
            if(!UpdateInvitation()||B("InvitationYes").IsVisible||!B("InvitationNo").IsEnabled)throw new InvalidDataException("waiting");
            Press("InvitationNo");
            if(UpdateInvitation()||!invitationDeclined)throw new InvalidDataException("cancel after accept");
            offer=new MatchOffer{id="table",phase="host"};
            if(!UpdateInvitation()||InvitationOpen||invitationCount!=2)throw new InvalidDataException("table prompt");
        }finally{
            HideInvitation();connected=online;hall=oldHall;offer=oldOffer;Title=oldTitle;
            invitationCount=0;Info("");
        }
    }
    bool SearchTest;
    int queueStep,inviteStep;
    // Refuse the first pairing *after* the auto-accepting host has published
    // a code. Neither emulator nor any Elo transaction should exist yet.
    bool CheckRankedInvitation(){
        if(account==9)return true;
        switch(inviteStep){
        case 0:
            if(offer?.matched!=true||!InvitationOpen)return false;
            if(invitationCount!=1||offer.ping<1||autoInvitation!=(account==1)||current?.Running==true||hall.playingCount!=0)
                throw new InvalidDataException("premature ranked game");
            if(account==1){
                if(!invitationAccepted||current==null||!announced)return false;
                MarkProfile("reserved");
            }else{
                if(!Session.Valid(offer.code??"")||!AtSpaceStep("reserved",1))return false;
                if(current!=null||invitationAccepted||!B("InvitationNo").IsEnabled)throw new InvalidDataException("guest gate");
                Capture("search-invite-0919");
                Press("InvitationNo");
            }
            inviteStep++;return false;
        case 1:
            if(current!=null||InvitationOpen||offer!=null||hall.searching||hall.playingCount!=0)return false;
            if(File.Exists(Path.Combine(runDir,"reservation"+account,"sf3-frames.tsv")))throw new InvalidDataException("emulator launched on decline");
            if(StatText(hall.meStats)!=StatText(beforeMatch))throw new InvalidDataException("decline counted");
            Note("DECLINED_NO_ELO");Press("FindGame");MarkProfile("refused");inviteStep++;return false;
        case 2:
            if(!AtSpaceStep("refused",3-account)||!B("ToggleSearch").IsEnabled)return false;
            if(account==2&&hall.searchingCount!=1)return false;
            Press("ToggleSearch");inviteStep++;return false;
        case 3:
            if(offer?.matched!=true||!InvitationOpen)return false;
            if(invitationCount!=2||autoInvitation!=(account==1)||current?.Running==true)throw new InvalidDataException("stale decision");
            if(account==2){
                if(invitationAccepted||!B("InvitationYes").IsEnabled)throw new InvalidDataException("manual requeue");
                Press("InvitationYes");
            }else if(!invitationAccepted)return false;
            Note("REQUEUE_ACCEPT");inviteStep++;return false;
        default:return true;
        }
    }
    Standing beforeMatch;
    bool probeCaptured,expandedCaptured;
    static string StatText(Standing s)=>s==null?"viewer":"ranked="+s.wins+"/"+s.losses+" lobby="+s.lobbyWins+"/"+s.lobbyLosses+" elo="+s.elo;
    bool CheckCredit(bool ranked){
        if(account==9)return true;
        if(creditedRound<1||offer?.scored!=true||!recordSaved)return false;
        Standing a=beforeMatch,b=hall.meStats;
        bool won=offer.winner==current.Side;
        int w=won?1:0,l=1-w;
        if(!hall.testBoard||offer.matched!=ranked||a==null||b==null||
            b.wins-a.wins!=(ranked?w:0)||b.losses-a.losses!=(ranked?l:0)||
            b.lobbyWins-a.lobbyWins!=(ranked?0:w)||b.lobbyLosses-a.lobbyLosses!=(ranked?0:l)||
            (ranked?Math.Sign(b.elo-a.elo)!=(won?1:-1):a.elo!=b.elo))
            throw new InvalidDataException("unexpected credit");
        return true;
    }
    const string LineOne="Кто сыграет за правую сторону?";
    const string LineTwo="Я займу место справа. 👍";
    void CheckSearchTest(){
        try{
            if(age.Elapsed.TotalSeconds>190)throw new TimeoutException();
            if(!Testing||!SearchTest||!connected||hall==null||pending!=0||spacePending||searchPending)return;
            if(!hall.testBoard||!TestSeats.Contains(account)||hall.searchingCount==null||
                hall.spaceMessages==null)throw new InvalidDataException("wrong board");
            if(hall.messages.Any(m=>m.text==LineOne||m.text==LineTwo))throw new InvalidDataException("public message");
            if(account==9&&(AtSpace||hall.spaceMessages.Length!=0||hall.spaces.Any(x=>x.name==ClosedTestRoom)))
                throw new InvalidDataException("outsider");
            switch(queueStep){
            case 0:
                if(hall.players.Length!=3||TestSeats.Any(n=>!hall.players.Any(p=>p.name==TestPlayer(n))))return;
                Directory.CreateDirectory(PreviewDir);
                Press("MainChat");
                if(account==1){
                    Capture("home-096");
                    if(HudOptions.AutoAccept(lab,account))throw new InvalidDataException("initial auto-accept");
                    Press("Settings");
                    ((Button)FindControl(Q<Grid>("Options"),"Emulator_tab7")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    ui.UpdateLayout();
                    var check=(CheckBox)FindControl(Q<Grid>("Options"),"Emulator_autoAccept");
                    check.IsChecked=true;check.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                    if(!HudOptions.AutoAccept(lab,1)||HudOptions.AutoAccept(lab,2)||HudOptions.AutoAccept(lab,9))
                        throw new InvalidDataException("auto-accept profile");
                    Press("MainChat");
                }
                Talk.Text="Черновик общего чата";Press("Hall");
                if(account==1){
                    Press("NewRoom");Press("PrivateSpace");Q<TextBox>("SpaceName").Text=ClosedTestRoom;Press("DialogApply");
                }
                break;
            case 1:
                if(account==1){
                    if(!AtSpace||!hall.space.locked)return;
                    ShareTestInvite(hall.space.code);
                }else if(account==2){
                    if(!AtSpaceStep("invite",1))return;
                    EnterTestInvite();
                }
                break;
            case 2:
                if(account!=9){
                    if(hall.space?.members.Length!=2)return;
                    if(RoomTalk.Text!=""||!B("RoomSend").IsVisible)throw new InvalidDataException("room input");
                    RoomTalk.Text=account==1?LineOne:LineTwo;
                    Press("RoomSend");
                }
                break;
            case 3:
                if(account!=9){
                    if(hall.spaceMessages.Length!=2||RoomTalk.Text.Length!=0)return;
                    if(!hall.spaceMessages.Any(m=>m.text==LineOne)||!hall.spaceMessages.Any(m=>m.text==LineTwo)||
                       Q<StackPanel>("RoomFeed").Children.Count!=2)throw new InvalidDataException("chat contents");
                    RoomTalk.Text="Черновик комнаты";
                    string previous=hall.space.id;Press("MainChat");
                    if(Talk.Text!="Черновик общего чата"||B("RoomSend").IsVisible)throw new InvalidDataException("wrong draft");
                    Press("Settings");Press("FindGame");
                    if(B("ToggleSearch").IsEnabled)throw new InvalidDataException("search inside room");
                    Press("Hall");
                    if(hall.space.id!=previous||!B("RoomSend").IsVisible||RoomTalk.Text!="Черновик комнаты")
                        throw new InvalidDataException("room lost");
                    Note("ROOM_CHANNEL_OK");
                }
                MarkProfile("chat-ok");break;
            case 4:
                if(!AllMarked("chat-ok"))return;
                if(account!=9)Press("LeaveSpace");else Note("OUTSIDER_OK");
                break;
            case 5:
                if(AtSpace||hall.spaceMessages.Length!=0)return;
                if(RoomTalk.Text!=""||Q<StackPanel>("RoomFeed").Children.Count>0)throw new InvalidDataException("stale room");
                Press("FindGame");MarkProfile("away");break;
            case 6:
                if(!AllMarked("away"))return;
                if(account==1){
                    if(!B("ToggleSearch").IsEnabled)return;
                    if(hall.searchEloGap!=75||hall.searchMaxPing!=60)throw new InvalidDataException("initial window");
                    Capture("search-096");Press("ToggleSearch");
                }
                break;
            case 7:
                if(account==1){
                    if(!hall.searching||hall.searchingCount!=1)return;
                    Press("ToggleSearch");
                }
                break;
            case 8:
                if(account==1){
                    if(hall.searching||hall.searchingCount!=0)return;
                    Note("CANCEL_OK");Press("ToggleSearch");
                }
                break;
            case 9:
                if(hall.searchingCount!=1||T("NowSearching").Text!="1")return;
                if(account==1){
                    if(!hall.searching)return;
                    Capture("searching-096");Press("MainChat");
                }
                if(account==9&&B("ToggleSearch").IsEnabled)throw new InvalidDataException("spectator queue");
                beforeMatch=hall.meStats;
                Note("COUNT 1 "+StatText(beforeMatch));MarkProfile("queued");break;
            case 10:
                if(!AllMarked("queued"))return;
                if(account==1&&!expandedCaptured){
                    if(!hall.searching||hall.searchSeconds>100)return;
                    if(hall.searchEloGap!=125||hall.searchMaxPing!=80)throw new InvalidDataException("expansion");
                    Press("FindGame");Capture("expanded-096");Press("MainChat");
                    expandedCaptured=true;Note("EXPAND "+hall.searchEloGap+" "+hall.searchMaxPing);MarkProfile("expanded");
                }
                if(!AtSpaceStep("expanded",1))return;
                if(account==2)Press("ToggleSearch");
                break;
            case 11:
                if(hall.probe!=null&&!probeCaptured){
                    if(!hall.searching||current!=null||offer!=null)throw new InvalidDataException("premature start");
                    if(account==2)Capture("probing-096");
                    probeCaptured=true;Note("PROBE");
                }
                if(!CheckRankedInvitation())return;
                if(account!=9&&offer==null&&current==null)throw new InvalidDataException("ranked game lost after acceptance");
                if(hall.searching||hall.searchingCount!=0||hall.playingCount!=2)return;
                if(account==9){
                    if(T("NowPlaying").Text!="2")return;
                    Capture("playing-096");
                }else if(current?.Running!=true||offer?.joined!=true||current.Side!=account)return;
                if(account!=9){
                    if(!offer.matched||offer.ping<1||offer.ping>180)throw new InvalidDataException("missing ping");
                    Note("MEASURED "+offer.ping+" ms");
                }
                Note("PLAYING 2");MarkProfile("found");break;
            case 12:
                if(!AllMarked("found"))return;
                if(!CheckCredit(true))return;
                MarkProfile("credit");break;
            case 13:
                if(!AllMarked("credit"))return;
                if(account==1){
                    if(current==null||!current.CloseTestWindow())throw new InvalidDataException("finish");
                }
                break;
            case 14:
                if(offer!=null||current!=null||hall.playingCount!=0||hall.searchingCount!=0)return;
                MarkProfile("finished");break;
            default:
                if(!AllMarked("finished"))return;
                Note("DONE");Environment.ExitCode=0;Close();return;
            }
            queueStep++;
        }catch(Exception e){
            Note("ERROR step="+queueStep+" "+e.GetType().Name);
            Environment.ExitCode=1;Close();
        }
    }

}
}
