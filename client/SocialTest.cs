using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Next {
internal sealed partial class Shell {
    int socialStep;
    long socialNotBefore;

    // Run only on the private three-seat test board. Markers coordinate when a
    // recipient may open the conversation, never transport the message text.
    void CheckSocial(){
        try{
            if(age.Elapsed.TotalSeconds>165)throw new TimeoutException("waiting");
            if(socialStep==95)return; // The replay downloader and ReplayTick own P9 now.
            if(socialStep==20){
                if(!File.Exists(Path.Combine(runDir,"watching"))||
                   !File.Exists(Path.Combine(runDir,"ok1"))||!File.Exists(Path.Combine(runDir,"ok2")))return;
                Note("DONE");Environment.ExitCode=0;Close();return;
            }
            if(!connected||hall==null||pending!=0)return;
            if(!Testing||!ProfileTest||!SocialTest||!TestSeats.Contains(account)||!hall.testBoard||
                offer!=null||current!=null||myTable!=null)throw new InvalidOperationException("unexpected session");
            if(hall.contacts==null)throw new InvalidDataException("contacts unavailable");
            string suffix=Path.GetFileName(runDir).Substring("sf3client-".Length,8).ToUpperInvariant();
            string first="Сыграем до трёх побед? · "+suffix;
            string answer="Да, я готов. Жду вызов! · "+suffix;
            if(hall.messages.Any(m=>m.text!=null&&m.text.Contains(suffix))||Talk.Text.Contains(suffix))
                throw new InvalidDataException("private text in public chat");
            if(social!=null&&social.Error.Text.Length!=0)throw new InvalidOperationException(social.Error.Text);
            if(socialStep==0){
                if(hall.players.Length!=3||TestSeats.Any(n=>!hall.players.Any(p=>p.name==TestPlayer(n))))return;
                Directory.CreateDirectory(PreviewDir);
                if(account==1){
                    Capture("lobby-093");
                    var scroll=Q<ScrollViewer>("TableScroll");
                    if(scroll.ScrollableHeight>1||Q<StackPanel>("Tables").Children.Count!=4)throw new InvalidDataException("table layout");
                    Note("VIEW "+ui.ActualWidth+"x"+ui.ActualHeight+" 4_TABLES");
                }
                Press("Friends");
                if(social==null||SocialId.Length!=0)throw new InvalidOperationException("friends navigation");
                MarkProfile("socialStart");
                socialStep=account==9?90:1;
                return;
            }
            if(!AllMarked("socialStart"))return;
            if(account==9){
                if(!File.Exists(Path.Combine(runDir,"private1"))||!File.Exists(Path.Combine(runDir,"private2")))return;
                var one=hall.players.Single(p=>p.name==TestPlayer(1));
                if(socialStep==90||socialStep==92){
                    var target=hall.contacts.Single(p=>p.name==TestPlayer(socialStep==90?1:2));
                    OpenSocial(target.id);
                    // An empty preview normally skips the network request. Explicitly
                    // read our own thread too, so both private responses are checked.
                    if(SocialReady)SocialRequest("thread",target.id,"");
                    socialStep++;return;
                }
                if(socialStep==91||socialStep==93){
                    if(!SocialReady)return;
                    if(social.Lines.Values.Any(m=>m.text!=null&&m.text.Contains(suffix)))
                        throw new InvalidDataException("private text visible to spectator");
                    if(socialStep==91){socialStep=92;return;}
                    CloseSocial();Note("PRIVATE_OK");MarkProfile("private");
                    InspectHistory(one.id);socialStep=94;return;
                }
                if(socialStep==94){
                    if(!CardLoaded)return;
                    if(CardCount==0)throw new InvalidDataException("no recorded fights");
                    Capture("profile-replay-093");
                    if(!ClickNewestReplay())throw new InvalidDataException("no confirmed replay");
                    Note("REPLAY_CLICK");MarkProfile("ok");socialStep=95;
                }
                return;
            }
            var peer=hall.contacts.Single(p=>p.name==TestPlayer(3-account));
            if(socialStep==1){
                OpenSocial(peer.id);socialStep=2;return;
            }
            if(socialStep==2){
                if(!SocialReady||peer.unread!=0)return;
                // Recover a test relation left by an interrupted earlier run.
                if(peer.relation!="none"){
                    if(account==2)return;
                    string op=peer.relation=="friend"?"remove":peer.relation=="incoming"?"decline":"cancel";
                    if(!SocialAction(op)||op=="remove"&&!SocialAction(op))throw new InvalidOperationException("reset relation");
                    return;
                }
                if(account==2)SelectSocial("");
                MarkProfile("clean");
                socialNotBefore=age.ElapsedMilliseconds+5300;
                socialStep=3;return;
            }
            if(socialStep==3){
                if(account==1){
                    if(age.ElapsedMilliseconds<socialNotBefore||!File.Exists(Path.Combine(runDir,"clean2")))return;
                    CloseSocial();InspectPeer(peer.alias);
                    card.Friend.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    if(SocialId!=peer.id)throw new InvalidOperationException("add from profile");
                    Note("CARD_REQUEST");
                }else{
                    if(peer.relation!="incoming"||!File.Exists(Path.Combine(runDir,"request1")))return;
                    OpenSocial(peer.id);
                }
                socialStep=4;return;
            }
            if(socialStep==4){
                if(!SocialReady)return;
                if(account==1){
                    if(peer.relation!="outgoing")throw new InvalidDataException("outgoing");
                    Note("REQUEST");MarkProfile("request");
                }else{
                    if(!SocialAction("accept"))throw new InvalidOperationException("accept");
                    Note("ACCEPT");
                }
                socialStep=5;return;
            }
            if(socialStep==5){
                if(!SocialReady||peer.relation!="friend")return;
                Note("FRIEND");
                if(account==2){
                    SelectSocial("");MarkProfile("accepted");socialStep=8;return;
                }
                social.Message.Text=first;
                OpenSocial(hall.contacts.Single(p=>p.name==TestPlayer(9)).id);
                if(social.Message.Text.Contains(suffix))throw new InvalidDataException("crossed draft");
                OpenSocial(peer.id);socialStep=6;return;
            }
            if(socialStep==6){
                if(!SocialReady||!File.Exists(Path.Combine(runDir,"accepted2")))return;
                if(social.Message.Text!=first)throw new InvalidDataException("lost draft");
                Note("DRAFT_OK");
                if(!SocialSend(first))throw new InvalidOperationException("first send");
                socialStep=7;return;
            }
            if(socialStep==7){
                if(!SocialReady)return;
                if(!SocialContains(first,true)||social.Message.Text.Length!=0)throw new InvalidDataException("outbox");
                SelectSocial("");MarkProfile("waiting");socialStep=8;return;
            }
            if(socialStep==8){
                if(peer.unread<1)return;
                if(SocialId.Length!=0)throw new InvalidDataException("unexpected recipient");
                Note("UNREAD");
                if(account==2){
                    CloseSocial();InspectPeer(peer.alias);
                    card.Message.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    if(SocialId!=peer.id)throw new InvalidOperationException("message from profile");
                    Note("CARD_MESSAGE");
                }else OpenSocial(peer.id);
                socialStep=9;return;
            }
            if(socialStep==9){
                if(!SocialReady||peer.unread!=0)return;
                if(!SocialContains(account==1?answer:first,false))throw new InvalidDataException("inbox");
                if(account==2){
                    if(!File.Exists(Path.Combine(runDir,"waiting1")))return;
                    if(!SocialSend(answer))throw new InvalidOperationException("reply");
                }
                socialStep=10;return;
            }
            if(socialStep==10){
                if(!SocialReady)return;
                if(!SocialContains(first,account==1)||!SocialContains(answer,account==2)||
                   social.Message.Text.Length!=0||social.Rows.Children.Count!=SocialCount)
                    throw new InvalidDataException("dialog");
                if(account==2)Capture("friends-093");
                Note("PRIVATE_OK");MarkProfile("private");socialStep=11;return;
            }
            if(socialStep==11){
                if(!AllMarked("private"))return;
                if(account==1&&(!SocialAction("remove")||!SocialAction("remove")))
                    throw new InvalidOperationException("remove");
                socialStep=12;return;
            }
            if(socialStep==12&&peer.relation=="none"&&SocialReady){
                CloseSocial();Note("REMOVED");MarkProfile("ok");socialStep=20;
            }
        }catch(Exception e){
            Note("ERROR social step="+socialStep+" "+e.GetType().Name+" "+e.Message);
            Environment.ExitCode=1;Close();
        }
    }
}
}

