using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Next {
internal sealed partial class Shell {
    static string CheckPingTip(TextBlock value){
        var button=value.Parent as Button;
        var tip=button?.ToolTip as ToolTip;
        var body=tip?.Content as TextBlock;
        if(body==null||tip.PlacementTarget!=button||!button.IsTabStop||!button.Focusable||
           System.Windows.Automation.AutomationProperties.GetHelpText(button)!=body.Text||
           System.Windows.Automation.AutomationProperties.GetAutomationId(button)!=button.Name||
           body.Text.Contains("GGPO")||body.Text.Contains(Lang.Get("Высокий пинг")))
            throw new InvalidDataException("Ping tooltip or accessibility");
        return body.Text;
    }
    void CheckInvitationPreview(){
        if(!Preview||wire!=null||current!=null)throw new InvalidOperationException("preview only");
        var oldHall=hall;var oldOffer=offer;bool online=connected;
        string oldTitle=Title;
        string SearchTip()=>CheckPingTip(T("SearchPing"));
        string InviteTip()=>CheckPingTip(T("InvitationPing"));
        try{
            var fixture=tourJson.Deserialize<LobbyState>("{\"players\":[{\"geoMs\":24},{\"lobbyMs\":100}],\"duel\":{\"geoMs\":39,\"ping\":87},\"lastGeoMs\":51,\"lastPing\":74}");
            if(fixture.players[0].geoMs!=24||fixture.players[1].geoMs!=null||fixture.duel.geoMs!=39||fixture.duel.ping!=87||
               fixture.lastGeoMs!=51||fixture.lastPing!=74)throw new InvalidDataException("Optional estimate fields");
            var rival=new PresenceRow{id="rival",name="Rival_20",country="JP",elo=7560,status="playing",link="wifi",lobbyMs=48};
            connected=true;hall=new LobbyState{players=new[]{rival},avatarWins=new int[Fighters.Length],
                searchMaxPing=60,searchingCount=1,meStats=new Standing{elo=1500}};
            if(page=="Match"){
                hall.searching=true;hall.lastPing=74;RefreshSearch();
                if(T("SearchPing").Text!=Lang.Get("до ")+"60"+Lang.Get(" мс")||!T("SearchHelp").Text.Contains("~74"))
                    throw new InvalidDataException("Queue limit or relay estimate");
                hall.lastGeoMs=fixture.lastGeoMs;RefreshSearch();
                if(!SearchTip().EndsWith(RegionPingHint,StringComparison.Ordinal)||!T("SearchHelp").Text.Contains("~51")||
                   T("SearchPing").Text.Contains("~")||hall.lastPing!=74)throw new InvalidDataException("Regional queue estimate");
                hall.lastGeoMs=null;RefreshSearch();
                if(!SearchTip().EndsWith(RelayPingHint,StringComparison.Ordinal)||!T("SearchHelp").Text.Contains("~74"))
                    throw new InvalidDataException("Expired regional queue estimate");
                hall.searching=false;
            }
            offer=new MatchOffer{id="one",name=rival.name,peer=rival.id,phase="incoming",seconds=15};
            if(UpdateInvitation()||UpdateInvitation()||!InvitationOpen||invitationCount!=1||T("InvitationLink").Text!="Wi-Fi"||
                T("InvitationPing").Text!="~48"+Lang.Get(" мс")||!InviteTip().EndsWith(RelayPingHint,StringComparison.Ordinal))
                throw new InvalidDataException("invitation");
            rival.geoMs=fixture.players[0].geoMs;
            if(UpdateInvitation()||T("InvitationPing").Text!="~24"+Lang.Get(" мс")||
               !InviteTip().Contains("Relay  ·  48"+Lang.Get(" мс"))||
               !InviteTip().EndsWith(RegionPingHint,StringComparison.Ordinal)||
               !RegionPingHint.EndsWith("\nIP Geolocation by DB-IP · db-ip.com",StringComparison.Ordinal))
                throw new InvalidDataException("Regional challenge estimate");
            ui.UpdateLayout();
            if(!B("InvitationYes").IsVisible||!B("InvitationNo").IsVisible||TierCount(Q<StackPanel>("InvitationMeta"))!=1)
                throw new InvalidDataException("invitation layout");
            Capture("locale-"+Lang.Code+"-Challenge");
            rival.lobbyMs=null;
            if(UpdateInvitation()||T("InvitationPing").Text!="~24"+Lang.Get(" мс")||InviteTip()!=RegionPingHint)
                throw new InvalidDataException("Missing relay must not erase the regional estimate");
            rival.geoMs=null;
            if(UpdateInvitation()||T("InvitationPing").Text!="—"||InviteTip().Contains(GeoCredit))throw new InvalidDataException("Expired challenge estimate");
            invitationEnd=age.ElapsedMilliseconds;
            TickInvitation();
            if(!invitationDeclined||UpdateInvitation()||B("InvitationYes").IsEnabled)throw new InvalidDataException("timeout");
            offer=null;UpdateInvitation();
            if(InvitationOpen)throw new InvalidDataException("stuck invitation");
            rival.lobbyMs=null;rival.link=null;
            offer=new MatchOffer{id="two",name=rival.name,peer=rival.id,phase="guest",matched=true,seconds=60,ping=87};
            offer.quality=new PeerReading{ms=59,route="relay",sent=10,received=10};
            RefreshSearch();
            if(UpdateInvitation()||T("InvitationLink").Text!=Lang.Get("Неизвестно")||T("InvitationPing").Text!="~87"+Lang.Get(" мс")||
               !InviteTip().Contains("Relay")||page=="Match"&&T("SearchPing").Text!=T("InvitationPing").Text)
                throw new InvalidDataException("ranked ping");
            offer.geoMs=fixture.duel.geoMs;RefreshSearch();
            if(UpdateInvitation()||T("InvitationPing").Text!="~39"+Lang.Get(" мс")||
               !InviteTip().Contains("Relay  ·  87"+Lang.Get(" мс"))||
               page=="Match"&&(T("SearchPing").Text!=T("InvitationPing").Text||SearchTip()!=InviteTip()))
                throw new InvalidDataException("Regional ranked estimate");
            // A slow relay must not color the estimate or label the future game.
            offer.geoMs=20;offer.ping=320;
            offer.quality=new PeerReading{ms=320,route="relay",sent=10,received=7,jitter_us=45000};
            RefreshSearch();
            if(UpdateInvitation()||T("InvitationPing").Text!="~20"+Lang.Get(" мс")||
               T("InvitationPing").Foreground.ToString()!=T("InvitationLink").Foreground.ToString()||
               !InviteTip().Contains("Relay  ·  320"+Lang.Get(" мс"))||!InviteTip().Contains(Lang.Get("Джиттер"))||
               !InviteTip().Contains(Lang.Get("Потери"))||!InviteTip().Contains("7 / 10")||
               page=="Match"&&(SearchTip()!=InviteTip()||T("SearchPingLabel").Text!=Lang.Get("Оценка пинга")))
                throw new InvalidDataException("Pre-match numbers or hidden details");
            Capture("locale-"+Lang.Code+"-RegionalInvite");
            offer.geoMs=null;
            offer.quality.route="unknown";RefreshSearch();
            if(UpdateInvitation()||T("InvitationPing").Text!="—"||InviteTip()!=PingGuide||
               page=="Match"&&T("SearchPing").Text!="—")throw new InvalidDataException("Unknown ranked route");
            offer.quality.route="relay";
            Press("InvitationYes");
            if(!UpdateInvitation()||B("InvitationYes").IsVisible||!B("InvitationNo").IsEnabled)throw new InvalidDataException("waiting");
            Press("InvitationNo");
            if(UpdateInvitation()||!invitationDeclined)throw new InvalidDataException("cancel after accept");
            offer=new MatchOffer{id="table",phase="host"};
            if(!UpdateInvitation()||InvitationOpen||invitationCount!=2)throw new InvalidDataException("table prompt");
        }finally{
            HideInvitation();connected=online;hall=oldHall;offer=oldOffer;Title=oldTitle;
            invitationCount=0;Info("");RefreshSearch();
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
                    var estimate=new PingEstimate(offer.geoMs,offer.ping);
                    if(!offer.matched||estimate.Relay==0||Math.Min(estimate.Relay,estimate.Ms)>180)
                        throw new InvalidDataException("Missing relay probe or ranked limit exceeded");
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
