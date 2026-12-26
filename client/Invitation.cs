using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Next {
internal sealed partial class Shell {
    // One decision per duel, never per lobby poll, room code or rematch.
    readonly MediaPlayer invitationSound=new MediaPlayer();
    string invitationId;
    bool requestedSearch,autoInvitation,invitationAccepted,invitationDeclined,directAnswerPending;
    long invitationEnd,invitationAutoAt,nextDecline;
    int invitationCount;
    bool InvitationOpen=>Q<Grid>("Invitation").Visibility==Visibility.Visible;
    TextBlock invitationQuality;
    void ShowLinkQuality(MatchOffer duel){
        var peer=hall?.players?.FirstOrDefault(p=>p.id==duel.peer);
        var reading=duel.matched?duel.quality:peer?.quality;
        if(!duel.matched&&peer!=null&&peer.lobbyMs.HasValue){
            T("InvitationPing").Text=PingText(peer);
        }
        invitationQuality.Visibility=Visibility.Visible;
        if(reading?.Valid==true){
            invitationQuality.Text=reading.Describe(false);
            invitationQuality.ToolTip=reading.Describe(true);
            invitationQuality.Foreground=BrushOf(reading.Grade==3?"#7EE787":reading.Grade==2?"#EAC54F":"#FF8981");
        }else{
            invitationQuality.ToolTip=null;
            invitationQuality.Foreground=BrushOf(Primer.Muted);
            invitationQuality.Text=Lang.Code=="ru"?"Нет данных о джиттере и потерях":"Jitter and loss unavailable";
        }
    }
    void InitInvitation(){
        invitationQuality=new TextBlock{FontSize=14,Margin=new Thickness(0,11,0,0),TextWrapping=TextWrapping.Wrap};
        System.Windows.Automation.AutomationProperties.SetAutomationId(invitationQuality,"InvitationQuality");
        var area=(StackPanel)((Grid)((StackPanel)T("InvitationLink").Parent).Parent).Parent;
        area.Children.Add(invitationQuality);
        On("InvitationYes",()=>AnswerInvitation(true));
        On("InvitationNo",()=>AnswerInvitation(false));
        invitationSound.MediaFailed+=(s,e)=>{
            if(Testing)Note("CUE failed");
            if(Normal)System.Media.SystemSounds.Exclamation.Play();
        };
        invitationSound.MediaOpened+=(s,e)=>{
            if(Testing)Note("CUE opened "+invitationSound.NaturalDuration);
        };
        invitationSound.MediaEnded+=(s,e)=>invitationSound.Close();
    }
    // MediaPlayer needs a file URI. Publish a complete, verified file even if
    // two profiles open their first invitation at the same time.
    string BundledInvitationCue(){
        var parent=Preview?PreviewDir:Testing?lab:Path.Combine(Session.Local,"client");
        var dir=Path.Combine(parent,"sounds");
        Directory.CreateDirectory(dir);
        var target=Path.Combine(dir,"rival-8e23472705e8d1bb.mp3");
        byte[] clip;
        using(var input=typeof(Shell).Assembly.GetManifestResourceStream("media.rival.mp3"))
        using(var buffer=new MemoryStream()){
            if(input==null)throw new InvalidDataException("Missing invitation cue");
            input.CopyTo(buffer);clip=buffer.ToArray();
        }
        bool Ready(){
            var f=new FileInfo(target);
            return f.Exists&&f.Length==clip.Length&&(f.Attributes&FileAttributes.ReparsePoint)==0&&
                File.ReadAllBytes(target).SequenceEqual(clip);
        }
        if(!Ready()){
            string tmp=target+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                File.WriteAllBytes(tmp,clip);
                if(File.Exists(target))File.Replace(tmp,target,null);
                else File.Move(tmp,target);
            }catch(IOException){if(!Ready())throw;}
            finally{try{File.Delete(tmp);}catch(IOException){}catch(UnauthorizedAccessException){}}
        }
        return target;
    }
    string InvitationCue(){
        string wav=Path.Combine(Root,"sounds","rival.wav");
        if(File.Exists(wav))return wav;
        var mp3=new FileInfo(Path.Combine(Root,"sounds","rival.mp3"));
        if(mp3.Exists){
            // Preserve custom sounds, but upgrade the exact 0.9.43 personal cue in place logically.
            if(mp3.Length!=186368)return mp3.FullName;
            using(var h=System.Security.Cryptography.SHA256.Create())
            using(var f=mp3.OpenRead())
                if(BitConverter.ToString(h.ComputeHash(f)).Replace("-","")!="697C412664C92CCA57E3C747C27ACA78DD2F293B08058904CA1337213C45B84F")
                    return mp3.FullName;
        }
        return BundledInvitationCue();
    }
    void RingInvitation(){
        if(Preview)return;
        try{
            string file=InvitationCue();
            invitationSound.Close();
            invitationSound.Volume=Testing?0:.45;
            invitationSound.Open(new Uri(file,UriKind.Absolute));
            invitationSound.Play();
        }catch(Exception e)when(e is IOException||e is InvalidOperationException||e is ArgumentException||e is UnauthorizedAccessException){
            if(Normal)System.Media.SystemSounds.Exclamation.Play();
        }
    }
    void HideInvitation(){
        See("Invitation",false);
        invitationId=null;
        invitationAccepted=invitationDeclined=directAnswerPending=autoInvitation=false;
    }
    bool UpdateInvitation(){
        var d=offer;
        if(d==null||d.id!=invitationId){
            if(InvitationOpen){
                if(d==null&&!invitationDeclined&&!closing)
                    Info(Lang.Get("Соперник отказался или вышел"));
                HideInvitation();
            }
        }
        if(d==null)return true;
        if(d.id==invitationId&&invitationDeclined)return false;
        if(d.joined||current?.Running==true||(!d.matched&&d.phase!="incoming")){
            if(InvitationOpen)HideInvitation();
            return true;
        }
        if(d.id!=invitationId){
            invitationId=d.id;
            invitationEnd=age.ElapsedMilliseconds+1000L*Math.Max(0,d.seconds);
            autoInvitation=d.matched&&requestedSearch&&HudOptions.AutoAccept(lab,account);
            requestedSearch=false;
            invitationAutoAt=age.ElapsedMilliseconds+900;
            CloseSpaceForm();CloseEmotes();CloseSocial();ClosePlayerCard();CloseProfile();See("EditBox",false);
            CancelEmulatorBinding();
            if(!d.matched)Title=Lang.Get("Вызов от ")+d.name+"   /   SF3 Next";
            T("InvitationTitle").Text=Lang.Get(d.matched?"Найден матч":"Вызов на бой");
            T("InvitationName").Text=d.name;
            Q<Border>("InvitationPortrait").Child=RoundHead(d.name,56);
            var meta=Q<StackPanel>("InvitationMeta");
            meta.Children.Clear();
            var peer=hall.players.FirstOrDefault(p=>p.id==d.peer);
            if(peer!=null){
                int? elo=PlayerElo(peer);
                if(elo.HasValue){
                    meta.Children.Add(NameTier(elo.Value,21));
                    meta.Children.Add(new TextBlock{Text=elo+" Elo",VerticalAlignment=VerticalAlignment.Center,Foreground=BrushOf("#B2BDCD"),FontSize=14});
                }
                AddFlag(meta,peer.country);
            }
            int ms=d.matched?d.ping:peer?.lobbyMs??0;
            T("InvitationPing").Text=ms>=1&&ms<=2000?ms+Lang.Get(" мс"):"—";
            T("InvitationPing").Foreground=BrushOf(ms<1||ms>2000?"#B2BDCD":ms<=80?"#6DD98D":ms<=140?"#F3CB62":"#FF9288");
            T("InvitationLink").Text=peer?.link=="wifi"||peer?.link=="cable"?LinkName(peer):Lang.Get("Неизвестно");
            See("Invitation",true);
            Q<Grid>("Invitation").Focus();
            invitationCount++;
            if(Testing)Note("INVITE "+invitationCount+" "+d.phase+" ranked="+d.matched+" auto="+autoInvitation+" ping="+ms+" link="+(peer?.link??"unknown"));
            RingInvitation();
        }
        ShowLinkQuality(d);
        ShowDelayForecast(d);
        // The master owns the absolute startup deadline. A later poll must not renew it.
        invitationEnd=Math.Min(invitationEnd,age.ElapsedMilliseconds+1000L*Math.Max(0,d.seconds));
        TickInvitation();
        // Host publishes the reserved room only after consent. Guest cannot connect
        // before receiving the code AND accepting locally. FBNeo waits for QUIC ready.
        return d.matched&&invitationAccepted&&!invitationDeclined&&connected;
    }
    void AnswerInvitation(bool accept){
        if(!InvitationOpen||offer==null||offer.id!=invitationId||offer.joined||invitationDeclined||directAnswerPending)return;
        if(accept){
            if(invitationAccepted||!connected||age.ElapsedMilliseconds>=invitationEnd)return;
            if(offer.matched){invitationAccepted=true;nextPoll=0;}
            else{directAnswerPending=true;Post("accept","",invitationId);}
        }else{
            invitationDeclined=true;
            nextDecline=0;
            if(FromHall&&current!=null)current.Stop(Lang.Get("Матч завершён."));
        }
        if(Testing)Note("DECISION "+(accept?"accept":"decline")+" "+offer.phase+" auto="+autoInvitation);
        TickInvitation();
    }
    void TickInvitation(){
        if(!InvitationOpen||offer==null||offer.id!=invitationId)return;
        if(current?.Running==true||offer.joined){HideInvitation();return;}
        long now=age.ElapsedMilliseconds;
        int left=(int)Math.Max(0,(invitationEnd-now+999)/1000);
        if(!invitationDeclined&&!directAnswerPending){
            if(left==0){
                Info(Lang.Get("Время ожидания истекло"));
                AnswerInvitation(false);return;
            }
            if(autoInvitation&&!invitationAccepted&&connected&&now>=invitationAutoAt){
                AnswerInvitation(true);return;
            }
        }
        if(invitationDeclined&&pending==0&&connected&&now>=nextDecline){
            nextDecline=now+1800;
            Post(offer.phase=="incoming"?"decline":"end","",invitationId);
        }
        bool waiting=invitationAccepted||directAnswerPending||invitationDeclined;
        T("InvitationClock").Text=left+Lang.Get(" с");
        B("InvitationYes").IsEnabled=connected&&!waiting;
        See("InvitationYes",!waiting);
        Grid.SetColumnSpan(B("InvitationNo"),waiting?2:1);
        B("InvitationNo").IsEnabled=!directAnswerPending&&!invitationDeclined;
        B("InvitationNo").Content=Lang.Get(waiting?"Отменить":"Отклонить");
        See("InvitationStatus",waiting||!connected);
        T("InvitationStatus").Text=Lang.Get(!connected?"Переподключение…":invitationDeclined?"Завершение…":directAnswerPending?"Подключаем игроков…":"Ждём ответа соперника");
    }
}
}
