using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;

namespace Next {
internal sealed partial class Shell {
    PracticePanel practicePanel;

    void InitTraining(){
        practicePanel=new PracticePanel(Q<Grid>("TrainingPage"),B("StartTraining"),i=>portraits.TryGetValue(i,out var face)?face:neutralPortrait);
    }

    void RefreshTraining(){
        if(practicePanel==null)return;
        // A direct --training start has no lobby slot. It uses the first local profile.
        int slot=account>0?account:1;
        string file=Normal?Path.Combine(Session.Local,"client","training-"+slot+".ini"):null;
        string folder=Normal?Path.Combine(Session.Local,"standalone","Offline"):null;
        practicePanel.Open(file,folder);
    }

    string TrainingConfig(){
        RefreshTraining();
        return practicePanel.Config();
    }

    void CheckTrainingUi(){
        if(Preview)practicePanel.Check(Capture);
    }

    sealed class PracticePanel {
        const string White=Primer.Text,Dim=Primer.Muted,Accent=Primer.Blue,Warning=Primer.Line;
        static readonly CultureInfo Culture=CultureInfo.InvariantCulture;
        // Limits and defaults mirror the standalone emulator's offline settings.
        sealed class Setting {
            internal readonly int Min,Max,Initial;
            internal readonly Action<int> Display;
            internal int Value;
            internal Setting(int min,int max,int initial,Action<int> display){
                Min=min;Max=max;Initial=Value=initial;Display=display;
            }
        }
        readonly Dictionary<string,Setting> values=new Dictionary<string,Setting>();
        readonly List<Button> tabs=new List<Button>();
        readonly List<Grid> pages=new List<Grid>();
        readonly Grid pane=new Grid();
        readonly ScrollViewer viewport=new ScrollViewer{
            HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};
        readonly TextBlock notice=Paragraph("",14,Dim);
        readonly TextBlock captureHint=Paragraph("",14,Dim);
        TextBlock specialHint;
        readonly Button[] slotButtons=new Button[8];
        readonly TextBlock[] slotInfo=new TextBlock[8];
        readonly int[] frames=new int[8];
        readonly Button save,restore;
        Button importSlot,exportSlot;
        readonly ComboBox exercise;
        readonly Style choiceStyle;
        bool updating=true,loaded;
        string settingsPath,folderPath,baseline;

        // Keep native ComboBox keyboard, focus and UI Automation support in the dark theme.
        internal const string ChoiceTemplate=@"
<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
       xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ComboBox'>
  <Setter Property='FontSize' Value='14'/>
  <Setter Property='Foreground' Value='{DynamicResource PaletteText}'/>
  <Setter Property='Height' Value='36'/>
  <Setter Property='VerticalAlignment' Value='Center'/>
  <Setter Property='MaxDropDownHeight' Value='358'/>
  <Setter Property='ItemContainerStyle'>
    <Setter.Value>
      <Style TargetType='ComboBoxItem'>
        <Setter Property='Foreground' Value='{DynamicResource PaletteText}'/>
        <Setter Property='Template'>
          <Setter.Value>
            <ControlTemplate TargetType='ComboBoxItem'>
              <Border Name='Item' Background='Transparent' Padding='12,7'>
                <ContentPresenter VerticalAlignment='Center'/>
              </Border>
              <ControlTemplate.Triggers>
                <Trigger Property='IsSelected' Value='True'>
                  <Setter Property='Foreground' Value='{DynamicResource PaletteBlue}'/>
                  <Setter TargetName='Item' Property='Background' Value='{DynamicResource PaletteRaised}'/>
                </Trigger>
                <Trigger Property='IsHighlighted' Value='True'>
                  <Setter TargetName='Item' Property='Background' Value='{DynamicResource PaletteBorder}'/>
                </Trigger>
              </ControlTemplate.Triggers>
            </ControlTemplate>
          </Setter.Value>
        </Setter>
      </Style>
    </Setter.Value>
  </Setter>
  <Setter Property='Template'>
    <Setter.Value>
      <ControlTemplate TargetType='ComboBox'>
        <Grid>
          <Border Name='Frame' Background='{DynamicResource PaletteCanvas}' BorderBrush='{DynamicResource PaletteBorder}' BorderThickness='1' CornerRadius='5'>
            <DockPanel Margin='12,0'>
              <TextBlock DockPanel.Dock='Right' FontFamily='Segoe MDL2 Assets' FontSize='12'
                         Foreground='{DynamicResource PaletteMuted}' VerticalAlignment='Center' Text='&#xE70D;'/>
              <ContentPresenter VerticalAlignment='Center' Content='{TemplateBinding SelectionBoxItem}' ContentTemplate='{TemplateBinding ItemTemplate}'/>
            </DockPanel>
          </Border>
          <ToggleButton Focusable='False' Cursor='Hand' ClickMode='Press'
                        IsChecked='{Binding IsDropDownOpen,Mode=TwoWay,RelativeSource={RelativeSource TemplatedParent}}'>
            <ToggleButton.Template>
              <ControlTemplate TargetType='ToggleButton'><Border Background='Transparent'/></ControlTemplate>
            </ToggleButton.Template>
          </ToggleButton>
          <Popup Name='PART_Popup' Placement='Bottom' Focusable='False' AllowsTransparency='True'
                 IsOpen='{TemplateBinding IsDropDownOpen}'>
            <Border MinWidth='{TemplateBinding ActualWidth}' Background='{DynamicResource PalettePanel}' BorderBrush='{DynamicResource PaletteSubtle}'
                    BorderThickness='1' Padding='3' CornerRadius='5' MaxHeight='{TemplateBinding MaxDropDownHeight}'>
              <ScrollViewer VerticalScrollBarVisibility='Auto' HorizontalScrollBarVisibility='Disabled'>
                <ItemsPresenter KeyboardNavigation.DirectionalNavigation='Contained'/>
              </ScrollViewer>
            </Border>
          </Popup>
        </Grid>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Frame' Property='BorderBrush' Value='{DynamicResource PaletteMuted}'/></Trigger>
          <Trigger Property='IsKeyboardFocusWithin' Value='True'><Setter TargetName='Frame' Property='BorderBrush' Value='{DynamicResource PaletteBlue}'/></Trigger>
          <Trigger Property='IsEnabled' Value='False'><Setter TargetName='Frame' Property='Opacity' Value='.45'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>";

