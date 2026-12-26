using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Next {
internal sealed partial class Shell {
    // The existing profile-N.txt file remains the source of the accepted lobby name.
    // Only the local avatar index and rematch preference go in this companion file.
    readonly string profileSample=Path.Combine(PreviewDir,"profile-"+Guid.NewGuid().ToString("N"));
    string ProfilePrefsPath=>ProfileTest?Path.Combine(lab,"profile.prefs"):Preview?Path.Combine(profileSample,account+".prefs"):Path.ChangeExtension(NickPath,".prefs");
    int profileFace=-1,draftFace=-1;
    bool profileAuto;
    Grid profileShade;
    TextBox profileName;
    AccountIdButton profileId;
    Image profilePortrait;
    TextBlock profileWarning,profileCaption;
    Button profileSave;
    TextBlock profileProgress;
    Button profileReset;
    AvatarChoice[] profileChoices;
    const int AvatarTarget=100;
    bool HasAvatarStats=>connected&&account>0&&account!=9&&hall!=null&&!hall.viewerOnly&&hall.avatarWins?.Length==Fighters.Length;
    int AvatarWins(int index)=>HasAvatarStats&&index>=0&&index<Fighters.Length?Math.Max(0,hall.avatarWins[index]):0;
    bool AvatarUnlocked(int index)=>AvatarWins(index)>=AvatarTarget;
    bool CanPickAvatar(int index)=>index==-1||(AvatarUnlocked(index)&&portraits.TryGetValue(index,out var image)&&image!=null);
    string pendingProfile;
    const string ProfileAccent=Primer.Blue,ProfileDim=Primer.Muted;

    BitmapSource LocalPortrait(string who) {
        if((Testing&&!ProfileTest)||!AvatarUnlocked(profileFace)||string.IsNullOrEmpty(nickname)||
            !string.Equals(who,nickname,StringComparison.Ordinal))return null;
        return portraits.TryGetValue(profileFace,out var photo)?photo:null;
    }

    void LoadProfile(){
        profileFace=-1;profileAuto=false;profileCountry="";
        if((Testing&&!ProfileTest)||account<=0)return;
        try{
            var file=new FileInfo(ProfilePrefsPath);
            if(file.Exists&&file.Length<=128&&(file.Attributes&FileAttributes.ReparsePoint)==0){
                var data=File.ReadAllLines(file.FullName);
                if(data.Length==2||data.Length==3){
                    if(data.Length==3&&Countries.Valid(data[2]))profileCountry=data[2];
                    if(int.TryParse(data[0],NumberStyles.Integer,CultureInfo.InvariantCulture,out int id)&&id>=0&&id<Fighters.Length)
                        profileFace=id;
                    profileAuto=account!=9&&data[1]=="1";
                }
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
        RefreshProfileAvatars();
    }

    static TextBlock ProfileText(string value,double size,string tint,bool bold=false) {
        return new TextBlock{Text=value,FontSize=size,Foreground=BrushOf(tint),VerticalAlignment=VerticalAlignment.Center,
            TextTrimming=TextTrimming.CharacterEllipsis,FontWeight=bold?FontWeights.Bold:FontWeights.Normal};
    }
    static Button ProfileAction(string label,int width,Action run,bool primary=false){
        var b=new Button{Content=label,Width=width,Height=40,FontSize=16,FontWeight=FontWeights.SemiBold,
            Background=BrushOf(primary?ProfileAccent:Primer.Raised),BorderBrush=BrushOf(primary?Primer.Blue:Primer.Border),
            Foreground=BrushOf(primary?Primer.Canvas:Primer.Text),Margin=new Thickness(10,0,0,0)};
        b.Click+=(s,e)=>run();
        return b;
    }
    static Image ProfileImage(BitmapSource image,int size){
        var photo=new Image{Source=image,Stretch=Stretch.Uniform,Height=size,Width=size};
        RenderOptions.SetBitmapScalingMode(photo,BitmapScalingMode.HighQuality);
        return photo;
    }

    // Only the master's public accountId belongs here. Session aliases and contact IDs are unrelated.
    static bool ValidAccountId(string value)=>value?.Length==16&&Regex.IsMatch(value,@"\A[0-9a-f]{16}\z");

    sealed class AccountIdButton {
        const string CopyGlyph="\uE8C8";
        string account="";
        readonly TextBlock value=ProfileText("",14,Primer.Text);
        readonly TextBlock icon=ProfileText(CopyGlyph,13,ProfileAccent);
        readonly string hint=Lang.Get("Скопировать")+" ID";
        public readonly Button View=new Button{Visibility=Visibility.Collapsed,Height=29,Padding=new Thickness(9,0,9,0),
            BorderBrush=BrushOf(Primer.Border),Background=BrushOf(Primer.Control),VerticalAlignment=VerticalAlignment.Center};

        public AccountIdButton(string automationId){
            var line=new StackPanel{Orientation=Orientation.Horizontal,FlowDirection=FlowDirection.LeftToRight};
            value.FontFamily=new FontFamily("Consolas");value.Margin=new Thickness(7,0,8,0);
            icon.FontFamily=new FontFamily("Segoe MDL2 Assets");
            line.Children.Add(ProfileText("ID",12,ProfileDim,true));line.Children.Add(value);line.Children.Add(icon);
            View.Content=line;
            AutomationProperties.SetAutomationId(View,automationId);
            View.Click+=(s,e)=>{
                if(!ValidAccountId(account))return;
                try{
                    Clipboard.SetText(account);
                    icon.Text="\uE73E";View.ToolTip=hint;
                }catch(Exception ex)when(ex is System.Runtime.InteropServices.ExternalException||ex is InvalidOperationException||ex is System.Security.SecurityException){
                    icon.Text="\uE783";View.ToolTip=Lang.Get("Не удалось открыть буфер обмена.");
                }
            };
            View.MouseLeave+=(s,e)=>Reset();
            View.LostKeyboardFocus+=(s,e)=>Reset();
        }
        void Reset(){icon.Text=CopyGlyph;View.ToolTip=hint;}
        public void Update(string id){
            string next=ValidAccountId(id)?id:"";
            if(next==account)return;
            // Group the public ID visually, but always copy its exact original value.
            account=next;
            value.Text=next.Length==0?"":next.Insert(12," ").Insert(8," ").Insert(4," ");
            Reset();
            AutomationProperties.SetName(View,next.Length==0?"":hint+" "+next);
            View.Visibility=next.Length==0?Visibility.Collapsed:Visibility.Visible;
        }
    }

    // Both profile views share the same two lines. Lobby matches never have an Elo or a place.
    sealed class ResultsByMode {
        readonly Grid grid=new Grid();
        public readonly Border Panel;
        public readonly TextBlock Elo,Rank,Wins,Losses,Rate,LobbyWins,LobbyLosses,LobbyRate;
        public ResultsByMode(){
            foreach(double width in new[]{1.14,0.82,0.96,1.0,1.22,1.0})
                grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(width,GridUnitType.Star)});
            foreach(int height in new[]{28,36,36})
                grid.RowDefinitions.Add(new RowDefinition{Height=new GridLength(height)});
            var band=new Border{Background=BrushOf(Primer.Control)};
            Grid.SetRow(band,1);Grid.SetColumnSpan(band,6);grid.Children.Add(band);
            Panel=new Border{Background=BrushOf(Primer.Panel),CornerRadius=new CornerRadius(7),Child=grid,
                BorderBrush=BrushOf(Primer.Border),BorderThickness=new Thickness(1)};
            string[] headings={Lang.Get("Режим"),"Elo",Lang.Get("Место"),Lang.Get("Победы"),Lang.Get("Поражения"),Lang.Get("% побед")};
            for(int i=0;i<headings.Length;i++)Cell(0,i,headings[i],ProfileDim);
            Cell(1,0,Lang.Get("Рейтинг"),ProfileAccent).ToolTip=Lang.Get("Только бои через «Поиск матча» меняют Elo.");
            Elo=Cell(1,1,"",CardWhite);Rank=Cell(1,2,"",CardWhite);
            Wins=Cell(1,3,"",ProfileAccent);Losses=Cell(1,4,"",CardRose);Rate=Cell(1,5,"",CardWhite);
            Cell(2,0,Lang.Get("Лобби"),Primer.Heading).ToolTip=Lang.Get("Комнаты и вызовы игроков не влияют на рейтинг.");
            Cell(2,1,"—",ProfileDim);Cell(2,2,"—",ProfileDim);
            LobbyWins=Cell(2,3,"",ProfileAccent);LobbyLosses=Cell(2,4,"",CardRose);LobbyRate=Cell(2,5,"",CardWhite);
        }
        TextBlock Cell(int row,int column,string text,string tint){
            var cell=ProfileText(text,row==0?13:column==0?15:17,tint,row>0);
            if(column==0)cell.Margin=new Thickness(16,0,0,0);
            else cell.TextAlignment=TextAlignment.Center;
            Grid.SetRow(cell,row);Grid.SetColumn(cell,column);grid.Children.Add(cell);
            return cell;
        }
        static string WinRate(int wins,int losses){
            long total=(long)wins+losses;
            return total>0?(100.0*wins/total).ToString("0.#",CardRussian)+"%":"—";
        }
        public void Update(int elo,int rank,int wins,int losses,int lobbyWins,int lobbyLosses){
            Elo.Text=elo.ToString(CardRussian);Rank.Text=rank>0?"№ "+rank:"—";
            Wins.Text=wins.ToString(CardRussian);Losses.Text=losses.ToString(CardRussian);
            Rate.Text=WinRate(wins,losses);
            LobbyWins.Text=lobbyWins.ToString(CardRussian);LobbyLosses.Text=lobbyLosses.ToString(CardRussian);
            LobbyRate.Text=WinRate(lobbyWins,lobbyLosses);
        }
    }

    // Keep the text outside the disabled button so that progress retains full contrast.
    sealed class AvatarChoice {
        public readonly Button Select=new Button{Background=Brushes.Transparent,BorderThickness=new Thickness(0)};
        public readonly Border Frame=new Border{BorderThickness=new Thickness(2),CornerRadius=new CornerRadius(6),Margin=new Thickness(3)};
        readonly Image photo;
        readonly TextBlock glyph=ProfileText("",14,ProfileDim),count=ProfileText("",14,ProfileDim);
        readonly Border progress=new Border{HorizontalAlignment=HorizontalAlignment.Left,CornerRadius=new CornerRadius(2)};
        readonly int index;
        int previousWins=-2;
        bool selected;
        public AvatarChoice(int id,BitmapSource image,Action<int> pick){
            index=id;
            var content=new Grid();
            var data=new DockPanel{Margin=new Thickness(7,0,7,0)};
            photo=ProfileImage(image,43);photo.Margin=new Thickness(0,0,9,0);
            data.Children.Add(photo);
            var info=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            var label=new DockPanel();
            glyph.FontFamily=new FontFamily("Segoe MDL2 Assets");
            DockPanel.SetDock(glyph,Dock.Right);label.Children.Add(glyph);
            label.Children.Add(ProfileText(Fighters[id],15,Primer.Text,true));
            info.Children.Add(label);info.Children.Add(count);
            info.Children.Add(new Border{Background=BrushOf(Primer.Border),HorizontalAlignment=HorizontalAlignment.Left,
                Width=94,Height=3,CornerRadius=new CornerRadius(2),Margin=new Thickness(0,3,0,0),Child=progress});
            data.Children.Add(info);
            content.Children.Add(data);content.Children.Add(Select);Frame.Child=content;
            AutomationProperties.SetAutomationId(Select,"Avatar_"+id);
            Select.Click+=(s,e)=>pick(id);
            ToolTipService.SetShowOnDisabled(Select,true);
        }
        public void Update(int wins,bool active){
            if(wins==previousWins&&selected==active)return;
            previousWins=wins;selected=active;
            bool unlocked=wins>=AvatarTarget;
            Select.IsEnabled=unlocked&&photo.Source!=null;
            photo.Opacity=unlocked?1:0.65;
            glyph.Text=unlocked?"\uE73E":"\uE72E";
            glyph.Foreground=BrushOf(unlocked?ProfileAccent:ProfileDim);
            count.Text=(wins<0?"—":Math.Min(wins,AvatarTarget).ToString())+" / "+AvatarTarget;
            count.Foreground=BrushOf(unlocked?ProfileAccent:ProfileDim);
            progress.Width=94.0*Math.Min(Math.Max(0,wins),AvatarTarget)/AvatarTarget;
            progress.Background=BrushOf(unlocked?ProfileAccent:Primer.Muted);
            Frame.BorderBrush=BrushOf(active?ProfileAccent:Primer.Border);
            Frame.Background=BrushOf(active?Primer.Raised:Primer.Surface);
            string state=wins<0?Lang.Get("Статистика недоступна"):!unlocked?Lang.Get("Аватар закрыт"):
                photo.Source==null?Lang.Get("Нет изображения"):active?Lang.Get("Выбран"):Lang.Get("Нажмите, чтобы выбрать");
            string tip=Fighters[index]+"   ·   "+count.Text+"   ·   "+state;
            if(wins>AvatarTarget)tip+=Lang.Get("\nВсего побед за бойца: ")+wins;
            Select.ToolTip=tip;
            AutomationProperties.SetName(Select,tip);
        }
    }

    void RefreshProfileAvatars(){
        Q<Image>("Thumb").Source=LocalPortrait(nickname)??Portrait(null);
        profileId?.Update(connected?hall?.accountId:null);
        if(profileChoices==null)return;
        if(!CanPickAvatar(draftFace))draftFace=-1;
        profilePortrait.Source=draftFace<0?Portrait(null):portraits[draftFace];
        profileCaption.Text=draftFace<0?Lang.Get("Стандартный"):Fighters[draftFace];
        profileReset.IsEnabled=draftFace>=0;
        int opened=0;
        for(int i=0;i<profileChoices.Length;i++){
            int wins=HasAvatarStats?AvatarWins(i):-1;
            if(wins>=AvatarTarget)opened++;
            profileChoices[i].Update(wins,i==draftFace);
        }
        profileProgress.Text=HasAvatarStats?Lang.Get("Открыто ")+opened+Lang.Get(" из ")+Fighters.Length:
            account==9?Lang.Get("Профиль зрителя"):Lang.Get("Прогресс недоступен");
    }
    void PickProfileFace(int index) {
        if(profileChoices==null||!CanPickAvatar(index))return;
        draftFace=index;
        RefreshProfileAvatars();
    }
    bool ValidProfileFace(){
        if(CanPickAvatar(draftFace))return true;
        RefreshProfileAvatars();
        profileWarning.Text=Lang.Get("Аватар недоступен. Выберите открытый или оставьте стандартный.");
        return false;
    }

    void OpenProfile(){
        if((Testing&&!ProfileTest)||closing||quitting||profileShade!=null)return;
        if(account==0)ShowPage("Hall");
        if(account==0){Info(Lang.Get("Нет свободного локального профиля."));return;}
        if(!((ui as Viewbox)?.Child is Grid stage))return;
        See("EditBox",false);
        pendingProfile=null;
        profileShade=new Grid{Background=BrushOf("#BC0D0816")};
        Grid.SetRowSpan(profileShade,Math.Max(1,stage.RowDefinitions.Count));
        Grid.SetColumnSpan(profileShade,Math.Max(1,stage.ColumnDefinitions.Count));
        Panel.SetZIndex(profileShade,500);
        KeyboardNavigation.SetTabNavigation(profileShade,KeyboardNavigationMode.Cycle);
        var body=new StackPanel();
        var window=new Border{Child=body,Background=BrushOf(Primer.Panel),BorderBrush=BrushOf(Primer.Border),BorderThickness=new Thickness(1),
            CornerRadius=new CornerRadius(10),Width=920,Padding=new Thickness(24,18,24,20),
            HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        if(hall?.tourVersion==1){window.Child=null;window.Child=TScroll(body);window.MaxHeight=730;}
        profileShade.Children.Add(window);
        var title=new DockPanel{Margin=new Thickness(0,0,0,12)};
        string tag=Preview&&connected?Lang.Get("Предпросмотр"):account==9?Lang.Get("Зритель"):Lang.Get("Профиль ")+account;
        var slot=ProfileText(tag,15,ProfileAccent,true);
        DockPanel.SetDock(slot,Dock.Right);title.Children.Add(slot);
        profileId=new AccountIdButton("OwnAccountId");
        profileId.View.Margin=new Thickness(12,0,14,0);
        DockPanel.SetDock(profileId.View,Dock.Right);title.Children.Add(profileId.View);
        title.Children.Add(ArcadeTitle(Lang.Get("Мой профиль"),20));body.Children.Add(title);

        var data=new DockPanel{Height=78};
        profilePortrait=ProfileImage(null,72);
        data.Children.Add(new Border{Child=profilePortrait,Width=78,Height=78,Background=BrushOf(Primer.Control),
            BorderThickness=new Thickness(1),BorderBrush=BrushOf(Primer.Subtle),CornerRadius=new CornerRadius(9),Margin=new Thickness(0,0,20,0)});
        AddCountryPicker(data);
        var nameBox=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
        var nameTitle=ProfileText(Lang.Get("Имя в лобби"),14,ProfileDim,true);
        nameBox.Children.Add(nameTitle);
        profileName=new TextBox{Text=nickname,MaxLength=20,Height=41,FontSize=18,Margin=new Thickness(0,6,0,0),
            IsReadOnly=current!=null||offer!=null||myTable!=null||IsViewing};
        var nameInput=profileName;
        Action updateCount=()=>nameTitle.Text=Lang.Get("Имя в лобби    ")+nameInput.Text.Length+" / "+nameInput.MaxLength;
        nameInput.TextChanged+=(s,e)=>updateCount();updateCount();
        AutomationProperties.SetName(profileName,Lang.Get("Имя в лобби"));
        if(profileName.IsReadOnly)profileName.ToolTip=Lang.Get("Изменить имя можно, когда вы свободны в лобби.");
        profileName.KeyDown+=(s,e)=>{if(e.Key==Key.Enter){SaveLocalProfile();e.Handled=true;}};
        var nameLine=new DockPanel();
        if(connected&&hall?.meStats!=null&&account!=9){
            var grade=NameTier(hall.meStats.elo,26);grade.Margin=new Thickness(0,6,10,0);
            nameLine.Children.Add(grade);
        }
        nameLine.Children.Add(profileName);nameBox.Children.Add(nameLine);data.Children.Add(nameBox);body.Children.Add(data);

        var stats=connected?hall?.meStats:null;
        if(stats!=null&&account!=9){
            var summary=new ResultsByMode();
            summary.Update(stats.elo,stats.rank,stats.wins,stats.losses,stats.lobbyWins,stats.lobbyLosses);
            summary.Panel.Margin=new Thickness(0,12,0,0);
            body.Children.Add(summary.Panel);
            if(hall?.tourVersion==1)body.Children.Add(TourMini(hall.accountId));
        }else{
            var note=ProfileText(account==9?Lang.Get("Зритель не участвует в рейтинге."):Lang.Get("Статистика доступна при подключении к лобби."),14,ProfileDim);
            note.Margin=new Thickness(0,16,0,0);body.Children.Add(note);
        }
        var heading=new DockPanel{Margin=new Thickness(3,12,3,2)};
        profileReset=ProfileAction(Lang.Get("Сбросить аватар"),152,()=>PickProfileFace(-1));profileReset.Height=32;profileReset.FontSize=14;
        DockPanel.SetDock(profileReset,Dock.Right);heading.Children.Add(profileReset);
        heading.Children.Add(ProfileText(Lang.Get("Аватар в лобби"),17,Primer.Text,true));
        profileCaption=ProfileText("",15,ProfileAccent,true);profileCaption.Margin=new Thickness(12,0,0,0);
        heading.Children.Add(profileCaption);body.Children.Add(heading);
        var hint=new DockPanel{Margin=new Thickness(3,0,3,7)};
        profileProgress=ProfileText("",14,ProfileAccent,true);
        DockPanel.SetDock(profileProgress,Dock.Right);hint.Children.Add(profileProgress);
        hint.Children.Add(ProfileText(Lang.Get("Наберите ")+AvatarTarget+Lang.Get(" побед за бойца. Победы в рейтинге и лобби суммируются."),15,ProfileDim));
        body.Children.Add(hint);
        var picker=new System.Windows.Controls.Primitives.UniformGrid{Columns=5,Rows=4,Height=hall?.tourVersion==1?248:264};
        profileChoices=new AvatarChoice[Fighters.Length];
        for(int i=0;i<Fighters.Length;i++){
            portraits.TryGetValue(i,out var photo);
            profileChoices[i]=new AvatarChoice(i,photo,PickProfileFace);
            picker.Children.Add(profileChoices[i].Frame);
        }
        body.Children.Add(picker);
        draftFace=profileFace;
        RefreshProfileAvatars();
        profileWarning=ProfileText("",14,Primer.Line);
        profileWarning.Margin=hall?.tourVersion==1?new Thickness(0,3,0,4):new Thickness(0,8,0,10);
        profileWarning.MinHeight=20;body.Children.Add(profileWarning);
        var actions=new DockPanel();
        profileSave=ProfileAction(Lang.Get("Сохранить"),145,SaveLocalProfile,true);
        DockPanel.SetDock(profileSave,Dock.Right);actions.Children.Add(profileSave);
        var cancel=ProfileAction(Lang.Get("Отмена"),105,()=>CloseProfile());DockPanel.SetDock(cancel,Dock.Right);actions.Children.Add(cancel);
        actions.Children.Add(ProfileText(Lang.Get("Ваш ник, аватар и выбранную страну видят все в лобби."),14,ProfileDim));
        body.Children.Add(actions);
        stage.Children.Add(profileShade);
        profileName.Focus();profileName.SelectAll();
    }

    void SaveLocalProfile(){
        if(profileShade==null||pendingProfile!=null||(Testing&&!ProfileTest)||quitting||closing||account<=0)return;
        if(!ValidProfileFace())return;
        string name=profileName.Text.Trim();
        if(TextPolicy.Blocked(name)){profileWarning.Text=Lang.Get("Уберите запрещённые слова из ника.");profileName.Focus();return;}
        if(!Regex.IsMatch(name,@"\A[A-Za-zА-Яа-яЁё0-9_-]{2,20}\z")){
            profileWarning.Text=Lang.Get("Имя от 2 до 20 символов. Допустимы буквы, цифры, дефис и подчёркивание.");
            profileName.Focus();return;
        }
        if(name==nickname){CommitProfile();return;}
        if(wire==null||current!=null||myTable!=null||offer!=null||IsViewing){
            profileWarning.Text=Lang.Get("Изменить имя можно, когда вы свободны в лобби.");return;
        }
        // Reuse the signed rename action. Lobby.cs saves the name only after acceptance.
        pendingProfile=name;profileSave.IsEnabled=false;profileName.IsReadOnly=true;
        profileWarning.Text=Lang.Get("Проверяем имя в лобби…");
        Post("hello",name);
    }
    void ProfileReply(string name,string error){
        if((Testing&&!ProfileTest)||profileShade==null||pendingProfile==null||pendingProfile!=name)return;
        pendingProfile=null;profileSave.IsEnabled=true;profileName.IsReadOnly=false;
        if(!string.IsNullOrEmpty(error)){profileWarning.Text=error;return;}
        CommitProfile();
    }
    void CommitProfile(){
        if((Testing&&!ProfileTest)||account<=0||profileShade==null)return;
        if(!ValidProfileFace())return;
        bool auto=account!=9&&profileAuto;
        string code=countryChoice.SelectedValue as string;
        if(!Countries.Valid(code))code="";
        if(!WritePreferences(draftFace,auto,code)){
            profileWarning.Text=Lang.Get("Не удалось записать настройки профиля. Проверьте доступ к локальной папке.");
            return;
        }
        ApplyProfile(auto,code);
    }
    bool WritePreferences(int face,bool auto,string code){
        if(account<=0||(Testing&&!ProfileTest))return false;
        string path=ProfilePrefsPath;
        string temporary=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using(var file=File.Open(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            using(var writer=new StreamWriter(file,new UTF8Encoding(false))){
                writer.WriteLine(face.ToString(CultureInfo.InvariantCulture));writer.WriteLine(auto?"1":"0");writer.WriteLine(code);
            }
            if(File.Exists(path))File.Replace(temporary,path,null);else File.Move(temporary,path);
        }catch(Exception e)when(e is IOException||e is UnauthorizedAccessException){
            return false;
        }finally{
            try{if(File.Exists(temporary))File.Delete(temporary);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
        return true;
    }
    void ApplyProfile(bool auto,string code){
        bool changed=profileFace!=draftFace||profileCountry!=code;
        profileCountry=code;
        profileFace=draftFace;profileAuto=auto;
        RefreshProfileAvatars();
        lastTables=rosterStamp=feedStamp="";
        if(!Preview&&connected&&hall!=null){DrawTables();DrawPlayers();DrawChat();}
        if(page=="Ratings"){rankKey=null;RefreshRanking();}
        CloseProfile();
        // Re-announce a saved selection even if the user's name stayed the same.
        if(changed&&connected&&wire!=null&&(current==null||FromHall))Post("hello",nickname);
    }
    bool CloseProfile(){
        if(profileShade==null)return false;
        (profileShade.Parent as Grid)?.Children.Remove(profileShade);
        profileShade=null;countryChoice=null;profileChoices=null;profileName=null;profileId=null;
        profilePortrait=null;profileWarning=profileCaption=profileProgress=null;profileSave=profileReset=null;pendingProfile=null;
        return true;
    }
}
}

