using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media.Imaging;
using System.Windows.Media;

namespace Next {
internal sealed partial class Shell {
    // Persist stable IDs. A missing photo must never select a different local file.
    readonly System.Collections.Generic.List<string> wallKeys=new System.Collections.Generic.List<string>();
    readonly System.Collections.Generic.List<ImageSource> wallImages=new System.Collections.Generic.List<ImageSource>();
    int WallpaperIndex(string id)=>Math.Max(0,wallKeys.IndexOf(id));
    readonly string wallpaperConfig=Path.Combine(Session.Local,"client","theme.txt");
    ComboBox TrackList=>Q<ComboBox>("TrackChoice");
    CheckBox LoopSong=>Q<CheckBox>("RepeatSong");
    ComboBox WallpaperList=>Q<ComboBox>("WallpaperChoice");

    // The search panel still uses the dedicated illustration.
    static BitmapImage UserArtwork(string filename){
        foreach(string folder in new[]{Root,Session.Local}){
            try{
                var file=new FileInfo(Path.Combine(folder,@"art-library\User",filename));
                if(!file.Exists||file.Length>16*1024*1024||(file.Attributes&FileAttributes.ReparsePoint)!=0)continue;
                var bitmap=LoadImage(file.FullName,0);
                if(bitmap!=null)return bitmap;
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        // The portable update replaces the EXE but leaves custom art alone.
        using(var data=typeof(Shell).Assembly.GetManifestResourceStream("media."+filename)){
            if(data==null)return null;
            var image=new BitmapImage();
            image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;
            image.StreamSource=data;image.EndInit();image.Freeze();
            return image;
        }
    }
    int ReadWallpaper(params string[] files){
        foreach(var path in files)try{
            var file=new FileInfo(path);
            if(!file.Exists||file.Length>40||(file.Attributes&FileAttributes.ReparsePoint)!=0)continue;
            string id=File.ReadAllText(file.FullName).Trim();
            if(wallKeys.Contains(id))return WallpaperIndex(id);
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return WallpaperIndex("poster");
    }

    void InitPersonalization(){
        AddLanguageSelector(Q<StackPanel>("LanguagePanel"));
        ColorChoices();
        var style=(Style)XamlReader.Parse(PracticePanel.ChoiceTemplate);
        WallpaperList.Style=TrackList.Style=style;
        void AddWall(string id,string label,ImageSource image){
            if(image==null)return;
            wallKeys.Add(id);wallImages.Add(image);
            WallpaperList.Items.Add(new ComboBoxItem{Content=Lang.Get(label)});
        }
        AddWall("gradient","Тёмный градиент",PaletteGradient());
        AddWall("wave","Тёмная волна",ClientTheme.Wallpaper(1));
        AddWall("cabinets","Аркадный зал",UserArtwork("cabinets.jpg"));
        AddWall("poster","Японский плакат",UserArtwork("poster.jpg"));
        var select=arts.FirstOrDefault(x=>x.EndsWith(@"Arcade-JP\Select.jpg",StringComparison.OrdinalIgnoreCase));
        AddWall("select","Выбор бойцов",UserArtwork("select.jpg")??(select!=null?LoadImage(select,0):null));
        // A local preference always takes priority over an optional portable default.
        int saved=Normal?ReadWallpaper(wallpaperConfig,Path.Combine(Root,@"art-library\User\theme.txt")):0;
        var wall=Q<Image>("Wall");
        var preview=Q<Image>("WallpaperPreview");
        void Apply(int index){
            var image=wallImages[index];
            bool photo=image is BitmapSource;
            wall.Stretch=preview.Stretch=photo?Stretch.UniformToFill:Stretch.Fill;
            wall.Source=preview.Source=image;
            wall.Opacity=photo?(wallKeys[index]=="select"?.32:.65):1;
            foreach(string panel in new[]{"ChatPanel","RoomChatPanel"})
                Q<Border>(panel).Background=BrushOf(photo?"#A0161B22":"#530B1018");
        }
        WallpaperList.SelectedIndex=Math.Max(saved,0);
        Apply(WallpaperList.SelectedIndex);
        WallpaperList.SelectionChanged+=(s,e)=>{
            int index=WallpaperList.SelectedIndex;
            if(index<0||index>=wallKeys.Count)return;
            Apply(index);
            T("AppearanceHealth").Text="";
            if(!Normal)return;
            try{
                Directory.CreateDirectory(Path.GetDirectoryName(wallpaperConfig));
                if(!File.Exists(wallpaperConfig)||(File.GetAttributes(wallpaperConfig)&FileAttributes.ReparsePoint)==0)
                    File.WriteAllText(wallpaperConfig,wallKeys[index]);
            }catch(Exception err)when(err is IOException||err is UnauthorizedAccessException){
                T("AppearanceHealth").Text=Lang.Get("Настройки не сохранены.");
            }
        };

        TrackList.SelectionChanged+=(s,e)=>{
            int index=TrackList.SelectedIndex;
            if(index<0||index>=songs.Count||song==index)return;
            preferredSong=index;
            preferenceChanged=true;
            SelectSong(index);
            if(primaryMusic&&D("Volume").Value>0)PlaySong();
            Save();
        };
        LoopSong.Click+=(s,e)=>{
            if(LoopSong.IsChecked==true)preferredSong=song;
            preferenceChanged=true;Save();
        };
    }

    void RefreshTracks(){
        // Display the disc as well as the file name. Preserve the true list index
        // even when a folder and its subfolders contain identical file names.
        TrackList.Items.Clear();
        foreach(string path in songs){
            string folder=Path.GetDirectoryName(path);
            string disc=string.Equals(dir,folder,StringComparison.OrdinalIgnoreCase)?"":Path.GetFileName(folder)+"   ·   ";
            string title=disc+Path.GetFileNameWithoutExtension(path);
            TrackList.Items.Add(new ComboBoxItem{Content=title,ToolTip=title});
        }
        if(songs.Count==0)TrackList.Items.Add(new ComboBoxItem{Content=Lang.Get("Добавьте MP3 в папку Music и перезапустите клиент."),IsEnabled=false});
        TrackList.SelectedIndex=song;
        TrackList.IsEnabled=LoopSong.IsEnabled=songs.Count>0;
    }

    // Exercise the same encoder and startup loader as a real restart, without
    // ever opening the player's configuration file in preview mode.
    void CheckTrackPersistence(int pick){
        if(!Preview)throw new InvalidOperationException("Preview only");
        var path=Path.GetTempFileName();
        var volume=D("Volume").Value;
        var delay=D("Delay").Value;
        try{
            LoopSong.IsChecked=false;
            Step(1);
            D("Volume").Value=.42;
            WriteSettings(path,true);
            RestoreSettings(null,true);
            if(LoopSong.IsChecked!=true)throw new InvalidDataException("Track repeat default");
            WriteSettings(path,false,5);
            RestoreSettings(ReadSettings(path),false);
            WriteSettings(path,true);
            var stored=ReadSettings(path);
            if(stored[2]!="5")throw new InvalidDataException("Music overwrote P2 input delay");
            RestoreSettings(stored,true);
            if(song!=pick||preferredSong!=pick||TrackList.SelectedIndex!=pick||
                LoopSong.IsChecked!=false||D("Volume").Value!=.42||stored[5]!=songs[pick])
                throw new InvalidDataException("Track restore");
            WriteSettings(path,false,AutomaticDelay);
            WriteSettings(path,true);
            if(StoredDelay(ReadSettings(path),3)!=AutomaticDelay)throw new InvalidDataException("Music overwrote automatic delay");
            // After a move the track index may change, but the CD and title identify it.
            stored[0]=@"Z:\Music";
            stored[3]=((pick+1)%songs.Count).ToString();
            stored[5]=stored[0]+songs[pick].Substring(dir.Length);
            if(FindTrack(stored)!=pick)throw new InvalidDataException("Portable album");
        }finally{
            File.Delete(path);
            D("Volume").Value=volume;
            inputDelay=(int)delay;D("Delay").Value=delay;
            LoopSong.IsChecked=true;
        }
    }

    static void CheckDelaySelection(){
        if(Session.DelayAtStart(3,true,"direct",0)!=0||Session.DelayAtStart(3,true,"direct",101)!=2||
           Session.DelayAtStart(3,false,"direct",4)!=3||Session.DelayAtStart(3,true,"relay",130)!=3||
           Session.DelayAtStart(3,true,"direct",-1)!=3||Session.DelayAtStart(3,true,null,0)!=3)
            throw new InvalidDataException("Post-consent GGPO delay");
        int[] pings={30,60,74,75,100,107,124,125,139,140,150,174,175,200,250},expected={1,1,1,2,2,2,2,3,3,4,4,4,5,5,5};
        for(int i=0;i<pings.Length;i++){
            int rtt=pings[i];
            if(Session.DelayAtStart(5,true,"direct",rtt)!=expected[i]||
               Session.DelayAtStart(1,true,"relay",rtt)!=expected[i]||
               Session.DelayAtStart(5,true,"relay",rtt)!=5||
               Session.DelayAtStart(0,false,"relay",rtt)!=0)
                throw new InvalidDataException("Delay matrix "+rtt);
        }
        var stats=new ConnectionSamples();
        stats.Observe("relay",100000);stats.Observe("relay",110000);
        stats.Observe("direct",120);stats.Observe("direct",140);
        stats.Observe("offline",-1);stats.Observe("direct",30000);
        if(stats.Switches!=1||stats.Direct!=3||stats.Relay!=2||stats.Count!=5||
           stats.JitterUs!=-1||stats.PeakUs!=110000||stats.Deltas!=2||stats.SumDelta!=10020)
            throw new InvalidDataException("RTT path isolation");
        var ranked=new MatchOffer{matched=true,ping=100};
        var other=new PresenceRow{lobbyMs=19};
        if(StoredDelay(null,AutomaticDelay)!=AutomaticDelay||StoredDelay(new[]{"","","auto",""},3)!=AutomaticDelay||
            StoredDelay(new[]{"","","-9",""},3)!=3||StoredDelay(new[]{"","","6",""},3)!=3||
            DelayFor(AutomaticDelay,null,null,out _)!=3)throw new InvalidDataException("Default GGPO delay");
        for(int i=0;i<=5;i++){
            int saved=StoredDelay(new[]{"","",DelaySetting(i),""},AutomaticDelay);
            if(saved!=i||DelayFor(saved,ranked,other,out _)!=i)throw new InvalidDataException("Manual GGPO delay");
        }
        for(int i=0;i<=5;i++){
            ranked.ping=Math.Max(1,i*50);
            int expectedDelay=i>=3?Math.Min(5,i+1):i;
            if(DelayFor(AutomaticDelay,ranked,other,out bool poor)!=expectedDelay||poor!=(ranked.ping>140))
                throw new InvalidDataException("Ranked GGPO delay "+i);
        }
        ranked.ping=97;
        ranked.quality=new PeerReading{route="relay",ms=94,jitter_us=14700,sent=15,received=15};
        if(DelayFor(AutomaticDelay,ranked,other,out _)!=2)throw new InvalidDataException("Measured GGPO delay");
        ranked.quality.jitter_us=34000;
        if(DelayFor(AutomaticDelay,ranked,other,out bool warning)!=3||!warning)
            throw new InvalidDataException("Jitter cushion");
        ranked.quality.jitter_us=0;ranked.quality.received=13;
        if(DelayFor(AutomaticDelay,ranked,other,out warning)!=3||!warning)
            throw new InvalidDataException("Loss cushion");
        ranked.quality.received=0;
        if(DelayFor(AutomaticDelay,ranked,other,out warning)!=2||warning||
            DelayFor(AutomaticDelay,new MatchOffer(),other,out _)!=0)
            throw new InvalidDataException("Lobby GGPO delay");
    }

    void CheckPersonalization(){
        CheckDelaySelection();
        if(!Preview)throw new InvalidOperationException("Preview only");
        void Tab(string id){
            var tab=(Button)FindControl(Q<Grid>("Options"),"Emulator_tab"+id);
            tab.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));ui.UpdateLayout();
        }
        int original=WallpaperList.SelectedIndex,track=song;
        var previousLoop=LoopSong.IsChecked;
        try{
            var search=Q<Image>("SearchArt").Source as BitmapImage;
            if(search==null||!search.IsFrozen||search.PixelWidth<=0||
                (search.UriSource==null&&(search.PixelWidth!=906||search.PixelHeight!=1283)))
                throw new InvalidDataException("Search artwork");
            if(wallKeys.Count!=5||ReadWallpaper()!=WallpaperIndex("poster"))
                throw new InvalidDataException("Built-in themes");
            var sound=BundledInvitationCue();
            if(new FileInfo(sound).Length!=96000||sound!=BundledInvitationCue())
                throw new InvalidDataException("Built-in cue");
            Tab("8");
            var sample=Q<StackPanel>("SamplePlayers");
            var first=(DockPanel)((Border)sample.Children[0]).Child;
            var nick=(TextBlock)((StackPanel)first.Children[1]).Children[0];
            if(nick.Text!=Lang.Get("Игрок_")+"1")throw new InvalidDataException("Stale appearance language");
            CheckColors();
            if(!WallpaperList.IsVisible||WallpaperList.ActualWidth<240||TrackList.IsVisible||
               !Q<StackPanel>("SamplePlayers").IsVisible||Q<StackPanel>("SamplePlayers").Children.Count!=3)
                throw new InvalidDataException("Appearance settings");
            Tab("5");
            if(!TrackList.IsVisible||!languageChoice.IsVisible||WallpaperList.IsVisible||TrackList.ActualWidth<380)
                throw new InvalidDataException("Client settings");
            if(songs.Count>0){
                int pick=(track+1)%songs.Count;
                TrackList.SelectedIndex=pick;
                LoopSong.IsChecked=true;
                if(song!=pick||TrackList.Items.Count!=songs.Count)
                    throw new InvalidDataException("Track selection");
                Step(LoopSong.IsChecked==true?0:1);
                if(song!=pick)throw new InvalidDataException("Track loop");
                CheckTrackPersistence(pick);
            }
            if(original!=0||WallpaperList.Items.Count!=wallKeys.Count||wallKeys.Count<2||
                WallpaperIndex("horizon")!=0||WallpaperIndex("missing")!=0||WallpaperIndex("wave")!=1)
                throw new InvalidDataException("Default theme");
            if(UserArtwork("select.jpg")!=null&&!wallKeys.Contains("select"))
                throw new InvalidDataException("Local select background");
            var bundledTheme=Path.Combine(Root,@"art-library\User\theme.txt");
            if(File.Exists(bundledTheme)&&wallKeys.Contains("poster")&&File.ReadAllText(bundledTheme).Trim()=="poster"&&
                ReadWallpaper(bundledTheme)!=wallKeys.IndexOf("poster"))
                throw new InvalidDataException("Portable wallpaper");
            foreach(string key in new[]{"cabinets","poster"})
                if((UserArtwork(key+".jpg")!=null)!=wallKeys.Contains(key))
                    throw new InvalidDataException("Local photo options");
            Tab("8");
            for(int i=0;i<wallKeys.Count;++i){
                WallpaperList.SelectedIndex=i;
                var image=Q<Image>("Wall").Source;
                if(image==null||!image.IsFrozen||WallpaperIndex(wallKeys[i])!=i||
                    !ReferenceEquals(image,wallImages[i])||!ReferenceEquals(image,Q<Image>("WallpaperPreview").Source)||
                    (i<2&&!(image is DrawingImage))||
                    (i>=2&&(!(image is BitmapSource)||Q<Image>("Wall").Stretch!=Stretch.UniformToFill)))
                    throw new InvalidDataException("Wallpaper selection");
                Capture("settings-"+wallKeys[i]+"-0929");
                Press("MainChat");Capture("wallpaper-"+wallKeys[i]+"-0929");Press("Settings");Tab("8");
            }

        }finally{
            WallpaperList.SelectedIndex=original;
            TrackList.SelectedIndex=track;
            LoopSong.IsChecked=previousLoop;
            Tab("0");
        }
    }
}
}