        static TextBlock Paragraph(string text,int size,string color){
            var block=ProfileText(text,size,color);
            block.TextTrimming=TextTrimming.None;block.TextWrapping=TextWrapping.Wrap;
            block.LineHeight=size+6;
            return block;
        }
        static void Identify(DependencyObject target,string id,string label){
            AutomationProperties.SetAutomationId(target,"Training_"+id);
            AutomationProperties.SetName(target,label);
        }
        static Border Frame(UIElement child,string fill,int x=0,int y=0){
            return new Border{Child=child,Background=BrushOf(fill),Padding=new Thickness(x,y,x,y)};
        }
        static void Pin(DockPanel parent,UIElement child,Dock side){
            DockPanel.SetDock(child,side);parent.Children.Add(child);
        }
        // Headings and notes use their natural height. The controls share the remaining space.
        static void AddRow(Grid parent,FrameworkElement child,int weight=0){
            Grid.SetRow(child,parent.RowDefinitions.Count);
            parent.RowDefinitions.Add(new RowDefinition{
                Height=weight==0?GridLength.Auto:new GridLength(weight,GridUnitType.Star)});
            parent.Children.Add(child);
        }
        static Button Command(string name,int width,Action run){
            var button=ProfileAction(name,width,run);
            button.FontSize=14;button.Height=38;button.Margin=new Thickness(0,0,10,0);
            return button;
        }
        ComboBox Choice(string id,string label,string[] items,Action<int> select){
            var field=new ComboBox{Style=choiceStyle,ItemsSource=items,SelectedIndex=0,Tag=id};
            Identify(field,id,label);
            field.SelectionChanged+=(sender,args)=>{
                if(!updating&&field.SelectedIndex>=0)select(field.SelectedIndex);
            };
            return field;
        }
        static void Paint(Button b,bool active){
            b.Foreground=BrushOf(active?Accent:Primer.Text);
            b.BorderBrush=BrushOf(active?Accent:Primer.Border);
            b.Background=BrushOf(active?Primer.Raised:Primer.Control);
        }

