using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Next {
internal sealed partial class Shell {
    readonly bool ProfileTest;
    int cardStep,openRevision;
    static readonly int[] TestSeats={1,2,9};

    // Test only. The runner uses a private desktop and per-run preferences.
    bool AllMarked(string phase)=>TestSeats.All(n=>File.Exists(Path.Combine(runDir,phase+n)));
    void MarkProfile(string phase)=>File.WriteAllText(Path.Combine(runDir,phase+account),"ok");
    Grid RosterCell(string alias){
        return Q<StackPanel>("Roster").Children.OfType<Border>().Select(b=>b.Child as Grid)
            .First(g=>g.Children.OfType<Button>().Any(b=>b.Tag as string==alias));
    }
    void InspectPeer(string alias){
        var button=RosterCell(alias).Children.OfType<Button>().Single(b=>b.Tag as string==alias);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(cardAlias!=alias)throw new InvalidOperationException("inspect");
    }
    void InspectHistory(string alias){
        ClosePlayerCard();Press("Replays");
        var item=HistoryPlayer.Items.OfType<ComboBoxItem>().Single(x=>x.Tag as string==alias);
        HistoryPlayer.SelectedItem=item;
        if(!B("MatchHistory").IsEnabled)throw new InvalidDataException("replay history disabled");
        if(Preview){
            ui.UpdateLayout();
            if(!HistoryPlayer.IsVisible||HistoryPlayer.Style==null)throw new InvalidDataException("replay roster hidden");
            Capture("replays-roster-0946");
        }
        Press("MatchHistory");
        if(cardAlias!=alias||card?.IsHistory!=true)throw new InvalidDataException("replay history");
    }
    bool FaceShown(PresenceRow row,int index) {
        if(row==null||row.avatar!=index)return false;
        var portrait=index<0?Portrait(null):portraits[index];
        if(portrait==null)return false;
        var cell=RosterCell(row.id);
        var face=(Image)cell.Children.OfType<Border>().First().Child;
        return ReferenceEquals(face.Source,portrait)&&ReferenceEquals(Portrait(row.name),portrait);
    }
    static long CompletedBattles(PresenceRow row)=>(long)row.wins+row.losses+row.lobbyWins+row.lobbyLosses+row.legacyCount;
    void CheckCardValues(PresenceRow peer){
        var stats=card.Stats;
        if(!ReferenceEquals(card.Head.Source,Portrait(peer.name))||card.Name.Text!=peer.name||
            stats.Elo.Text!=peer.elo.ToString(CardRussian)||stats.Rank.Text!=(peer.rank>0?"№ "+peer.rank:"—")||
            stats.Wins.Text!=peer.wins.ToString(CardRussian)||stats.Losses.Text!=peer.losses.ToString(CardRussian)||
            stats.LobbyWins.Text!=peer.lobbyWins.ToString(CardRussian)||stats.LobbyLosses.Text!=peer.lobbyLosses.ToString(CardRussian))
            throw new InvalidDataException("wrong profile values");
        long total=CompletedBattles(peer);
        if(peer.elo<1||CardCount!=Math.Min(10,total)||CardOffset!=0||CardHasMore!=(total>10))throw new InvalidDataException("totals");
    }
    static void CheckBundledPortraits(){
        // Never allow an artist's local files to hide missing release resources.
        var resources=typeof(Shell).Assembly.GetManifestResourceNames();
        if(Fighters.Length!=20||Faces.Length!=20||
           resources.Count(n=>n.StartsWith("portraits.",StringComparison.Ordinal))!=20)
            throw new InvalidDataException("Embedded portrait count");
        for(int i=0;i<Fighters.Length;i++){
            var image=BundledPortrait(i);
            if(image==null||!image.IsFrozen||image.PixelWidth!=228||image.PixelHeight!=228||
               image.Format!=System.Windows.Media.PixelFormats.Pbgra32)
                throw new InvalidDataException("Embedded portrait "+Fighters[i]);
            var pixels=new byte[image.PixelWidth*image.PixelHeight*4];
            image.CopyPixels(pixels,image.PixelWidth*4,0);
            bool empty=false,solid=false;
            for(int offset=3;offset<pixels.Length;offset+=4){
                empty|=pixels[offset]==0;solid|=pixels[offset]==255;
            }
            if(!empty||!solid)throw new InvalidDataException("Portrait alpha "+Fighters[i]);
        }
    }
    // Counts are synthetic only in the isolated preview. Never create matches or touch a live account.
    void CheckLiveCard(){
        if(!Preview||wire!=null)throw new InvalidOperationException("offline live-card fixtures only");
        var saved=hall;
        var left=new PresenceRow{id="left",name="Player_1",status="playing",avatar=11,elo=1562,country="BR"};
        var right=new PresenceRow{id="right",name="Player_2",status="playing",avatar=3,elo=1511,country="JP"};
        var spectator=new PresenceRow{id="viewer",name="Player_3",status="online",elo=1500};
        var game=new LiveMatch{id=new string('a',32),left="left",right="right",table=1,space="",matched=true};
        hall=new LobbyState{self=spectator.id,players=new[]{left,right,spectator},tables=Array.Empty<ArcadeTable>(),
            directWatch=true,contacts=new[]{new ContactRow{id="one",alias=right.id,relation="none"}}};
        try{
            void Check(bool visible,bool enabled){
                RefreshPlayerCard();ui.UpdateLayout();
                if(card==null||card.LivePanel.IsVisible!=visible||card.LiveWatch.IsEnabled!=enabled||
                    card.Panel.Height!=(visible?370:274))throw new InvalidDataException("Profile match availability");
                if(!visible){
                    if(card.Match!=null||card.LiveRight.Text!=""||card.LiveScore.Text!="")throw new InvalidDataException("Stale profile");
                    return;
                }
                if(card.LiveLeft.Text!=left.name||card.LiveRight.Text!=right.name||
                   card.LiveScore.Text!=game.leftWins+" : "+game.rightWins||
                   card.LiveWatch.ActualWidth<180||card.LivePanel.ActualHeight<80)
                    throw new InvalidDataException("Incorrect sides, score or layout");
            }
            DrawPlayers();OpenPlayerCard(right.id);Check(false,false);
            hall.liveMatches=new[]{game};Check(true,false);
            game.live=true;Check(true,true);
            game.leftWins=1;Check(true,true);
            if(!card.LiveMode.Text.Contains("FT2")||CanChallenge(left.id)||CanChallenge(right.id))
                throw new InvalidDataException("Ranked profile");
            Capture("profile-ranked-0948");
            OpenPlayerCard(left.id);Check(true,true);
            game.rightWins=1;Check(true,true);
            game.leftWins=2;game.finished=true;game.live=false;Check(true,false);
            if(!Equals(card.LiveWatch.Content,Lang.Get("Матч завершён.")))throw new InvalidDataException("Finished FT2");
            game.leftWins=1;game.finished=false;game.live=true;Check(true,true);
            hall.searching=true;Check(true,false);hall.searching=false;
            changingView=true;
            try{
                LayoutUpdate();Check(true,false);
                if(B("StartTraining").IsEnabled||B("Offline").IsEnabled||CanQueue)
                    throw new InvalidDataException("A local session could interrupt a pending watch");
            }finally{changingView=false;LayoutUpdate();}
            game.watchers=8;Check(true,false);game.watchers=3;
            game.space="open";game.matched=false;Check(false,false);
            var lobby=new Space{id="open",name=new string('W',32),members=new[]{left.id,right.id}};
            hall.spaces=new[]{lobby};Check(true,true);
            if(!Equals(card.LiveWatch.Content,Lang.Get("Войти и смотреть")))throw new InvalidDataException("Open room");
            left.name=new string('W',20);right.name=new string('Ж',20);
            Check(true,true);Capture("profile-width-0948");
            lobby.locked=true;hall.spaces=Array.Empty<Space>();left.status=right.status="busy";Check(false,false);
            hall.space=lobby;left.status=right.status="playing";Check(true,true);
            if(!Equals(card.LiveWatch.Content,Lang.Get("Смотреть бой")))throw new InvalidDataException("Private member");
            hall.liveMatches=Array.Empty<LiveMatch>();Check(false,false);
            left.status="online";Check(false,false);
        }finally{
            ClosePlayerCard();hall=saved;rosterStamp="";DrawPlayers();
        }
    }

    void CheckLocalProfile(){
        if(!Preview||wire!=null||Testing)throw new InvalidOperationException("profile fixture requires offline preview");
        CheckBundledPortraits();
        var oldHall=hall;bool oldConnection=connected;
        int oldAccount=account;string oldName=nickname;string oldLabel=T("MyName").Text;
        account=1;nickname="Player_1";T("MyName").Text=nickname;
        var wins=new int[Fighters.Length];
        wins[0]=99;wins[1]=100;wins[2]=142;wins[3]=37;wins[11]=68;
        hall=new LobbyState{self="sample",avatarWins=wins,meStats=new Standing{name=nickname,me=true,elo=1500,wins=187,lobbyWins=259}};
        connected=true;
        try{
            hall.viewerOnly=true;
            if(AvatarUnlocked(1))throw new InvalidDataException("viewer avatar");
            hall.viewerOnly=false;hall.avatarWins=new[]{100};
            if(AvatarUnlocked(0))throw new InvalidDataException("partial avatar stats");
            hall.avatarWins=wins;
            LoadProfile();OpenProfile();
            if(countryChoice.Items.Count!=251||countryChoice.SelectedIndex!=0||Countries.Names.Count!=250)
                throw new InvalidDataException("country list");
            countryChoice.SelectedValue="BR";
            if(profileFace!=-1||draftFace!=-1||AvatarUnlocked(0)||AvatarUnlocked(-1)||AvatarUnlocked(wins.Length)||
               profileChoices[0].Select.IsEnabled||!profileChoices[1].Select.IsEnabled||!profileChoices[2].Select.IsEnabled||
               !profileChoices[0].Select.ToolTip.ToString().Contains("99 / 100"))throw new InvalidDataException("avatar thresholds");
            void ClickFace(int i)=>profileChoices[i].Select.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ClickFace(0);
            if(draftFace!=-1||!ReferenceEquals(profilePortrait.Source,Portrait(null)))throw new InvalidDataException("locked selection");
            draftFace=0;SaveLocalProfile();
            if(draftFace!=-1||profileShade==null||File.Exists(ProfilePrefsPath))throw new InvalidDataException("locked save");
            CloseProfile();OpenProfile();
            if(countryChoice.SelectedIndex!=0)throw new InvalidDataException("country cancel");
            countryChoice.SelectedValue="JP";Capture("profile-locked-0919");
            wins[0]++;RefreshProfileAvatars();
            if(!profileChoices[0].Select.IsEnabled||draftFace!=-1||profileFace!=-1||File.Exists(ProfilePrefsPath))
                throw new InvalidDataException("unexpected avatar grant");
            ClickFace(0);TestAutoPreference();Capture("profile-unlocks-0919");
            SaveLocalProfile();
            if(profileShade!=null||profileFace!=0||!ReferenceEquals(LocalPortrait(nickname),portraits[0]))
                throw new InvalidDataException("100 wins");
            account=2;LoadProfile();
            if(profileAuto||profileFace!=-1||profileCountry!="")throw new InvalidDataException("mixed profiles");
            account=1;LoadProfile();OpenProfile();
            if(!profileAuto||draftFace!=0||profileCountry!="JP"||!Equals(countryChoice.SelectedValue,"JP")||!ReferenceEquals(profilePortrait.Source,portraits[0]))throw new InvalidDataException("profile not restored");
            ClickFace(2);
            if(draftFace!=2)throw new InvalidDataException("over threshold");
            CloseProfile();LoadProfile();OpenProfile();
            if(draftFace!=0)throw new InvalidDataException("cancel changed avatar");
            ClickFace(2);SaveLocalProfile();LoadProfile();
            if(profileFace!=2||!ReferenceEquals(LocalPortrait(nickname),portraits[2]))throw new InvalidDataException("142 wins");
            wins[2]=99;LoadProfile();OpenProfile();
            if(LocalPortrait(nickname)!=null||draftFace!=-1||!ReferenceEquals(Q<Image>("Thumb").Source,Portrait(null))||
               !ReferenceEquals(profilePortrait.Source,Portrait(null)))throw new InvalidDataException("locked preference visible");
            CloseProfile();wins[2]=142;
            connected=false;LoadProfile();
            if(LocalPortrait(nickname)!=null||AvatarUnlocked(2))throw new InvalidDataException("offline avatar");
            connected=true;RefreshProfileAvatars();OpenProfile();
            if(draftFace!=2)throw new InvalidDataException("avatar lost on reconnect");
            countryChoice.SelectedIndex=0;
            profileReset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));SaveLocalProfile();LoadProfile();
            if(profileCountry!="")throw new InvalidDataException("country reset");
            File.WriteAllLines(ProfilePrefsPath,new[]{"-1","1"});
            LoadProfile();
            if(profileCountry!="")throw new InvalidDataException("legacy country");
            if(profileFace!=-1||LocalPortrait(nickname)!=null||!profileAuto)throw new InvalidDataException("avatar reset");
            CheckProfileStats();
        }finally{
            CloseProfile();account=1;
            if(File.Exists(ProfilePrefsPath))File.Delete(ProfilePrefsPath);
            if(Directory.Exists(profileSample))Directory.Delete(profileSample);
            account=oldAccount;nickname=oldName;T("MyName").Text=oldLabel;profileAuto=false;profileFace=-1;
            hall=oldHall;connected=oldConnection;RefreshProfileAvatars();
        }
    }

    // Offline preview only. Exercise both profile views, all history labels, archive rows and a full page.
    void TestAutoPreference(){
        // Regression fixture for profiles that had auto-rematch enabled.
        // The reserved preference bit must still round-trip for older builds.
        profileAuto=true;
    }
    void CheckProfileStats(){
        if(!Preview||wire!=null)throw new InvalidOperationException("profile fixture requires offline preview");
        var oldHall=hall;bool oldConnection=connected;
        var row=new PresenceRow{id="sample",name=nickname,avatar=profileFace,rank=3,elo=1531,wins=4,losses=2,
            lobbyWins=1,lobbyLosses=2,legacyCount=1};
        hall=new LobbyState{self=row.id,fighterPairs=true,players=new[]{row},avatarWins=new int[Fighters.Length],meStats=new Standing{name=row.name,me=true,rank=row.rank,
            elo=row.elo,wins=row.wins,losses=row.losses,lobbyWins=row.lobbyWins,lobbyLosses=row.lobbyLosses}};
        connected=true;hall.avatarWins[0]=row.wins+row.lobbyWins;
        try{
            OpenProfile();Capture("profile-stats-0919");CloseProfile();
            OpenPlayerCard(row.id);
            if(!CardLoaded||card.IsHistory||card.History!=null||card.Loading||CardCount!=0)
                throw new InvalidDataException("history leaked into card");
            Capture("player-card-0946");
            InspectHistory(row.id);
            long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            int?[] changes={16,null,-17,null,15,16,-15,null,16,null};
            var history=changes.Select((value,i)=>new BattleEntry{
                opponent="Игрок_"+(i+2),played=now-(i+1)*645,round=1,
                won=value.HasValue?value>0:i==3||i==9,delta=value,
                mode=value.HasValue?"ranked":i==9?"legacy":"lobby",replay=i%3==0?"":"sample"
            }).ToArray();
            history[4].beforeElo=1485;history[4].afterElo=1500;
            PlayerCardReply(row.id,0,new PlayerPage{id=row.id,history=history,rankedExits=3,frequentExits=true,
                fighterRows=new[]{new FighterRow{mode="ranked",fighter=0,wins=2,losses=1,vsWins=1,vsLosses=2},
                    new FighterRow{mode="lobby",fighter=0,wins=1,vsWins=1},
                    new FighterRow{mode="ranked",fighter=11,wins=1,losses=2,vsWins=2,vsLosses=1},
                    new FighterRow{mode="lobby",fighter=11,losses=1,vsLosses=1}}},"");
            CheckCardValues(row);
            if(card.Watch!=null)throw new InvalidDataException("self transfer");
            Capture("player-stats-0919");
            if(card.Stats.Rate.Text!="66,7%"||card.Stats.LobbyRate.Text!="33,3%"||card.Scroll.ScrollableHeight>1)
                throw new InvalidDataException("profile layout");
            string Cell(int i,int column)=>((TextBlock)((Grid)((Border)card.Rows.Children[i]).Child).Children[column]).Text;
            if(Cell(0,2)!="Рейтинг"||Cell(0,5)!="+16"||Cell(1,2)!="Лобби"||Cell(1,5)!="—"||Cell(2,5)!="-17"||
                Cell(9,2)!="Архив"||Cell(9,5)!="—")throw new InvalidDataException("profile history");
            if(Cell(4,5)!="1500  +15")throw new InvalidDataException("rating history");
            SwitchCard(card,true);
            if(card.Characters||card.FightersButton.Visibility!=Visibility.Collapsed||card.FightersButton.Parent!=null||
               card.Breakdown.Visibility!=Visibility.Collapsed||card.History.Visibility!=Visibility.Visible||
               !card.ExitInfo.Text.Contains("3")||CardCount!=10)
                throw new InvalidDataException("hidden character breakdown or missing history");
            int revision=cardRevision;
            row.lobbyWins++;RefreshPlayerCard();
            if(cardRevision==revision||card.Stats.LobbyWins.Text!="2"||card.Stats.Elo.Text!="1531")
                throw new InvalidDataException("lobby result refresh");
            ClosePlayerCard();Press("MainChat");OpenPlayerCard(row.id);
            row.elo=12500;RefreshPlayerCard();ui.UpdateLayout();
            if(card.Stats.Elo.Text!="12500"||(card.Badge.Child as Border)?.Tag as string!="tier:S")
                throw new InvalidDataException("high rating card");
            Capture("profile-s-0919");
            row.wins=row.losses=row.rank=0;row.elo=1500;RefreshPlayerCard();
            if(card.Stats.Rate.Text!="—"||card.Stats.Rank.Text!="—"||card.Stats.LobbyRate.Text!="50%")
                throw new InvalidDataException("unranked profile");
        }finally{
            CloseProfile();ClosePlayerCard();hall=oldHall;connected=oldConnection;
        }
    }
    void CheckPlayerProfiles(){
        try{
            if(age.Elapsed.TotalSeconds>55)throw new TimeoutException();
            if(cardStep==8){
                if(!File.Exists(Path.Combine(runDir,"end")))return;
                Note("DONE");Environment.ExitCode=0;Close();return;
            }
            if(!connected||hall==null||pending!=0)return;
            if(cardStep==0&&ticks%10==0)Note("PRESENCE players="+hall.players.Length+" faces="+string.Join(",",hall.players.Select(p=>p.avatar))+" templates="+portraits.Count);
            if(!hall.testBoard||offer!=null||current!=null)throw new InvalidOperationException("unexpected session");
            if(hall.players.Length!=3||TestSeats.Any(n=>!hall.players.Any(p=>p.name==TestPlayer(n))))return;
            var one=hall.players.Single(p=>p.name==TestPlayer(1));
            var two=hall.players.Single(p=>p.name==TestPlayer(2));
            var spectator=hall.players.Single(p=>p.name==TestPlayer(9));
            var peer=account==1?two:one;
            if(cardStep==0){
                if(!FaceShown(one,-1)||!FaceShown(two,-1)||!FaceShown(spectator,-1))return;
                if(hall.avatarWins?.Length!=Fighters.Length||hall.avatarWins.Any(n=>n<0||account==9&&n!=0))
                    throw new InvalidDataException("avatar counts");
                Directory.CreateDirectory(PreviewDir);
                CheckOnlineTiers();
                Note("ALL_AVATARS initial=-1,-1,-1");
                InspectPeer(spectator.id);cardStep=1;return;
            }
            if(cardStep==1){
                if(!CardLoaded)return;
                if(CardCount!=0||spectator.elo!=0)throw new InvalidDataException("spectator");
                if(account==2)Capture("viewer-card-0919");
                ClosePlayerCard();Note("SPECTATOR_EMPTY");InspectPeer(peer.id);cardStep=2;return;
            }
            if(cardStep==2){
                if(!CardLoaded)return;
                if(!card.IsHistory){
                    if(CardCount!=0||card.Loading||card.History!=null)throw new InvalidDataException("compact profile");
                    InspectHistory(peer.id);return;
                }
                CheckCardValues(peer);
                Note("CARD rank="+peer.rank+" wins="+peer.wins+" losses="+peer.losses+" elo="+peer.elo+
                    " lobbyWins="+peer.lobbyWins+" lobbyLosses="+peer.lobbyLosses+" legacy="+peer.legacyCount+" rows="+CardCount+" more="+CardHasMore);
                if(CardHasMore){
                    if(!TurnPlayerPage(1))throw new InvalidOperationException("next");
                    cardStep=3;return;
                }
                cardStep=4;
            }
            if(cardStep==3){
                if(!CardLoaded||CardOffset!=10)return;
                if(CardCount!=Math.Min(10,CompletedBattles(peer)-10))throw new InvalidDataException("page");
                Note("PAGE_2 rows="+CardCount);
                if(account==2)Capture("page2-0919");
                if(CardHasMore){
                    if(!TurnPlayerPage(1))throw new InvalidOperationException("last");
                    cardStep=31;return;
                }
                if(!TurnPlayerPage(-1))throw new InvalidOperationException("back");
                cardStep=4;return;
            }
            if(cardStep==31){
                if(!CardLoaded||CardOffset!=20)return;
                if(CardCount!=Math.Min(10,CompletedBattles(peer)-20))throw new InvalidDataException("third page");
                Note("PAGE_3 rows="+CardCount+" more="+CardHasMore);
                if(account==2)Capture("page3-0919");
                if(!TurnPlayerPage(-1))throw new InvalidOperationException("back 2");
                cardStep=32;return;
            }
            if(cardStep==32){
                if(!CardLoaded||CardOffset!=10)return;
                if(!TurnPlayerPage(-1))throw new InvalidOperationException("back 1");
                cardStep=4;return;
            }
            if(cardStep==4){
                if(!CardLoaded||CardOffset!=0)return;
                ClosePlayerCard();Press("MainChat");InspectPeer(peer.id);
                openRevision=cardRevision;
                if(account==2)Capture("before-0919");
                MarkProfile("seen");cardStep=5;return;
            }
            if(cardStep==5){
                if(!AllMarked("seen"))return;
                if(account==1){
                    ClosePlayerCard();Press("Profile");
                    for(int i=0;i<profileChoices.Length;i++){
                        if(AvatarUnlocked(i))continue;
                        var button=profileChoices[i].Select;
                        if(button.IsEnabled)throw new InvalidDataException("locked button");
                        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        if(draftFace!=-1)throw new InvalidDataException("locked button accepted");
                    }
                    countryChoice.SelectedValue="JP";TestAutoPreference();Capture("editor-0919");
                    profileSave.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    if(profileFace!=-1||profileShade!=null)throw new InvalidDataException("save");
                    MarkProfile("saved");
                }
                cardStep=6;return;
            }
            if(cardStep==6){
                if(!File.Exists(Path.Combine(runDir,"saved1"))||!FaceShown(one,-1)||one.country!="JP")return;
                if(account!=1&&(cardRevision!=openRevision||cardAlias!=one.id||!CardLoaded||!(card.Flag.Content is Image)||!ReferenceEquals(card.Head.Source,Portrait(null))))throw new InvalidOperationException("stale");
                if(account==1){
                    LoadProfile();if(profileFace!=-1||!profileAuto||profileCountry!="JP")throw new InvalidDataException("local");
                    Note("LOCAL_RELOAD");
                }else{
                    if(account==2)Capture("player-card-0919");
                    Note("NEUTRAL_IN_OPEN_CARD");
                    ClosePlayerCard();
                }
                var result=hall.ranking.FirstOrDefault(r=>r.name==one.name);
                if(result!=null){
                    if(result.country!="JP")throw new InvalidDataException("ranking country");
                    Press("Ratings");ui.UpdateLayout();
                    BoardRows.SelectedIndex=Array.FindIndex(standings,r=>r.name==one.name);
                    if(!(Q<Border>("RankCountry").Child is Image flag)||flag.Source!=Countries.Load("JP"))
                        throw new InvalidDataException("ranking detail");
                    if(account==2)Capture("ranking-country-0919");
                    Note("RANK_FLAG_OK");Press("MainChat");
                }
                Note("COUNTRY_OK");Note("AVATAR_POLICY_OK");MarkProfile("changed");cardStep=7;return;
            }
            if(cardStep==7&&AllMarked("changed")){
                if(account==2)Capture("roster-updated-0919");
                if(offer!=null||myTable!=null)throw new InvalidOperationException("accidental challenge");
                MarkProfile("ok");cardStep=8;
            }
        }catch(Exception e){
            Note("ERROR step="+cardStep+" "+e.GetType().Name);Environment.ExitCode=1;Close();
        }
    }
}
}
