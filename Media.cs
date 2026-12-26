using System;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;

namespace Next {
internal sealed partial class Shell {
    // Background audio is opt-in. Never scan external drives or extract sounds from ROMs.
    readonly string config=Path.Combine(Session.Local,"client","player.txt");
    readonly List<string> arts=new List<string>(),songs=new List<string>();
    readonly MediaPlayer player=new MediaPlayer();
    string dir,opened;
    // The playlist can advance without changing the user's start-up track.
    int song,preferredSong;
    bool playing,resume,waitingForMusic;
    double savedVolume=.18;
    static readonly string Images=Path.Combine(Root,@"art-library\Capcom-Direct");
    readonly Dictionary<int,BitmapSource> portraits=new Dictionary<int,BitmapSource>();
    static readonly string[] Fighters={"Ryu","Makoto","Q","Chun-Li","Akuma","Alex","Dudley","Elena","Gill","Hugo","Ibuki","Ken","Necro","Oro","Remy","Sean","Twelve","Urien","Yang","Yun"};
    readonly BitmapSource neutralPortrait=DefaultPortrait();
    static BitmapSource DefaultPortrait(){
        var tile=new DrawingVisual();
        using(var dc=tile.RenderOpen()){
            dc.DrawRoundedRectangle(BrushOf("#213244"),null,new System.Windows.Rect(0,0,80,80),12,12);
            var ink=BrushOf("#9BBFE1");
            dc.DrawEllipse(ink,null,new System.Windows.Point(40,28),13,13);
            dc.DrawGeometry(ink,null,Geometry.Parse("M 15,64 C 15,39 65,39 65,64 Q 40,68 15,64 Z"));
        }
        var image=new RenderTargetBitmap(80,80,96,96,PixelFormats.Pbgra32);
        image.Render(tile);image.Freeze();return image;
    }
    BitmapSource ServerPortrait(int index){
        return connected&&hall?.avatarWins?.Length==Fighters.Length&&index>=0&&portraits.TryGetValue(index,out var image)?image:neutralPortrait;
    }
    BitmapSource Portrait(string name){
        if(string.IsNullOrEmpty(name))return neutralPortrait;
        if(name==nickname)return LocalPortrait(name)??neutralPortrait;
        var peer=connected?hall?.players?.FirstOrDefault(p=>p.name==name):null;
        return ServerPortrait(peer?.avatar??-1);
    }
    void LoadArt() {
        // The local portrait set takes precedence. Keep the verified art
        // for the chat banners and fallback portraits.
        for(int i=0;i<Fighters.Length;i++){
            // Exercise the portable fallback on a clean preview even on a developer PC
            // that has a personal art library under LocalAppData.
            var portrait=Preview && !Directory.Exists(Path.Combine(Root,@"art-library\User\Portraits"))
                ? null : CustomPortrait(i);
            if(portrait!=null)portraits[i]=portrait;
        }
        var catalog=Path.Combine(Images,"manifest.csv");
        if(File.Exists(catalog))try {
            var known=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            foreach(string line in File.ReadAllLines(catalog).Skip(1)){
                var cells=line.Split(';');
                if(cells.Length<6)continue;
                string file=cells[0].Trim('"').Replace('/','\\');
                if(file.Contains("..")||Path.IsPathRooted(file))continue;
                string full=Path.Combine(Images,file);
                if(!File.Exists(full))continue;
                using(var hash=System.Security.Cryptography.SHA256.Create())
                using(var stream=File.OpenRead(full)) {
                    string value=BitConverter.ToString(hash.ComputeHash(stream)).Replace("-","");
                    if(string.Equals(cells[3].Trim('"'),value,StringComparison.OrdinalIgnoreCase))known[file]=full;
                }
            }
            arts.AddRange(known.Values);
            for(int i=0;i<Fighters.Length;i++){
                string name=@"Avatars\"+(i+1).ToString("00")+".png";
                if(known.TryGetValue(name,out var full)){
                    if(!portraits.ContainsKey(i))portraits[i]=LoadImage(full,76);
                }
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
        // Preserve local overrides, then fill missing portraits from the EXE.
        for(int i=0;i<Fighters.Length;i++)
            if(!portraits.TryGetValue(i,out var face)||face==null)
                portraits[i]=BundledPortrait(i)??FighterInitials(i);
        Q<Image>("Thumb").Source=neutralPortrait;
    }
    static BitmapSource FighterInitials(int index){
        var colors=new[]{"#285484","#753E50","#3E5374","#315B65","#774831","#55457A"};
        string fighter=Fighters[index];
        string label=fighter.Substring(0,Math.Min(2,fighter.Length)).ToUpperInvariant();
        var glyph=new FormattedText(label,CultureInfo.InvariantCulture,System.Windows.FlowDirection.LeftToRight,
            new Typeface(ArcadeRankFont(),System.Windows.FontStyles.Normal,System.Windows.FontWeights.Normal,
                         System.Windows.FontStretches.Normal),53,Brushes.White,1);
        var tile=new DrawingVisual();
        using(var dc=tile.RenderOpen()){
            dc.DrawRoundedRectangle(BrushOf(colors[index%colors.Length]),null,new System.Windows.Rect(0,0,80,80),10,10);
            dc.DrawText(glyph,new System.Windows.Point((80-glyph.Width)/2,(80-glyph.Height)/2));
        }
        var image=new RenderTargetBitmap(80,80,96,96,PixelFormats.Pbgra32);
        image.Render(tile);image.Freeze();return image;
    }
    static BitmapImage LoadImage(string file,int limit) {
        try {
            var bitmap=new BitmapImage();
            bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;
            bitmap.UriSource=new Uri(file);if(limit>0)bitmap.DecodePixelWidth=limit;
            bitmap.EndInit(); bitmap.Freeze(); return bitmap;
        }catch(Exception){return null;}
    }
    static IEnumerable<string> AlbumFiles(string root){
        foreach(var folder in new[]{root,Path.Combine(root,"CD1"),Path.Combine(root,"CD2")}){
            string[] files;
            try{
                if(!Directory.Exists(folder)||(File.GetAttributes(folder)&FileAttributes.ReparsePoint)!=0)continue;
                files=Directory.GetFiles(folder,"*.mp3");
            }catch(IOException){continue;}catch(UnauthorizedAccessException){continue;}
            foreach(var path in files.OrderBy(f=>f,StringComparer.OrdinalIgnoreCase))
                if(string.Equals(Path.GetExtension(path),".mp3",StringComparison.OrdinalIgnoreCase)&&
                   IsLocalTrack(path))yield return path;
        }
    }
    static bool IsLocalTrack(string file){
        try{return (File.GetAttributes(file)&FileAttributes.ReparsePoint)==0;}
        catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
    }
    void LoadAlbum(){
        // Prefer the portable album. A saved path is only a track key, never a search root.
        dir=Path.Combine(Root,"Music");
        songs.AddRange(AlbumFiles(dir));

    }
    int FindTrack(string[] pref){
        int index=1; // Menu theme for a new profile.
        if(pref!=null&&int.TryParse(pref[3],out int id)&&id>=0)index=id;
        if(pref?.Length==6&&!string.IsNullOrEmpty(pref[5])){
            int exact=songs.FindIndex(f=>string.Equals(f,pref[5],StringComparison.OrdinalIgnoreCase));
            if(exact>=0)return exact;
            // Keep the disc as part of the key when moving the album to another PC.
            if(!string.IsNullOrEmpty(pref[0])){
                string prefix=pref[0].TrimEnd('\\')+@"\";
                if(pref[5].StartsWith(prefix,StringComparison.OrdinalIgnoreCase)){
                    string moved=dir.TrimEnd('\\')+@"\"+pref[5].Substring(prefix.Length);
                    int match=songs.FindIndex(f=>string.Equals(f,moved,StringComparison.OrdinalIgnoreCase));
                    if(match>=0)return match;
                }
            }
        }
        return index<songs.Count?index:0;
    }
    void SelectSong(int i) {
        song=i;
        bool any=songs.Count!=0;
        T("MusicLabel").Text=any?Lang.Get("Фоновая музыка"):Lang.Get("Музыка недоступна");
        B("Mute").IsEnabled=D("Volume").IsEnabled=any;
        if(any&&opened!=songs[song]){player.Close();opened=null;playing=false;}
        if(any&&TrackList.Items.Count==songs.Count&&TrackList.SelectedIndex!=i)
            TrackList.SelectedIndex=i;
    }
    void AudioFailure() {
        playing=false;resume=false;opened=null;
        T("MusicLabel").Text=Lang.Get("Ошибка чтения MP3");
    }
    void PlaySong() {
        if(songs.Count==0||suspended)return;
        try {
            if(opened!=songs[song]) {
                opened=songs[song];player.Open(new Uri(opened,UriKind.Absolute));
            }
            player.Volume=Normal?D("Volume").Value:0;
            player.Play();playing=true;
        }catch(Exception){AudioFailure();}
    }
    void PauseMusic(){player.Pause();playing=false;}
    void Step(int n) {
        if(songs.Count==0||suspended)return;
        bool keep=playing;
        SelectSong((song+n+songs.Count)%songs.Count);
        if(keep)PlaySong();
    }
    bool suspended;
    void PauseForGame() {
        if(suspended)return;
        suspended=true;resume=playing;
        if(playing)PauseMusic();
    }
    void ResumeAfterGame() {
        suspended=false;
        if(!playing&&((Normal&&primaryMusic&&D("Volume").Value>0)||(!Normal&&resume)))PlaySong();resume=false;
    }
    bool preferenceChanged;
    // -1 is a UI preference only. The session always receives 0..5 frames.
    const int AutomaticDelay=-1;
    int inputDelay=AutomaticDelay;
    static int StoredDelay(string[] prefs,int fallback){
        if(prefs==null||prefs.Length<3)return fallback;
        if(prefs[2]=="auto")return AutomaticDelay;
        return int.TryParse(prefs[2],NumberStyles.Integer,CultureInfo.InvariantCulture,out int count)
            &&count>=0&&count<=5?count:fallback;
    }
    static string DelaySetting(int choice)=>choice==AutomaticDelay?"auto":choice.ToString(CultureInfo.InvariantCulture);

    // Estimate once per session. A half round trip at 60 Hz costs ~1 frame per
    // 33 ms of RTT. Absorb about two thirds as local delay, leaving the rest
    // to rollback. Jitter or lost replies may add at most one more frame.
    static int DelayFor(int choice,MatchOffer duel,PresenceRow peer,out bool poor){
        bool ranked=duel?.matched==true;
        var reading=ranked?duel.quality:peer?.quality;
        int ms=ranked?duel.ping:peer?.lobbyMs??0;
        if(ms<1||ms>2000)ms=0;
        int cushion=0;
        bool measured=reading?.Valid==true;
        if(measured){
            ms=Math.Max(ms,reading.ms); // Ranked RTT includes the slower of both reports.
            int jitter=Math.Max(0,reading.jitter_us/1000-6);
            int loss=reading.Loss>=10?35:reading.Loss>0?12:0;
            cushion=Math.Min(50,2*jitter+loss);
        }
        poor=ms>140||(measured&&reading.Grade==1);
        if(choice>=0&&choice<=5)return choice;
        // Room codes have no pre-match probe. Keep the known working fallback.
        return ms==0?3:Math.Min(5,(ms+cushion+25)/50);
    }
    int DelayForOffer(int choice,MatchOffer duel,out bool poor){
        var peer=duel!=null&&!duel.matched?hall?.players?.FirstOrDefault(p=>p.id==duel.peer):null;
        return DelayFor(choice,duel,peer,out poor);
    }
    int MatchDelay(){
        int choice=CurrentDelay();
        int frames=DelayForOffer(choice,FromHall?offer:null,out bool poor);
        if(Testing&&FromHall)Note("INPUT_DELAY frames="+frames+" auto="+(choice==AutomaticDelay)+" poor="+poor);
        return frames;
    }
    void ShowDelayForecast(MatchOffer duel){
        // ShowLinkQuality rebuilt the quality label for this offer.
        int choice=CurrentDelay();
        int n=DelayForOffer(choice,duel,out bool poor);
        string mode=choice==AutomaticDelay?"  ·  "+Lang.Get("Автоматически"):"";
        invitationQuality.Text+="\n"+Lang.Get("Задержка GGPO")+"  ·  "+DelayLabel(n)+mode;
        if(poor){
            invitationQuality.Foreground=BrushOf("#FF8981");
            if(duel.matched&&duel.quality?.Grade!=1)
                invitationQuality.Text+="  ·  "+Lang.Get("Высокий пинг");
        }
    }
    static string DelayLabel(int n)=>n==AutomaticDelay?Lang.Get("Автоматически"):
        n+(n==1?Lang.Get(" кадр"):n==0||n>=5?Lang.Get(" кадров"):Lang.Get(" кадра"));
    int CurrentDelay(){
        if(Normal)try{inputDelay=StoredDelay(ReadSettings(config),inputDelay);}
        catch(IOException){}catch(UnauthorizedAccessException){}
        return inputDelay;
    }
    void CommitDelay(){
        int value=(int)D("Delay").Value;
        if(!Normal)return;
        Directory.CreateDirectory(Path.GetDirectoryName(config));
        WriteSettings(config,primaryMusic,value);
        inputDelay=value;preferenceChanged=false;
    }
    static string[] ReadSettings(string path){
        if(!File.Exists(path))return null;
        var values=File.ReadAllLines(path);
        return values.Length==4||values.Length==6?values:null;
    }
    void RestoreSettings(string[] pref,bool restoreDelay){
        double volume=.1;
        if(pref!=null&&double.TryParse(pref[1],NumberStyles.Float,CultureInfo.InvariantCulture,out double v)&&v>=0&&v<=1)
            volume=v;
        if(restoreDelay){
            inputDelay=StoredDelay(pref,AutomaticDelay);
            D("Delay").Value=inputDelay;
            FrameLabel();
        }
        LoopSong.IsChecked=pref?.Length!=6||pref[4]=="1";
        preferredSong=FindTrack(pref);
        SelectSong(preferredSong);
        D("Volume").Value=volume;
    }
    void WriteSettings(string path,bool audioOwner,int? delay=null){
        var prefs=new[]{dir,D("Volume").Value.ToString(CultureInfo.InvariantCulture),
            DelaySetting(delay??inputDelay),preferredSong.ToString(CultureInfo.InvariantCulture),
            LoopSong.IsChecked==true?"1":"0",songs.Count==0?"":songs[preferredSong]};
        // Only the owner writes music settings. Preserve the selection if the
        // album was on an unavailable drive during this session.
        // A music change must not undo the delay saved by another window.
        var existing=ReadSettings(path);
        if(existing!=null){
            if(!delay.HasValue)prefs[2]=DelaySetting(StoredDelay(existing,inputDelay));
            if(!audioOwner||songs.Count==0){existing[2]=prefs[2];prefs=existing;}
        }
        File.WriteAllLines(path,prefs);
    }
    void Save() {
        if(!Normal||!preferenceChanged)return;
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(config));
            WriteSettings(config,primaryMusic);
            preferenceChanged=false;
        }catch(IOException){Notify(Lang.Get("Настройки не сохранены."));}catch(UnauthorizedAccessException){Notify(Lang.Get("Нет доступа к настройкам."));}
    }
    void InitMedia() {
        LoadArt();
        LoadAlbum();
        player.MediaEnded+=(s,e)=>{
            if(playing){player.Position=TimeSpan.Zero;Step(LoopSong.IsChecked==true?0:1);}
        };
        player.MediaFailed+=(s,e)=>AudioFailure();
        On("Mute",()=>{var vol=D("Volume");if(vol.Value==0)vol.Value=savedVolume;else{savedVolume=vol.Value;vol.Value=0;}});
        D("Volume").ValueChanged+=(s,e)=>{
            player.Volume=Normal?e.NewValue:0;
            B("Mute").Content=e.NewValue==0?"\uE74F":"\uE767";
            if(e.NewValue==0&&playing)PauseMusic();
            if(e.NewValue>0&&!playing&&Normal&&!suspended&&IsLoaded&&primaryMusic)PlaySong();
        };
        D("Delay").ValueChanged+=(s,e)=>FrameLabel();
        string[] pref=null;
        if(Normal)try{pref=ReadSettings(config);}catch(IOException){}catch(UnauthorizedAccessException){}
        RestoreSettings(pref,true);
        RefreshTracks();
        if(!Normal)player.Volume=0;
        InitPersonalization();
        if(D("Volume").Value==0)B("Mute").Content="\uE74F";
        if(Normal){
            musicOwner=new System.Threading.Mutex(false,@"Local\SF3NextBackgroundMusic");
            Loaded+=(s,e)=>TryBackground();
            Closed+=(s,e)=>{
                Save();
                if(primaryMusic)musicOwner.ReleaseMutex();
                musicOwner.Dispose();
            };
        }
        D("Volume").ValueChanged+=(s,e)=>preferenceChanged=true;
        // The battle settings page commits its delay independently of audio edits.
    }
    bool primaryMusic;
    System.Threading.Mutex musicOwner;
    void TryBackground(){
        if(!Normal||musicOwner==null||primaryMusic)return;
        try{primaryMusic=musicOwner.WaitOne(0);}
        catch(System.Threading.AbandonedMutexException){primaryMusic=true;}
        TrackList.IsEnabled=LoopSong.IsEnabled=primaryMusic&&songs.Count>0;
        if(!primaryMusic){
            waitingForMusic=true;
            T("MusicLabel").Text=Lang.Get("Музыка в первом окне");
            B("Mute").IsEnabled=D("Volume").IsEnabled=false;return;
        }
        if(waitingForMusic){
            bool dirty=preferenceChanged;
            try{
                var previous=ReadSettings(config);
                if(previous!=null)RestoreSettings(previous,false);
            }catch(IOException){}catch(UnauthorizedAccessException){}
            preferenceChanged=dirty;
            waitingForMusic=false;
        }
        if(songs.Count==0){T("MusicLabel").Text=Lang.Get("Музыка недоступна");return;}
        T("MusicLabel").Text=Lang.Get("Фоновая музыка");B("Mute").IsEnabled=D("Volume").IsEnabled=true;
        if(!playing&&!suspended&&D("Volume").Value>0)PlaySong();
    }
    void FrameLabel(){
        int n=(int)D("Delay").Value;
        T("FrameCount").Text=DelayLabel(n);
        T("DelayRange").Text=Lang.Get("Автоматически")+"   /   0 – 5";
    }
}
}
