using System;
using System.IO;
using System.Globalization;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Automation;

namespace Next {
internal static class HudOptions {
    // Shared layout with sf3_hud.h. The chat and rematch indicators work without the top bar.
    internal const int Bar=1, Names=2, Flags=4, Ping=8, Rollback=16, Route=32, Chat=64;
    internal const int Ranks=128, Score=256;
    internal const int Countdown=512, Confirmations=1024, Rematch=Countdown|Confirmations;
    const int Legacy=Bar|Names|Flags|Ping|Rollback|Route|Chat, V2=Legacy|Ranks|Score;
    internal const int All=V2|Rematch, BarFields=V2&~(Chat|Bar);
    internal const int Graph=2048, Allowed=All|Graph;
    const string MaskPrefix="v4:";
    internal const string DisabledMask=MaskPrefix+"0";
    static string FileName(string labDir)=>Path.Combine(labDir??Path.Combine(Session.Local,"standalone"),"hud.options");

    static string AheadFile(string labDir)=>Path.Combine(Path.GetDirectoryName(FileName(labDir)),"net-preview.option");
    internal static bool LoadAhead(string labDir){
        try{
            var f=new FileInfo(AheadFile(labDir));
            return f.Exists&&f.Length<=8&&(f.Attributes&FileAttributes.ReparsePoint)==0&&File.ReadAllText(f.FullName).Trim()=="1";
        }catch(Exception e)when(e is IOException||e is UnauthorizedAccessException||e is System.Security.SecurityException){return false;}
    }
    internal static void SaveAhead(string labDir,bool value){
        string path=AheadFile(labDir);
        if((Directory.CreateDirectory(Path.GetDirectoryName(path)).Attributes&FileAttributes.ReparsePoint)!=0||
           (File.Exists(path)&&(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0))throw new IOException();
        WriteOption(path,value?"1":"0");
    }
    static string AutoAcceptFile(string labDir,int account){
        if(account<1||account>8)throw new ArgumentOutOfRangeException(nameof(account));
        string name="profile-"+account.ToString(CultureInfo.InvariantCulture)+".autoaccept";
        return Path.Combine(labDir??Path.Combine(Session.Local,"client"),name);
    }
    internal static bool AutoAccept(string labDir)=>AutoAccept(labDir,1);
    internal static bool AutoAccept(string labDir,int account){
        if(account<1||account>8)return false;
        try{
            var file=new FileInfo(AutoAcceptFile(labDir,account));
            return file.Exists&&file.Length<=8&&(file.Attributes&FileAttributes.ReparsePoint)==0&&
                File.ReadAllText(file.FullName).Trim()=="1";
        }catch(Exception e)when(e is IOException||e is UnauthorizedAccessException||e is System.Security.SecurityException){return false;}
    }
    internal static void SaveAutoAccept(string labDir,bool value,int account=1){
        string path=AutoAcceptFile(labDir,account);
        if((Directory.CreateDirectory(Path.GetDirectoryName(path)).Attributes&FileAttributes.ReparsePoint)!=0||
            (File.Exists(path)&&(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0))
            throw new IOException(Lang.Get("Для профиля нужна обычная папка."));
        WriteOption(path,value?"1":"0");
    }
    static void WriteOption(string path,string content){
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            using(var writer=new StreamWriter(f))writer.WriteLine(content);
            if(File.Exists(path))File.Replace(temp,path,null);
            else File.Move(temp,path);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }

    internal static int ParseMask(string text){
        bool current=text.StartsWith(MaskPrefix,StringComparison.Ordinal);
        bool v2=text.StartsWith("v2:",StringComparison.Ordinal);
        bool v3=text.StartsWith("v3:",StringComparison.Ordinal);
        int allowed=current?Allowed:(v3?All:(v2?V2:Legacy));
        if(current||v3||v2)text=text.Substring(MaskPrefix.Length);
        if(!int.TryParse(text,NumberStyles.None,CultureInfo.InvariantCulture,out int mask)||
            (mask&~allowed)!=0)return 0;
        // v1 lacked grades and scores. v2 already allowed hiding either one.
        if(!current&&!v2&&!v3&&(mask&Bar)!=0)mask|=Ranks|Score;
        // Older versions showed both rematch indicators independently of the bar.
        return current||v3?mask:mask|Rematch;
    }
    internal static int LoadMask(string labDir) {
        // Avoid enabling chat on corrupt settings. The next explicit save repairs the file.
        try{
            var file=new FileInfo(FileName(labDir));
            if(!file.Exists)return All;
            if(file.Length>32||(file.Attributes&FileAttributes.ReparsePoint)!=0)return 0;
            return ParseMask(File.ReadAllText(file.FullName).Trim());
        }catch(Exception e)when(e is IOException||e is UnauthorizedAccessException||e is System.Security.SecurityException){return 0;}
    }
    internal static int SaveMask(string labDir,int original,int value) {
        if(value==original)return value;
        string path=FileName(labDir);
        if((Directory.CreateDirectory(Path.GetDirectoryName(path)).Attributes&FileAttributes.ReparsePoint)!=0||
            (File.Exists(path)&&(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0))
            throw new IOException(Lang.Get("Для настроек эмулятора нужна обычная папка."));
        // Another launcher window can set different options while this draft is open.
        int changed=(original^value)&Allowed;
        int merged=(LoadMask(labDir)&~changed)|(value&changed);
        WriteOption(path,MaskPrefix+merged.ToString(CultureInfo.InvariantCulture));
        return merged;
    }
}

internal sealed partial class Shell {
    void SetupAutoAccept(CheckBox box){
        string hint=Lang.Get("Действует только в поиске матча для этого профиля. Вызовы в лобби вы принимаете вручную.");
        box.IsVisibleChanged+=(sender,args)=>{
            if(!box.IsVisible||Preview)return;
            box.IsEnabled=account>0&&account<9;
            box.IsChecked=HudOptions.AutoAccept(lab,account);
            box.ToolTip=box.IsEnabled?hint:account==9?Lang.Get("Этот профиль доступен только для просмотра."):Lang.Get("Нет свободного профиля");
            emulatorPane.AcceptanceMessage(box.IsEnabled?"":box.ToolTip.ToString(),Primer.Line);
        };
        box.Click+=(sender,args)=>{
            if(Preview||account<1||account>8)return;
            try{
                HudOptions.SaveAutoAccept(lab,box.IsChecked==true,account);
                emulatorPane.AcceptanceMessage(Lang.Get("Настройки сохранены для этого профиля."),Primer.Blue);
            }catch(Exception e)when(e is IOException||e is UnauthorizedAccessException||e is System.Security.SecurityException){
                box.IsChecked=HudOptions.AutoAccept(lab,account);
                emulatorPane.AcceptanceMessage(Lang.Get("Не удалось записать настройки профиля. Проверьте доступ к локальной папке."),Primer.Line);
            }
        };
    }

    sealed partial class EmulatorPane {
        readonly TextBlock acceptNotice=Note("",14,Accent),battleNotice=Note("",13,Dim);
        Button saveHud,cancelHud;
        Border battleFooter;
        Slider delayControl;
        int originalDelay;
        Action persistDelay;
        internal void RefreshDelay(int value){
            if(delayControl==null||(int)delayControl.Value!=originalDelay)return;
            originalDelay=value;
            delayControl.Value=value;
        }
        internal void BindDelay(Slider slider,Action commit){
            delayControl=slider;originalDelay=(int)slider.Value;persistDelay=commit;
            slider.ValueChanged+=(s,e)=>UpdateBattleButtons();
        }
        internal void AcceptanceMessage(string text,string color){
            acceptNotice.Text=text;acceptNotice.Foreground=BrushOf(color);
        }
        StackPanel BuildAcceptance(Action<CheckBox> setup){
            var section=new StackPanel{Margin=new Thickness(24,22,24,16)};
            section.Children.Add(ProfileText(Lang.Get("Поиск матча"),19,White,true));
            var body=new StackPanel();
            var caption=Lang.Get("Автоматически принимать найденный матч");
            var toggle=new CheckBox{Content=Note(caption,16,White),VerticalContentAlignment=VerticalAlignment.Center,
                HorizontalContentAlignment=HorizontalAlignment.Stretch,Padding=new Thickness(9,0,0,0)};
            Identify(toggle,"autoAccept",caption);setup(toggle);
            body.Children.Add(toggle);
            var help=Note(Lang.Get("Действует только в поиске матча для этого профиля. Вызовы в лобби вы принимаете вручную."),14);
            help.Margin=new Thickness(26,9,0,0);body.Children.Add(help);
            var frame=Box(body,Primer.Canvas,18,18);
            frame.CornerRadius=new CornerRadius(7);frame.Margin=new Thickness(0,16,0,14);
            frame.BorderThickness=new Thickness(1);frame.BorderBrush=BrushOf(Primer.Border);
            section.Children.Add(frame);
            var state=new StackPanel();
            void Summary(){
                state.Children.Clear();
                foreach(bool search in new[]{true,false}){
                    var row=new DockPanel{Height=48};
                    bool auto=search&&toggle.IsChecked==true;
                    Pin(row,ProfileText(Lang.Get(auto?"Автоматически":"Вручную"),14,auto?Accent:White,true),Dock.Right);
                    row.Children.Add(Note(Lang.Get(search?"Рейтинговый матч":"Вызов на бой"),14));
                    state.Children.Add(new Border{Child=row,BorderThickness=new Thickness(0,0,0,1),BorderBrush=BrushOf(Primer.Border)});
                }
            }
            toggle.Checked+=(s,e)=>Summary();toggle.Unchecked+=(s,e)=>Summary();Summary();
            section.Children.Add(state);
            acceptNotice.Margin=new Thickness(0,18,0,0);
            AutomationProperties.SetLiveSetting(acceptNotice,AutomationLiveSetting.Polite);
            section.Children.Add(acceptNotice);
            return section;
        }
        StackPanel AcceptanceGuide(){
            var panel=GuideColumn(Lang.Get("Принятие матча"));
            panel.Children.Add(Note(Lang.Get("Вы можете принять или отклонить найденный матч."),14));
            Tip(panel,Lang.Get("Автоматически"),Lang.Get("После запуска поиска игра начнётся, когда оба игрока примут матч."));
            Tip(panel,Lang.Get("Лобби"),Lang.Get("Вызовы других игроков всегда требуют подтверждения."));
            return panel;
        }
        void SetupBattleFooter(DockPanel body){
            var actions=new DockPanel{Height=58};
            battleFooter=Box(actions,Primer.Control,22);
            Pin(body,battleFooter,Dock.Bottom);
            saveHud=Command(Lang.Get("Сохранить"),142,SaveBattle,true);
            saveHud.Margin=new Thickness(0);Identify(saveHud,"hud_save",Lang.Get("Сохранить"));
            Pin(actions,saveHud,Dock.Right);
            cancelHud=Command(Lang.Get("Отменить"),128,()=>{
                hudDraft=hudSaved;
                delayControl.Value=originalDelay;
                runAhead.IsChecked=originalAhead;
                RenderHud();UpdateBattleButtons();
            });
            Identify(cancelHud,"hud_cancel",Lang.Get("Отменить"));Pin(actions,cancelHud,Dock.Right);
            var resetHud=Command(Lang.Get("Сбросить"),136,()=>{
                hudDraft=HudOptions.All;delayControl.Value=-1;runAhead.IsChecked=false;
                RenderHud();UpdateBattleButtons();
            });
            Identify(resetHud,"hud_reset",Lang.Get("Сбросить"));Pin(actions,resetHud,Dock.Left);
            AutomationProperties.SetLiveSetting(battleNotice,AutomationLiveSetting.Polite);
            actions.Children.Add(battleNotice);
        }
        void SetBattleVisible(bool active)=>battleFooter.Visibility=active?Visibility.Visible:Visibility.Collapsed;
        readonly CheckBox runAhead=new CheckBox{Margin=new Thickness(0,14,0,12),VerticalContentAlignment=VerticalAlignment.Center};
        bool originalAhead;
        void ReadBattleSettings(){
            originalAhead=!preview&&HudOptions.LoadAhead(hudLab);
            runAhead.IsChecked=originalAhead;
            hudDraft=hudSaved=preview?HudOptions.All:HudOptions.LoadMask(hudLab);
            RenderHud();UpdateBattleButtons();
        }
        void UpdateBattleButtons(){
            bool dirty=(runAhead.IsChecked==true)!=originalAhead||hudDraft!=hudSaved||(delayControl!=null&&(int)delayControl.Value!=originalDelay);
            saveHud.IsEnabled=cancelHud.IsEnabled=dirty;
            battleNotice.Foreground=BrushOf(Dim);
            battleNotice.Text=dirty?Lang.Get("Сохраните изменения перед следующим запуском игры."):"";
        }
        void SaveBattle(){
            if(preview||!saveHud.IsEnabled)return;
            try{
                if((runAhead.IsChecked==true)!=originalAhead){
                    HudOptions.SaveAhead(hudLab,runAhead.IsChecked==true);
                    originalAhead=runAhead.IsChecked==true;
                }
                hudDraft=hudSaved=HudOptions.SaveMask(hudLab,hudSaved,hudDraft);
                if(originalDelay!=(int)delayControl.Value){
                    persistDelay();
                    originalDelay=(int)delayControl.Value;
                }
                RenderHud();UpdateBattleButtons();
                battleNotice.Foreground=BrushOf(Accent);
                battleNotice.Text=Lang.Get("Настройки боя сохранены.");
            }catch(Exception e)when(DiskError(e)){
                battleNotice.Foreground=BrushOf(Warning);battleNotice.Text=Lang.Get("Настройки не сохранены.");
            }
        }
        readonly string hudLab;
        int hudDraft=HudOptions.All,hudSaved=HudOptions.All;
        readonly StackPanel hudLeft=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Left};
        readonly StackPanel hudRight=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        readonly StackPanel hudStats=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
        readonly StackPanel hudKeys=new StackPanel();
        readonly Dictionary<int,Button[]> hudButtons=new Dictionary<int,Button[]>();

        StackPanel BuildHud(StackPanel delay){
            var panel=new StackPanel{Margin=new Thickness(24,18,24,16)};
            panel.Children.Add(ProfileText(Lang.Get("Предпросмотр"),14,Dim,true));
            var strip=new Grid{Height=48};
            Identify(strip,"hud_preview",Lang.Get("Верхняя панель"));
            strip.Children.Add(hudLeft);strip.Children.Add(hudStats);strip.Children.Add(hudRight);
            var previewBox=Box(strip,Primer.Canvas,16);
            previewBox.CornerRadius=new CornerRadius(5);previewBox.BorderBrush=BrushOf(Primer.Border);
            previewBox.BorderThickness=new Thickness(1);previewBox.Margin=new Thickness(0,8,0,12);
            panel.Children.Add(previewBox);

            void AddOption(int bit,string id,string label){
                var row=new DockPanel{MinHeight=42};
                var buttons=new Button[2];
                hudButtons.Add(bit,buttons);
                var pair=new UniformGrid{Columns=2,Width=230,VerticalAlignment=VerticalAlignment.Center};
                Pin(row,pair,Dock.Right);
                for(int j=0;j<2;j++){
                    bool enable=j==1;
                    string option=Lang.Get(enable?"Вкл.":"Выкл.");
                    var b=Command(option,0,()=>{
                        if(draft==null||rendering)return;
                        hudDraft=enable?hudDraft|bit:hudDraft&~bit;
                        Render();
                    });
                    b.Width=double.NaN;b.Margin=new Thickness(enable?4:0,0,enable?0:4,0);
                    Identify(b,"hud_"+id+"_"+j,label+" · "+option);
                    buttons[j]=b;pair.Children.Add(b);
                }
                bool secondary=(bit&HudOptions.BarFields)!=0;
                var name=ProfileText(label,secondary?14:15,White,!secondary);
                if((bit&(HudOptions.Rematch|HudOptions.Graph))!=0)name.TextWrapping=TextWrapping.Wrap;
                name.Margin=new Thickness(secondary?20:0,0,10,0);
                row.Children.Add(name);
                panel.Children.Add(new Border{Child=row,BorderBrush=BrushOf(secondary?Primer.Raised:Primer.Border),
                    BorderThickness=new Thickness(0,bit==HudOptions.Bar?0:1,0,0)});
            }
            AddOption(HudOptions.Bar,"bar",Lang.Get("Верхняя панель"));
            AddOption(HudOptions.Names,"names",Lang.Get("Ники игроков"));
            AddOption(HudOptions.Flags,"flags",Lang.Get("Флаги стран"));
            AddOption(HudOptions.Ranks,"ranks",Lang.Get("Ранги игроков"));
            AddOption(HudOptions.Score,"score",Lang.Get("Счёт серии"));
            AddOption(HudOptions.Ping,"ping",Lang.Get("Пинг и потери пакетов"));
            AddOption(HudOptions.Rollback,"rollback",Lang.Get("Кадры отката (RB)"));
            AddOption(HudOptions.Route,"route",Lang.Get("Тип соединения"));
            AddOption(HudOptions.Graph,"graph",Lang.Get("График связи и откатов"));
            AddOption(HudOptions.Chat,"chat",Lang.Get("Чат с соперником"));
            AddOption(HudOptions.Countdown,"countdown",Lang.Get("Таймер реванша"));
            AddOption(HudOptions.Confirmations,"confirmations",Lang.Get("Кто подтвердил реванш"));
            panel.Children.Add(delay);
            string aheadLabel=Lang.Get("Сетевой Run-Ahead · 1 кадр");
            runAhead.Content=Note(aheadLabel,15,White);
            runAhead.ToolTip=Lang.Get("Показывает предполагаемый следующий кадр. Повышает нагрузку на процессор.");
            Identify(runAhead,"online_run_ahead",aheadLabel);
            runAhead.Checked+=(s,e)=>UpdateBattleButtons();
            runAhead.Unchecked+=(s,e)=>UpdateBattleButtons();
            panel.Children.Add(runAhead);
            return panel;
        }
        StackPanel HudGuide(){
            var guide=GuideColumn(Lang.Get("Чат с соперником"));
            void Shortcut(string key,string action){
                var row=new DockPanel{MinHeight=37};
                var text=ProfileText(key,13,Primer.Heading,true);
                text.TextAlignment=TextAlignment.Center;
                var cap=Box(text,Primer.Control,4);
                cap.BorderBrush=BrushOf(Primer.Border);cap.BorderThickness=new Thickness(1,1,1,2);
                cap.Width=58;cap.Height=28;cap.Margin=new Thickness(0,0,12,0);cap.CornerRadius=new CornerRadius(4);
                Pin(row,cap,Dock.Left);row.Children.Add(Note(action,14,White));hudKeys.Children.Add(row);
            }
            Shortcut("F8",Lang.Get("Открыть чат"));
            Shortcut("Enter",Lang.Get("Отправить"));
            Shortcut("Esc",Lang.Get("Отменить"));
            hudKeys.Margin=new Thickness(0,0,0,10);guide.Children.Add(hudKeys);
            guide.Children.Add(Note(Lang.Get("До 160 знаков. Сообщения видны только вам и сопернику. Бой не останавливается.")));
            Tip(guide,Lang.Get("После боя"),Lang.Get("Для реванша у обоих игроков есть 10 секунд. Нажмите удар или Start. Если кто-то не подтвердит, матч завершится без штрафа. Даже со скрытым таймером игра и отсчёт продолжаются."));
            Tip(guide,Lang.Get("Кадры отката (RB)"),Lang.Get("Максимальный откат за последние 60 кадров."));
            Tip(guide,Lang.Get("Тип соединения"),Lang.Get("P2P — напрямую. Relay — через сервер."));
            var hint=Note(Lang.Get("Сохраните изменения. Они применятся со следующего сетевого матча."),13.5,Primer.MenuActive);
            hint.Margin=new Thickness(0,22,0,0);
            guide.Children.Add(hint);
            return guide;
        }
        void RenderHud(){
            bool On(int bit)=>(hudDraft&bit)!=0;
            bool bar=On(HudOptions.Bar);
            foreach(var pair in hudButtons){
                bool selected=On(pair.Key);
                for(int j=0;j<2;j++){
                    var b=pair.Value[j];
                    b.IsEnabled=bar||(pair.Key&HudOptions.BarFields)==0;
                    Mark(b,selected==(j==1));
                    AutomationProperties.SetItemStatus(b,Lang.Get(selected?"Вкл.":"Выкл."));
                }
            }
            hudKeys.Opacity=On(HudOptions.Chat)?1:.45;
            hudLeft.Children.Clear();hudRight.Children.Clear();hudStats.Children.Clear();
            if(!bar||(hudDraft&HudOptions.BarFields)==0){
                hudStats.Children.Add(ProfileText(Lang.Get("Выкл."),14,Dim));return;
            }
            if(On(HudOptions.Flags))hudLeft.Children.Add(CountryFlag("JP",25));
            if(On(HudOptions.Ranks))hudLeft.Children.Add(NameTier(1500,20));
            if(On(HudOptions.Names)){
                hudLeft.Children.Add(ProfileText("Player_1",16,Accent,true));
                hudRight.Children.Add(ProfileText("Player_2",16,Pink,true));
            }
            if(On(HudOptions.Ranks))hudRight.Children.Add(NameTier(10000,20,6));
            if(On(HudOptions.Flags)){
                var right=CountryFlag("BR",25);right.Margin=new Thickness(6,0,0,0);hudRight.Children.Add(right);
            }
            void Metric(string value,string color){
                if(hudStats.Children.Count>0)hudStats.Children.Add(ProfileText("   |   ",14,Primer.Subtle));
                hudStats.Children.Add(ProfileText(value,15,color,true));
            }
            Border ScoreBox(string value,string color,string fill){
                var label=ProfileText(value,16,color,true);
                label.TextAlignment=TextAlignment.Center;
                var box=Box(label,fill,3);
                box.Width=34;box.Height=28;box.Margin=new Thickness(18,0,18,0);box.CornerRadius=new CornerRadius(4);
                return box;
            }
            // The preview is from P1's seat. FBNeo mirrors the metrics for P2.
            if(On(HudOptions.Rollback))Metric("RB 2",Primer.MenuActive);
            if(On(HudOptions.Route))Metric("P2P",White);
            if(On(HudOptions.Ping))Metric("42 ms","#79E5BC");
            if(On(HudOptions.Score)){
                hudStats.Children.Insert(0,ScoreBox("2",Accent,"#20364B"));
                hudStats.Children.Add(ScoreBox("1",Pink,"#462933"));
            }
        }

        void CheckHud(Action<string> capture){
            Show(Hud);
            capture("hud-settings-0920");
            void Click(int bit,int value)=>hudButtons[bit][value].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(HudOptions.ParseMask("127")!=HudOptions.All||
                HudOptions.ParseMask("v2:511")!=HudOptions.All||
                HudOptions.ParseMask("v2:1")!=(HudOptions.Bar|HudOptions.Rematch)||
                HudOptions.ParseMask("0")!=HudOptions.Rematch||
                HudOptions.ParseMask(HudOptions.DisabledMask)!=0||
                HudOptions.ParseMask("v3:512")!=HudOptions.Countdown||
                HudOptions.ParseMask("v3:1024")!=HudOptions.Confirmations||
                HudOptions.ParseMask("v2:512")!=0||HudOptions.ParseMask("v3:2048")!=0)
                throw new InvalidDataException("HUD mask migration");
            if(HudOptions.ParseMask("v4:2048")!=HudOptions.Graph||HudOptions.ParseMask("v4:4095")!=HudOptions.Allowed||
               HudOptions.ParseMask("v4:4096")!=0)throw new InvalidDataException("HUD graph mask");
            if(hudButtons.Count!=12||hudLeft.Children.Count!=3||hudRight.Children.Count!=3||hudStats.Children.Count!=7)
                throw new InvalidDataException("HUD preview");
            foreach(int bit in hudButtons.Keys){
                if(bit==HudOptions.Bar||bit==HudOptions.Graph)continue;
                Click(bit,0);
                if(hudDraft!=(HudOptions.All^bit)||!saveHud.IsEnabled||save.IsEnabled||
                    (bit==HudOptions.Ranks&&(hudLeft.Children.Count!=2||hudRight.Children.Count!=2))||
                    (bit==HudOptions.Score&&hudStats.Children.Count!=5))throw new InvalidDataException("HUD option "+bit);
                Click(bit,1);
            }
            Click(HudOptions.Graph,1);
            if(hudDraft!=HudOptions.Allowed||!saveHud.IsEnabled)throw new InvalidDataException("Graph toggle");
            Click(HudOptions.Graph,0);
            Click(HudOptions.Bar,0);
            if(!hudButtons[HudOptions.Graph][1].IsEnabled)throw new InvalidDataException("Graph without HUD");
            if(hudButtons[HudOptions.Names][1].IsEnabled||hudButtons[HudOptions.Ranks][1].IsEnabled||
                hudButtons[HudOptions.Score][1].IsEnabled||!hudButtons[HudOptions.Chat][0].IsEnabled||hudLeft.Children.Count!=0)
                throw new InvalidDataException("HUD master");
            if(!hudButtons[HudOptions.Countdown][0].IsEnabled||!hudButtons[HudOptions.Confirmations][0].IsEnabled)
                throw new InvalidDataException("Rematch controls depend on the bar");
            Click(HudOptions.Countdown,0);
            if((hudDraft&HudOptions.Rematch)!=HudOptions.Confirmations)
                throw new InvalidDataException("Rematch clock");
            Click(HudOptions.Confirmations,0);
            if((hudDraft&HudOptions.Rematch)!=0)throw new InvalidDataException("Rematch both hidden");
            Click(HudOptions.Countdown,1);
            if((hudDraft&HudOptions.Rematch)!=HudOptions.Countdown)
                throw new InvalidDataException("Rematch confirmations");
            Click(HudOptions.Chat,0);
            if((hudDraft&(HudOptions.Chat|HudOptions.Bar))!=0)throw new InvalidDataException("HUD chat");
            cancelHud.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(hudDraft!=HudOptions.All||saveHud.IsEnabled||!hudButtons[HudOptions.Names][1].IsEnabled)
                throw new InvalidDataException("HUD cancel");
        }
    }
}
}