        // These five choices are independent of exercise presets. Roster indices
        // match Media.Fighters. The native picker translates them into grid coordinates.
        static bool MatchOption(string key)=>key=="stage"||key=="fighter1"||key=="fighter2"||key=="super1"||key=="super2";
        ComboBox MatchChoice(string key,string label,string[] items,int initial,Action<int> update=null){
            var field=Choice(key,label,items,i=>Change(key,i));
            values.Add(key,new Setting(0,items.Length-1,initial,i=>{
                field.SelectedIndex=i;
                update?.Invoke(i);
            }));
            return field;
        }
        Grid PickColumn(string title,string color,ComboBox field){
            var column=new Grid();
            var label=ProfileText(title,13,color,true);
            label.Margin=new Thickness(1,0,0,5);
            AddRow(column,label);
            AddRow(column,field);
            return column;
        }
        DockPanel FighterFields(int side,Func<int,ImageSource> portrait){
            string role=Lang.Get(side==1?"P1  ·  Игрок":"P2  ·  Манекен");
            string accent=side==1?Accent:"#FF988E";
            var row=new DockPanel{VerticalAlignment=VerticalAlignment.Center};
            var face=new Image{Stretch=Stretch.Uniform,Width=66,Height=66};
            RenderOptions.SetBitmapScalingMode(face,BitmapScalingMode.HighQuality);
            var tile=Frame(face,Primer.Control);
            tile.Margin=new Thickness(0,0,13,0);tile.CornerRadius=new CornerRadius(6);
            tile.BorderBrush=BrushOf(Primer.Border);tile.BorderThickness=new Thickness(1);
            Pin(row,tile,Dock.Left);
            var super=MatchChoice("super"+side,"P"+side+" Super Art",new[]{"I","II","III"},0);
            var art=PickColumn("Super Art",Dim,super);
            art.Width=95;art.Margin=new Thickness(12,0,0,0);Pin(row,art,Dock.Right);
            var fighter=MatchChoice("fighter"+side,role,Fighters,side==1?0:11,i=>{
                face.Source=portrait(i);tile.ToolTip=Fighters[i];
            });
            row.Children.Add(PickColumn(role,accent,fighter));
            return row;
        }
        Border MatchStrip(Func<int,ImageSource> portrait){
            var strip=new Grid();
            strip.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(5,GridUnitType.Star)});
            strip.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(2,GridUnitType.Star),MinWidth=340,MaxWidth=440});
            var pair=new Grid{Margin=new Thickness(26,13,26,13)};
            pair.ColumnDefinitions.Add(new ColumnDefinition());
            pair.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(60)});
            pair.ColumnDefinitions.Add(new ColumnDefinition());
            pair.Children.Add(FighterFields(1,portrait));
            var vs=ArcadeTitle("VS",17);vs.Foreground=BrushOf(Primer.MenuActive);
            vs.HorizontalAlignment=HorizontalAlignment.Center;vs.VerticalAlignment=VerticalAlignment.Center;
            Grid.SetColumn(vs,1);pair.Children.Add(vs);
            var second=FighterFields(2,portrait);Grid.SetColumn(second,2);pair.Children.Add(second);
            strip.Children.Add(pair);
            var stages=new[]{Lang.Get("Как в игре"),"Gill","Alex","Ryu","Yun","Dudley","Necro","Hugo","Ibuki","Elena","Oro",
                            "Yang","Ken","Sean","Urien","Akuma","Shin Akuma","Chun-Li","Makoto","Twelve","Remy"};
            var stageLabel=Lang.Get("Арена");
            var location=PickColumn(stageLabel,White,MatchChoice("stage",stageLabel,stages,0));
            location.Margin=new Thickness(24,0,24,0);location.VerticalAlignment=VerticalAlignment.Center;
            Grid.SetColumn(location,1);strip.Children.Add(location);
            return new Border{Child=strip,Background=BrushOf(Primer.Panel),BorderThickness=new Thickness(0,0,0,1),BorderBrush=BrushOf(Primer.Border)};
        }

        internal PracticePanel(Grid root,Button start,Func<int,ImageSource> portrait){
            choiceStyle=(Style)XamlReader.Parse(ChoiceTemplate);
            root.Children.Remove(start);
            var body=new DockPanel();
            var shell=Frame(body,Primer.Panel);
            shell.CornerRadius=new CornerRadius(8);shell.BorderBrush=BrushOf(Primer.Border);shell.BorderThickness=new Thickness(1);
            root.Children.Add(shell);

            var header=new DockPanel{Height=64};
            Pin(body,Frame(header,Primer.Control,22,0),Dock.Top);
            var title=ArcadeTitle(Lang.Get("Тренировка"),19);
            title.Margin=new Thickness(0,0,32,0);Pin(header,title,Dock.Left);
            exercise=Choice("exercise",Lang.Get("Упражнение"),new[]{Lang.Get("Свой набор"),Lang.Get("Отработка комбо"),Lang.Get("Ответ после блока"),
                Lang.Get("Подъём с атакой"),Lang.Get("Случайный блок"),Lang.Get("Парирование P2"),Lang.Get("Разрыв броска")},
                index=>{if(index==0)Load();else ApplyExercise(index);});
            exercise.Width=193;
            exercise.ToolTip=Lang.Get("Выбрать упражнение и заменить текущие параметры. Сохранённый набор останется на диске.");
            Pin(header,exercise,Dock.Right);
            var label=ProfileText(Lang.Get("Упражнение"),13,Dim);
            label.Margin=new Thickness(5,0,10,0);Pin(header,label,Dock.Right);
            var row=new StackPanel{Orientation=Orientation.Horizontal};
            header.Children.Add(row);
            foreach(string name in new[]{Lang.Get("Манекен"),Lang.Get("Контратака"),Lang.Get("Записи"),Lang.Get("Бой"),Lang.Get("Экран"),Lang.Get("Приёмы")}){
                int index=tabs.Count;
                var tab=ProfileAction(name,0,()=>ShowPage(index));
                tab.Width=double.NaN;tab.Height=63;tab.FontSize=15;
                tab.Padding=new Thickness(14,0,14,0);tab.Margin=new Thickness(0);
                tab.BorderThickness=new Thickness(0,0,0,3);
                Identify(tab,"tab"+index,name);
                tabs.Add(tab);row.Children.Add(tab);
                var page=new Grid{Margin=new Thickness(26,22,26,22)};
                Identify(page,"page"+index,name);
                pages.Add(page);pane.Children.Add(page);
            }

            Pin(body,MatchStrip(portrait),Dock.Top);
            var foot=new DockPanel{MinHeight=68};
            Pin(body,Frame(foot,Primer.Control,22,0),Dock.Bottom);
            start.Content=Lang.Get("Начать тренировку");start.Height=42;start.Width=212;start.Margin=new Thickness(0);
            start.FontSize=16;start.VerticalAlignment=VerticalAlignment.Center;
            start.ToolTip=Lang.Get("Запустить FBNeo с текущими параметрами");
            Pin(foot,start,Dock.Right);
            save=Command(Lang.Get("Сохранить"),122,Save);
            save.ToolTip=Lang.Get("Запомнить настройки на этом ПК для своего профиля");
            Pin(foot,save,Dock.Right);
            var reset=Command(Lang.Get("Сбросить"),108,()=>ApplyExercise(0));
            reset.ToolTip=Lang.Get("Вернуть исходные параметры. Записи в слотах сохранятся.");
            Pin(foot,reset,Dock.Left);
            restore=Command(Lang.Get("Загрузить"),108,Load);
            restore.ToolTip=Lang.Get("Вернуть последний сохранённый набор этого профиля");
            Pin(foot,restore,Dock.Left);
            notice.Margin=new Thickness(7,0,12,0);
            AutomationProperties.SetLiveSetting(notice,AutomationLiveSetting.Polite);
            foot.Children.Add(notice);

            pane.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(5,GridUnitType.Star)});
            pane.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(2,GridUnitType.Star),MinWidth=340,MaxWidth=440});
            var keys=new Grid();
            var guide=Frame(keys,Primer.Canvas,24,22);
            Identify(guide,"shortcuts",Lang.Get("Клавиши в FBNeo"));
            Grid.SetColumn(guide,1);pane.Children.Add(guide);
            AddRow(keys,ProfileText(Lang.Get("Клавиши в FBNeo"),17,White,true));
            AddRow(keys,new Border{Height=11});
            Hotkey(keys,"F2",Lang.Get("Подтвердить выбор за P2"));
            Hotkey(keys,"F3",Lang.Get("Сбросить бой"));
            Hotkey(keys,"F4",Lang.Get("Вернуться к выбору бойцов"));
            Hotkey(keys,"F5",Lang.Get("Настроить управление"));
            AddRow(keys,new Border{Height=1,Background=BrushOf(Primer.Border),Margin=new Thickness(0,8,0,8)});
            Hotkey(keys,"F6",Lang.Get("Начать или завершить запись"));
            Hotkey(keys,"F7",Lang.Get("Включить или остановить повтор"));
            Hotkey(keys,"F8",Lang.Get("Перейти к следующему слоту"));
            Hotkey(keys,"F9",Lang.Get("Показать хитбоксы"));
            Hotkey(keys,"F11",Lang.Get("Показать историю ввода"));
            Hotkey(keys,"F12 ×2",Lang.Get("Удалить запись из слота"));
            Identify(viewport,"viewport",Lang.Get("Параметры тренировки"));
            viewport.Content=pane;
            body.Children.Add(viewport);

            BuildDummy(pages[0]);BuildCounter(pages[1]);BuildRecorder(pages[2]);
            BuildFight(pages[3]);BuildDisplay(pages[4]);BuildSpecial(pages[5]);
            ShowPage(0);
            updating=false;
        }

        static void Hotkey(Grid parent,string key,string text){
            var row=new DockPanel{MinHeight=37};
            var letter=ProfileText(key,13,key=="F12 ×2"?"#FFB8BB":Accent,true);
            letter.HorizontalAlignment=HorizontalAlignment.Center;
            var chip=Frame(letter,Primer.Control);chip.Width=58;chip.Height=25;
            chip.Margin=new Thickness(0,0,11,0);chip.CornerRadius=new CornerRadius(4);
            var description=ProfileText(text,13.5,White);
            description.TextTrimming=TextTrimming.None;description.TextWrapping=TextWrapping.Wrap;
            row.Children.Add(chip);row.Children.Add(description);AddRow(parent,row,1);
        }
        void ShowPage(int selected){
            for(int i=0;i<pages.Count;i++){
                bool on=i==selected;
                pages[i].Visibility=on?Visibility.Visible:Visibility.Collapsed;
                MarkTab(tabs[i],on,TabAccent);
            }
            if(selected==2&&loaded)ReadSlots();
            viewport.ScrollToTop();
        }

        static TextBlock Heading(Grid page,string title,string hint){
            AddRow(page,ProfileText(title,20,White,true));
            var help=Paragraph(hint,14,Dim);help.Margin=new Thickness(0,4,0,13);
            AddRow(page,help);
            return help;
        }
        static void Line(Grid page,string title,string hint,FrameworkElement field){
            var grid=new Grid{MinHeight=48};
            grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(3,GridUnitType.Star)});
            grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(2,GridUnitType.Star),MinWidth=294,MaxWidth=520});
            var names=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,3,14,3)};
            names.Children.Add(ProfileText(title,15,White,true));
            if(!string.IsNullOrEmpty(hint)){
                var tip=Paragraph(hint,13,Dim);tip.Margin=new Thickness(0,1,0,0);
                names.Children.Add(tip);
            }
            grid.Children.Add(names);Grid.SetColumn(field,1);grid.Children.Add(field);
            AddRow(page,new Border{Child=grid,BorderThickness=new Thickness(0,1,0,0),BorderBrush=BrushOf(Primer.Border)},1);
        }
        void Options(Grid page,string id,string title,string hint,int initial,params string[] items){
            var field=Choice(id,title,items,i=>Change(id,i));
            values.Add(id,new Setting(0,items.Length-1,initial,i=>field.SelectedIndex=i));
            Line(page,title,hint,field);
        }
        void Switch(Grid page,string id,string title,string hint,int initial=0,string no=null,string yes=null){
            no=no??Lang.Get("Выкл.");yes=yes??Lang.Get("Вкл.");
            var pair=new UniformGrid{Columns=2};
            var left=Command(no,0,()=>Change(id,0));
            var right=Command(yes,0,()=>Change(id,1));
            left.Width=right.Width=double.NaN;
            left.Margin=new Thickness(0,0,6,0);right.Margin=new Thickness(6,0,0,0);
            left.Height=right.Height=35;
            Identify(left,id+"_0",title+" · "+no);Identify(right,id+"_1",title+" · "+yes);
            pair.Children.Add(left);pair.Children.Add(right);
            values.Add(id,new Setting(0,1,initial,i=>{Paint(left,i==0);Paint(right,i!=0);}));
            Line(page,title,hint,pair);
        }
        void Range(Grid page,string id,string title,string hint,int min,int max,int initial){
            var control=new DockPanel{VerticalAlignment=VerticalAlignment.Center};
            var amount=ProfileText("",15,Accent,true);
            amount.TextAlignment=TextAlignment.Center;amount.Width=50;
            var minus=Command("−",32,()=>Change(id,values[id].Value-1));
            var plus=Command("+",32,()=>Change(id,values[id].Value+1));
            Identify(plus,id+"_plus",Lang.Get("Увеличить · ")+title);Identify(minus,id+"_minus",Lang.Get("Уменьшить · ")+title);
            plus.Margin=minus.Margin=new Thickness(0);plus.Height=minus.Height=32;
            Pin(control,plus,Dock.Right);Pin(control,amount,Dock.Right);Pin(control,minus,Dock.Right);
            var slider=new Slider{Minimum=min,Maximum=max,TickFrequency=1,SmallChange=1,LargeChange=5,
                IsSnapToTickEnabled=true,IsMoveToPointEnabled=true,VerticalAlignment=VerticalAlignment.Center,
                Margin=new Thickness(0,0,13,0)};
            Identify(slider,id,title);
            slider.ValueChanged+=(s,e)=>{if(!updating)Change(id,(int)Math.Round(e.NewValue));};
            values.Add(id,new Setting(min,max,initial,n=>{
                slider.Value=n;amount.Text=n.ToString(Culture);
                minus.IsEnabled=n>min;plus.IsEnabled=n<max;
            }));
            control.Children.Add(slider);
            Line(page,title,hint,control);
        }

        void BuildDummy(Grid page){
            Heading(page,Lang.Get("Манекен P2"),Lang.Get("Выберите стойку и защиту второго бойца. Бойцов и Super Art можно сменить в игре по F4."));
            Options(page,"dummy",Lang.Get("Стойка и движение"),Lang.Get("Для ручного управления настройте P2 по F5."),0,
                Lang.Get("Второй контроллер"),Lang.Get("Стоять"),Lang.Get("Сидеть"),Lang.Get("Прыгать на месте"),Lang.Get("Прыгать вперёд"),Lang.Get("Прыгать назад"),Lang.Get("Идти вперёд"),Lang.Get("Идти назад"));
            Options(page,"guard",Lang.Get("Защита"),Lang.Get("Блок после первого удара помогает проверять комбо."),0,
                Lang.Get("Без защиты"),Lang.Get("Блок стоя"),Lang.Get("Блок сидя"),Lang.Get("Случайный блок"),Lang.Get("Блок после первого удара"),
                Lang.Get("Верхнее парирование"),Lang.Get("Нижнее парирование"),Lang.Get("Случайное парирование"),
                Lang.Get("Красное парри вверх"),Lang.Get("Красное парри вниз"));
            Range(page,"red_hits",Lang.Get("Блоки до красного парри"),Lang.Get("Сколько ударов принять в блок перед парированием."),1,20,1);
            Range(page,"red_delay",Lang.Get("Задержка красного парри"),Lang.Get("Кадры от блока до попытки парирования."),1,30,4);
            Options(page,"techthrows",Lang.Get("Разрыв броска"),Lang.Get("Как манекен реагирует на попытку броска."),0,
                Lang.Get("Вручную"),Lang.Get("Пытаться каждый раз"),Lang.Get("Случайно"));
            Options(page,"quickrise",Lang.Get("Быстрый подъём"),Lang.Get("После нокдауна, если игра позволяет подняться раньше."),0,
                Lang.Get("Вручную"),Lang.Get("Всегда"),Lang.Get("Никогда"),Lang.Get("Случайно"));
            Switch(page,"parrycooldown",Lang.Get("Пауза между парированиями"),Lang.Get("Сброс влияет только на попытки парирования P2."),0,Lang.Get("Как в игре"),Lang.Get("Сбрасывать"));
            Options(page,"spacing",Lang.Get("Начальная дистанция"),Lang.Get("При старте боя и после сброса по F3."),0,
                Lang.Get("Как в игре"),Lang.Get("Вплотную"),Lang.Get("Средняя"),Lang.Get("Далеко"));
        }

        void BuildCounter(Grid page){
            Heading(page,Lang.Get("Контратака манекена"),Lang.Get("Манекен попытается выполнить выбранное действие, когда снова сможет двигаться."));
            Options(page,"counter",Lang.Get("Действие"),Lang.Get("Можно повторить комбинацию из выбранного слота."),0,
                Lang.Get("Без контратаки"),Lang.Get("LP   Лёгкий удар рукой"),Lang.Get("MP   Средний удар рукой"),Lang.Get("HP   Сильный удар рукой"),
                Lang.Get("LK   Лёгкий удар ногой"),Lang.Get("MK   Средний удар ногой"),Lang.Get("HK   Сильный удар ногой"),Lang.Get("Бросок"),Lang.Get("Прыжок назад"),Lang.Get("Запись из слота"),
                Lang.Get("Прыжок вперёд"),Lang.Get("Рывок вперёд"),Lang.Get("Рывок назад"),Lang.Get("Оверхед MP+MK"),
                "↓ ↘ →  HP","→ ↓ ↘  HP","↓ ↙ ←  HK","↓ ↘ → ↓ ↘ →  HP",Lang.Get("Случайная запись с весами"),Lang.Get("Своя команда"));
            Options(page,"motion",Lang.Get("Направление"),Lang.Get("Для действия «Своя команда». Ввод для бойца слева."),0,
                Lang.Get("Без направления"),Lang.Get("Вперёд   →"),Lang.Get("Назад   ←"),Lang.Get("Вниз   ↓"),"236    ↓ ↘ →","214    ↓ ↙ ←",
                "623    → ↓ ↘","421    ← ↓ ↙","41236    ← ↙ ↓ ↘ →","63214    → ↘ ↓ ↙ ←",
                "236236    ↓ ↘ → ↓ ↘ →","214214    ↓ ↙ ← ↓ ↙ ←",Lang.Get("[4] 6    Зажать ←, затем →"),Lang.Get("[2] 8    Зажать ↓, затем ↑"));
            Options(page,"button",Lang.Get("Кнопки"),Lang.Get("Для действия «Своя команда». P — рука, K — нога."),1,
                Lang.Get("Без кнопки"),"LP","MP","HP","LK","MK","HK","LP + MP","MP + HP","LK + MK","MK + HK",
                "LP + LK","MP + MK","HP + HK","LP + MP + HP","LK + MK + HK");
            Options(page,"trigger",Lang.Get("Момент ответа"),Lang.Get("Когда пробовать контратаку."),0,
                Lang.Get("После любого контакта"),Lang.Get("После попадания"),Lang.Get("После блока"),Lang.Get("После парирования"),Lang.Get("После нокдауна"));
            Range(page,"delay",Lang.Get("Задержка в кадрах"),Lang.Get("Ноль для ответа без дополнительной паузы."),0,60,0);
            Range(page,"delayrng",Lang.Get("Случайная добавка в кадрах"),Lang.Get("К задержке добавится от нуля до выбранного значения."),0,15,0);
            var hint=Paragraph(Lang.Get("Для повтора комбинации выберите «Запись из слота». Во вкладке «Записи» задайте слот и ручной повтор. Для случайного ответа задайте веса записей."),14,Dim);
            hint.Margin=new Thickness(0,11,0,0);AddRow(page,hint);
        }

        void BuildRecorder(Grid page){
            Heading(page,Lang.Get("Записи манекена"),Lang.Get("Выберите слот. Число под ним задаёт вес при случайном выборе. Ноль исключает запись."));
            var slots=new UniformGrid{Columns=8,Height=68,Margin=new Thickness(0,2,0,9)};
            var weights=new UniformGrid{Columns=8,Height=36,Margin=new Thickness(0,0,0,12)};
            string[] amounts=Enumerable.Range(0,11).Select(n=>n.ToString(Culture)).ToArray();
            for(int i=0;i<8;i++){
                int slot=i+1;
                var button=slotButtons[i]=Command("",84,()=>Change("slot",slot));
                button.Width=double.NaN;button.Height=64;button.Margin=new Thickness(0,0,i==7?0:6,0);
                button.Padding=new Thickness(1);
                var content=new StackPanel();
                var number=ProfileText(slot.ToString(Culture),18,White,true);
                number.HorizontalAlignment=HorizontalAlignment.Center;content.Children.Add(number);
                slotInfo[i]=ProfileText("",12,Dim);slotInfo[i].HorizontalAlignment=HorizontalAlignment.Center;
                content.Children.Add(slotInfo[i]);button.Content=content;slots.Children.Add(button);
                Identify(button,"slot"+slot,Lang.Get("Слот ")+slot);
                string id="weight"+slot;
                var weight=Choice(id,Lang.Get("Вес слота ")+slot,amounts,n=>Change(id,n));
                weight.Margin=button.Margin;
                weight.ToolTip=Lang.Get("Вес слота ")+slot+Lang.Get(" при случайном воспроизведении");
                weights.Children.Add(weight);
                values.Add(id,new Setting(0,10,1,n=>weight.SelectedIndex=n));
            }
            AddRow(page,slots);AddRow(page,weights);
            values.Add("slot",new Setting(1,8,1,n=>{
                for(int i=0;i<8;i++)Paint(slotButtons[i],n==i+1);
            }));
            Options(page,"playback",Lang.Get("Повтор"),Lang.Get("Для ручного повтора нажмите F7 в игре."),0,
                Lang.Get("Вручную"),Lang.Get("Один раз автоматически"),Lang.Get("По кругу"),Lang.Get("Случайно по кругу"));
            Range(page,"record_offset",Lang.Get("Сдвиг повтора в кадрах"),Lang.Get("Минус пропускает первые кадры, плюс добавляет паузу."),-60,60,0);
            Switch(page,"trim",Lang.Get("Паузы в начале и конце"),Lang.Get("Убирать нейтральные кадры при записи."),0,Lang.Get("Оставить"),Lang.Get("Обрезать"));
            var files=new DockPanel{MinHeight=40,Margin=new Thickness(0,7,0,0)};
            importSlot=Command(Lang.Get("Импорт .bin"),115,()=>TransferSlot(true));
            exportSlot=Command(Lang.Get("Экспорт .bin"),118,()=>TransferSlot(false));
            exportSlot.Margin=new Thickness(0);
            importSlot.ToolTip=Lang.Get("Загрузить запись SF3 Next в выбранный слот");
            exportSlot.ToolTip=Lang.Get("Сохранить копию записи из выбранного слота");
            Identify(importSlot,"import",Lang.Get("Импортировать запись"));Identify(exportSlot,"export",Lang.Get("Экспортировать запись"));
            Pin(files,exportSlot,Dock.Right);Pin(files,importSlot,Dock.Right);
            captureHint.Margin=new Thickness(0,0,12,0);files.Children.Add(captureHint);AddRow(page,files);
            var help=Paragraph(Lang.Get("Для записи нажмите F6, введите серию на P1 и снова нажмите F6. Лимит 1 800 кадров, около 30 секунд. Слоты общие на этом ПК. Для удаления дважды нажмите F12 за две секунды."),14,Dim);
            help.Margin=new Thickness(0,6,0,0);AddRow(page,help);
        }

        void BuildFight(Grid page){
            Heading(page,Lang.Get("Ресурсы бойцов"),Lang.Get("Настройки P1 и P2 применяются независимо. Для восстановления задайте паузу в кадрах."));
            var grid=new Grid{Margin=new Thickness(0,6,0,15)};
            grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(174)});
            grid.ColumnDefinitions.Add(new ColumnDefinition());grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.RowDefinitions.Add(new RowDefinition{Height=new GridLength(30)});
            for(int i=1;i<=3;i++)grid.RowDefinitions.Add(new RowDefinition{MinHeight=51});
            string[] labels={"",Lang.Get("Здоровье"),Lang.Get("Оглушение"),"Super Art"};
            for(int i=1;i<=3;i++){
                var title=ProfileText(labels[i],15,White,true);Grid.SetRow(title,i);grid.Children.Add(title);
            }
            for(int side=1;side<=2;side++){
                var who=ProfileText(side==1?Lang.Get("P1    Игрок"):Lang.Get("P2    Манекен"),15,side==1?Accent:"#FFB3C3",true);
                who.Margin=new Thickness(8,0,0,0);Grid.SetColumn(who,side);grid.Children.Add(who);
                for(int i=1;i<=3;i++){
                    string id=(i==1?"life":i==2?"stun":"meter")+side;
                    string[] options=i==1?new[]{Lang.Get("Как в игре"),Lang.Get("После комбо"),Lang.Get("Бесконечное")}:
                        i==2?new[]{Lang.Get("Как в игре"),Lang.Get("Сброс после комбо"),Lang.Get("Отключено")}:
                        new[]{Lang.Get("Как в игре"),Lang.Get("Полная шкала"),Lang.Get("Пустая шкала"),Lang.Get("После комбо")};
                    var choice=Choice(id,labels[i]+" P"+side,options,n=>Change(id,n));
                    choice.Margin=new Thickness(8,0,0,0);
                    Grid.SetColumn(choice,side);Grid.SetRow(choice,i);grid.Children.Add(choice);
                    values.Add(id,new Setting(0,options.Length-1,1,n=>choice.SelectedIndex=n));
                }
            }
            AddRow(page,grid,3);
            Range(page,"refill",Lang.Get("Пауза до восстановления"),Lang.Get("Кадры покоя для режимов «После комбо»."),1,120,20);
            Switch(page,"timer",Lang.Get("Время раунда"),Lang.Get("Остановите таймер для длинных серий."),1,Lang.Get("Как в игре"),Lang.Get("Бесконечное"));
        }

        void BuildDisplay(Grid page){
            Heading(page,Lang.Get("Информация в бою"),Lang.Get("Отметьте, какие данные показывать в окне эмулятора при старте тренировки."));
            Switch(page,"inputs",Lang.Get("История ввода"),Lang.Get("Направления и кнопки обоих игроков. В игре нажмите F11."));
            Switch(page,"gauges",Lang.Get("Значения шкал"),Lang.Get("Здоровье, оглушение, энергия Super Art и запас делений."));
            Switch(page,"boxes",Lang.Get("Хитбоксы"),Lang.Get("Области взаимодействия бойцов. В игре нажмите F9."));
            Switch(page,"damage",Lang.Get("Урон и комбо"),Lang.Get("Показывать урон и число попаданий."));
            Switch(page,"advantage",Lang.Get("Преимущество в кадрах"),Lang.Get("Оценка разницы во времени восстановления бойцов."));
            Switch(page,"distance",Lang.Get("Дистанция"),Lang.Get("Расстояние между осями бойцов в игровых пикселях."));
        }

        void BuildSpecial(Grid page){
            specialHint=Heading(page,Lang.Get("Отработка приёмов P1"),"");
            Options(page,"special",Lang.Get("Подсказки в игре"),Lang.Get("Выберите, какой приём отрабатывать первым бойцом."),0,
                Lang.Get("Выключены"),Lang.Get("Парирование"),Lang.Get("Заряд приёма"),"Hyakuretsu Kyaku   ·   Chun-Li");
            Switch(page,"follow",Lang.Get("Расположение"),Lang.Get("Индикатор может перемещаться вместе с бойцом."),0,Lang.Get("Сверху"),Lang.Get("Рядом с P1"));
            Switch(page,"parry_forward",Lang.Get("Парирование вперёд"),Lang.Get("Показать момент ввода вперёд на земле."),1);
            Switch(page,"parry_down",Lang.Get("Нижнее парирование"),Lang.Get("Показать момент ввода вниз на земле."),1);
            Switch(page,"parry_air",Lang.Get("Парирование в воздухе"),Lang.Get("При прыжке первым бойцом."),1);
            Switch(page,"parry_anti",Lang.Get("Парирование атаки с воздуха"),Lang.Get("Когда соперник атакует из прыжка."),1);
            Switch(page,"overcharge",Lang.Get("После полного заряда"),Lang.Get("Показывать дополнительные кадры удержания."));
        }

        void ReadSlots(){
            for(int i=0;i<8;i++){
                int length=frames[i]=SlotLength(i+1);
                string info=length<0?Lang.Get("Ошибка"):length==0?Lang.Get("Пусто"):length+Lang.Get(" к.");
                slotInfo[i].Text=info;slotInfo[i].Foreground=BrushOf(length<0?Warning:length>0?Accent:Dim);
                slotButtons[i].ToolTip=length>0?Lang.Get("Слот ")+(i+1)+"   ·   "+length+Lang.Get(" кадр."):Lang.Get("Слот ")+(i+1)+"   ·   "+info;
            }
            UpdateHint();
        }
        string SlotFile(int slot)=>Path.Combine(folderPath,"training-slot-"+slot.ToString(Culture)+".bin");
        const int ShortestClip=10,LongestClip=8+1800*2;
        static bool ValidClip(byte[] data){
            // Same format as the native trainer. Bits 2..11 are directions and six buttons.
            if(data==null||data.Length<ShortestClip||data.Length>LongestClip||(data.Length&1)!=0||
                Encoding.ASCII.GetString(data,0,8)!="SF3REC01")return false;
            for(int i=8;i<data.Length;i+=2){
                int keys=data[i]|(data[i+1]<<8);
                if((keys&~0xffc)!=0)return false;
            }
            return true;
        }
        static void CheckClipValidation(){
            var sample=new byte[ShortestClip];
            Encoding.ASCII.GetBytes("SF3REC01").CopyTo(sample,0);
            sample[8]=0xfc;sample[9]=0x0f;
            if(!ValidClip(sample))throw new InvalidDataException("Training clip mask");
            sample[8]|=1;
            if(ValidClip(sample))throw new InvalidDataException("Training system input");
            sample[8]=0;sample[9]=16;
            if(ValidClip(sample))throw new InvalidDataException("Training replay input");
            Array.Resize(ref sample,LongestClip);sample[9]=0;
            if(!ValidClip(sample))throw new InvalidDataException("Training clip limit");
            sample[LongestClip-1]=0x80;
            if(ValidClip(sample))throw new InvalidDataException("Training last input");
            sample[LongestClip-1]=0;
            Array.Resize(ref sample,LongestClip+2);
            if(ValidClip(sample))throw new InvalidDataException("Training excessive length");
            Array.Resize(ref sample,11);
            if(ValidClip(sample))throw new InvalidDataException("Training short frame");
            Array.Resize(ref sample,10);sample[0]=0;
            if(ValidClip(sample))throw new InvalidDataException("Training bad header");
        }
        static void CheckBinPath(string path){
            if(!Path.GetExtension(path).Equals(".bin",StringComparison.OrdinalIgnoreCase)||
                path.IndexOf(':',2)>=0)throw new InvalidDataException();
            if(File.Exists(path)&&(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
                throw new IOException();
        }
        static byte[] ReadClip(string path){
            CheckBinPath(path);
            using(var fs=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read))
            using(var reader=new BinaryReader(fs)){
                long length=fs.Length;
                if(length<ShortestClip||length>LongestClip)throw new InvalidDataException();
                var data=reader.ReadBytes((int)length);
                if(data.Length!=length||!ValidClip(data))throw new InvalidDataException();
                return data;
            }
        }
        int SlotLength(int slot){
            if(folderPath==null)return 0;
            try{
                string path=SlotFile(slot);
                return File.Exists(path)?(ReadClip(path).Length-8)/2:0;
            }catch(InvalidDataException){return -1;}
            catch(IOException){return -1;}catch(UnauthorizedAccessException){return -1;}
        }
        static void WriteClip(string path,byte[] data,bool replace){
            CheckBinPath(path);
            if(!ValidClip(data))throw new InvalidDataException();
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            bool created=false;
            try{
                using(var stream=File.Open(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    created=true;stream.Write(data,0,data.Length);stream.Flush(true);
                }
                if(replace)File.Replace(temp,path,null);
                else File.Move(temp,path);
                created=false;
            }finally{
                if(created)try{File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }
        void TransferSlot(bool import){
            if(folderPath==null)return;
            int slot=values["slot"].Value;
            string local=SlotFile(slot);
            var owner=Window.GetWindow(pane);
            try{
                Microsoft.Win32.FileDialog dlg=import?
                    (Microsoft.Win32.FileDialog)new Microsoft.Win32.OpenFileDialog{
                        Title=Lang.Get("Загрузить запись в слот ")+slot,CheckFileExists=true,Multiselect=false}:
                    new Microsoft.Win32.SaveFileDialog{
                        Title=Lang.Get("Экспорт записи из слота ")+slot,OverwritePrompt=true,FileName="SF3-Next-"+slot+".bin"};
                dlg.DefaultExt=".bin";dlg.AddExtension=true;dlg.Filter=Lang.Get("Запись манекена SF3 Next (*.bin)|*.bin");
                dlg.ValidateNames=true;dlg.CheckPathExists=true;
                if(dlg.ShowDialog(owner)!=true)return;
                string external=Path.GetFullPath(dlg.FileName);
                if(!import){
                    if(Enumerable.Range(1,8).Any(i=>string.Equals(external,SlotFile(i),StringComparison.OrdinalIgnoreCase))){
                        Message(Lang.Get("Выберите отдельный файл для экспорта."),Warning);return;
                    }
                    WriteClip(external,ReadClip(local),File.Exists(external));
                    Message(Lang.Get("Запись из слота ")+slot+Lang.Get(" сохранена в файле."),Accent);
                    return;
                }
                byte[] data=ReadClip(external);
                if(string.Equals(local,external,StringComparison.OrdinalIgnoreCase)){
                    Message(Lang.Get("Этот файл уже находится в выбранном слоте."));return;
                }
                // Share the offline session guard with Session.Start. FBNeo keeps all clips in memory.
                using(var reservation=new System.Threading.Mutex(true,@"Local\SF3NextSession_0",out bool acquired)){
                    if(!acquired){Message(Lang.Get("Закройте офлайн-игру перед импортом."),Warning);return;}
                    try{
                        bool replace=File.Exists(local);
                        if(replace&&MessageBox.Show(owner,Lang.Get("Заменить запись в слоте ")+slot+
                            Lang.Get("? Она общая для всех профилей на этом ПК."),Lang.Get("Импорт записи"),
                            MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                        if((Directory.CreateDirectory(folderPath).Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException();
                        WriteClip(local,data,replace);
                    }finally{reservation.ReleaseMutex();}
                }
                Message(Lang.Get("Запись загружена в слот ")+slot+".",Accent);
            }catch(InvalidDataException){Message(Lang.Get("Нужна запись SF3 Next .bin длиной до 1 800 кадров."),Warning);}
            catch(Exception e) when(e is IOException||e is UnauthorizedAccessException||e is NotSupportedException||
                e is ArgumentException||e is System.Runtime.InteropServices.COMException||e is System.Security.SecurityException){
                Message(Lang.Get("Ошибка доступа к файлу. Проверьте папку и повторите."),Warning);
            }finally{ReadSlots();}
        }
        void UpdateHint(){
            int mode=values["special"].Value;
            bool noParry=mode==1&&values["parry_forward"].Value+values["parry_down"].Value+
                values["parry_air"].Value+values["parry_anti"].Value==0;
            specialHint.Foreground=BrushOf(noParry?Warning:Dim);
            specialHint.Text=noParry?Lang.Get("Включите хотя бы один вид парирования, чтобы увидеть индикаторы в игре."):
                mode==1?Lang.Get("Индикаторы покажут окно ввода, паузу в кадрах и оценку момента нажатия."):
                mode==2?Lang.Get("Заряд из 43 кадров и время до сброса для Alex, Oro, Urien, Remy, Q и Chun-Li."):
                mode==3?Lang.Get("Выберите Chun-Li за P1. Следите за числом нажатий LK, MK и HK и временем до сброса."):
                Lang.Get("Включите подсказки для парирования, заряда приёма или серии ударов ногой Chun-Li.");
            int slot=values["slot"].Value;
            int n=frames[slot-1];
            importSlot.IsEnabled=folderPath!=null;
            exportSlot.IsEnabled=folderPath!=null&&n>0;
            string text=n<0?Lang.Get("Не удалось прочитать запись в слоте ")+slot+".":n==0?
                Lang.Get("Слот ")+slot+Lang.Get(" пуст. Запишите действия в игре по F6."):
                Lang.Get("В слоте ")+slot+Lang.Get(" уже есть запись. Новая серия заменит её.");
            bool random=values["playback"].Value==3||values["counter"].Value==18;
            bool missing=random&&!frames.Where((count,i)=>count>0&&values["weight"+(i+1)].Value>0).Any();
            if(missing)text=Lang.Get("Для случайного выбора нужна хотя бы одна запись с весом больше нуля.");
            else missing=n<=0&&((values["playback"].Value>0&&values["playback"].Value<3)||values["counter"].Value==9);
            captureHint.Foreground=BrushOf(missing||n<0?Warning:Accent);
            captureHint.Text=text;
        }
        internal void Message(string text,string color=Dim){
            notice.Text=text;notice.ToolTip=text;notice.Foreground=BrushOf(color);
        }
        void Change(string key,int value){
            if(updating)return;
            var field=values[key];
            if(value<field.Min||value>field.Max||field.Value==value)return;
            updating=true;
            try{
                field.Value=value;field.Display(value);if(!MatchOption(key))exercise.SelectedIndex=0;
            }finally{updating=false;}
            UpdateHint();UpdateNotice();
        }
        void UpdateNotice(){
            bool changed=baseline!=Config();
            restore.IsEnabled=changed;
            Message(changed?Lang.Get("Изменения не сохранены. Можно сразу начать тренировку."):Lang.Get("Локальная тренировка без рейтинга."));
        }
        void Render(int recipe){
            updating=true;
            try{
                exercise.SelectedIndex=recipe;
                foreach(var field in values.Values)field.Display(field.Value);
            }finally{updating=false;}
            UpdateHint();UpdateNotice();
        }
        void ApplyExercise(int index){
            foreach(var item in values)if(index==0||!MatchOption(item.Key))item.Value.Value=item.Value.Initial;
            if(index!=0){
                values["dummy"].Value=1;values["spacing"].Value=1;
                values["inputs"].Value=1;values["gauges"].Value=1;
            }
            if(index==1)values["guard"].Value=4;
            if(index==2){
                values["guard"].Value=1;values["trigger"].Value=2;values["counter"].Value=1;
            }
            if(index==3){
                values["quickrise"].Value=1;values["trigger"].Value=4;values["counter"].Value=1;
            }
            if(index==4)values["guard"].Value=3;
            if(index==5)values["guard"].Value=7;
            if(index==6)values["techthrows"].Value=2;
            Render(index);
            if(index!=0)ShowPage(index==2||index==3?1:0);
        }

        internal void Open(string file,string folder){
            if(!loaded||settingsPath!=file){
                loaded=true;settingsPath=file;folderPath=folder;
                Load();
            }
            ReadSlots();
        }
        internal void TestExercise(int drill){
            if(settingsPath!=null)throw new InvalidOperationException("Training test must use isolated profile");
            Change("fighter1",drill==3?3:drill==2?5:0);
            Change("fighter2",drill==3?11:drill==2?10:0);
            Change("super1",drill%3);Change("super2",(drill+1)%3);Change("stage",drill==3?6:drill==2?17:20);
            ApplyExercise(2);
            // The scripted forward + HP is an overhead with Alex.
            Change("guard",drill==2?1:2);Change("boxes",1);Change("timer",1);
            Change("special",drill);Change("follow",1);Change("overcharge",1);
        }
        internal string Config(){
            var result=new StringBuilder();
            foreach(var key in values.Keys.OrderBy(x=>x,StringComparer.Ordinal))
                result.Append(key).Append('=').Append(values[key].Value.ToString(Culture)).AppendLine();
            return result.ToString();
        }

        void Load(){
            foreach(var field in values.Values)field.Value=field.Initial;
            bool failed=false;
            if(settingsPath!=null)try{
                var file=new FileInfo(settingsPath);
                if(file.Exists){
                    if((file.Attributes&FileAttributes.ReparsePoint)!=0||file.Length>4096)throw new IOException();
                    foreach(var line in File.ReadAllLines(settingsPath,Encoding.ASCII)){
                        int i=line.IndexOf('=');
                        if(i<1||!values.TryGetValue(line.Substring(0,i),out var field))continue;
                        if(int.TryParse(line.Substring(i+1),NumberStyles.AllowLeadingSign,Culture,out int n)&&n>=field.Min&&n<=field.Max)
                            field.Value=n;
                    }
                }
            }catch(IOException){failed=true;}catch(UnauthorizedAccessException){failed=true;}
            baseline=Config();
            Render(0);
            if(failed)Message(Lang.Get("Не удалось прочитать настройки. Загружены исходные значения."),Warning);
        }
        void Save(){
            if(settingsPath==null){Message(Lang.Get("В режиме проверки настройки не сохраняются."),Warning);return;}
            string temp=settingsPath+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                string data=Config();
                Directory.CreateDirectory(Path.GetDirectoryName(settingsPath));
                File.WriteAllText(temp,data,Encoding.ASCII);
                if(File.Exists(settingsPath)){
                    if((File.GetAttributes(settingsPath)&FileAttributes.ReparsePoint)!=0)throw new IOException();
                    File.Replace(temp,settingsPath,null);
                }else File.Move(temp,settingsPath);
                baseline=data;restore.IsEnabled=false;
                Message(Lang.Get("Настройки сохранены для этого профиля."),Accent);
            }catch(IOException){Message(Lang.Get("Не удалось сохранить настройки. Можно начать тренировку."),Warning);}
            catch(UnauthorizedAccessException){Message(Lang.Get("Нет доступа к папке настроек."),Warning);}
            finally{
                try{if(File.Exists(temp))File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }

        // Runs only in the isolated --preview path. No access to personal files.
        internal void Check(Action<string> capture){
            if(!loaded||settingsPath!=null||folderPath!=null)throw new InvalidOperationException("Training preview isolation");
            string initial=Config();
            if(values.Count!=52||!initial.Contains("slot=1\r\n")||!initial.Contains("refill=20\r\n"))
                throw new InvalidDataException("Training defaults");
            Change("fighter1",3);Change("fighter2",7);Change("super1",1);Change("super2",2);Change("stage",13);
            exercise.SelectedIndex=2;
            if(values["fighter1"].Value!=3||values["fighter2"].Value!=7||values["stage"].Value!=13||
                values["super1"].Value!=1||values["super2"].Value!=2)throw new InvalidDataException("Preset changed fighters");
            capture("training-pair-0919");
            if(values["counter"].Value!=1||values["trigger"].Value!=2)throw new InvalidDataException("Exercise selection");
            string[] names={"dummy","counter","record","fight","display","special"};
            for(int i=0;i<tabs.Count;i++){
                tabs[i].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(i==2)slotButtons[7].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(i==5)Change("special",1);
                if(i!=0)capture("training-"+names[i]+"-0919");
                pane.UpdateLayout();
                var page=pages[i];
                if(page.Visibility!=Visibility.Visible||page.ActualWidth<=0||page.ActualHeight<=0||
                    Math.Abs(page.ActualWidth+page.Margin.Left+page.Margin.Right-pane.ColumnDefinitions[0].ActualWidth)>2||
                    Math.Abs(page.ActualHeight+page.Margin.Top+page.Margin.Bottom-pane.ActualHeight)>2||
                    pane.ActualHeight+2<viewport.ViewportHeight||pane.ActualWidth+2<viewport.ViewportWidth)
                    throw new InvalidDataException("Training page layout "+i);
            }
            if(!Config().Contains("slot=8\r\n"))throw new InvalidDataException("Training slots");
            Change("delay",60);Change("delayrng",15);Change("refill",120);Change("counter",18);
            Change("weight8",10);Change("weight1",0);Change("guard",9);Change("red_delay",30);
            if(!Config().Contains("delay=60\r\n")||!Config().Contains("refill=120\r\n")||
                !Config().Contains("counter=18\r\n")||!Config().Contains("weight8=10\r\n")||
                !Config().Contains("weight1=0\r\n")||!Config().Contains("guard=9\r\n"))
                throw new InvalidDataException("Training ranges");
            Change("counter",19);Change("motion",13);Change("button",15);Change("red_hits",20);
            Change("record_offset",-60);Change("overcharge",1);Change("special",3);
            if(!Config().Contains("record_offset=-60\r\n")||!Config().Contains("counter=19\r\n")||
                !Config().Contains("motion=13\r\n")||!Config().Contains("button=15\r\n")||
                !Config().Contains("special=3\r\n")||!Config().Contains("red_hits=20\r\n"))
                throw new InvalidDataException("Special training ranges");
            CheckClipValidation();
            ApplyExercise(0);ShowPage(0);
            if(Config()!=initial)throw new InvalidDataException("Training reset");
        }
    }
}
}

