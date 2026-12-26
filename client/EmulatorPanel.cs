using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace Next {
internal sealed partial class Shell {
    EmulatorPane emulatorPane;
    internal Action<EmulatorOptions> ControlsChanged {get;set;}

    void InitEmulatorPanel(){
        On("AppearanceDone",()=>{Save();GoBack();});
        emulatorPane=new EmulatorPane(Q<Grid>("Options"),Q<StackPanel>("LauncherOptions"),
            Q<StackPanel>("AppearanceOptions"),Q<StackPanel>("RosterOptions"),
            Q<StackPanel>("BattleDelay"),SetupAutoAccept,
            ()=>Preview?new EmulatorOptions():EmulatorOptions.Load(lab),
            ()=>{if(!Preview){Save();LaunchStandalone();}},Preview,lab,StartControlTest,i=>portraits.TryGetValue(i,out var face)?face:neutralPortrait);
        emulatorPane.BindDelay(D("Delay"),CommitDelay);
        if(Normal){
            Loaded+=(s,e)=>emulatorPane.MonitorControllers(this,opt=>ControlsChanged?.Invoke(opt));
            Closed+=(s,e)=>emulatorPane.StopMonitoring();
        }
    }
    void ShowEmulatorPanel(){
        emulatorPane.RefreshDelay(CurrentDelay());
        emulatorPane.Open();
    }
    internal bool IsBindingControl=>emulatorPane?.IsBinding==true;
    bool CancelEmulatorBinding()=>emulatorPane!=null&&emulatorPane.CancelBinding();
    void CheckEmulatorPanel(){if(Preview)emulatorPane.Check(Capture);}

    // A draft belongs to this window. Opening another tab won't discard unsaved bindings.
    sealed partial class EmulatorPane {
        const string White=Primer.Text,Dim=Primer.Muted,Accent=Primer.Blue,Pink="#FFB5C4",Warning=Primer.Line;
        static readonly string Video=Lang.Get("Видео"),Audio=Lang.Get("Звук"),Keys=Lang.Get("Управление"),Emulation=Lang.Get("Эмуляция"),Ui=Lang.Get("Интерфейс");
        static readonly string Client=Lang.Get("Клиент"),Appearance=Lang.Get("Оформление"),Hud=Lang.Get("Бой"),AcceptPage=Lang.Get("Принятие матча");
        static readonly Dictionary<string,string> pageIds=new Dictionary<string,string>{{Video,"video"},{Audio,"audio"},
            {Keys,"keys"},{Emulation,"emulation"},{Ui,"interface"},{Client,"client"},{Appearance,"appearance"},{Hud,"hud"},{AcceptPage,"accept"}};
        readonly Style choiceStyle=(Style)XamlReader.Parse(PracticePanel.ChoiceTemplate);
        readonly Func<EmulatorOptions> read;
        readonly Action launch;
        readonly bool preview;
        readonly TextBlock notice=ProfileText("",13,Dim);
        readonly Grid panels=new Grid();
        readonly StackPanel menu=new StackPanel{Orientation=Orientation.Horizontal};
        readonly StackPanel emulatorMenu=new StackPanel{Orientation=Orientation.Horizontal};
        readonly Border emulatorHeader,emulatorFooter;
        readonly Button emulatorTab;
        string selectedEmulatorPage=Video;
        readonly Dictionary<string,Button> tabs=new Dictionary<string,Button>();
        readonly Dictionary<string,UIElement> pages=new Dictionary<string,UIElement>();
        readonly Dictionary<string,Action<int>> displays=new Dictionary<string,Action<int>>();
        readonly Button[,] bindings=new Button[2,EmulatorOptions.Actions.Length];
        readonly Button[] presets=new Button[4];
        readonly Button revert,save,start;
        readonly ComboBox[] layouts=new ComboBox[2];
        readonly Button[,] motion=new Button[2,2];
        readonly Button[] pickPad=new Button[2];
        readonly HashSet<int> conflicts=new HashSet<int>();
        EmulatorOptions draft;
        int[] baseline;
        int bindSide,bindIndex;
        internal bool IsBinding=>bindSide!=0;
        bool rendering,applySet;

        static void Identify(DependencyObject target,string id,string label){
            AutomationProperties.SetAutomationId(target,"Emulator_"+id);
            AutomationProperties.SetName(target,label);
        }
        static void Pin(DockPanel parent,UIElement child,Dock side){
            DockPanel.SetDock(child,side);parent.Children.Add(child);
        }
        static Border Box(UIElement child,string bg,int x,int y=0){
            return new Border{Child=child,Background=BrushOf(bg),Padding=new Thickness(x,y,x,y)};
        }
        static Button Command(string name,int width,Action run,bool primary=false){
            var b=ProfileAction(name,width,run,primary);
            b.Height=34;b.FontSize=13.5;b.Margin=new Thickness(0,0,9,0);
            b.Padding=new Thickness(7,0,7,0);
            return b;
        }
        static TextBlock Note(string text,double size=13.5,string color=Dim){
            var t=ProfileText(text,size,color);
            t.TextTrimming=TextTrimming.None;t.TextWrapping=TextWrapping.Wrap;t.LineHeight=size+6;
            return t;
        }
        static void Mark(Button b,bool active){
            b.Foreground=BrushOf(active?Accent:Primer.Text);
            b.BorderBrush=active?BrushOf(Accent):BrushOf(Primer.Border);
            b.Background=active?BrushOf(Primer.Raised):BrushOf(Primer.Control);
        }

        internal EmulatorPane(Grid root,StackPanel launcher,StackPanel appearance,StackPanel roster,StackPanel delay,Action<CheckBox> setupAccept,
            Func<EmulatorOptions> load,Action run,bool isPreview,string labDir,Action<string,int> fight,Func<int,ImageSource> portrait){
            read=load;launch=run;preview=isPreview;hudLab=labDir;
            root.Children.Remove(launcher);root.Children.Remove(delay);
            root.Children.Remove(appearance);root.Children.Remove(roster);
            var body=new DockPanel();
            var shell=Box(body,Primer.Panel,0);
            shell.CornerRadius=new CornerRadius(8);shell.BorderBrush=BrushOf(Primer.Border);shell.BorderThickness=new Thickness(1);
            root.Children.Add(shell);
            var header=new DockPanel{Height=56};
            Pin(body,Box(header,Primer.Control,22),Dock.Top);
            var title=ArcadeTitle(Lang.Get("Настройки"),19);
            title.Margin=new Thickness(0,0,28,0);
            Pin(header,title,Dock.Left);
            start=Command(Lang.Get("Открыть эмулятор"),174,()=>{if(SaveDraft())launch();},true);
            start.Margin=new Thickness(0);start.ToolTip=Lang.Get("Сохранить параметры FBNeo и запустить игру");
            Identify(start,"launch",Lang.Get("Открыть эмулятор"));Pin(header,start,Dock.Right);
            header.Children.Add(menu);
            emulatorHeader=Box(emulatorMenu,Primer.Surface,22);
            emulatorHeader.BorderBrush=BrushOf(Primer.Border);
            emulatorHeader.BorderThickness=new Thickness(0,0,0,1);
            Pin(body,emulatorHeader,Dock.Top);

            var footer=new DockPanel{Height=58};
            emulatorFooter=Box(footer,Primer.Control,22);
            Pin(body,emulatorFooter,Dock.Bottom);
            save=Command(Lang.Get("Сохранить FBNeo"),154,()=>SaveDraft(),true);
            save.Margin=new Thickness(0);Identify(save,"save",Lang.Get("Сохранить настройки эмулятора"));Pin(footer,save,Dock.Right);
            revert=Command(Lang.Get("Отменить"),106,LoadDraft);
            revert.ToolTip=Lang.Get("Загрузить сохранённые настройки FBNeo");
            Identify(revert,"restore",Lang.Get("Отменить изменения"));Pin(footer,revert,Dock.Right);
            var reset=Command(Lang.Get("Сбросить FBNeo"),150,()=>{
                draft.Reset();ClearMapSelection();applySet=true;Render();
            });
            reset.ToolTip=Lang.Get("Вернуть исходные параметры эмулятора и клавиш. Нажмите «Сохранить», чтобы применить.");
            Identify(reset,"reset",Lang.Get("Сбросить настройки FBNeo"));Pin(footer,reset,Dock.Left);
            notice.Margin=new Thickness(8,0,12,0);
            notice.TextWrapping=TextWrapping.Wrap;
            AutomationProperties.SetLiveSetting(notice,AutomationLiveSetting.Polite);
            footer.Children.Add(notice);
            SetupBattleFooter(body);
            body.Children.Add(panels);

            AddFields(Video);AddFields(Audio);
            AddPage(Keys,BuildKeys(),KeyGuide(fight,portrait));
            AddFields(Emulation);AddFields(Ui);
            AddPage(Client,BuildClient(launcher),Guide(Client));
            emulatorTab=Navigation(Lang.Get("Эмулятор"),"tabFBNeo",()=>Show(selectedEmulatorPage),false);
            menu.Children.Add(emulatorTab);
            AddPage(Hud,BuildHud(delay),HudGuide());
            AddPage(AcceptPage,BuildAcceptance(setupAccept),AcceptanceGuide());
            // Keep the existing automation IDs, including those for battle and acceptance.
            AddPage(Appearance,appearance,roster);
            Show(Client);
        }

        static Button Navigation(string name,string id,Action select,bool secondary){
            var tab=Command(name,0,select);
            tab.Height=secondary?42:55;tab.Width=double.NaN;tab.Margin=new Thickness(0);
            tab.FontSize=secondary?13.5:15;tab.BorderThickness=new Thickness(0,0,0,3);
            double inset=secondary?14:18;
            tab.Padding=new Thickness(inset,0,inset,0);
            Identify(tab,id,name);return tab;
        }
        static bool IsEmulatorPage(string group)=>group!=Client&&group!=Appearance&&group!=Hud&&group!=AcceptPage;
        void AddPage(string group,UIElement content,FrameworkElement side){
            bool secondary=IsEmulatorPage(group);
            var tab=Navigation(group,"tab"+tabs.Count,()=>Show(group),secondary);
            tabs.Add(group,tab);
            if(group==Appearance)menu.Children.Insert(1,tab);
            else (secondary?emulatorMenu:menu).Children.Add(tab);
            var page=new Grid();
            page.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(7,GridUnitType.Star)});
            page.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(3,GridUnitType.Star),MinWidth=320,MaxWidth=520});
            // Both columns scroll independently. Keep the tabs and action bar in view.
            side.Margin=new Thickness(22,18,22,18);
            var main=Scroll(content);
            var guide=Scroll(side);
            Identify(main,"content_"+pageIds[group],group);
            Identify(guide,"guide_"+pageIds[group],Lang.Get("Подсказки · ")+group);
            var rail=Box(guide,Primer.Canvas,0);
            Grid.SetColumn(rail,1);
            page.Children.Add(main);page.Children.Add(rail);
            panels.Children.Add(page);pages.Add(group,page);
        }
        void Show(string group){
            CancelBinding();
            bool emulator=IsEmulatorPage(group);
            if(emulator)selectedEmulatorPage=group;
            emulatorHeader.Visibility=emulatorFooter.Visibility=start.Visibility=emulator?Visibility.Visible:Visibility.Collapsed;
            MarkTab(emulatorTab,emulator,MenuAccent);
            SetBattleVisible(group==Hud);
            foreach(var pair in tabs){
                bool selected=pair.Key==group;
                MarkTab(pair.Value,selected,IsEmulatorPage(pair.Key)?TabAccent:MenuAccent);
                pages[pair.Key].Visibility=selected?Visibility.Visible:Visibility.Collapsed;
            }
        }
        static ScrollViewer Scroll(UIElement content){
            return new ScrollViewer{Content=content,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,HorizontalContentAlignment=HorizontalAlignment.Stretch,
                VerticalContentAlignment=VerticalAlignment.Stretch,
                CanContentScroll=false,Focusable=false};
        }
        void AddFields(string group){
            var fields=EmulatorOptions.Fields.Where(f=>f.Group==group).ToArray();
            if(fields.Length==0)return;
            var list=new Grid{Margin=new Thickness(24,5,24,5)};
            foreach(var f in fields){
                var row=new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(3,GridUnitType.Star)});
                row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(2,GridUnitType.Star),MinWidth=232,MaxWidth=600});
                FrameworkElement control;
                if(f.Id=="nAudVolume"){
                    var volume=new DockPanel();
                    var level=ProfileText("",14,Accent,true);level.Width=56;level.TextAlignment=TextAlignment.Right;
                    Pin(volume,level,Dock.Right);
                    var slider=new Slider{Minimum=0,Maximum=f.Choices.Length-1,TickFrequency=1,
                        IsSnapToTickEnabled=true,SmallChange=1,LargeChange=2,VerticalAlignment=VerticalAlignment.Center};
                    Identify(slider,f.Id,f.Label);
                    slider.ValueChanged+=(s,e)=>{if(!rendering)SetField(f.Id,(int)Math.Round(slider.Value));};
                    displays.Add(f.Id,i=>{slider.Value=i;level.Text=f.Choices[i];});
                    volume.Children.Add(slider);control=volume;
                }else if(f.Choices.Length==2&&f.Choices.All(x=>x.Length<=13)){
                    var pair=new UniformGrid{Columns=2};
                    Button left=Command(f.Choices[0],0,()=>SetField(f.Id,0));
                    Button right=Command(f.Choices[1],0,()=>SetField(f.Id,1));
                    left.Width=right.Width=double.NaN;right.Margin=new Thickness(4,0,0,0);left.Margin=new Thickness(0,0,4,0);
                    Identify(left,f.Id+"_0",f.Label+" "+f.Choices[0]);
                    Identify(right,f.Id+"_1",f.Label+" "+f.Choices[1]);
                    pair.Children.Add(left);pair.Children.Add(right);
                    displays.Add(f.Id,i=>{Mark(left,i==0);Mark(right,i==1);});
                    control=pair;
                }else{
                    var combo=new ComboBox{Style=choiceStyle,ItemsSource=f.Choices,Height=33};
                    Identify(combo,f.Id,f.Label);
                    combo.SelectionChanged+=(s,e)=>{if(!rendering&&combo.SelectedIndex>=0)SetField(f.Id,combo.SelectedIndex);};
                    displays.Add(f.Id,i=>combo.SelectedIndex=i);control=combo;
                }
                control.VerticalAlignment=VerticalAlignment.Center;control.ToolTip=f.Hint;
                Grid.SetColumn(control,1);row.Children.Add(control);
                var names=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,1,14,1)};
                names.Children.Add(ProfileText(f.Label,14,White,true));
                if(!string.IsNullOrEmpty(f.Hint))names.Children.Add(Note(f.Hint,12.5));
                row.Children.Add(names);
                var line=new Border{Child=row,BorderBrush=BrushOf(Primer.Raised)};
                if(list.Children.Count>0)line.BorderThickness=new Thickness(0,1,0,0);
                Grid.SetRow(line,list.RowDefinitions.Count);
                list.RowDefinitions.Add(new RowDefinition{MinHeight=43,MaxHeight=90});
                list.Children.Add(line);
            }
            AddPage(group,list,group==Video?PresetGuide():Guide(group));
        }
        void SetField(string id,int value){
            if(rendering||draft==null||draft[id]==value)return;
            draft[id]=value;
            if(id=="nInputSelect")ClearMapSelection();
            Render();
        }

        static StackPanel GuideColumn(string title){
            var guide=new StackPanel{VerticalAlignment=VerticalAlignment.Top};
            var label=ProfileText(title,17,White,true);label.Margin=new Thickness(0,0,0,9);
            guide.Children.Add(label);
            return guide;
        }
        static void Tip(StackPanel guide,string title,string hint){
            var heading=ProfileText(title,14,Accent,true);heading.Margin=new Thickness(0,15,0,4);
            guide.Children.Add(heading);guide.Children.Add(Note(hint));
        }
        internal readonly TextBlock emulatorHealth=Note("",13);
        StackPanel PresetGuide(){
            var guide=GuideColumn(Lang.Get("Пресеты графики"));
            guide.Children.Add(Note(Lang.Get("Меняют только видео. Настройки звука и клавиш сохранятся.")));
            string[] names={Lang.Get("Аркада"),Lang.Get("Низкая задержка"),Lang.Get("Сглаживание"),Lang.Get("ЭЛТ")};
            string[] hints={Lang.Get("D3D11 · точечный фильтр · экран 4:3"),Lang.Get("Без VSync · VRR при поддержке"),Lang.Get("Линейная фильтрация при масштабировании."),Lang.Get("Фильтр CRT 3×3")};
            for(int i=0;i<names.Length;i++){
                int index=i;
                var b=Command(names[i],0,()=>{draft.Preset(index);applySet=true;Render();});
                b.Width=double.NaN;b.Height=double.NaN;b.MinHeight=65;b.Margin=new Thickness(0,11,0,0);
                b.Padding=new Thickness(12,7,12,7);
                b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                var caption=new StackPanel();
                // The shared button template centers content. Align all preset labels to the same inset.
                b.SizeChanged+=(sender,e)=>caption.Width=Math.Max(0,e.NewSize.Width-28);
                var title=ProfileText(names[i],14,White,true);title.ClearValue(TextBlock.ForegroundProperty);
                caption.Children.Add(title);
                caption.Children.Add(Note(hints[i],12.5));
                b.Content=caption;Identify(b,"preset"+i,names[i]);
                presets[i]=b;guide.Children.Add(b);
            }
            emulatorHealth.Margin=new Thickness(0,20,0,0);
            guide.Children.Add(emulatorHealth);
            return guide;
        }

        StackPanel Guide(string group){
            var guide=GuideColumn(group==Audio?Lang.Get("Звук в игре"):group==Emulation?Lang.Get("Режимы работы"):group==Ui?Lang.Get("Окно FBNeo"):Lang.Get("В клиенте SF3 Next"));
            string link=null,label=null;
            switch(pageIds[group]){
                case "audio":
                    Tip(guide,Lang.Get("Звук FBNeo"),Lang.Get("Эти параметры относятся к звуку самой игры. Изменения вступят в силу при следующем запуске."));
                    link=Client;label=Lang.Get("Настроить музыку");break;
                case "emulation":
                    Tip(guide,Lang.Get("Только офлайн"),Lang.Get("Эти параметры действуют в обычной локальной игре. В тренировке и сетевом матче они не применяются."));
                    Tip(guide,Lang.Get("Сетевой матч"),Lang.Get("Задержка ввода GGPO задаётся отдельно. Её можно изменить до начала следующего матча."));
                    link=Hud;label=Lang.Get("Задержка GGPO");break;
                case "interface":
                    Tip(guide,Lang.Get("Настройки FBNeo"),Lang.Get("Чтобы проверить изменения, откройте эмулятор кнопкой в правом верхнем углу."));
                    Tip(guide,Lang.Get("Управление"),Lang.Get("Для настройки кнопок обоих игроков перейдите к раскладкам клавиатуры и геймпадов."));
                    link=Keys;label=Lang.Get("Настроить управление");break;
                default:
                    Tip(guide,Lang.Get("Язык клиента"),Lang.Get("Язык интерфейса меняется сразу."));
                    Tip(guide,Lang.Get("Музыка"),Lang.Get("Выберите трек для воспроизведения. Включите повтор, чтобы слушать только его. Без повтора треки идут по порядку."));
                    link=Audio;label=Lang.Get("Перейти к звуку игры");break;
            }
            var go=Command(label,0,()=>Show(link));go.Width=double.NaN;go.Margin=new Thickness(0,20,0,0);
            guide.Children.Add(go);return guide;
        }

        static UIElement BuildClient(StackPanel launcher){
            // Preserve the launcher's named controls, event handlers and independent persistence.
            launcher.Margin=new Thickness(24,18,24,18);
            if(launcher.Children.Count>1&&launcher.Children[1] is TextBlock heading){
                heading.Text=Lang.Get("Настройки клиента");heading.FontSize=20;heading.Margin=new Thickness(0,2,0,14);
            }
            foreach(var child in launcher.Children){
                if(child is Button back){back.Height=36;back.FontSize=14;back.Margin=new Thickness(0,10,0,0);}
                if(child is TextBlock t&&t.FontSize==15){t.FontSize=13;t.LineHeight=18;}
            }
            return launcher;
        }

        readonly TextBlock controllerNames=Note(Lang.Get("Поиск устройств…"),14,White);
        readonly System.Windows.Threading.DispatcherTimer deviceTimer=new System.Windows.Threading.DispatcherTimer();
        System.Windows.Interop.HwndSource deviceWindow;
        readonly Button[] padDrivers=new Button[2];
        Controller[] attached=new Controller[0];
        System.Threading.CancellationTokenSource listener;
        bool scanning,rescan;
        int deviceGeneration;
        int padDriver=-1;

        // A USB connection can send multiple WM_DEVICECHANGE messages before
        // DirectInput has finished publishing the new device. Coalesce them
        // and keep a slower fallback for wireless and virtual controllers.
        IntPtr DeviceChange(IntPtr hwnd,int message,IntPtr reason,IntPtr data,ref bool handled){
            if(message==0x0219&&deviceTimer.IsEnabled){
                long change=reason.ToInt64();
                if(change==7||change==0x8000||change==0x8004){
                    deviceDirty=true;deviceTimer.Interval=TimeSpan.FromMilliseconds(125);
                }
            }
            return IntPtr.Zero;
        }
        readonly EmulatorOptions.AutomaticControls runtime=new EmulatorOptions.AutomaticControls();
        bool monitoring,initialScan,deviceDirty;
        Action<EmulatorOptions> autoChanged;
        internal void MonitorControllers(Window owner,Action<EmulatorOptions> changed){
            if(preview||monitoring)return;
            monitoring=true;autoChanged=changed;
            deviceWindow=PresentationSource.FromVisual(owner) as System.Windows.Interop.HwndSource;
            deviceWindow?.AddHook(DeviceChange);
            deviceTimer.Interval=TimeSpan.FromSeconds(1);
            deviceTimer.Start();
            EmulatorOptions.RuntimeControls=ControlsAtLaunch;
            LoadDraft();
        }
        internal void StopMonitoring(){
            if(!monitoring)return;
            monitoring=false;autoChanged=null;
            EmulatorOptions.RuntimeControls=null;
            StopControllerScan();
        }
        EmulatorOptions.AutomaticControls ControlsAtLaunch(){
            // --offline can reach FBNeo before the first timer tick. Keep the
            // common path nonblocking, with a first-launch check for that race.
            if((!initialScan||deviceDirty)&&draft!=null&&maps.Count!=0){
                try{ShowControllers(Controllers.Scan(draft["nInputSelect"]==1));}
                catch(Exception e)when(ControllerError(e)){Status(Lang.Get("Ошибка опроса устройств"),Warning);}
            }
            return runtime;
        }
        void ResolveAutomatic(){
            if(!monitoring||!initialScan||draft==null||loadFailed)return;
            EmulatorOptions source;
            try{
                source=read();
                if(source["nInputSelect"]!=draft["nInputSelect"])return;
                maps=source.ReadControlPresets();
            }catch(Exception e)when(DiskError(e)){
                Status(Lang.Get("Не удалось прочитать параметры эмулятора. Проверьте доступ к файлу."),Warning);
                return;
            }
            var previous=(bool[])runtime.Managed.Clone();
            bool changed=runtime.Resolve(source,maps,attached);
            var view=runtime.Current;
            for(int i=0;i<2;i++){
                int side=i+1;
                // A manual draft wins until the player saves or cancels it.
                if(draft.EditedControls(side)||(!runtime.Managed[i]&&!previous[i]))continue;
                int[] keys=view.Controls(side);
                if(draft.EditedControls(3-side)&&keys.Any(k=>k!=0&&draft.Controls(3-side).Contains(k)))continue;
                var pick=runtime.Picks[i];
                activeMap[i]=pick;expectedDevice[i]=pick==null||pick.Keyboard?null:pick.DeviceKey;
                draft.DisplayControls(side,keys);
                Array.Copy(keys,0,baseline,EmulatorOptions.Fields.Length+i*keys.Length,keys.Length);
                if(targetSide==side){
                    bool typing=controlName.IsKeyboardFocusWithin||
                        (controlName.Text.Length!=0&&controlName.Text!=SelectedMap?.Name);
                    RefreshMaps(pick,typing);
                }
            }
            if(changed&&!view.Conflict()&&(previous.Any(x=>x)||runtime.Managed.Any(x=>x)))autoChanged?.Invoke(view);
        }

        void StopControllerScan(){
            ++deviceGeneration;rescan=false;
            deviceTimer.Stop();
            if(deviceWindow!=null&&!deviceWindow.IsDisposed)deviceWindow.RemoveHook(DeviceChange);
            deviceWindow=null;
            CancelBinding();
        }

        // Named layouts are independent of "Save FBNeo". Choose a destination
        // player, load a map into that draft, then save or try it in-game.
        readonly Button[] controlSides=new Button[2];
        readonly TextBox controlName=new TextBox{MaxLength=32,Height=33,FontSize=14,Padding=new Thickness(10,0,10,0),VerticalContentAlignment=VerticalAlignment.Center};
        readonly TextBlock controlDevice=ProfileText("",13,Dim);
        readonly string[] expectedDevice=new string[2];
        readonly EmulatorOptions.ControlPreset[] activeMap=new EmulatorOptions.ControlPreset[2];
        List<EmulatorOptions.ControlPreset> maps=new List<EmulatorOptions.ControlPreset>();
        ComboBox savedMaps,testFighter;
        Button storeMap,deleteMap,testControls,moveP2;
        int targetSide=1;
        bool updatingMaps,deletePending,loadFailed;
        EmulatorOptions.ControlPreset SelectedMap=>(savedMaps.SelectedItem as ComboBoxItem)?.Tag as EmulatorOptions.ControlPreset;

        void AddControlTools(StackPanel guide,Action<string,int> fight,Func<int,ImageSource> portrait){
            var title=ProfileText(Lang.Get("Мои пресеты"),17,White,true);
            title.Margin=new Thickness(0,14,0,7);guide.Children.Add(title);
            var pair=new UniformGrid{Columns=2};
            for(int i=0;i<2;i++){
                int side=i+1;
                var b=controlSides[i]=Command("P"+side,0,()=>Target(side));
                b.Width=double.NaN;b.Margin=new Thickness(i==0?0:4,0,i==0?4:0,0);
                Identify(b,"presetSide"+side,"P"+side);pair.Children.Add(b);
            }
            guide.Children.Add(pair);
            controlDevice.Margin=new Thickness(0,6,0,6);guide.Children.Add(controlDevice);
            savedMaps=new ComboBox{Style=choiceStyle,Height=34,Margin=new Thickness(0,0,0,7)};
            savedMaps.ToolTip=Lang.Get("Сохраните раскладку или выберите готовую для P1 или P2.");
            Identify(savedMaps,"userPresets",Lang.Get("Мои пресеты"));
            savedMaps.SelectionChanged+=(sender,args)=>{
                if(updatingMaps||draft==null)return;
                deletePending=false;
                var map=SelectedMap;
                controlName.Text=map?.Name??"";
                if(map==null){DisplayMap();return;}
                if(!draft.TryControlPreset(targetSide,map,attached)){
                    DisplayMap();
                    Status(map.Driver!=draft["nInputSelect"]?Lang.Get("Для этого пресета выберите драйвер")+" "+(map.Driver==0?"DirectInput":"XInput"):
                        Lang.Get("Устройство не найдено"),Warning);
                    return;
                }
                expectedDevice[targetSide-1]=map.Keyboard?null:map.DeviceKey;
                activeMap[targetSide-1]=map;
                applySet=true;Render();
            };
            guide.Children.Add(savedMaps);
            Identify(controlName,"presetName",Lang.Get("Название пресета"));
            var entry=SocialInput(controlName,ProfileText(Lang.Get("Название пресета"),13,Dim));
            entry.Margin=new Thickness(0,0,0,7);guide.Children.Add(entry);
            var commands=new UniformGrid{Columns=2};
            storeMap=Command(Lang.Get("Сохранить"),0,()=>WriteMap(false));
            deleteMap=Command(Lang.Get("Удалить"),0,()=>WriteMap(true));
            Identify(storeMap,"savePreset",Lang.Get("Сохранить"));Identify(deleteMap,"deletePreset",Lang.Get("Удалить"));
            storeMap.Width=deleteMap.Width=double.NaN;
            storeMap.Margin=new Thickness(0,0,4,0);deleteMap.Margin=new Thickness(4,0,0,0);
            commands.Children.Add(storeMap);commands.Children.Add(deleteMap);guide.Children.Add(commands);
            controlName.TextChanged+=(sender,args)=>{deletePending=false;if(!updatingMaps&&draft!=null)DisplayMap();};

            var header=ProfileText(Lang.Get("Проверка управления"),17,White,true);
            header.Margin=new Thickness(0,18,0,9);guide.Children.Add(header);
            var row=new DockPanel();
            var face=new Image{Width=52,Height=52,Stretch=Stretch.Uniform};
            RenderOptions.SetBitmapScalingMode(face,BitmapScalingMode.HighQuality);
            var tile=Box(face,Primer.Control,0);tile.CornerRadius=new CornerRadius(5);
            tile.Margin=new Thickness(0,0,10,0);Pin(row,tile,Dock.Left);
            testFighter=new ComboBox{Style=choiceStyle,ItemsSource=Fighters};
            Identify(testFighter,"testFighter",Lang.Get("Игрок"));
            testFighter.SelectionChanged+=(sender,args)=>{if(testFighter.SelectedIndex>=0)face.Source=portrait(testFighter.SelectedIndex);};
            testFighter.SelectedIndex=0;
            row.Children.Add(testFighter);guide.Children.Add(row);
            testControls=Command(Lang.Get("Начать бой"),0,()=>{
                if(draft==null||testFighter.SelectedIndex<0||preview)return;
                CancelBinding();
                if(!ValidDevice(targetSide))return;
                // The test uses an independent FBNeo directory. Commit even
                // default controls so the on-screen draft is what gets tested.
                if(!runtime.Managed[targetSide-1]||draft.EditedControls(targetSide))
                    for(int i=0;i<EmulatorOptions.Actions.Length;i++)draft.SetKey(targetSide,i,draft.Key(targetSide,i));
                draft["nInputSelect"]=draft["nInputSelect"];
                applySet=true;Render();
                if(SaveDraft())fight(Fighters[testFighter.SelectedIndex],targetSide);
            },true);
            testControls.Width=double.NaN;testControls.Margin=new Thickness(0,8,0,0);
            Identify(testControls,"controlTest",Lang.Get("Начать бой"));guide.Children.Add(testControls);
        }
        void Target(int side){
            if(targetSide==side)return;
            targetSide=side;deletePending=false;
            RefreshMaps(activeMap[side-1]);
        }
        void ClearMapSelection(){
            Array.Clear(activeMap,0,2);Array.Clear(expectedDevice,0,2);
            RefreshMaps(null);
        }
        void ReadMaps(){
            try{
                maps=draft.ReadControlPresets();
                loadFailed=false;
            }catch(Exception e)when(DiskError(e)){
                maps.Clear();loadFailed=true;
            }
            RefreshMaps(null);
        }
        void RefreshMaps(EmulatorOptions.ControlPreset selected,bool keepName=false){
            updatingMaps=true;
            try{
                savedMaps.Items.Clear();
                savedMaps.Items.Add(new ComboBoxItem{Content=Lang.Get("Выберите пресет")});
                int index=0;
                foreach(var map in maps){
                    var label=map.Name+"   ·   P"+map.Side+"   ·   "+map.Display;
                    var item=new ComboBoxItem{Content=label,Tag=map,ToolTip=label};
                    if(!map.Keyboard&&(map.Driver!=padDriver||map.Find(attached)==null))
                        item.Foreground=BrushOf(Dim);
                    savedMaps.Items.Add(item);
                    if(map.Same(selected))index=savedMaps.Items.Count-1;
                }
                savedMaps.SelectedIndex=index;
                if(!keepName)controlName.Text=SelectedMap?.Name??"";
                deletePending=false;
            }finally{updatingMaps=false;}
            DisplayMap();
        }
        void DisplayMap(){
            Mark(controlSides[0],targetSide==1);Mark(controlSides[1],targetSide==2);
            var selected=SelectedMap;
            testControls.Content=Lang.Get("Начать бой")+" · P"+targetSide;
            testControls.IsEnabled=conflicts.Count==0;
            controlDevice.Foreground=BrushOf(Dim);
            bool exists=false;
            try{
                var map=draft.MakeControlPreset(targetSide,"_",attached);
                controlDevice.Text=map.Keyboard?map.Display:DeviceLabel(map.Find(attached));
                if(!map.Keyboard&&expectedDevice[targetSide-1]!=null&&expectedDevice[targetSide-1]!=map.DeviceKey)
                    throw new InvalidDataException(Lang.Get("Устройство не найдено"));
                var name=controlName.Text.Trim();
                exists=maps.Any(x=>x.Side==targetSide&&x.DeviceKey==map.DeviceKey&&x.Driver==map.Driver&&string.Equals(x.Name,name,StringComparison.OrdinalIgnoreCase));
            }catch(InvalidDataException e){controlDevice.Text=e.Message;controlDevice.Foreground=BrushOf(Warning);}
            var missing=selected!=null&&!selected.Keyboard&&(selected.Driver!=padDriver||selected.Find(attached)==null);
            if(missing){
                controlDevice.Text=selected.Driver==padDriver?Lang.Get("Устройство не найдено"):
                    Lang.Get("Для этого пресета выберите драйвер")+" "+(selected.Driver==0?"DirectInput":"XInput");
                controlDevice.Foreground=BrushOf(Warning);
                testControls.IsEnabled=false;
            }
            controlDevice.ToolTip=controlDevice.Text;
            // After a failed selection the current bindings belong to a different
            // device. Never overwrite that offline map with the previous draft.
            storeMap.IsEnabled=!loadFailed&&!missing&&!string.IsNullOrWhiteSpace(controlName.Text);
            storeMap.Content=exists?Lang.Get("Заменить"):Lang.Get("Сохранить");
            deleteMap.IsEnabled=!loadFailed&&selected!=null;
            deleteMap.Content=deletePending?Lang.Get("Да, удалить"):Lang.Get("Удалить");
        }
        bool ValidDevice(int side){
            var keys=draft.Controls(side).Where(k=>k>=0x4000).ToArray();
            foreach(int code in keys){
                var pad=attached.FirstOrDefault(d=>d.Slot==((code>>8)&15));
                if(pad==null||expectedDevice[side-1]!=null&&pad.DeviceKey!=expectedDevice[side-1]){
                    Status(Lang.Get("Устройство не найдено"),Warning);return false;
                }
            }
            return true;
        }
        void WriteMap(bool remove){
            if(preview||loadFailed)return;
            var previous=SelectedMap;
            if(remove&&previous==null)return;
            if(remove&&!deletePending){deletePending=true;DisplayMap();return;}
            if(!remove&&!ValidDevice(targetSide))return;
            try{
                var item=remove?previous:draft.MakeControlPreset(targetSide,controlName.Text,attached);
                maps=draft.WriteControlPreset(item,maps.FirstOrDefault(p=>p.Same(item)),remove);
                if(monitoring){
                    if(!remove&&!draft.DriverEdited&&!draft.Conflict())draft.AcceptPreset(targetSide);
                    runtime.PreferSaved(item,remove);
                    ResolveAutomatic();Render();
                }
                if(remove){
                    for(int i=0;i<2;i++)if(item.Same(activeMap[i]))activeMap[i]=null;
                    RefreshMaps(activeMap[targetSide-1]);Status(Lang.Get("Мои пресеты")+" · "+maps.Count,Accent);
                }else{
                    activeMap[targetSide-1]=item;
                    expectedDevice[targetSide-1]=item.Keyboard?null:item.DeviceKey;
                    RefreshMaps(item);Status(Lang.Get("Пресет сохранён")+" · "+item.Name,Accent);
                }
            }catch(InvalidDataException e){Status(e.Message,Warning);}
            catch(Exception e)when(DiskError(e)){
                ReadMaps();
                Status(Lang.Get("Не удалось сохранить параметры FBNeo. Проверьте доступ к папке."),Warning);
            }
        }
        internal void RefreshDeviceLabels(){
            if(draft==null)return;
            RefreshMaps(SelectedMap,true);
            if(bindSide==0)Render();
        }
        internal void VerifyControlLaunch(int side){
            if(preview||side<1||side>2)throw new InvalidOperationException();
            Show(Keys);Target(side);
            draft.Layout(1,0);draft.Layout(2,0);
            bindSide=side;bindIndex=4;Assign(side==1?Key.V:Key.B);
            testFighter.SelectedIndex=side==1?0:3;
            if(!testControls.IsEnabled)throw new InvalidDataException("Test disabled");
            testControls.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }

        StackPanel KeyGuide(Action<string,int> fight,Func<int,ImageSource> portrait){
            var guide=GuideColumn(Lang.Get("Подключённые геймпады"));
            Identify(controllerNames,"connectedPads",Lang.Get("Подключённые геймпады"));
            AutomationProperties.SetLiveSetting(controllerNames,AutomationLiveSetting.Polite);
            var pair=new UniformGrid{Columns=2,Margin=new Thickness(0,0,0,9)};
            for(int i=0;i<2;i++){
                int index=i;
                var button=padDrivers[i]=Command(i==0?"DirectInput":"XInput",0,()=>SetField("nInputSelect",index));
                button.Width=double.NaN;button.Margin=new Thickness(i==0?0:4,0,i==0?4:0,0);
                Identify(button,"padDriver"+i,i==0?"DirectInput":"XInput");pair.Children.Add(button);
            }
            guide.Children.Add(pair);guide.Children.Add(controllerNames);
            AddControlTools(guide,fight,portrait);
            deviceTimer.Tick+=(sender,e)=>{
                deviceTimer.Interval=TimeSpan.FromSeconds(1);
                ScanControllers();
            };
            guide.IsVisibleChanged+=(sender,e)=>{
                if(monitoring){
                    if(guide.IsVisible)ScanControllers();else CancelBinding();
                    return;
                }
                if(guide.IsVisible&&!preview){
                    deviceWindow=PresentationSource.FromVisual(guide) as System.Windows.Interop.HwndSource;
                    deviceWindow?.AddHook(DeviceChange);
                    deviceTimer.Interval=TimeSpan.FromSeconds(1);
                    deviceTimer.Start();ScanControllers();
                }else StopControllerScan();
            };
            guide.Unloaded+=(sender,e)=>{if(!monitoring)StopControllerScan();};
            Tip(guide,Lang.Get("Автовыбор пресета"),Lang.Get("При подключении — последний сохранённый пресет. При отключении — клавиатура."));
            Tip(guide,Lang.Get("Назначение кнопок"),Lang.Get("Выберите действие и нажмите кнопку геймпада или клавишу. Delete снимает назначение, Esc отменяет ввод."));
            Tip(guide,Lang.Get("Выбрать кнопкой"),Lang.Get("Нажмите кнопку на нужном геймпаде. Esc — отмена."));
            Tip(guide,Lang.Get("P1   Онлайн и офлайн"),Lang.Get("В сетевом матче используйте кнопки P1, даже если играете справа."));
            Tip(guide,Lang.Get("P2   Локальная игра"),Lang.Get("Второй игрок на этом ПК или манекен в режиме тренировки."));
            return guide;
        }
        void ShowControllers(Controller[] devices,bool failed=false){
            // A failed API call is not a disconnect. Keep the last known map.
            if(failed&&monitoring){
                controllerNames.Text=Lang.Get("Ошибка опроса устройств");controllerNames.Foreground=BrushOf(Warning);return;
            }
            bool changed=(monitoring&&!initialScan)||attached.Length!=devices.Length||devices.Where((p,i)=>!p.Same(attached[i])).Any();
            initialScan=true;deviceDirty=false;
            attached=devices;
            controllerNames.Text=failed?Lang.Get("Ошибка опроса устройств"):devices.Length==0?Lang.Get("Подключите геймпад"):
                string.Join("\n",devices.Select(DeviceLabel));
            controllerNames.Foreground=BrushOf(failed?Warning:devices.Length==0?Dim:Accent);
            if(!changed)return;
            ResolveAutomatic();
            // Follow an already selected pad if FBNeo has renumbered it.
            // Retain every manual binding, including keyboard actions.
            for(int i=0;i<2;i++){
                if(monitoring&&runtime.Managed[i]&&!draft.EditedControls(i+1))continue;
                var id=expectedDevice[i];
                var pad=devices.FirstOrDefault(d=>d.DeviceKey==id);
                if(pad==null)continue;
                int[] keys=draft.Controls(i+1);
                var slots=keys.Where(k=>k>=0x4000).Select(k=>(k>>8)&15).Distinct().ToArray();
                if(slots.Length!=1||slots[0]==pad.Slot)continue;
                for(int n=0;n<keys.Length;n++)if(keys[n]>=0x4000)draft.SetKey(i+1,n,pad.Code(keys[n]&255));
            }
            // A rejected selection must be selectable again on reconnect.
            var selected=SelectedMap;
            if(selected!=null&&!selected.Same(activeMap[targetSide-1])&&selected.Find(devices)!=null)
                RefreshMaps(null);
            else RefreshMaps(selected,true);
            if(bindSide!=0)CancelBinding();
            else if(draft!=null)Render();
        }
        async void ScanControllers(){
            if(!deviceTimer.IsEnabled||draft==null)return;
            if(scanning){rescan=true;return;}
            scanning=true;rescan=false;
            int driver=draft["nInputSelect"],generation=deviceGeneration;
            bool Current()=>deviceTimer.IsEnabled&&generation==deviceGeneration&&driver==draft?["nInputSelect"];
            try{
                var devices=await System.Threading.Tasks.Task.Run(()=>Controllers.Scan(driver==1));
                if(Current())ShowControllers(devices);
            }catch(Exception e)when(ControllerError(e)){
                if(Current())ShowControllers(new Controller[0],true);
            }finally{
                scanning=false;
                if(rescan)ScanControllers();
            }
        }
        static bool ControllerError(Exception e)=>e is System.Runtime.InteropServices.ExternalException||
            e is DllNotFoundException||e is EntryPointNotFoundException||e is UnauthorizedAccessException||
            e is ArgumentException||e is InvalidOperationException;
        static string DeviceModel(Controller p){
            string name=string.IsNullOrWhiteSpace(p.Name)?Lang.Get("Геймпад"):p.Name.Trim();
            // The slot belongs to FBNeo. Compact two common Windows names without
            // guessing a model for unpaired XInput slots.
            if(name=="Controller (XBOX 360 For Windows)")name="Xbox 360";
            if(name=="Совместимое устройство ввода Bluetooth XINPUT"||name=="Bluetooth XINPUT compatible input device")
                name="Bluetooth XInput";
            return name;
        }
        string DeviceLabel(Controller p){
            string model=DeviceModel(p);
            bool numbered=p.DeviceKey.StartsWith("slot:",StringComparison.Ordinal)||
                attached.Any(other=>other.Slot!=p.Slot&&DeviceModel(other)==model);
            return numbered?model+"  #"+(p.Slot+1):model;
        }
        Controller BoundPad(int side,int slot){
            string expected=expectedDevice[side-1];
            return attached.FirstOrDefault(p=>p.Slot==slot&&(expected==null||p.DeviceKey==expected));
        }
        void SyncLayouts(int side){
            int index=side-1;
            var slots=draft.Controls(side).Where(k=>k>=0x4000).Select(k=>(k>>8)&15).Distinct().ToArray();
            var pad=slots.Length==1?BoundPad(side,slots[0]):null;
            bool missing=slots.Length==1&&pad==null;
            var combo=layouts[index];
            combo.Items.Clear();
            if(missing||slots.Length>1){
                string text=missing?Lang.Get("Устройство не найдено"):Lang.Get("Своя раскладка");
                combo.Items.Add(new ComboBoxItem{Content=text,ToolTip=text,IsEnabled=false});
            }
            combo.Items.Add(new ComboBoxItem{Content=Lang.Get("Клавиатура")});
            int selected=0;
            foreach(var device in attached){
                if(device==pad)selected=combo.Items.Count;
                combo.Items.Add(new ComboBoxItem{Content=DeviceLabel(device),Tag=device,ToolTip=device.Name});
            }
            combo.SelectedIndex=selected;
            combo.ToolTip=((ComboBoxItem)combo.SelectedItem).Content;
            pickPad[index].IsEnabled=attached.Length>0;
            pickPad[index].Content=Lang.Get("Выбрать кнопкой");
            Mark(pickPad[index],false);
            for(int i=0;i<2;i++){
                var button=motion[index,i];
                button.IsEnabled=pad!=null;
                button.Content=i==0?Lang.Get("Стик"):Lang.Get("Крестовина");
                Mark(button,pad!=null&&draft.UsesDirections(side,pad.Slot,i==1));
            }
        }
        void ChooseDevice(int side,Controller pad,bool byButton=false){
            if(pad!=null&&!attached.Any(d=>d.Same(pad))){
                Render();Status(Lang.Get("Устройство не найдено"),Warning);return;
            }
            int index=side-1;
            var selected=(layouts[index].SelectedItem as ComboBoxItem)?.Tag as Controller;
            // A physical identification of the already selected pad must not reset custom keys.
            if(byButton&&pad!=null&&pad.Same(selected)){
                Target(side);Render();return;
            }
            var prev=draft.Layout(side);
            bool hat=prev>0&&EmulatorOptions.LayoutHat(prev);
            draft.Layout(side,pad==null?0:EmulatorOptions.PadLayout(pad.Slot,hat));
            activeMap[index]=null;expectedDevice[index]=pad?.DeviceKey;
            targetSide=side;RefreshMaps(null);
            applySet=true;Render();
        }
        void ChooseMotion(int side,bool hat){
            var pad=(layouts[side-1].SelectedItem as ComboBoxItem)?.Tag as Controller;
            if(pad==null||BoundPad(side,pad.Slot)==null)return;
            Target(side);
            if(draft.UsesDirections(side,pad.Slot,hat))return;
            draft.Directions(side,pad.Slot,hat);
            applySet=true;Render();
        }
        void IdentifyPad(int side){
            if(bindSide==side&&bindIndex==-1){CancelBinding();return;}
            CancelBinding();Target(side);
            var button=pickPad[side-1];
            Controllers.StartBinding();button.Focus();
            bindSide=side;bindIndex=-1;
            button.Content=Lang.Get("Нажмите кнопку");Mark(button,true);
            Status(Lang.Get("Нажмите кнопку на нужном геймпаде. Esc — отмена."),Accent);
            ListenForButton(button);
        }
        static readonly string[] XboxButtons={"A","B","X","Y","LB","RB","Back","Start","LS","RS"};
        string BindingText(int side,int code){
            var pad=(layouts[side-1].SelectedItem as ComboBoxItem)?.Tag as Controller;
            if(code<0x4000)return (code!=0&&pad!=null?Lang.Get("Клавиатура")+"  ·  ":"")+EmulatorOptions.KeyName(code);
            if(pad==null||pad.Code(code&255)!=code)return EmulatorOptions.KeyName(code);
            int key=code&255;
            if(pad.Xbox&&key>=128&&key<128+XboxButtons.Length)return XboxButtons[key-128];
            if(pad.Xbox&&(key==9||key==11))return key==9?"LT":"RT";
            if(key<4||key>=16&&key<20)
                return (key<4?Lang.Get("Стик"):Lang.Get("Крестовина"))+"  "+new[]{"←","→","↑","↓"}[key&3];
            if(key>=128)return "B"+(key-127);
            return EmulatorOptions.KeyName(code);
        }

        async void ListenForButton(Button button){
            if(preview||attached.Length==0||!button.IsVisible)return;
            var window=Window.GetWindow(button);
            if(window==null||!window.IsActive)return;
            var handle=new System.Windows.Interop.WindowInteropHelper(window).Handle;
            var devices=attached;
            var source=listener=new System.Threading.CancellationTokenSource();
            var token=source.Token;
            bool identifying=bindIndex==-1;
            if(identifying)source.CancelAfter(TimeSpan.FromSeconds(15));
            try{
                await System.Threading.Tasks.Task.Run(()=>Controllers.Listen(devices,handle,token,code=>
                    button.Dispatcher.BeginInvoke(new Action(()=>{
                        if(listener==source&&bindSide!=0&&button.IsKeyboardFocused&&window.IsActive)
                            AssignCode(code);
                    }))));
            }catch(Exception e)when(ControllerError(e)){
                if(listener==source)Status(Lang.Get("Ошибка опроса устройств"),Warning);
            }finally{
                if(listener==source){
                    listener=null;
                    if(identifying){
                        bindSide=0;Render();
                        Status(Lang.Get("Устройство не найдено"),Warning);
                    }
                }
                source.Dispose();
            }
        }
        void StopListening(){
            if(listener==null)return;
            listener.Cancel();listener=null;
        }

        UIElement BuildKeys(){
            string[] details={"","","","",Lang.Get("Лёгкий удар рукой"),Lang.Get("Средний удар рукой"),Lang.Get("Сильный удар рукой"),
                Lang.Get("Лёгкий удар ногой"),Lang.Get("Средний удар ногой"),Lang.Get("Сильный удар ногой"),Lang.Get("Старт"),Lang.Get("Монета")};
            var table=new Grid{Margin=new Thickness(24,10,24,10)};
            table.ColumnDefinitions.Add(new ColumnDefinition{MinWidth=234,MaxWidth=480});
            for(int i=0;i<2;i++)table.ColumnDefinitions.Add(new ColumnDefinition());
            table.RowDefinitions.Add(new RowDefinition{Height=new GridLength(32)});
            table.RowDefinitions.Add(new RowDefinition{Height=new GridLength(39)});
            table.RowDefinitions.Add(new RowDefinition{Height=new GridLength(38)});
            table.Children.Add(ProfileText(Lang.Get("Управление"),17,White,true));
            // FBNeo's initial P2 assignment owns Pad 1. Offer a one-click
            // resolution, but never silently replace the other player's keys.
            moveP2=Command("P2 → "+Lang.Get("Клавиатура"),0,()=>{
                if(draft.Layout(2)<=0||!draft.CanUseKeyboard(2)||!draft.Conflict())return;
                draft.Layout(2,0);expectedDevice[1]=null;activeMap[1]=null;
                if(targetSide==2)RefreshMaps(null);
                applySet=true;Render();
            },true);
            moveP2.Width=double.NaN;moveP2.Height=25;moveP2.FontSize=12.5;
            moveP2.HorizontalAlignment=HorizontalAlignment.Right;moveP2.Margin=new Thickness(0);
            moveP2.Visibility=Visibility.Collapsed;
            moveP2.ToolTip=Lang.Get("В управлении есть повторы. Выберите разные кнопки для P1 и P2.");
            Identify(moveP2,"freePad1","P2 → "+Lang.Get("Клавиатура"));
            // Leave both identification buttons accessible during a P1/P2 conflict.
            Grid.SetRow(moveP2,1);Panel.SetZIndex(moveP2,1);table.Children.Add(moveP2);
            var source=ProfileText(Lang.Get("Устройство"),14,Dim);
            Grid.SetRow(source,1);table.Children.Add(source);
            var direction=ProfileText(Lang.Get("Движение"),14,Dim);
            Grid.SetRow(direction,2);table.Children.Add(direction);
            for(int n=0;n<EmulatorOptions.Actions.Length;n++){
                table.RowDefinitions.Add(new RowDefinition{MinHeight=34,MaxHeight=60});
                var action=new StackPanel{Orientation=Orientation.Horizontal};
                var keyName=ProfileText(EmulatorOptions.Actions[n],14,White,true);
                action.Children.Add(keyName);
                if(n<details.Length&&details[n]!=""){
                    keyName.Width=50;action.Children.Add(ProfileText(details[n],13,Dim));
                }
                Grid.SetRow(action,n+3);table.Children.Add(action);
            }
            for(int s=1;s<=2;s++){
                int side=s;
                var heading=ProfileText("P"+side,14,side==1?Accent:Pink,true);
                heading.Margin=new Thickness(9,0,0,0);Grid.SetColumn(heading,side);table.Children.Add(heading);
                var pick=pickPad[side-1]=Command(Lang.Get("Выбрать кнопкой"),0,()=>IdentifyPad(side));
                pick.Width=double.NaN;pick.Height=25;pick.FontSize=12.5;
                pick.HorizontalAlignment=HorizontalAlignment.Right;pick.Margin=new Thickness(0);
                pick.ToolTip=Lang.Get("Нажмите кнопку на нужном геймпаде. Esc — отмена.");
                Identify(pick,"detect"+side,Lang.Get("Выбрать кнопкой")+" P"+side);
                pick.PreviewKeyDown+=(sender,e)=>{
                    if(bindSide!=side||bindIndex!=-1)return;
                    if(e.Key==Key.Tab){CancelBinding();return;}
                    e.Handled=true;
                    if(e.Key==Key.Escape)CancelBinding();
                };
                pick.LostKeyboardFocus+=(sender,e)=>{if(bindSide==side&&bindIndex==-1)CancelBinding();};
                Grid.SetColumn(pick,side);table.Children.Add(pick);
                var combo=layouts[side-1]=new ComboBox{Style=choiceStyle,Height=32,Margin=new Thickness(9,0,0,0)};
                Identify(combo,"layout"+side,Lang.Get("Устройство")+" P"+side);
                combo.SelectionChanged+=(sender,args)=>{
                    if(rendering||!(combo.SelectedItem is ComboBoxItem option)||!option.IsEnabled)return;
                    ChooseDevice(side,option.Tag as Controller);
                };
                Grid.SetRow(combo,1);Grid.SetColumn(combo,side);table.Children.Add(combo);
                var pair=new UniformGrid{Columns=2,Margin=new Thickness(9,0,0,0)};
                for(int i=0;i<2;i++){
                    bool hat=i==1;
                    string label=hat?Lang.Get("Крестовина"):Lang.Get("Стик");
                    var move=motion[side-1,i]=Command(label,0,()=>ChooseMotion(side,hat));
                    move.Width=double.NaN;move.Height=30;move.FontSize=13;
                    move.Margin=new Thickness(hat?3:0,0,hat?0:3,0);
                    Identify(move,"motion"+side+"_"+i,label+" P"+side);
                    pair.Children.Add(move);
                }
                Grid.SetRow(pair,2);Grid.SetColumn(pair,side);table.Children.Add(pair);
                for(int n=0;n<EmulatorOptions.Actions.Length;n++){
                    int index=n;
                    var button=Command("",0,()=>BeginBinding(side,index));
                    button.Width=button.Height=double.NaN;button.Margin=new Thickness(9,3,0,3);button.MaxHeight=42;
                    Identify(button,"bind"+side+"_"+index,"P"+side+" "+Lang.Refresh(EmulatorOptions.Actions[index]));
                    button.PreviewKeyDown+=(sender,e)=>{
                        if(bindSide!=side||bindIndex!=index)return;
                        if(e.Key==Key.Tab){CancelBinding();return;}
                        if(e.Key==Key.System)return;
                        e.Handled=true;
                        if(!e.IsRepeat)Assign(e.Key);
                    };
                    button.LostKeyboardFocus+=(sender,e)=>{if(bindSide==side&&bindIndex==index)CancelBinding();};
                    bindings[side-1,index]=button;
                    Grid.SetRow(button,index+3);Grid.SetColumn(button,side);table.Children.Add(button);
                }
            }
            return table;
        }
        void BeginBinding(int side,int index){
            if(bindSide==side&&bindIndex==index){CancelBinding();return;}
            CancelBinding();
            var b=bindings[side-1,index];
            Controllers.StartBinding();
            Target(side);b.Focus();bindSide=side;bindIndex=index;
            b.Content=Lang.Get("Нажмите кнопку");Mark(b,true);ListenForButton(b);
            Status("P"+side+"   ·   "+Lang.Refresh(EmulatorOptions.Actions[index])+Lang.Get("     Delete — снять назначение, Esc — отменить."),Accent);
        }
        internal bool CancelBinding(){
            StopListening();
            if(bindSide==0)return false;
            bindSide=0;Render();return true;
        }
        void Assign(Key key){
            if(key==Key.Escape){CancelBinding();return;}
            bool clear=key==Key.Delete||key==Key.Back;
            int code=clear?0:EmulatorOptions.FromKey(key);
            if(!clear&&code==0){Status(Lang.Get("Клавиша недоступна. Выберите другую или нажмите Esc."),Warning);return;}
            AssignCode(code);
        }
        void AssignCode(int code){
            if(bindSide==0)return;
            if(bindIndex==-1){
                // Ignore stick drift and hats. Only a new physical button identifies a pad.
                if(code<0x4000||(code&255)<128)return;
                var pad=attached.FirstOrDefault(p=>p.Slot==((code>>8)&15));
                if(pad==null)return;
                int side=bindSide;StopListening();bindSide=0;
                ChooseDevice(side,pad,true);return;
            }
            if(code!=0){
                for(int s=1;s<=2;s++)for(int n=0;n<EmulatorOptions.Actions.Length;n++)
                    if((s!=bindSide||n!=bindIndex)&&draft.Key(s,n)==code){
                        Status(Lang.Get("Кнопка уже назначена на P")+s+" · "+Lang.Refresh(EmulatorOptions.Actions[n])+Lang.Get(". Выберите другую."),Warning);return;
                    }
            }
            StopListening();draft.SetKey(bindSide,bindIndex,code);
            if(code>=0x4000)expectedDevice[bindSide-1]=attached.FirstOrDefault(d=>d.Slot==((code>>8)&15))?.DeviceKey;
            bindSide=0;Render();
        }

        static int[] Snapshot(EmulatorOptions opt){
            var values=EmulatorOptions.Fields.Select(f=>opt[f.Id]).ToList();
            for(int s=1;s<=2;s++)for(int i=0;i<EmulatorOptions.Actions.Length;i++)values.Add(opt.Key(s,i));
            return values.ToArray();
        }
        internal void Status(string text,string color=Dim){
            notice.Text=text;notice.ToolTip=text;notice.Foreground=BrushOf(color);
        }
        void Render(){
            rendering=true;
            try{
                foreach(var pair in displays)pair.Value(draft[pair.Key]);
                var reference=new EmulatorOptions();
                // Presets leave some fields (e.g. window scale) untouched.
                foreach(var f in EmulatorOptions.Fields)if(f.Group==Video)reference[f.Id]=draft[f.Id];
                for(int i=0;i<presets.Length;i++){
                    reference.Preset(i);
                    bool active=EmulatorOptions.Fields.Where(f=>f.Group==Video).All(f=>draft[f.Id]==reference[f.Id]);
                    Mark(presets[i],active);
                }
                int driver=draft["nInputSelect"];
                for(int i=0;i<2;i++)Mark(padDrivers[i],driver==i);
                if(padDriver!=driver){
                    padDriver=driver;attached=new Controller[0];initialScan=false;
                    controllerNames.Text=preview?Lang.Get("Подключите геймпад"):Lang.Get("Поиск устройств…");
                    ScanControllers();
                }
                conflicts.Clear();
                var used=new HashSet<int>();
                for(int s=1;s<=2;s++)for(int i=0;i<EmulatorOptions.Actions.Length;i++){
                    int code=draft.Key(s,i);
                    if(code!=0&&!used.Add(code))conflicts.Add(code);
                }
                for(int s=1;s<=2;s++){
                    SyncLayouts(s);
                    for(int i=0;i<EmulatorOptions.Actions.Length;i++){
                        var button=bindings[s-1,i];int code=draft.Key(s,i);
                        button.Content=BindingText(s,code);
                        button.ToolTip="P"+s+"   ·   "+Lang.Refresh(EmulatorOptions.Actions[i])+"   ·   "+button.Content;
                        Mark(button,false);
                        if(conflicts.Contains(code))button.BorderBrush=button.Foreground=BrushOf(Warning);
                    }
                }
                moveP2.Content="P2 → "+Lang.Get("Клавиатура");
                moveP2.Visibility=conflicts.Count!=0&&draft.Layout(2)>0&&draft.CanUseKeyboard(2)?Visibility.Visible:Visibility.Collapsed;
                DisplayMap();
                RenderHud();
                UpdateBattleButtons();
                bool changed=applySet||baseline==null||!baseline.SequenceEqual(Snapshot(draft));
                save.IsEnabled=changed&&conflicts.Count==0;
                revert.IsEnabled=changed;
                start.IsEnabled=conflicts.Count==0;
                if(conflicts.Count!=0)Status(Lang.Get("В управлении есть повторы. Выберите разные кнопки для P1 и P2."),Warning);
                else Status(changed?Lang.Get("Сохраните изменения перед следующим запуском игры."):Lang.Get("Настройки FBNeo общие для всех профилей на этом ПК."));
            }finally{rendering=false;}
        }
        static bool DiskError(Exception e)=>e is IOException||e is UnauthorizedAccessException||
            e is InvalidOperationException||e is InvalidDataException||e is System.Security.SecurityException;
        void LoadDraft(){
            StopListening();bindSide=0;
            try{
                draft=read();
                ClearMapSelection();ReadMaps();
                baseline=Snapshot(draft);applySet=false;
                if(draft["nInputSelect"]==padDriver)ResolveAutomatic();
                Render();
                if(loadFailed)Status(Lang.Get("Не удалось прочитать параметры эмулятора. Проверьте доступ к файлу."),Warning);
            }catch(Exception e) when(DiskError(e)){
                if(draft==null){draft=new EmulatorOptions();Render();}
                Status(Lang.Get("Не удалось прочитать параметры эмулятора. Проверьте доступ к файлу."),Warning);
            }
        }
        internal void ImportControls(EmulatorOptions.ControlSync changes){
            try{
                int changed=changes.Commit();
                if(changed==0)return;
                for(int i=0;i<2;i++)if((changed&(1<<i))!=0)runtime.PreferManual(i+1);
                if(draft==null||!revert.IsEnabled){LoadDraft();return;}
                // Preserve pending edits if a match began with the settings
                // page open. Never overwrite an unsaved side or device choice.
                var latest=read();
                if((changed&EmulatorOptions.ControlSync.DriverChanged)!=0&&!draft.DriverEdited){
                    draft.DisplayDriver(latest);
                    baseline[Array.FindIndex(EmulatorOptions.Fields,f=>f.Id=="nInputSelect")]=draft["nInputSelect"];
                }
                for(int i=0;i<2;i++){
                    if((changed&(1<<i))==0||draft.EditedControls(i+1))continue;
                    int[] keys=latest.Controls(i+1);
                    draft.DisplayControls(i+1,keys);
                    Array.Copy(keys,0,baseline,EmulatorOptions.Fields.Length+i*keys.Length,keys.Length);
                    activeMap[i]=null;expectedDevice[i]=null;
                    if(targetSide==i+1)RefreshMaps(null,true);
                }
                ResolveAutomatic();Render();
            }catch(Exception e)when(DiskError(e)){
                Status(Lang.Get("Не удалось сохранить параметры FBNeo. Проверьте доступ к папке."),Warning);
            }
        }
        internal void Open(){
            if(hudDraft==hudSaved)ReadBattleSettings();
            if(draft==null||!revert.IsEnabled)LoadDraft();
            else if(!CancelBinding())Render();
        }
        bool SaveDraft(){
            CancelBinding();
            if(preview||conflicts.Count!=0)return false;
            if(!save.IsEnabled)return true;
            try{
                bool[] manual={draft.EditedControls(1),draft.EditedControls(2)};
                draft.Save();
                if(monitoring)for(int i=0;i<2;i++)if(manual[i])runtime.PreferManual(i+1);
                baseline=Snapshot(draft);applySet=false;ResolveAutomatic();Render();
                Status(Lang.Get("Сохранено. Параметры FBNeo применятся при следующем запуске."),Accent);
                return true;
            }catch(Exception e) when(DiskError(e)){
                Status(Lang.Get("Не удалось сохранить параметры FBNeo. Проверьте доступ к папке."),Warning);
                return false;
            }
        }

        internal void VerifyLaunch(int preset,bool standalone){
            if(preview)throw new InvalidOperationException();
            Show(Video);
            presets[preset].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            // Exercise the same controls as the settings page in the isolated Runner profile.
            SetField("nAudVolume",12);
            bindSide=1;bindIndex=4;Assign(Key.V);
            bindSide=2;bindIndex=4;Assign(Key.B);
            if(!save.IsEnabled||!start.IsEnabled)throw new InvalidDataException("Preset not selected");
            (standalone?start:save).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        internal void Check(Action<string> capture){
            if(!preview)throw new InvalidOperationException("Emulator preview requires an isolated draft");
            LoadDraft();
            if(displays.Count!=EmulatorOptions.Fields.Length)throw new InvalidDataException("Emulator option missing");
            void Select(Button tab)=>tab.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(menu.Children.Count!=5||menu.Children[1]!=tabs[Appearance]||emulatorMenu.Children.Count!=5)
                throw new InvalidDataException("Settings menu");
            Select(emulatorTab);
            Select(tabs[Audio]);
            int volume=draft["nAudVolume"]==0?1:0;
            SetField("nAudVolume",volume);
            foreach(var group in new[]{Hud,AcceptPage,Client,Appearance}){
                Select(tabs[group]);
                if(start.Visibility!=Visibility.Collapsed||emulatorHeader.Visibility!=Visibility.Collapsed||
                    emulatorFooter.Visibility!=Visibility.Collapsed||pages[group].Visibility!=Visibility.Visible)
                    throw new InvalidDataException("Unexpected emulator controls on "+group);
            }
            Select(emulatorTab);
            if(!save.IsEnabled||draft["nAudVolume"]!=volume||pages[Audio].Visibility!=Visibility.Visible||
                start.Visibility!=Visibility.Visible||emulatorHeader.Visibility!=Visibility.Visible||
                emulatorFooter.Visibility!=Visibility.Visible)
                throw new InvalidDataException("Emulator draft or last subtab lost");
            Select(revert);
            foreach(var group in pages.Keys){
                if(group==Hud){CheckHud(capture);continue;}
                Show(group);capture("settings-"+pageIds[group]+"-0920");
            }
            foreach(var f in EmulatorOptions.Fields)SetField(f.Id,f.Choices.Length-1);
            Show(Video);
            for(int n=0;n<4;n++){
                presets[n].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(!EmulatorOptions.Fields.All(f=>draft[f.Id]>=0&&draft[f.Id]<f.Choices.Length&&
                    (f.Group==Video||draft[f.Id]==f.Choices.Length-1)))
                    throw new InvalidDataException("Invalid emulator preset");
            }
            Show(Keys);
            void Pick(int side,Controller pad){
                var combo=layouts[side-1];
                var option=combo.Items.Cast<ComboBoxItem>().Single(i=>i.IsEnabled&&i.Tag==pad);
                combo.SelectedItem=option;
            }
            if(layouts[0].Items.Cast<ComboBoxItem>().Count(i=>i.IsEnabled)!=1||pickPad[0].IsEnabled)
                throw new InvalidDataException("Phantom gamepads");
            var first=new Controller(0,"Arcade A",Guid.NewGuid());
            var second=new Controller(1,"Arcade B",Guid.NewGuid());
            ShowControllers(new[]{first,second});
            Pick(1,first);Pick(2,first);
            if(start.IsEnabled||save.IsEnabled)throw new InvalidDataException("Duplicate gamepads");
            capture("settings-keys-conflict-0920");
            if(moveP2.Visibility!=Visibility.Visible)throw new InvalidDataException("Pad 1 conflict resolution missing");
            Select(moveP2);
            if(!start.IsEnabled||draft.Layout(1)!=1||draft.Layout(2)!=0||moveP2.Visibility!=Visibility.Collapsed)
                throw new InvalidDataException("Pad 1 explicit reassignment");
            Pick(2,second);Select(motion[1,1]);
            if(draft.Layout(2)!=4)throw new InvalidDataException("Second controller D-pad");
            if(!start.IsEnabled)throw new InvalidDataException("Separate gamepads");
            bindSide=1;bindIndex=0;Assign(Key.Delete);
            if(draft.Key(1,0)!=0)throw new InvalidDataException("Unbind P1");
            bindSide=1;Assign(Key.A);
            if(draft.Key(1,0)==0)throw new InvalidDataException("Assign P1");
            int previous=draft.Key(2,0);
            bindSide=2;Assign(Key.A);
            if(draft.Key(2,0)!=previous||!CancelBinding())throw new InvalidDataException("Duplicate input");
            // Isolated UI simulation. Never persist or probe a user's devices here.
            var simulated=new Controller(4,"Test controller",Guid.NewGuid());
            ShowControllers(new[]{simulated});
            capture("settings-pad-simulation-0920");
            if(!controllerNames.Text.Contains("Test controller")||
               layouts[0].Items.Cast<ComboBoxItem>().Count(i=>i.IsEnabled)!=2)
                throw new InvalidDataException("Pad insertion");
            Pick(1,simulated);
            if(draft.Key(1,0)!=0x4402)throw new InvalidDataException("Pad layout");
            bindSide=1;bindIndex=11;AssignCode(0x4487);
            var custom=draft.MakeControlPreset(1,"Stick β",attached);
            maps.Add(custom);
            ShowControllers(new Controller[0]);
            if(draft.Key(1,11)!=0x4487||controllerNames.Text.Contains("Test controller"))
                throw new InvalidDataException("Pad removal");
            Pick(1,null);
            var previousKeys=draft.Controls(1);
            savedMaps.SelectedIndex=1;
            if(notice.Text!=Lang.Get("Устройство не найдено")||testControls.IsEnabled||!previousKeys.SequenceEqual(draft.Controls(1)))
                throw new InvalidDataException("Offline preset");
            ShowControllers(new[]{new Controller(3,"Test controller",simulated.Instance)});
            savedMaps.SelectedIndex=1;testFighter.SelectedIndex=3;
            if(draft.Key(1,11)!=0x4387||controlName.Text!="Stick β"||!testControls.IsEnabled||testFighter.Items.Count!=20)
                throw new InvalidDataException("Saved preset attachment");
            capture("settings-presets-0924");
            ShowControllers(new Controller[0]);
            if(testControls.IsEnabled||controlDevice.Text!=Lang.Get("Устройство не найдено"))
                throw new InvalidDataException("Active preset disconnected");
            ShowControllers(new[]{simulated});
            if(!testControls.IsEnabled||draft.Key(1,11)!=0x4487)throw new InvalidDataException("Hot-plug slot remap");
            Select(controlSides[1]);
            if(targetSide!=2||SelectedMap!=null)throw new InvalidDataException("Switch preset side");
            Select(controlSides[0]);testFighter.SelectedIndex=0;
            var xboxA=new Controller(0,"XInput",Guid.Empty);
            var xboxB=new Controller(1,"XInput",Guid.Empty);
            var pro=new Controller(4,"Pro Controller",Guid.NewGuid());
            ShowControllers(new[]{xboxA,xboxB,pro});
            Pick(1,null);Pick(2,null);
            Select(pickPad[0]);AssignCode(0x4101);
            if(!IsBinding||draft.Layout(1)!=0)throw new InvalidDataException("Identification must ignore axes");
            AssignCode(0x4181);
            if(IsBinding||draft.Layout(1)!=2||!Equals(bindings[0,4].Content,"A"))throw new InvalidDataException("XInput selection");
            Pick(2,pro);
            if(layouts[0].Items.Count!=4||layouts[1].Items.Count!=4||
                layouts[0].Items.Cast<ComboBoxItem>().Select(i=>i.Content).Distinct().Count()!=4)
                throw new InvalidDataException("One option per device");
            Select(motion[1,1]);
            if(draft.Layout(2)!=11)throw new InvalidDataException("Sparse slot D-pad");
            capture("settings-pads-0950");
            bindSide=1;bindIndex=11;AssignCode(0x4187);
            var previousButtons=draft.Controls(1).Skip(4).ToArray();
            Select(motion[0,1]);Select(pickPad[0]);AssignCode(0x4182);
            if(!draft.UsesDirections(1,1,true)||!previousButtons.SequenceEqual(draft.Controls(1).Skip(4)))
                throw new InvalidDataException("Motion or identification changed custom buttons");
            Select(pickPad[1]);ShowControllers(new[]{xboxA,pro});
            if(IsBinding||motion[0,0].IsEnabled)throw new InvalidDataException("Unplug during identification");
            ShowControllers(new[]{xboxA,xboxB,pro});
            if(!motion[0,0].IsEnabled||!draft.UsesDirections(1,1,true))
                throw new InvalidDataException("Reconnected custom device");
            // Optional, offline-only verification with the PC's actual device list.
            if(preview&&Environment.GetEnvironmentVariable("SF3_PREVIEW_PADS")=="1"){
                for(int driver=0;driver<=1;driver++){
                    SetField("nInputSelect",driver);
                    var devices=Controllers.Scan(driver==1);
                    ShowControllers(devices);
                    Pick(1,null);Pick(2,null);
                    for(int i=0;i<devices.Length;i++){
                        if(layouts[0].Items.Count!=devices.Length+1)
                            throw new InvalidDataException("Device count mismatch");
                        Pick(1,devices[i]);
                        // Picking another pad keeps the last direction mode.
                        if(draft.Key(1,0)!=devices[i].Code(i==0?2:18))
                            throw new InvalidDataException("Wrong device or mode "+driver+" / "+i+" / "+draft.Key(1,0));
                        Select(motion[0,0]);
                        if(draft.Key(1,0)!=devices[i].Code(2))throw new InvalidDataException("Wrong stick");
                        Select(motion[0,1]);
                        if(draft.Key(1,0)!=devices[i].Code(18))throw new InvalidDataException("Wrong device hat");
                    }
                    Pick(1,null);
                    for(int i=0;i<Math.Min(2,devices.Length);i++)Pick(i+1,devices[i]);
                    if(devices.Length>0)Select(motion[0,1]);
                    capture("local-devices-"+driver+"-"+devices.Length);
                }
            }
            LoadDraft();Show(Video);
            if(save.IsEnabled||revert.IsEnabled)throw new InvalidDataException("Emulator baseline");
            Show(Client);
        }
    }
}
}
