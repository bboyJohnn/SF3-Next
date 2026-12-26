using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace Next {
internal sealed partial class Shell {
    const string OpenTestRoom="Клуб 3rd Strike",ClosedTestRoom="Закрытая тренировка";
    int spacesStep;
    string openTestId,rightAlias,leftAlias,viewerAlias;
    MemoryMappedFile testInvitation;
    string TestInvitationName=>@"Local\SF3NextInvite-"+Path.GetFileName(runDir);
    bool AtSpaceStep(string name,int seat)=>File.Exists(Path.Combine(runDir,name+seat));

    // Keep the clipboard untouched, but drive the same copy button and handler.
    string ReadTestInvite(){
        if(!Testing&&!Preview)throw new InvalidOperationException();
        var write=writeInvite;
        string value=null;
        try{
            writeInvite=s=>value=s;
            Press("Passcode");
            return value;
        }finally{writeInvite=write;}
    }
    void ShareMaskedTestInvite(Space room){
        ui.UpdateLayout();
        if(!B("Passcode").IsVisible||!B("RevealInvite").IsVisible||T("InviteValue").Text!=InviteMask)
            throw new InvalidDataException("private invitation not masked");
        var value=ReadTestInvite();
        if(room.code!=value||T("InviteValue").Text!=InviteMask)throw new InvalidDataException("copy invitation");
        ShareTestInvite(value);
        Note("PRIVATE_MASKED_COPY");
    }
    void CheckPrivateInvitePreview(){
        if(!Preview)return;
        var room=hall.space;
        string id=room.id,owner=room.owner,code=room.code;
        bool locked=room.locked;
        string[] members=room.members;
        void Require(bool expected,string reason){
            ui.UpdateLayout();
            if(B("Passcode").IsVisible!=expected||B("RevealInvite").IsVisible!=expected||
                T("InviteValue").Text!=(expected?InviteMask:""))throw new InvalidDataException(reason);
        }
        try{
            Require(false,"public invitation visible");
            room.locked=true;room.code="DEMO2345";
            UpdateSpaces();Require(true,"member invitation not masked");
            room.owner=hall.self;
            UpdateSpaces();Require(true,"host invitation not masked");
            if(ReadTestInvite()!=room.code)throw new InvalidDataException("wrong clipboard data");
            Require(true,"copy exposed an invitation");
            Info("");Capture("private-code-0925");
            Press("RevealInvite");UpdateSpaces();
            if(T("InviteValue").Text!=room.code||B("RevealInvite").Content as string!=Lang.Get("Скрыть"))
                throw new InvalidDataException("reveal invitation");
            Press("RevealInvite");Require(true,"hide invitation");
            Press("RevealInvite");Press("MainChat");Require(false,"invitation on home");
            Press("Hall");Require(true,"return invitation");
            Press("RevealInvite");Press("Settings");Require(false,"invitation in settings");
            Press("Hall");Require(true,"return from settings");
            Press("RevealInvite");room.id="other";room.code="TEST6789";
            UpdateSpaces();Require(true,"stale invitation");
            room.members=new[]{"other"};UpdateSpaces();Require(false,"outsider invitation");
            if(ReadTestInvite()!=null)throw new InvalidDataException("outsider copied invitation");
            room.members=members;room.code="";UpdateSpaces();Require(false,"missing invitation");
            room.code="TEST6789";connected=false;UpdateSpaces();Require(false,"offline invitation");
            connected=true;UpdateSpaces();Require(true,"reconnected invitation");
        }finally{
            connected=true;
            room.id=id;room.owner=owner;room.members=members;room.locked=locked;room.code=code;
            revealedInviteId=null;
            Info("");UpdateSpaces();
        }
    }

    // The test invitation is exchanged locally in RAM. It never goes to the
    // public chat, a report, a screenshot or command-line arguments.
    void ShareTestInvite(string code){
        if(!Session.Valid(code))throw new InvalidDataException("private code");
        testInvitation=MemoryMappedFile.CreateNew(TestInvitationName,8);
        using(var view=testInvitation.CreateViewAccessor())
            view.WriteArray(0,Encoding.ASCII.GetBytes(code),0,8);
        MarkProfile("invite");
    }
    void EnterTestInvite(){
        var bytes=new byte[8];
        using(var map=MemoryMappedFile.OpenExisting(TestInvitationName,MemoryMappedFileRights.Read))
        using(var view=map.CreateViewAccessor(0,8,MemoryMappedFileAccess.Read))view.ReadArray(0,bytes,0,8);
        Press("ByCode");
        Q<TextBox>("SpaceCode").Text=Encoding.ASCII.GetString(bytes);
        Press("DialogApply");
    }
    static void PressSpaceTestButton(Button button){
        if(button==null||!button.IsEnabled||!button.IsVisible)throw new InvalidDataException("table button");
        button.BringIntoView();
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }
    bool ViewerCaughtUp(){
        if(viewSession?.Running!=true||hall.watch?.table!=8||received<780)return false;
        try{
            string trace=Path.Combine(viewSession.DirectoryPath,"sf3-frames.tsv");
            using(var fs=File.Open(trace,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                fs.Position=Math.Max(0,fs.Length-4096);
                using(var reader=new StreamReader(fs)){
                    var rows=reader.ReadToEnd().Split('\n');
                    return rows.Length>=3&&rows.Skip(1).Take(rows.Length-2).Select(row=>row.Split('\t'))
                        .Any(f=>f.Length==9&&int.TryParse(f[0],out int frame)&&frame>=650&&frame<=received);
                }
            }
        }catch(IOException){return false;}
    }

    readonly bool privatePairTest,guestCloses;
    string pairSpaceId,opponentAlias;
    Button previousChallenge;
    bool PairMarked(string marker)=>AtSpaceStep(marker,1)&&AtSpaceStep(marker,2);

    // In both runs two real windows use temporary profiles. Room codes stay in
    // the existing private memory mapping. Never capture the private room.
    void CheckPrivatePair(){
        try{
            if(age.Elapsed.TotalSeconds>165||File.Exists(Path.Combine(runDir,"end")))throw new TimeoutException();
            if(!connected||hall==null||pending!=0||tablePending||spacePending||changingView)return;
            if(!Testing||!SpacesTest||!ProfileTest||!hall.testBoard||account<1||account>2||hall.spaces==null)
                throw new InvalidDataException("private fixture");
            var room=hall.space;
            if(spacesStep==0){
                if(hall.players.Length!=2||!hall.players.Any(p=>p.name==TestPlayer(3-account)))return;
                Press("Hall");
                opponentAlias=hall.players.Single(p=>p.name==TestPlayer(3-account)).id;
                if(!CanChallenge(opponentAlias))return;
                OpenPlayerCard(opponentAlias);
                previousChallenge=card?.Challenge;
                if(previousChallenge==null||!previousChallenge.IsEnabled)throw new InvalidDataException("missing profile challenge");
                ClosePlayerCard();
                MarkProfile("free");spacesStep=1;return;
            }
            if(spacesStep==1){
                if(!PairMarked("free"))return;
                if(account==1){
                    Press("NewRoom");Press("PrivateSpace");Q<TextBox>("SpaceName").Text=ClosedTestRoom;
                    Press("DialogApply");
                }
                spacesStep=2;return;
            }
            if(hall.spaces.Any(x=>x.name==ClosedTestRoom))throw new InvalidDataException("listed private room");
            if(spacesStep==2){
                if(account==1){
                    if(room?.locked!=true)return;
                    ShareMaskedTestInvite(room);
                    Note("PRIVATE_CREATED");
                }else{
                    if(!AtSpaceStep("invite",1))return;
                    EnterTestInvite();Note("ENTER_BY_CODE");
                }
                spacesStep=3;return;
            }
            if(spacesStep==3){
                if(room?.members.Length!=2)return;
                if(!room.locked||room.name!=ClosedTestRoom||room.owner!=(account==1?hall.self:opponentAlias)||
                    !room.members.Contains(opponentAlias)||!room.members.Contains(hall.self))throw new InvalidDataException("membership");
                pairSpaceId=room.id;
                if(account==1){testInvitation.Dispose();testInvitation=null;}
                if(!ClickSeat(2,account))throw new InvalidDataException("seat");
                Note("PRIVATE_JOINED");spacesStep=4;return;
            }
            if(spacesStep==9){
                if(room!=null)return;
                MarkProfile("outside");spacesStep=10;return;
            }
            if(spacesStep==10){
                if(!PairMarked("outside")||!CanChallenge(opponentAlias))return;
                Note("AVAILABLE_AGAIN");MarkProfile("available");spacesStep=11;return;
            }
            if(spacesStep==11){
                if(!PairMarked("available"))return;
                Note("DONE");Environment.ExitCode=0;Close();return;
            }
            if(spacesStep==8&&AtSpaceStep("restored",account)&&PairMarked("restored")){
                Press("LeaveSpace");spacesStep=9;return;
            }
            if(room?.id!=pairSpaceId||!room.locked||room.members.Length!=2)throw new InvalidDataException("lost room");
            var table=hall.tables.Single(t=>t.number==2);
            if(spacesStep==4){
                if(table.seats.Length!=2||myTable?.number!=2)return;
                if(offer!=null||current!=null)throw new InvalidDataException("early start");
                beforeMatch=hall.meStats;
                PressSpaceTestButton(tableButtons[1]);Note("READY side="+account);spacesStep=5;return;
            }
            if(table.seats.Length!=2||myTable?.number!=2||
                !table.seats.Any(p=>p.side==account&&p.id==hall.self)||
                !table.seats.Any(p=>p.side==3-account&&p.id==opponentAlias))throw new InvalidDataException("seat changed");
            if(spacesStep==5){
                if(current?.Running!=true||offer?.joined!=true||table.state!="playing"||!table.live)return;
                if(current.Side!=account||offer.table!=2||room.playing!=1||
                    hall.players.Any(p=>p.status!="playing")||CanChallenge(opponentAlias))
                    throw new InvalidDataException("playing presence");
                // Leave the room tab before shutting the emulator. No tab clicks are
                // allowed after this point until we prove the automatic return.
                Press("MainChat");ui.UpdateLayout();
                if(matchesSelected||!B("MainChat").IsVisible||CanChallenge(opponentAlias))throw new InvalidDataException("chat");
                previousChallenge.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(!previousChallenge.IsEnabled||placing||pending!=0)throw new InvalidDataException("stale click");
                Note("GAME table=2 side="+current.Side+" NO_CHALLENGE");
                spacesStep=6;return;
            }
            if(spacesStep==6){
                if(current?.Running!=true||offer==null)throw new InvalidDataException("unexpected end");
                if(guestCloses){
                    if(!CheckCredit(false))return;
                    Note("SCORED_TEST_ROUND");
                }else{
                    if(!File.Exists(current.FeedPath))return;
                    using(var feed=File.Open(current.FeedPath,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
                        if(feed.Length<4*820)return;
                }
                MarkProfile("battle");spacesStep=7;return;
            }
            if(spacesStep==7){
                if(!PairMarked("battle"))return;
                if(account==(guestCloses?2:1)){
                    if(current==null||!current.CloseTestWindow())throw new InvalidDataException("FBNeo close");
                    Note("CLOSE_FBNEO");
                }
                spacesStep=8;return;
            }
            if(spacesStep==8){
                if(current!=null||offer!=null||FromHall||room.playing!=0||table.state!="waiting")return;
                ui.UpdateLayout();
                if(page!="Hall"||!matchesSelected||!B("RoomSend").IsVisible||!Q<ScrollViewer>("TableScroll").IsVisible||
                   Q<Border>("SessionView").IsVisible||table.live||table.seats.Any(p=>p.ready)||
                   tableButtons[1]?.IsEnabled!=true||!tableButtons[1].IsVisible||standControl?.IsVisible!=true)
                    throw new InvalidDataException("room UI or readiness");
                if(!AtSpaceStep("restored",account)){
                    Note("RETURN_SAME_ROOM table=2 seats=preserved ready=0/2 chat=visible");
                    MarkProfile("restored");
                }
                if(!PairMarked("restored"))return;
                Press("LeaveSpace");spacesStep=9;return;
            }
        }catch(Exception e){
            testInvitation?.Dispose();testInvitation=null;
            Note("ERROR pair step="+spacesStep+" "+e.GetType().Name+
                (e is InvalidDataException?" "+e.Message:""));
            Environment.ExitCode=1;Close();
        }
    }

    // Runner uses three signed profiles on an isolated desktop. Leave the normal
    // Session.Tick, WatchTick and FinishMatch paths in charge of the actual games.
    void CheckSpaces(){
        try{
            if(age.Elapsed.TotalSeconds>180)throw new TimeoutException();
            if(!connected||hall==null||pending!=0||changingView||tablePending)return;
            if(!Testing||!SpacesTest||!ProfileTest||!TestSeats.Contains(account)||!hall.testBoard)
                throw new InvalidDataException("test board");
            if(hall.spaces==null)throw new InvalidDataException("no room support");
            var room=hall.space;
            if(spacesStep==0){
                if(hall.players.Length!=3||TestSeats.Any(n=>!hall.players.Any(p=>p.name==TestPlayer(n))))return;
                rightAlias=hall.players.Single(p=>p.name==TestPlayer(1)).id;
                leftAlias=hall.players.Single(p=>p.name==TestPlayer(2)).id;
                viewerAlias=hall.players.Single(p=>p.name==TestPlayer(9)).id;
                Directory.CreateDirectory(PreviewDir);
                Press("Hall");
                if(account==1){
                    Press("NewRoom");Press("PublicSpace");
                    Q<TextBox>("SpaceName").Text=OpenTestRoom;
                    for(int i=0;i<8&&spaceCapacity<8;i++)Press("MoreTables");
                    if(spaceCapacity!=8)throw new InvalidDataException("capacity");
                    Capture("create-0919");Press("DialogApply");spacesStep=2;
                }else spacesStep=1;
                return;
            }
            if(spacesStep==1){
                var open=hall.spaces.FirstOrDefault(x=>x.owner==rightAlias&&x.name==OpenTestRoom);
                if(open==null)return;
                if(open.capacity!=8||open.locked||!string.IsNullOrEmpty(open.code))
                    throw new InvalidDataException("public listing");
                if(account==2)Capture("rooms-0919");
                if(!ClickSpace(open.id))throw new InvalidDataException("join button");
                spacesStep=2;return;
            }
            if(spacesStep==2){
                if(room==null||room.members.Length!=3)return;
                if(room.name!=OpenTestRoom||room.locked||room.capacity!=8||room.owner!=rightAlias||
                   hall.tables.Length!=8||!room.members.Contains(viewerAlias))throw new InvalidDataException("public room");
                if(account==1)Capture("seats-0919");
                if(account==1||account==2){
                    RoomTalk.Text=account==1?"Играем на восьмом столе?":"Да, я слева. 👍";
                    Press("RoomSend");
                }
                beforeMatch=hall.meStats;Note("BEFORE "+StatText(beforeMatch));
                openTestId=room.id;Note("OPEN 8");MarkProfile("entered");spacesStep=3;return;
            }
            if(spacesStep>=3&&spacesStep<=8){
                if(!AllMarked("entered")||hall.spaceMessages?.Length!=2)return;
                var table=hall.tables.Single(t=>t.number==8);
                var right=table.seats.SingleOrDefault(p=>p.side==2);
                var left=table.seats.SingleOrDefault(p=>p.side==1);
                if((right!=null&&right.id!=rightAlias)||(left!=null&&left.id!=leftAlias))
                    throw new InvalidDataException("side changed");
                if(spacesStep==3){
                    if(account==9){
                        if(!table.live||room.playing!=1||watchButtons[7]==null)return;
                        watchButtons[7].BringIntoView();Capture("play-0919");
                        PressSpaceTestButton(watchButtons[7]);spacesStep=6;return;
                    }
                    if(account==2&&(right?.ready!=true||!AtSpaceStep("early",1)))return;
                    if(!ClickSeat(8,3-account))throw new InvalidDataException("seat button");
                    spacesStep=4;return;
                }
                if(spacesStep==4){
                    if(myTable?.number!=8||(account==1?right:left)==null)return;
                    if(offer!=null||current!=null||table.state!="waiting")throw new InvalidDataException("early start");
                    if(account==2){
                        if(right?.ready!=true||left.ready)throw new InvalidDataException("first readiness");
                        tableButtons[7]?.BringIntoView();Capture("space-0919");
                        if(hall.spaceMessages.Any(m=>m.elo!=hall.players.Single(p=>p.name==m.name).elo)||
                           TierCount(Q<StackPanel>("RoomFeed"))!=2||TierCount(Q<StackPanel>("Tables"))!=2)
                            throw new InvalidDataException("room badges");
                        Note("ROOM_BADGES_OK");
                        Press("Ratings");Press("Hall");
                        if(!AtSpace||myTable?.number!=8)throw new InvalidDataException("rating navigation");
                    }
                    PressSpaceTestButton(tableButtons[7]);spacesStep=account==1?5:6;return;
                }
                if(spacesStep==5){
                    if(right?.ready!=true)return;
                    if(left!=null||current!=null||offer!=null)throw new InvalidDataException("solo readiness");
                    Note("READY_ALONE RIGHT");MarkProfile("early");spacesStep=6;return;
                }
                if(spacesStep==6){
                    if(account==9){
                        if(!ViewerCaughtUp())return;
                        Note("WATCHED 8 received="+received);
                    }else{
                        if(current?.Running!=true||offer?.joined!=true||!table.live)return;
                        if(offer.table!=8||current.Side!=3-account||table.state!="playing"||room.playing!=1)
                            throw new InvalidDataException("running side");
                        if(!CheckCredit(false))return;
                        Note("GAME table=8 side="+current.Side);
                    }
                    MarkProfile("playing");spacesStep=7;return;
                }
                if(spacesStep==7){
                    if(!AllMarked("playing"))return;
                    if(account==1){
                        if(current==null||!current.CloseTestWindow())throw new InvalidDataException("FBNeo close");
                        Note("CLOSE_FBNEO");
                    }
                    spacesStep=8;return;
                }
                if(current!=null||offer!=null||IsViewing||room.playing!=0||table.state!="waiting")return;
                if(right==null||left==null||right.ready||left.ready||table.live||table.watchers!=0)
                    throw new InvalidDataException("readiness after stop");
                Note("RESET 8");MarkProfile("reset");spacesStep=25;return;
            }
            if(spacesStep==25){
                if(!AllMarked("reset"))return;
                if(account==1){
                    Press("MainChat");Press("Training");Press("Settings");Press("Replays");Press("Hall");
                    if(!AtSpace||hall.space.id!=openTestId||myTable?.number!=8||!B("RoomSend").IsVisible)
                        throw new InvalidDataException("navigation");
                    Capture("right-0919");PressSpaceTestButton(standControl);
                }
                spacesStep=26;return;
            }
            if(spacesStep==26){
                if(hall.tables[7].seats.Length!=1||hall.tables[7].seats[0].id!=leftAlias)return;
                Note("STAND");MarkProfile("stood");spacesStep=9;return;
            }
            if(spacesStep==9){
                if(!AllMarked("stood"))return;
                if(!AllMarked("reset"))return;
                if(account==1){Moderate(leftAlias);Capture("admin-0919");Press("GiveRoom");Press("DialogApply");}
                spacesStep=10;return;
            }
            if(spacesStep==10){
                if(room?.owner!=leftAlias)return;
                Note("TRANSFER");MarkProfile("transfer");spacesStep=11;return;
            }
            if(spacesStep==11){
                if(!AllMarked("transfer"))return;
                if(account==2){Moderate(rightAlias);Press("RemoveMember");Press("DialogApply");}
                spacesStep=12;return;
            }
            if(spacesStep==12){
                if(account==1){
                    if(room!=null||hall.spaces.Any(x=>x.id==openTestId))return;
                }else if(room==null||room.members.Length!=2||room.members.Contains(rightAlias))return;
                Note("KICK");MarkProfile("kicked");spacesStep=13;return;
            }
            if(spacesStep==13){
                if(!AllMarked("kicked"))return;
                if(account==2&&room.members.Contains(viewerAlias))return;
                if(account!=1)Press("LeaveSpace");
                spacesStep=14;return;
            }
            if(spacesStep==14){
                if(room!=null||hall.spaces.Any(x=>x.id==openTestId))return;
                MarkProfile("empty");spacesStep=15;return;
            }
            if(hall.spaces.Any(s=>s.name==ClosedTestRoom))throw new InvalidDataException("listed private space");
            if(spacesStep==15){
                if(!AllMarked("empty"))return;
                if(account==1){
                    Press("NewRoom");Press("PrivateSpace");Q<TextBox>("SpaceName").Text=ClosedTestRoom;
                    Press("DialogApply");
                }
                spacesStep=16;return;
            }
            if(spacesStep==16){
                if(account==1){
                    if(room?.locked!=true||room.name!=ClosedTestRoom)return;
                    ShareMaskedTestInvite(room);
                }else{
                    if(!AtSpaceStep("invite",1))return;
                    if(account==2)EnterTestInvite();
                }
                spacesStep=17;return;
            }
            if(spacesStep==17||spacesStep==20){
                if(account==9){
                    if(room!=null)throw new InvalidDataException("outsider membership");
                    if(!AtSpaceStep(spacesStep==17?"joinedPrivate":"rejoinedPrivate",2))return;
                    if(!hall.players.Where(x=>x.id==rightAlias||x.id==leftAlias).All(x=>x.status=="busy"))return;
                }else if(room?.locked!=true||room.name!=ClosedTestRoom||room.members.Length!=2)return;
                Note(spacesStep==17?"PRIVATE":"REJOIN");
                MarkProfile(spacesStep==17?"joinedPrivate":"rejoinedPrivate");spacesStep++;return;
            }
            if(spacesStep==18||spacesStep==21){
                if(!AllMarked(spacesStep==18?"joinedPrivate":"rejoinedPrivate"))return;
                if(account==2)Press("LeaveSpace");
                spacesStep++;return;
            }
            if(spacesStep==19||spacesStep==22){
                if(account==1){
                    if(room?.members.Length!=1)return;
                    if(spacesStep==19)MarkProfile("guestLeft");
                    else{testInvitation.Dispose();testInvitation=null;Press("LeaveSpace");}
                }else if(account==2){
                    if(room!=null)return;
                    if(spacesStep==19){if(!AtSpaceStep("guestLeft",1))return;EnterTestInvite();}
                }
                spacesStep++;return;
            }
            if(spacesStep==23){
                if(room!=null)return;
                MarkProfile("out");spacesStep=24;return;
            }
            if(AllMarked("out")){Note("DONE");Environment.ExitCode=0;Close();}
        }catch(Exception e){
            testInvitation?.Dispose();testInvitation=null;
            Note("ERROR spaces step="+spacesStep+" "+e.GetType().Name+
                 (e is InvalidDataException?" "+e.Message:""));
            Environment.ExitCode=1;Close();
        }
    }
}
}

