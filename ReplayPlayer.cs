using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Next {
// All positions in this window are relative to the selected game. The worker
// reconstructs any inputs from earlier games in the set before showing frame 0.
internal sealed class ReplayPlayer : Window {
    const string Layout = @"
<Grid xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
      xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
      Background='#141A22' TextElement.Foreground='#E6EDF3' TextElement.FontSize='14'
      SnapsToDevicePixels='True' UseLayoutRounding='True' Focusable='True'>
  <Grid.Resources>
    <Style TargetType='Button'>
      <Setter Property='Background' Value='#1E2732'/><Setter Property='Foreground' Value='#E6EDF3'/>
      <Setter Property='BorderBrush' Value='#384454'/><Setter Property='Height' Value='38'/>
      <Setter Property='Padding' Value='10,0'/><Setter Property='Margin' Value='0,0,7,0'/>
      <Setter Property='MinWidth' Value='42'/><Setter Property='Cursor' Value='Hand'/>
      <Setter Property='FontWeight' Value='SemiBold'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/>
      <Setter Property='Template'><Setter.Value>
        <ControlTemplate TargetType='Button'>
          <Border x:Name='Edge' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' CornerRadius='5'
                  Padding='{TemplateBinding Padding}' Background='{TemplateBinding Background}'>
            <ContentPresenter VerticalAlignment='Center' HorizontalAlignment='Center'/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Edge' Property='Background' Value='#2B3848'/></Trigger>
            <Trigger Property='Tag' Value='on'><Setter Property='Foreground' Value='#FFDA69'/><Setter TargetName='Edge' Property='Background' Value='#332E20'/><Setter TargetName='Edge' Property='BorderBrush' Value='#967639'/></Trigger>
            <Trigger Property='Tag' Value='play'><Setter TargetName='Edge' Property='Background' Value='#F1CA51'/><Setter Property='Foreground' Value='#181D25'/></Trigger>
            <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='Edge' Property='BorderBrush' Value='#84C4FF'/></Trigger>
            <Trigger Property='IsPressed' Value='True'><Setter TargetName='Edge' Property='Opacity' Value='.67'/></Trigger>
            <Trigger Property='IsEnabled' Value='False'><Setter TargetName='Edge' Property='Opacity' Value='.36'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value></Setter>
    </Style>
    <Style TargetType='ComboBoxItem'>
      <Setter Property='Foreground' Value='#E6EDF3'/><Setter Property='Cursor' Value='Hand'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ComboBoxItem'>
        <Border x:Name='Tile' Padding='12,7' Background='#1E2732'><ContentPresenter/></Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsSelected' Value='True'><Setter Property='Foreground' Value='#FFDA69'/></Trigger>
          <Trigger Property='IsHighlighted' Value='True'><Setter TargetName='Tile' Property='Background' Value='#344150'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style TargetType='TextBlock'><Setter Property='VerticalAlignment' Value='Center'/></Style>
  </Grid.Resources>
  <Grid.RowDefinitions>
    <RowDefinition Height='56'/><RowDefinition Height='32'/><RowDefinition/>
    <RowDefinition Height='Auto'/><RowDefinition Height='Auto'/><RowDefinition Height='Auto'/>
  </Grid.RowDefinitions>
  <Border Background='#0D1117' BorderBrush='#303944' BorderThickness='0,0,0,1' Padding='18,0'>
    <DockPanel>
      <StackPanel DockPanel.Dock='Right' Orientation='Horizontal'>
        <Button x:Name='FrameToggle' Height='34'/><Button x:Name='Inputs' Height='34'/>
        <Button x:Name='DurationToggle' Height='34'/><Button x:Name='Hitboxes' Height='34'/>
        <Button x:Name='Fullscreen' FontFamily='Segoe MDL2 Assets' Height='34' Margin='0' Content='&#xE740;'/>
      </StackPanel>
      <TextBlock FontFamily='Impact, Arial Black' Foreground='#FF5968' FontStyle='Italic' FontSize='24' Text='SF3 NEXT' Margin='0,0,17,1'/>
      <TextBlock x:Name='Heading' FontWeight='Bold' FontSize='17'/>
      <TextBlock x:Name='DateLabel' Foreground='#A6B5C8' Margin='15,0,0,0' FontSize='13' TextTrimming='CharacterEllipsis'/>
    </DockPanel>
  </Border>
  <Grid Grid.Row='1' Background='#10161E'>
    <Grid.ColumnDefinitions><ColumnDefinition/><ColumnDefinition Width='Auto'/><ColumnDefinition/></Grid.ColumnDefinitions>
    <DockPanel Margin='18,0,10,0'>
      <Button x:Name='TakeP1' Height='26' Margin='0,0,10,0' Padding='9,0' FontSize='12'/>
      <TextBlock x:Name='P1' Foreground='#82D8FF' FontSize='16' FontWeight='Bold' TextTrimming='CharacterEllipsis'/>
    </DockPanel>
    <TextBlock x:Name='Match' Grid.Column='1' FontWeight='SemiBold' Foreground='#C3CDDF'/>
    <DockPanel Grid.Column='2' Margin='10,0,18,0'>
      <Button x:Name='TakeP2' DockPanel.Dock='Right' Height='26' Margin='10,0,0,0' Padding='9,0' FontSize='12'/>
      <TextBlock x:Name='P2' Foreground='#FF8B89' FontSize='16' FontWeight='Bold' TextAlignment='Right' TextTrimming='CharacterEllipsis'/>
    </DockPanel>
  </Grid>
  <Grid Grid.Row='2' Background='#05080C'>
    <Image x:Name='Picture' Stretch='Uniform' RenderOptions.BitmapScalingMode='NearestNeighbor'/>
    <Grid x:Name='InputLayer'>
      <StackPanel x:Name='Input1' VerticalAlignment='Top' HorizontalAlignment='Left'/>
      <StackPanel x:Name='Input2' VerticalAlignment='Top' HorizontalAlignment='Right'/>
    </Grid>
    <Border x:Name='Wait' HorizontalAlignment='Center' VerticalAlignment='Center' Background='#DD0A1019' Padding='20,11' CornerRadius='6'>
      <TextBlock x:Name='WaitLabel' FontWeight='SemiBold' Foreground='#FFDA69'/>
    </Border>
  </Grid>
  <Grid Grid.Row='3' x:Name='FramePanel' Visibility='Collapsed' Background='#10161E' Height='64'>
    <Grid.ColumnDefinitions><ColumnDefinition/><ColumnDefinition Width='1'/><ColumnDefinition/></Grid.ColumnDefinitions>
    <Border Grid.Column='1' Background='#394756' Margin='0,7'/>
    <Grid Grid.Column='0' Margin='10,0'>
      <Grid.ColumnDefinitions>
        <ColumnDefinition Width='1.12*'/>
        <ColumnDefinition/><ColumnDefinition/><ColumnDefinition Width='1.14*'/><ColumnDefinition/>
        <ColumnDefinition Width='1.82*'/>
      </Grid.ColumnDefinitions>
      <StackPanel VerticalAlignment='Center' HorizontalAlignment='Center'>
        <TextBlock Text='P1' FontWeight='Bold' FontSize='13' Foreground='#82D8FF' HorizontalAlignment='Center'/>
        <TextBlock x:Name='F1Move' FontWeight='Bold' FontSize='15' FontFamily='Consolas' HorizontalAlignment='Center'/>
      </StackPanel>
      <StackPanel Grid.Column='1' VerticalAlignment='Center' HorizontalAlignment='Center'>
        <TextBlock x:Name='F1StartLabel' FontSize='12' Foreground='#B3C1D2' HorizontalAlignment='Center'/>
        <TextBlock x:Name='F1Start' FontFamily='Consolas' Foreground='#84D2FF' FontSize='18' FontWeight='Bold' HorizontalAlignment='Center'/>
      </StackPanel>
      <StackPanel Grid.Column='2' VerticalAlignment='Center' HorizontalAlignment='Center'>
        <TextBlock x:Name='F1ActiveLabel' FontSize='12' Foreground='#B3C1D2' HorizontalAlignment='Center'/>
        <TextBlock x:Name='F1Active' FontFamily='Consolas' Foreground='#FFC85E' FontSize='18' FontWeight='Bold' HorizontalAlignment='Center'/>
      </StackPanel>
      <StackPanel Grid.Column='3' VerticalAlignment='Center' HorizontalAlignment='Center'>
        <TextBlock x:Name='F1RecoveryLabel' FontSize='12' Foreground='#B3C1D2' HorizontalAlignment='Center'/>
        <TextBlock x:Name='F1Recovery' FontFamily='Consolas' Foreground='#C1ADF9' FontSize='18' FontWeight='Bold' HorizontalAlignment='Center'/>
      </StackPanel>
      <StackPanel Grid.Column='4' VerticalAlignment='Center' HorizontalAlignment='Center'>
        <TextBlock x:Name='F1TotalLabel' FontSize='12' Foreground='#B3C1D2' HorizontalAlignment='Center'/>
        <TextBlock x:Name='F1Total' FontFamily='Consolas' Foreground='#EBF2FB' FontSize='18' FontWeight='Bold' HorizontalAlignment='Center'/>
      </StackPanel>
      <StackPanel Grid.Column='5' VerticalAlignment='Center' HorizontalAlignment='Center'>
        <TextBlock x:Name='F1Result' FontSize='12' Foreground='#B3C1D2' HorizontalAlignment='Center'/>
        <TextBlock x:Name='F1Adv' FontFamily='Consolas' Foreground='#F7FBFF' FontSize='18' FontWeight='Bold' HorizontalAlignment='Center'/>
      </StackPanel>
      <Grid Grid.Column='1' Grid.ColumnSpan='4' x:Name='F1Strip' VerticalAlignment='Bottom' Height='3' Margin='4,0,4,6' Visibility='Hidden'>
        <Grid.ColumnDefinitions><ColumnDefinition/><ColumnDefinition/><ColumnDefinition/><ColumnDefinition/></Grid.ColumnDefinitions>
        <Border Background='#78C7FC'/><Border Grid.Column='1' Background='#F4BE54'/><Border Grid.Column='2' Background='#576676'/><Border Grid.Column='3' Background='#AA8CEE'/>
      </Grid>
    </Grid>
<Grid Grid.Column='2' Margin='10,0'>
      <Grid.ColumnDefinitions>
        <ColumnDefinition Width='1.12*'/>
        <ColumnDefinition/><ColumnDefinition/><ColumnDefinition Width='1.14*'/><ColumnDefinition/>
        <ColumnDefinition Width='1.82*'/>
      </Grid.ColumnDefinitions>
      <StackPanel VerticalAlignment='Center' HorizontalAlignment='Center'>
        <TextBlock Text='P2' FontWeight='Bold' FontSize='13' Foreground='#FF8B89' HorizontalAlignment='Center'/>
        <TextBlock x:Name='F2Move' FontWeight='Bold' FontSize='15' FontFamily='Consolas' HorizontalAlignment='Center'/>
      </StackPanel>
      <StackPanel Grid.Column='1' VerticalAlignment='Center' HorizontalAlignment='Center'>
        <TextBlock x:Name='F2StartLabel' FontSize='12' Foreground='#B3C1D2' HorizontalAlignment='Center'/>
        <TextBlock x:Name='F2Start' FontFamily='Consolas' Foreground='#84D2FF' FontSize='18' FontWeight='Bold' HorizontalAlignment='Center'/>
      </StackPanel>
      <StackPanel Grid.Column='2' VerticalAlignment='Center' HorizontalAlignment='Center'>
        <TextBlock x:Name='F2ActiveLabel' FontSize='12' Foreground='#B3C1D2' HorizontalAlignment='Center'/>
        <TextBlock x:Name='F2Active' FontFamily='Consolas' Foreground='#FFC85E' FontSize='18' FontWeight='Bold' HorizontalAlignment='Center'/>
      </StackPanel>
      <StackPanel Grid.Column='3' VerticalAlignment='Center' HorizontalAlignment='Center'>
        <TextBlock x:Name='F2RecoveryLabel' FontSize='12' Foreground='#B3C1D2' HorizontalAlignment='Center'/>
        <TextBlock x:Name='F2Recovery' FontFamily='Consolas' Foreground='#C1ADF9' FontSize='18' FontWeight='Bold' HorizontalAlignment='Center'/>
      </StackPanel>
      <StackPanel Grid.Column='4' VerticalAlignment='Center' HorizontalAlignment='Center'>
        <TextBlock x:Name='F2TotalLabel' FontSize='12' Foreground='#B3C1D2' HorizontalAlignment='Center'/>
        <TextBlock x:Name='F2Total' FontFamily='Consolas' Foreground='#EBF2FB' FontSize='18' FontWeight='Bold' HorizontalAlignment='Center'/>
      </StackPanel>
      <StackPanel Grid.Column='5' VerticalAlignment='Center' HorizontalAlignment='Center'>
        <TextBlock x:Name='F2Result' FontSize='12' Foreground='#B3C1D2' HorizontalAlignment='Center'/>
        <TextBlock x:Name='F2Adv' FontFamily='Consolas' Foreground='#F7FBFF' FontSize='18' FontWeight='Bold' HorizontalAlignment='Center'/>
      </StackPanel>
      <Grid Grid.Column='1' Grid.ColumnSpan='4' x:Name='F2Strip' VerticalAlignment='Bottom' Height='3' Margin='4,0,4,6' Visibility='Hidden'>
        <Grid.ColumnDefinitions><ColumnDefinition/><ColumnDefinition/><ColumnDefinition/><ColumnDefinition/></Grid.ColumnDefinitions>
        <Border Background='#78C7FC'/><Border Grid.Column='1' Background='#F4BE54'/><Border Grid.Column='2' Background='#576676'/><Border Grid.Column='3' Background='#AA8CEE'/>
      </Grid>
    </Grid>

  </Grid>
  <Grid x:Name='Transport' Grid.Row='4' Margin='18,10,18,12'>
    <Grid.RowDefinitions><RowDefinition Height='34'/><RowDefinition Height='52'/><RowDefinition Height='38'/></Grid.RowDefinitions>
    <DockPanel>
      <TextBox x:Name='Clock' IsUndoEnabled='False' FontFamily='Consolas' FontWeight='Bold' FontSize='17' Foreground='#F2F7FF'
          Background='#0B1017' Width='116' MaxLength='12' BorderBrush='#3B4658' CaretBrush='White'
          VerticalContentAlignment='Center' HorizontalContentAlignment='Center'/>
      <TextBlock x:Name='Total' FontFamily='Consolas' Foreground='#A6B5C8' FontSize='16' Margin='8,0,14,0'/>
      <TextBlock x:Name='FrameText' DockPanel.Dock='Right' FontFamily='Consolas' Margin='12,0,0,0' Foreground='#C3D0E0'/>
      <TextBlock x:Name='StateText' FontWeight='SemiBold' Foreground='#FFDA69' Margin='0,0,14,0'/>
      <TextBlock x:Name='Note' TextTrimming='CharacterEllipsis' FontSize='13' Foreground='#A6B5C8'/>
    </DockPanel>
    <Canvas Grid.Row='1' x:Name='Timeline' Background='Transparent' Cursor='Hand' Panel.ZIndex='3'>
      <Border x:Name='Track' Height='8' Canvas.Top='11' Background='#394454' CornerRadius='3'/>
      <Border x:Name='Played' Height='8' Canvas.Top='11' Background='#E9BF44' CornerRadius='3'/>
      <Border x:Name='Section' Height='4' Canvas.Top='3' Background='#7BC5FF' CornerRadius='1'/>
      <Border x:Name='Handle' Height='20' Width='16' Canvas.Top='5' CornerRadius='4' Background='#FFDA64' BorderBrush='#141A22' BorderThickness='1'/>
      <Border x:Name='Tip' Canvas.Top='-28' Background='#FB080E17' CornerRadius='4' Padding='6,4' Visibility='Collapsed' IsHitTestVisible='False' Panel.ZIndex='2'>
        <StackPanel>
          <Image x:Name='PreviewImage' Width='128' Height='74' Visibility='Collapsed' Margin='0,0,0,4' Stretch='Fill'/>
          <TextBlock x:Name='TipLabel' FontFamily='Consolas' TextAlignment='Center'/>
        </StackPanel>
      </Border>
    </Canvas>
    <DockPanel Grid.Row='2'>
      <StackPanel x:Name='TakeActions' Visibility='Collapsed' DockPanel.Dock='Right' Orientation='Horizontal'>
        <Button x:Name='TakeRetry'/>
        <Button x:Name='TakeReturn' Margin='0'/>
      </StackPanel>
      <StackPanel x:Name='LoopActions' DockPanel.Dock='Right' Orientation='Horizontal'>
        <Button x:Name='LoopA'/><Button x:Name='LoopB'/><Button x:Name='Reset' Margin='0'/>
      </StackPanel>
      <StackPanel Orientation='Horizontal'>
        <Button x:Name='Back'/>
        <Button x:Name='Prev' ClickMode='Press'><Path Fill='#E6EDF3' Data='M3 3H5V17H3ZM17 3L6 10L17 17Z'/></Button>
        <Button x:Name='Play' Tag='play' Width='58'><Path x:Name='PlayIcon' Fill='#181D25' Data='M4 3H8V17H4ZM12 3H16V17H12Z'/></Button>
        <Button x:Name='Next' ClickMode='Press'><Path Fill='#E6EDF3' Data='M15 3H17V17H15ZM3 3L14 10L3 17Z'/></Button>
        <Button x:Name='Ahead'/>
        <ComboBox x:Name='Speed' Width='76' SelectedIndex='2' FontWeight='SemiBold' Foreground='#E6EDF3'>
          <ComboBox.Template>
            <ControlTemplate TargetType='ComboBox'>
              <Grid>
                <ToggleButton IsChecked='{Binding IsDropDownOpen,RelativeSource={RelativeSource TemplatedParent},Mode=TwoWay}' Cursor='Hand' Focusable='False'>
                  <ToggleButton.Template>
                    <ControlTemplate TargetType='ToggleButton'>
                      <Border x:Name='Box' BorderThickness='1' BorderBrush='#384454' Background='#1E2732' CornerRadius='5'>
                        <Path HorizontalAlignment='Right' VerticalAlignment='Center' Margin='0,0,10,0' Stroke='#C4CCDB' StrokeThickness='1.5' Data='M0 0L4 4L8 0'/>
                      </Border>
                      <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Box' Property='Background' Value='#2B3848'/></Trigger></ControlTemplate.Triggers>
                    </ControlTemplate>
                  </ToggleButton.Template>
                </ToggleButton>
                <ContentPresenter Margin='10,0,0,0' VerticalAlignment='Center' IsHitTestVisible='False' Content='{TemplateBinding SelectionBoxItem}'/>
                <Popup x:Name='PART_Popup' Placement='Top' IsOpen='{TemplateBinding IsDropDownOpen}' AllowsTransparency='True'>
                  <Border MinWidth='76' BorderBrush='#384454' Background='#1E2732' BorderThickness='1' CornerRadius='4'><ItemsPresenter/></Border>
                </Popup>
              </Grid>
            </ControlTemplate>
          </ComboBox.Template>
          <ComboBoxItem>0.25×</ComboBoxItem><ComboBoxItem>0.5×</ComboBoxItem><ComboBoxItem>1×</ComboBoxItem>
          <ComboBoxItem>1.5×</ComboBoxItem><ComboBoxItem>2×</ComboBoxItem><ComboBoxItem>4×</ComboBoxItem>
        </ComboBox>
        <Button x:Name='Sound' Margin='9,0,0,0' FontFamily='Segoe MDL2 Assets' FontWeight='Normal' Content='&#xE767;'/>
      </StackPanel>
    </DockPanel>
  </Grid>
  <Border x:Name='Footer' Height='33' Grid.Row='5' Background='#10161E' BorderBrush='#2E3746' BorderThickness='0,1,0,0' Padding='18,0'>
    <DockPanel>
      <TextBlock x:Name='Legend' DockPanel.Dock='Right' FontSize='12' Margin='12,0,0,0'/>
      <TextBlock x:Name='Keys' TextTrimming='CharacterEllipsis' Foreground='#A6B5C8' FontSize='13'/>
    </DockPanel>
  </Border>
</Grid>";

    readonly ReplayBridge bridge;
    readonly Grid root;
    readonly DispatcherTimer timer=new DispatcherTimer(DispatcherPriority.Render){Interval=TimeSpan.FromMilliseconds(10)};
    readonly Canvas rail;
    readonly TextBox clock;
    readonly ComboBox speed;
    readonly Button prev,next,play,hitboxes,inputs,durationToggle,frameToggle,sound,aButton,bButton,reset;
    readonly TextBlock frameText,stateText,note,total,waitLabel;
    readonly Button takeP1,takeP2;
    readonly string normalKeys;
    ReplayTakeoverInput localInput;
    int takeSide,takeAnchor=-1;
    bool takeArmed,extraPad;
    readonly Border played,thumb,section,tip,wait;
    readonly TextBlock[] ticks=new TextBlock[5];
    readonly int last;
    readonly string game;
    readonly int[] starts={-1,-1,-1};
    readonly Border[] markers=new Border[3];
    readonly TextBlock[] rounds=new TextBlock[3];
    const int HistoryRows=12, GapFrames=30;
    readonly Border[] rows=new Border[2*HistoryRows];
    readonly StackPanel[] buttons=new StackPanel[2*HistoryRows];
    readonly TextBlock[] durations=new TextBlock[2*HistoryRows];
    readonly Border[] durationBadges=new Border[2*HistoryRows],symbolSlots=new Border[2*HistoryRows];
    readonly string[] inputNames=new string[2*HistoryRows];
    readonly int[] heldFrames=new int[2*HistoryRows];
    readonly int[] masks=new int[2*HistoryRows];
    readonly int[] rates={25,50,100,150,200,400};
    readonly Geometry pauseIcon=Geometry.Parse("M4 3H8V17H4ZM12 3H16V17H12Z");
    readonly Geometry playIcon=Geometry.Parse("M5 2L18 10L5 18Z");
    readonly System.Diagnostics.Stopwatch elapsed=System.Diagnostics.Stopwatch.StartNew();
    int requested=-1,rate=100,flags,loopA=-1,loopB=-1,drag=-1;
    long repeatAt,dragAt,waitAt;
    bool running=true,full,showDurations=true;
    WindowState previous;
    double paintedFps;
    static string T(string ru,string en)=>Lang.Code=="ru"?ru:en;
    U Find<U>(string name) where U:FrameworkElement=>(U)root.FindName(name);
    Button ActionButton(string name,string label,string help,Action action){
        var b=Find<Button>(name);
        if(label!=null)b.Content=label;
        b.ToolTip=help;
        AutomationProperties.SetName(b,help);
        b.Click+=(s,e)=>action();
        return b;
    }
    internal ReplayPlayer(ReplayInfo info,ReplayBridge bridge){
        this.bridge=bridge;last=info.Frames-1;
        // Remember the last *visible* window state. Activation or a queued
        // shortcut can coincide with minimizing the player.
        StateChanged+=(s,e)=>{
            if(!full&&WindowState!=WindowState.Minimized)previous=WindowState;
        };
        Title="SF3 Next   ·   "+T("Разбор повтора","Replay player")+"   —   "+info.P1+" vs "+info.P2;
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        Background=Brushes.Black;FontFamily=new FontFamily("Segoe UI");
        var area=SystemParameters.WorkArea;
        MinWidth=Math.Min(760,area.Width);MinHeight=Math.Min(500,area.Height);
        Height=Math.Min(930,area.Height*.95);
        Width=Math.Min(area.Width*.96,Math.Max(900,Math.Min(1170,(Height-285)*1.78)));
        Content=root=(Grid)XamlReader.Parse(Layout);
        Find<TextBlock>("Heading").Text=T("Разбор повтора","Replay player");
        Find<TextBlock>("DateLabel").Text=info.When.ToString("dd.MM.yyyy   HH:mm");
        game=T("Бой ","Game ")+info.Round;
        Find<TextBlock>("Match").Text=game;
        Find<TextBlock>("P1").Text=info.P1;
        Find<TextBlock>("P2").Text=info.P2;
        Find<TextBlock>("Keys").Text=T("Пробел — пауза    ·    ← → — кадр    ·    Shift + ← → — 5 с    ·    F11 — весь экран",
                                          "Space  Play / pause    ·    ← →  Frame    ·    Shift + ← →  5s    ·    F11  Full screen");
        normalKeys=Find<TextBlock>("Keys").Text+T("    ·    F1 / F2 — перехват","    ·    F1 / F2  Takeover");
        Legend(T("Удар","Attack"),"#FF484F");Legend(T("Уязвимость","Hurt"),"#5BA3FF");Legend(T("Столкновение","Push"),"#C96DFF");
        Find<Image>("Picture").Source=bridge.Image;
        wait=Find<Border>("Wait");waitLabel=Find<TextBlock>("WaitLabel");
        frameText=Find<TextBlock>("FrameText");stateText=Find<TextBlock>("StateText");
        note=Find<TextBlock>("Note");total=Find<TextBlock>("Total");
        clock=Find<TextBox>("Clock");speed=Find<ComboBox>("Speed");
        rail=Find<Canvas>("Timeline");played=Find<Border>("Played");thumb=Find<Border>("Handle");
        section=Find<Border>("Section");tip=Find<Border>("Tip");
        for(int i=0;i<ticks.Length;i++){
            ticks[i]=new TextBlock{IsHitTestVisible=false,FontFamily=new FontFamily("Consolas"),
                FontSize=13,Foreground=new SolidColorBrush(Color.FromRgb(164,180,201))};
            rail.Children.Add(ticks[i]);Canvas.SetTop(ticks[i],27);
        }
        for(int i=0;i<3;i++){
            markers[i]=new Border{Width=2,Height=15,Background=Brushes.LightSteelBlue,IsHitTestVisible=false};
            Canvas.SetTop(markers[i],7);Panel.SetZIndex(markers[i],1);rail.Children.Add(markers[i]);
            rounds[i]=new TextBlock{FontFamily=new FontFamily("Consolas"),FontSize=13,
                Foreground=Brushes.LightSteelBlue,IsHitTestVisible=false};
            Canvas.SetTop(rounds[i],27);rail.Children.Add(rounds[i]);
        }
        Panel.SetZIndex(thumb,2);
        for(int i=0;i<rows.Length;i++)BuildRow(i);
        Find<Grid>("InputLayer").SizeChanged+=(s,e)=>PlaceInputs(e.NewSize);
        rail.SizeChanged+=(s,e)=>{DrawScale();DrawControls();DrawPosition();};
        rail.MouseLeftButtonDown+=BeginDrag;
        rail.MouseMove+=MoveOnRail;
        rail.MouseLeftButtonUp+=(s,e)=>{if(drag>=0){drag=At(e);rail.ReleaseMouseCapture();e.Handled=true;}};
        rail.LostMouseCapture+=(s,e)=>FinishDrag();
        rail.MouseLeave+=(s,e)=>{if(drag<0)tip.Visibility=Visibility.Collapsed;};
        clock.ToolTip=T("Введите минуты и секунды и нажмите Enter","Enter minutes and seconds, then press Enter");
        AutomationProperties.SetName(clock,(string)clock.ToolTip);
        clock.PreviewMouseLeftButtonDown+=(s,e)=>{
            if(!clock.IsKeyboardFocusWithin){clock.Focus();e.Handled=true;}
        };
        clock.GotKeyboardFocus+=(s,e)=>clock.SelectAll();
        clock.LostKeyboardFocus+=(s,e)=>{clock.BorderBrush=SystemColors.ControlDarkBrush;DrawPosition();};
        speed.ToolTip=T("Скорость воспроизведения","Playback speed");
        AutomationProperties.SetName(speed,(string)speed.ToolTip);
        speed.SelectionChanged+=(s,e)=>{
            if(speed.SelectedIndex<0)return;
            rate=rates[speed.SelectedIndex];Send(-1);
        };
        frameToggle=ActionButton("FrameToggle",null,T("Фреймдата обоих игроков (D)","Frame data for both players (D)"),()=>Toggle(4));
        for(int p=0;p<2;p++)InitFrameCard(p);
        root.SizeChanged+=(s,e)=>{
            var title=e.NewSize.Width<810?Visibility.Collapsed:Visibility.Visible;
            Find<TextBlock>("Heading").Visibility=title;
            Find<TextBlock>("DateLabel").Visibility=e.NewSize.Width<920?Visibility.Collapsed:Visibility.Visible;
            FitFramePanel();
        };
        inputs=ActionButton("Inputs",null,T("Ввод обоих игроков (I) · голубой — слабый, жёлтый — средний, красный — сильный",
            "Player inputs (I) · cyan — light, yellow — medium, red — heavy"),()=>Toggle(1));
        durationToggle=ActionButton("DurationToggle",null,T("Сколько кадров удерживались кнопки (K)",
            "Show how many frames each input was held (K)"),ToggleDurations);
        hitboxes=ActionButton("Hitboxes",null,T("Показать хитбоксы (H)","Show hitboxes (H)"),()=>Toggle(2));
        ActionButton("Fullscreen",null,T("Весь экран (F11)","Full screen (F11)"),Fullscreen);
        ActionButton("Back",T("−5 с","−5s"),T("Назад на 5 секунд (Shift + ←)","Back 5 seconds (Shift + ←)"),()=>Skip(-1));
        prev=ActionButton("Prev",null,T("На кадр назад (←)","Previous frame (←)"),()=>StartStep(-1));
        play=ActionButton("Play",null,T("Старт / пауза (пробел)","Play / pause (Space)"),PlayPause);
        next=ActionButton("Next",null,T("На кадр вперёд (→)","Next frame (→)"),()=>StartStep(1));
        ActionButton("Ahead",T("+5 с","+5s"),T("Вперёд на 5 секунд (Shift + →)","Forward 5 seconds (Shift + →)"),()=>Skip(1));
        sound=ActionButton("Sound",null,T("Звук работает на скорости 1× (M)","Audio plays at 1× (M)"),()=>{
            bridge.Volume=bridge.Volume==0?65:0;DrawControls();
        });
        aButton=ActionButton("LoopA",T("A · Начало","A · Start"),T("Начало отрезка (A)","Set loop start (A)"),MarkStart);
        bButton=ActionButton("LoopB",T("B · Конец","B · End"),T("Конец отрезка (B)","Set loop end (B)"),MarkEnd);
        reset=ActionButton("Reset",T("Сбросить","Clear"),T("Убрать повтор отрезка","Clear loop"),()=>{loopA=loopB=-1;Send(-1);});
        takeP1=ActionButton("TakeP1",null,T("Управлять P1 с этого кадра (F1)","Take over P1 from this frame (F1)"),()=>BeginTake(1));
        takeP2=ActionButton("TakeP2",null,T("Управлять P2 с этого кадра (F2)","Take over P2 from this frame (F2)"),()=>BeginTake(2));
        ActionButton("TakeRetry",T("Заново","Retry"),T("Ещё одна попытка с исходного кадра (F3)","Retry from the original frame (F3)"),RetryTake);
        ActionButton("TakeReturn",T("К реплею","Back to replay"),T("Вернуть исходный кадр и выйти из перехвата (Esc)","Restore the original replay frame (Esc)"),ReturnToReplay);
        PreviewKeyDown+=OnShortcut;
        PreviewKeyUp+=(s,e)=>{
            if(localInput!=null&&localInput.Handle(e,false)){e.Handled=true;SampleControls();}
        };
        Deactivated+=(s,e)=>{
            if(takeSide!=0&&running)PlayPause();
            else if(takeSide!=0)ReleaseControls();
        };
        timer.Tick+=(s,e)=>Tick();
        Loaded+=(s,e)=>{root.Focus();timer.Start();};
        Closed+=(s,e)=>{
            timer.Stop();
            bridge.SetLiveInput(0);
            localInput?.Dispose();localInput=null;
        };
        DrawScale();DrawControls();DrawPosition();
    }
    void Legend(string text,string color){
        var spans=Find<TextBlock>("Legend").Inlines;
        spans.Add(new System.Windows.Documents.Run("     ■  "){Foreground=(Brush)new BrushConverter().ConvertFromString(color)});
        spans.Add(text);
    }
    void Fullscreen(){
        if(!full&&WindowState!=WindowState.Minimized)previous=WindowState;
        var target=full?previous:WindowState.Maximized;
        full=!full;
        WindowState=WindowState.Normal;
        WindowStyle=full?WindowStyle.None:WindowStyle.SingleBorderWindow;
        ResizeMode=full?ResizeMode.NoResize:ResizeMode.CanResize;
        WindowState=target;
        Find<Button>("Fullscreen").Content=full?"\uE73F":"\uE740";
    }
    int Position=>drag>=0?drag:requested>=0?requested:Math.Max(0,bridge.Frame);
    int Clamp(int value)=>Math.Max(0,Math.Min(last,value));
    void Send(int target){
        if(target>=0)requested=Clamp(target);
        bool loop=takeSide==0&&loopB>=0;
        bridge.Send(target<0?-1:requested,running&&drag<0,rate,flags,loop?loopA:-1,loop?loopB:-1);
        DrawControls();DrawPosition();
    }
    void BeginTake(int side){
        if(!bridge.TakeSupported||drag>=0||speed.IsDropDownOpen)return;
        if(takeSide==0){
            if(bridge.Pending||bridge.Seeking||bridge.Frame<0||bridge.Frame>=last)return;
            takeAnchor=bridge.Frame;
            localInput=new ReplayTakeoverInput(this);
        }
        root.Focus();
        ReleaseControls();
        takeSide=side;takeArmed=true;running=false;
        bridge.SelectSide(side);
        // Freeze exactly the frame which was on screen at the click, even
        // if the worker has already rendered the next frame.
        Send(takeAnchor);
    }
    void RetryTake(){
        if(takeSide!=0)BeginTake(takeSide);
    }
    void ReturnToReplay(){
        if(takeSide==0)return;
        root.Focus();
        ReleaseControls();
        localInput.Dispose();localInput=null;
        int original=takeAnchor;
        takeAnchor=-1;takeSide=0;takeArmed=false;running=false;
        bridge.SelectSide(0);
        Send(original);
    }
    void ReleaseControls(){
        localInput?.Clear();
        extraPad=false;
        bridge.SetLiveInput(0);
    }
    void SampleControls(){
        if(localInput==null||(!takeArmed&&!running))return;
        int mask=localInput.Mask;
        if(extraPad!=localInput.ExtraPadActive){
            extraPad=localInput.ExtraPadActive;
            DrawControlHints();
        }
        bridge.SetLiveInput(mask);
        // Send keeps an unacknowledged seek, so even a tap immediately
        // after F1/F2 starts at the right frame.
        if(takeArmed&&mask!=0){
            takeArmed=false;running=true;
            Send(-1);
        }
    }
    void Tick(){
        SampleControls();
        long now=elapsed.ElapsedMilliseconds;
        if(drag>=0&&now>=dragAt&&drag!=(requested>=0?requested:bridge.Frame)){
            dragAt=now+95;Send(drag);
        }
        if((prev.IsPressed||next.IsPressed)&&now>=repeatAt){
            repeatAt=now+78;Step(prev.IsPressed?-1:1);
        }
        if(!bridge.Poll())return;
        bool redraw=paintedFps!=bridge.Fps;
        for(int i=0;i<3;i++){
            int frame=bridge.RoundStart[i];
            if(frame>=0&&frame<=last&&frame!=starts[i]){
                starts[i]=frame;redraw=true;
            }
        }
        if(redraw)DrawScale();
        if((flags&1)!=0)DrawInputs();
        if((flags&4)!=0)DrawFrameData();
        if(!bridge.Pending&&!bridge.Seeking){
            requested=-1;
            if(drag<0&&running!=bridge.Playing){
                running=bridge.Playing;
                if(takeSide!=0&&!running)ReleaseControls();
                DrawControls();
            }
            // Never cache a preview of a temporary attempt on the timeline.
            if(takeSide==0&&bridge.Frame>=0)SampleFrame(bridge.Frame);
        }
        DrawPosition();
    }
    void Toggle(int bit){flags^=bit;Send(-1);}
    void ToggleDurations(){
        // Frame counts are already part of the current snapshot. Toggling
        // their labels on a paused image must not send a seek to FBNeo.
        bool visible=(flags&1)!=0;
        showDurations=!visible||!showDurations;
        foreach(var badge in durationBadges)
            badge.Visibility=showDurations?Visibility.Visible:Visibility.Collapsed;
        if(!visible)Toggle(1);
        else DrawControls();
    }
    void PlayPause(){
        if(takeSide!=0){
            if(!running&&Position>=last){RetryTake();return;}
            takeArmed=false;
            running=!running;
            if(running)SampleControls();
            Send(-1);
            if(!running)ReleaseControls();
            return;
        }
        running=!running;
        Send(running&&Position>=last?(loopB>=0?loopA:0):-1);
    }
    void StartStep(int direction){repeatAt=elapsed.ElapsedMilliseconds+380;Step(direction);}
    void Step(int direction){
        if(takeSide!=0)return;
        // Accumulate against a pending target, not the last image copied by
        // the dispatcher. Rapid single presses must not cancel one another.
        running=false;
        Seek(Position+direction);
    }
    void Skip(int direction)=>Seek(Position+direction*(int)Math.Round(bridge.Fps*5));
    void Seek(int target){
        if(takeSide!=0)return;
        target=Clamp(target);
        if(loopB>=0&&(target<loopA||target>loopB))loopA=loopB=-1;
        Send(target);
    }
    void MarkStart(){
        if(Position>=last)return;
        loopA=Position;loopB=-1;Send(-1);
    }
    void MarkEnd(){
        if(loopA<0||Position<=loopA)return;
        loopB=Position;Send(running?loopA:-1);
    }
    void OnShortcut(object sender,KeyEventArgs e){
        if(clock.IsKeyboardFocusWithin&&e.Key==Key.F11&&Keyboard.Modifiers==ModifierKeys.None)root.Focus();
        if(clock.IsKeyboardFocusWithin){
            if(e.Key==Key.Enter){
                if(TryTime(clock.Text,out int target)){root.Focus();Seek(target);}
                else{clock.BorderBrush=Brushes.Tomato;clock.SelectAll();}
                e.Handled=true;
            }else if(e.Key==Key.Escape){root.Focus();e.Handled=true;}
            return;
        }
        if(speed.IsDropDownOpen||drag>=0)return;
        if(takeSide!=0&&e.Key==Key.Escape){
            if(!e.IsRepeat)ReturnToReplay();
            e.Handled=true;
            return;
        }
        if(localInput!=null){
            // Bindings such as A, D and the arrows belong to the fighter.
            if(localInput.Handle(e,true)){e.Handled=true;SampleControls();return;}
            if(e.Key==Key.Left||e.Key==Key.Right||e.Key==Key.A||e.Key==Key.B||
               e.Key==Key.Up||e.Key==Key.Down){e.Handled=true;return;}
        }
        if((Keyboard.Modifiers&~ModifierKeys.Shift)!=0)return;
        if(e.Key==Key.Left||e.Key==Key.Right){
            int d=e.Key==Key.Left?-1:1;
            if((Keyboard.Modifiers&ModifierKeys.Shift)!=0)Skip(d);else Step(d);
        }else if(!e.IsRepeat){
            switch(e.Key){
                case Key.Space: PlayPause();break;
                case Key.D: Toggle(4);break;
                case Key.I: Toggle(1);break;
                case Key.K: ToggleDurations();break;
                case Key.H: Toggle(2);break;
                case Key.M: bridge.Volume=bridge.Volume==0?65:0;DrawControls();break;
                case Key.A: MarkStart();break;
                case Key.B: MarkEnd();break;
                case Key.F1: BeginTake(1);break;
                case Key.F2: BeginTake(2);break;
                case Key.F3: RetryTake();break;
                case Key.F11: Fullscreen();break;
                case Key.Escape: if(full)Fullscreen();else Close();break;
                default:return;
            }
        }else if(e.Key!=Key.Space)return;
        e.Handled=true;
    }
    string TimeAt(int frame,bool precise=true){
        int cs=(int)Math.Round(frame*100.0/bridge.Fps);
        return (cs/6000).ToString("00")+":"+(cs/100%60).ToString("00")+(precise?"."+(cs%100).ToString("00"):"");
    }
    bool TryTime(string text,out int frame){
        frame=0;
        var pieces=text.Trim().Replace(',','.').Split(':');
        var culture=CultureInfo.InvariantCulture;
        int minutes=0;
        if(pieces.Length>2||(pieces.Length==2&&(!int.TryParse(pieces[0],NumberStyles.None,culture,out minutes)||minutes>999)))return false;
        if(!double.TryParse(pieces[pieces.Length-1],NumberStyles.AllowDecimalPoint,culture,out double seconds)||
            !(seconds>=0&&seconds<=(pieces.Length==2?59.9999:99999)))return false;
        frame=Clamp((int)Math.Round((minutes*60.0+seconds)*bridge.Fps));
        return true;
    }

    double X(int frame)=>last>0?rail.ActualWidth*frame/last:0;
    int At(MouseEventArgs e){
        Point point=e.GetPosition(rail);
        if(point.Y>=25&&point.Y<=rail.ActualHeight){
            for(int i=0;i<rounds.Length;i++){
                double x=point.X-Canvas.GetLeft(rounds[i]);
                if(starts[i]>=0&&x>=0&&x<=rounds[i].DesiredSize.Width)return starts[i];
            }
        }
        return Clamp((int)Math.Round(point.X*last/Math.Max(1,rail.ActualWidth)));
    }
    void BeginDrag(object sender,MouseButtonEventArgs e){
        if(takeSide!=0)return;
        root.Focus();
        if(!rail.CaptureMouse())return;
        drag=At(e);dragAt=elapsed.ElapsedMilliseconds+95;
        Seek(drag);ShowPreview(drag);e.Handled=true;
    }
    void MoveOnRail(object sender,MouseEventArgs e){
        int frame=At(e);
        ShowPreview(frame);
        if(drag<0)return;
        drag=frame;DrawPosition();
    }
    void FinishDrag(){
        if(drag<0)return;
        int target=drag;drag=-1;
        tip.Visibility=Visibility.Collapsed;
        if(bridge.Frame==target&&!bridge.Pending&&!bridge.Seeking){
            if(running)Send(-1);else DrawPosition();
        }else Seek(target);
    }
    void DrawScale(){
        paintedFps=bridge.Fps;
        total.Text="/ "+TimeAt(last);
        Find<Border>("Track").Width=rail.ActualWidth;
        double cell=0;
        int known=0;
        for(int i=0;i<3;i++){
            var label=rounds[i];
            markers[i].Visibility=label.Visibility=starts[i]<0?Visibility.Collapsed:Visibility.Visible;
            if(starts[i]<0)continue;
            known++;
            Canvas.SetLeft(markers[i],X(starts[i])-1);
            label.Text=T("Раунд ","Round ")+(i+1)+" · "+TimeAt(starts[i],false);
            label.Measure(new Size(double.PositiveInfinity,25));
            cell=Math.Max(cell,label.DesiredSize.Width+14);
        }
        // Keep the labels clickable even for very short or uneven rounds.
        double left=57;
        for(int i=0,remaining=known;i<3;i++){
            if(starts[i]<0)continue;
            double point=X(starts[i])-rounds[i].DesiredSize.Width/2;
            double x=Math.Max(left,Math.Min(point,rail.ActualWidth-50-cell*remaining));
            Canvas.SetLeft(rounds[i],x);
            left=x+cell;remaining--;
        }
        for(int i=0;i<ticks.Length;i++){
            ticks[i].Visibility=known>0&&i!=0&&i!=ticks.Length-1?Visibility.Collapsed:Visibility.Visible;
            int frame=last*i/(ticks.Length-1);
            TextBlock t=ticks[i];
            t.Text=TimeAt(frame,last<bridge.Fps*10);
            t.Measure(new Size(double.PositiveInfinity,25));
            Canvas.SetLeft(t,(rail.ActualWidth-t.DesiredSize.Width)*i/(ticks.Length-1));
        }
    }
    void DrawControlHints(){
        var device=extraPad?T("Геймпад + клавиатура","Gamepad + keyboard"):T("Раскладка P1","P1 controls");
        Find<TextBlock>("Keys").Text=takeSide==0?normalKeys:device+T(
            "   ·   Пробел — пауза   ·   F3 — заново   ·   Esc — к реплею",
            "   ·   Space to pause   ·   F3 to retry   ·   Esc to return");
    }
    void DrawControls(){
        Find<System.Windows.Shapes.Path>("PlayIcon").Data=running?pauseIcon:playIcon;
        AutomationProperties.SetName(play,running?T("Пауза","Pause"):T("Воспроизвести","Play"));
        sound.Content=rate==100&&bridge.Volume>0?"\uE767":"\uE74F";
        sound.IsEnabled=rate==100;
        bool data=(flags&4)!=0;
        frameToggle.Content=(data?"●  ":"○  ")+T("Фреймдата","Frame data");
        frameToggle.Tag=data?"on":null;
        Find<Grid>("FramePanel").Visibility=data?Visibility.Visible:Visibility.Collapsed;
        FitFramePanel();
        if(data)DrawFrameData();
        inputs.Content=((flags&1)!=0?"●  ":"○  ")+T("Ввод P1 и P2","P1 + P2 inputs");
        hitboxes.Content=((flags&2)!=0?"●  ":"○  ")+T("Хитбоксы","Hitboxes");
        Find<StackPanel>("Input1").Visibility=Find<StackPanel>("Input2").Visibility=(flags&1)!=0?Visibility.Visible:Visibility.Collapsed;
        inputs.Tag=(flags&1)!=0?"on":null;
        bool counts=(flags&1)!=0&&showDurations;
        durationToggle.Content=(counts?"●  ":"○  ")+T("Кадры","Frames");
        durationToggle.Tag=counts?"on":null;
        hitboxes.Tag=(flags&2)!=0?"on":null;
        Find<TextBlock>("Legend").Visibility=(flags&2)!=0?Visibility.Visible:Visibility.Collapsed;
        aButton.Tag=loopA>=0?"on":null;bButton.Tag=loopB>=0?"on":null;
        reset.IsEnabled=loopA>=0;
        note.Text=loopA>=0?"A  "+TimeAt(loopA)+(loopB<0?"     B  —":"     B  "+TimeAt(loopB)):
            T("Введите время или выберите момент на шкале","Enter a time or click the timeline");
        note.Foreground=loopA>=0?Brushes.LightSkyBlue:Brushes.LightSlateGray;
        section.Width=loopA<0?0:Math.Max(3,X(loopB)-X(loopA));
        Canvas.SetLeft(section,loopA<0?0:X(loopA));

        bool live=takeSide!=0;
        takeP1.Content=takeSide==1?T("● Вы · P1","● You · P1"):T("Играть за P1","Take over P1");
        takeP2.Content=takeSide==2?T("● Вы · P2","● You · P2"):T("Играть за P2","Take over P2");
        takeP1.Tag=takeSide==1?"on":null;
        takeP2.Tag=takeSide==2?"on":null;
        Find<StackPanel>("LoopActions").Visibility=section.Visibility=
            prev.Visibility=next.Visibility=Find<Button>("Back").Visibility=Find<Button>("Ahead").Visibility=
            live?Visibility.Collapsed:Visibility.Visible;
        Find<StackPanel>("TakeActions").Visibility=live?Visibility.Visible:Visibility.Collapsed;
        clock.IsReadOnly=live;
        clock.IsHitTestVisible=!live;
        clock.Focusable=rail.IsEnabled=!live;
        DrawControlHints();
        if(live){
            tip.Visibility=Visibility.Collapsed;
            note.Text=takeArmed?T("Нажмите направление или удар","Press a direction or attack"):
                Position>=last?T("F3 — заново · Esc — к реплею","F3 to retry · Esc to return"):
                !running?T("Пробел — продолжить","Space to resume"):
                "P"+(3-takeSide)+T(" играет по записи"," follows the replay");
            note.Foreground=Brushes.LightSkyBlue;
        }
    }
    // One report per attacker, including the last completed move. Values are
    // produced on the emulation thread even while the panel is hidden.
    readonly TextBlock[,] cells=new TextBlock[2,7];
    readonly Grid[] strips=new Grid[2];
    readonly int[] displayed=new int[26];
    readonly string[] frameNames={"Move","Start","Active","Recovery","Total","Result","Adv"};
    readonly Brush positive=new SolidColorBrush(Color.FromRgb(99,228,162));
    readonly Brush negative=new SolidColorBrush(Color.FromRgb(255,132,129));
    void InitFrameCard(int side){
        string id="F"+(side+1);
        for(int i=0;i<7;i++)cells[side,i]=Find<TextBlock>(id+frameNames[i]);
        displayed[side*13]=-1;
        strips[side]=Find<Grid>(id+"Strip");
        Find<TextBlock>(id+"StartLabel").Text=T("Старт","Startup");
        Find<TextBlock>(id+"ActiveLabel").Text=T("Актив","Active");
        Find<TextBlock>(id+"RecoveryLabel").Text=T("Восст.","Recovery");
        Find<TextBlock>(id+"TotalLabel").Text=T("Всего","Total");
        var panel=(Grid)strips[side].Parent;
        panel.Background=Brushes.Transparent;
        panel.ToolTip=T("Старт — номер первого активного кадра. Всего — длительность без стоп-кадров.\nПлюс означает, что атакующий может действовать раньше. Минус — позже.\nПоказан исход этого удара в записи. Прочерк — нет замера.",
                        "Startup is the first active frame. Total excludes hitstop.\nPositive means the attacker can act first. Negative means the defender can.\nOnly the recorded outcome is shown. A dash means no measurement.");
    }
    void FitFramePanel(){
        bool small=(flags&4)!=0&&root.ActualHeight<530;
        Find<Grid>("FramePanel").Height=small?46:64;
        Find<Border>("Footer").Visibility=small?Visibility.Collapsed:Visibility.Visible;
        Find<Grid>("Transport").Margin=small?new Thickness(18,3,18,4):new Thickness(18,10,18,12);
        Find<TextBlock>("DateLabel").Visibility=root.ActualWidth<900?Visibility.Collapsed:Visibility.Visible;
        foreach(var strip in strips)strip.Margin=new Thickness(4,0,4,small?0:6);
    }
    static string MoveKeys(int keys){
        string label="";
        for(int i=0;i<6;i++)if((keys&(64<<i))!=0)
            label+=(label.Length>0?"+":"")+Attacks[i];
        return label.Length==0?"—":label.Length>5?"MULTI":label;
    }
    void DrawFrameData(){
        int[] f=bridge.FrameData;
        for(int p=0;p<2;p++){
            int b=p*13;
            int k=0;
            while(k<13&&displayed[b+k]==f[b+k])k++;
            if(k==13)continue;
            Array.Copy(f,b,displayed,b,13);
            bool present=f[b]>0;
            int kind=f[b+1],start=f[b+3],active=f[b+4],recovery=f[b+5],total=f[b+6];
            int delta=f[b+7],status=f[b+8],phase=f[b+10];
            bool measured=status==2&&(kind==1||kind==2);
            cells[p,0].Text=present?MoveKeys(f[b+9]):"—";
            cells[p,0].ToolTip=present?T("Начало на кадре ","Starts on frame ")+f[b]:null;
            cells[p,1].Text=start>0?start.ToString():"—";
            cells[p,2].Text=active>0?active.ToString():"—";
            cells[p,3].Text=active>0&&(phase==0||phase==3)?recovery.ToString():"—";
            cells[p,4].Text=present?total.ToString():"—";
            string result=!present?T("Нет удара","No attack"):
                status==5?"K.O.":status==3?T("Нокдаун","Knockdown"):
                kind==3?T("Парирование","Parry"):
                kind==2?T("Блок","Block"):kind==1?T("Попадание","Hit"):
                phase==4?T("Прерван","Interrupted"):
                phase==1?T("Старт","Startup"):phase==2?T("Активен","Active"):
                phase==3?T("Восстановл.","Recovery"):T("Промах","Whiff");
            cells[p,5].Text=result;
            cells[p,6].Text=measured?delta.ToString("+0;-0;0",CultureInfo.InvariantCulture):
                status==1?"…":"—";
            cells[p,6].Foreground=!measured?Brushes.LightSlateGray:delta>0?positive:delta<0?negative:Brushes.White;
            cells[p,6].ToolTip=measured?
                T("Контакт на кадре ","Contact frame ")+f[b+2]+"\n"+
                T("Атакующий свободен с ","Attacker ready on ")+f[b+11]+"\n"+
                T("Соперник свободен с ","Opponent ready on ")+f[b+12]:
                status==4?T("Обмен прерван или удар отменён","Interrupted or cancelled"):
                status==6?T("Нет отдельного замера. В серии проверьте последнее попадание.","No separate measurement. For multi-hits check the final contact."):null;
            var bar=strips[p];
            bar.Visibility=present&&total>0&&(start>0||phase==1)?Visibility.Visible:Visibility.Hidden;
            int before=start>0?start-1:total;
            var columns=bar.ColumnDefinitions;
            columns[0].Width=new GridLength(Math.Max(0,before),GridUnitType.Star);
            columns[1].Width=new GridLength(Math.Max(0,active),GridUnitType.Star);
            int gaps=Math.Max(0,total-before-active-recovery);
            columns[2].Width=new GridLength(gaps,GridUnitType.Star);
            columns[3].Width=new GridLength(Math.Max(0,recovery),GridUnitType.Star);
            cells[p,4].ToolTip=gaps>0?T("Неактивных кадров между ударами — ","Inactive frames between hits — ")+gaps:null;
        }
    }

    void DrawPosition(){
        int pos=Position;
        int round=0;
        for(int i=0;i<3;i++)if(starts[i]>=0&&bridge.Frame>=starts[i])round=i+1;
        takeP1.IsEnabled=takeP2.IsEnabled=bridge.TakeSupported&&
            (takeSide!=0||(!bridge.Pending&&!bridge.Seeking&&bridge.Frame>=0&&bridge.Frame<last));
        Find<TextBlock>("Match").Text=takeSide!=0?T("Перехват · P","Takeover · P")+takeSide:round==0?game:game+T("   ·   Раунд ","   ·   Round ")+round;
        if(!clock.IsKeyboardFocusWithin)clock.Text=TimeAt(pos);
        frameText.Text=T("Кадр ","Frame ")+(pos+1)+" / "+(last+1);
        played.Width=X(pos);Canvas.SetLeft(thumb,X(pos)-8);
        aButton.IsEnabled=pos<last;bButton.IsEnabled=loopA>=0&&pos>loopA;
        bool loading=bridge.Frame<0;
        bool busy=loading||bridge.Seeking||(requested>=0&&bridge.Pending);
        if(!busy)waitAt=0;
        else if(waitAt==0)waitAt=elapsed.ElapsedMilliseconds+150;
        wait.Visibility=loading||busy&&elapsed.ElapsedMilliseconds>=waitAt?Visibility.Visible:Visibility.Collapsed;
        waitLabel.Text=(loading?T("Загрузка повтора","Loading replay"):T("Перемотка","Seeking"))+
            (bridge.Seeking&&bridge.Progress>0&&bridge.Progress<100?"   "+bridge.Progress+"%":"");
        stateText.Text=loading?T("Загрузка","Loading"):busy?T("Перемотка","Seeking"):
            takeArmed?T("Готов","Ready"):running?(takeSide==0?T("Просмотр","Playing"):T("Играете","Playing")):
            pos==last&&(takeSide!=0||loopB<0)?T("Конец","End"):T("Пауза","Paused");
    }

    // The path data ships inside the client. Credits, source links and
    // redistribution terms are included in licenses/UI-NOTICES.txt.
    // Punch and Plain arrow (Game-icons), Sneaker Move fill (Phosphor).
    static Geometry IconData(string path){
        var geometry=Geometry.Parse("F1 "+path);
        geometry.Freeze();
        return geometry;
    }
    static readonly Geometry Fist=IconData("M198.844 64.75c-.985 0-1.974.03-2.97.094-15.915 1.015-32.046 11.534-37.78 26.937-34.072 91.532-51.085 128.865-61.5 222.876 14.633 13.49 31.63 26.45 50.25 38.125l66.406-196.467 17.688 5.968L163.28 362.5c19.51 10.877 40.43 20.234 62 27.28l75.407-201.53 17.5 6.53-74.937 200.282c19.454 5.096 39.205 8.2 58.78 8.875L381.345 225.5l17.094 7.594-75.875 170.656c21.82-1.237 43.205-5.768 63.437-14.28 43.317-53.844 72.633-109.784 84.5-172.69 5.092-26.992-14.762-53.124-54.22-54.81l-6.155-.282-2.188-5.75c-8.45-22.388-19.75-30.093-31.5-32.47-11.75-2.376-25.267 1.535-35.468 7.376l-13.064 7.47-.906-15c-.99-16.396-10.343-29.597-24.313-35.626-13.97-6.03-33.064-5.232-54.812 9.906l-10.438 7.25-3.812-12.125c-6.517-20.766-20.007-27.985-34.78-27.97zM103.28 188.344C71.143 233.448 47.728 299.56 51.407 359.656c27.54 21.84 54.61 33.693 80.063 35.438 14.155.97 27.94-1.085 41.405-6.438-35.445-17.235-67.36-39.533-92.594-63.53l-3.343-3.157.5-4.595c5.794-54.638 13.946-91.5 25.844-129.03z");
    static readonly Geometry Shoe=IconData("M70.8,184H32a8,8,0,0,1,0-16H70.8a8,8,0,1,1,0,16Zm32,16H48a8,8,0,0,0,0,16h54.8a8,8,0,1,0,0-16Zm128.36-33.37-28.63-14.31A47.74,47.74,0,0,1,176,109.39V80a8,8,0,0,0-7.93-8A48.05,48.05,0,0,1,120,24.07a8,8,0,0,0-12.83-6.44L45.11,64.68a4,4,0,0,0-.41,6l51.44,51.44a8.19,8.19,0,0,1,.6,11.09,8,8,0,0,1-11.71.43l-53-53a4,4,0,0,0-6.44,1.09,16,16,0,0,0,3.12,18.22L142.4,213.66a8,8,0,0,0,5.66,2.34H224a16,16,0,0,0,16-16V180.94A15.92,15.92,0,0,0,231.16,166.63Z");
    static readonly Geometry Arrow=IconData("M130.81 21.785v245.95H43.84L256 489.382l212.158-221.644H381.19V21.786H130.81z");
    static readonly Brush[] StrengthColor={
        new SolidColorBrush(Color.FromRgb(0,223,255)),
        new SolidColorBrush(Color.FromRgb(255,243,38)),
        new SolidColorBrush(Color.FromRgb(255,64,70))
    };
    static readonly Brush CountBacking=new SolidColorBrush(Color.FromArgb(189,5,12,22));
    static readonly Brush InputBacking=new SolidColorBrush(Color.FromArgb(132,5,12,22));
    static readonly string[] Attacks={"LP","MP","HP","LK","MK","HK"};
    // The unrotated artwork points down. Both players' arrows correspond
    // to the physical direction, independent of character facing.
    static readonly int[] DirectionBits={4,8,16,32,20,36,24,40};
    static readonly int[] Angle={180,0,90,-90,135,-135,45,-45};
    static readonly string[] DirRu={"Вверх","Вниз","Влево","Вправо","Вверх-влево","Вверх-вправо","Вниз-влево","Вниз-вправо"};
    static readonly string[] DirEn={"Up","Down","Left","Right","Up-left","Up-right","Down-left","Down-right"};
    static readonly string[] PowerRu={"Слабый","Средний","Сильный"};
    static readonly string[] PowerEn={"Light","Medium","Heavy"};
    // Place inputs relative to the displayed 384:224 picture, not to the
    // window. A 1536 by 896 picture has a 40-pixel input pitch.
    void PlaceInputs(Size area){
        double width=Math.Min(area.Width,area.Height*384/224);
        double height=width*224/384;
        double side=(area.Width-width)/2;
        double pitch=Math.Min(Math.Max(14,Math.Ceiling(height/22.4)),Math.Floor(area.Height/HistoryRows));
        double top=Math.Max(0,Math.Floor(Math.Min(area.Height-HistoryRows*pitch,(area.Height-height)/2+height*.31)));
        // In the smallest window use the available side margins instead.
        bool margins=height<380&&side>=4*pitch;
        // A 48x40 cell holds one arrow or attack. Reserve three cells so
        // direction + two buttons always starts at the same x on the right.
        double chord=Math.Ceiling(3*48*pitch/40);
        double left=Math.Round(margins?(side-chord)/2:side+width*.03);
        double right=margins?left:Math.Round(side+Math.Max(2,width*.10-chord));
        double limit=Math.Max(0,Math.Min(9*pitch,area.Width*.5-Math.Max(left,right)-4));
        Find<StackPanel>("Input1").Margin=new Thickness(left,top,0,0);
        Find<StackPanel>("Input2").Margin=new Thickness(0,top,right,0);
        for(int i=0;i<rows.Length;i++){
            // Keep the first symbol at a stable x for ordinary right-side
            // inputs; longer simultaneous chords expand toward the middle.
            symbolSlots[i].MinWidth=i<HistoryRows?0:Math.Min(chord,limit);
            durations[i].FontSize=Math.Max(11,Math.Min(20,Math.Round(pitch*.56)));
            rows[i].MaxWidth=limit;
            rows[i].Height=pitch;
        }
    }

    static System.Windows.Shapes.Path Glyph(Geometry shape,Brush fill,object tag){
        bool arrow=tag is int;
        return new System.Windows.Shapes.Path{
            Data=shape,Tag=tag,Fill=fill,Stroke=Brushes.Black,StrokeLineJoin=PenLineJoin.Round,
            StrokeThickness=arrow?4:2.5,Stretch=Stretch.Uniform,
            Width=arrow?38:44,Height=arrow?38:40,
            Margin=arrow?new Thickness(5,1,5,1):new Thickness(2,0,2,0),
            VerticalAlignment=VerticalAlignment.Center
        };
    }

    void BuildRow(int i){
        bool left=i<HistoryRows;
        var keys=buttons[i]=new StackPanel{Orientation=Orientation.Horizontal};
        // Reuse the glyphs across ticks and seeks. Hidden keys take no space.
        foreach(int degrees in Angle){
            var arrow=Glyph(Arrow,Brushes.White,degrees);
            arrow.RenderTransformOrigin=new Point(.5,.5);
            arrow.RenderTransform=new RotateTransform(degrees);
            keys.Children.Add(arrow);
        }
        for(int k=0;k<6;k++)
            keys.Children.Add(Glyph(k<3?Fist:Shoe,StrengthColor[k%3],Attacks[k]));
        foreach(string text in new[]{"Coin","Start"})
            keys.Children.Add(new TextBlock{Text=text.Substring(0,1),Tag=text,FontSize=30,FontWeight=FontWeights.ExtraBold,
                Foreground=Brushes.White,Background=Brushes.Black,TextAlignment=TextAlignment.Center,Width=34,Height=36,
                Margin=new Thickness(5,2,5,2)});
        // A faint backing follows the actual chord, never the reserved width
        // of a column. The one-unit gap scales with the symbols.
        var backing=new Border{Child=keys,Background=InputBacking,CornerRadius=new CornerRadius(6),
            Margin=new Thickness(0,0,0,1)};
        var glyphs=new Viewbox{Child=backing,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center};
        // Keep counts on the side toward the center of the playfield. A
        // growing number must not shift the arrows or shrink a normal chord.
        var countText=durations[i]=new TextBlock{FontFamily=new FontFamily("Consolas"),
            FontWeight=FontWeights.Bold,Foreground=Brushes.White,VerticalAlignment=VerticalAlignment.Center};
        var badge=durationBadges[i]=new Border{Child=countText,Background=CountBacking,
            CornerRadius=new CornerRadius(3),Padding=new Thickness(4,0,4,0),
            Margin=new Thickness(2,0,2,0),VerticalAlignment=VerticalAlignment.Center};
        var line=new DockPanel();
        DockPanel.SetDock(badge,left?Dock.Right:Dock.Left);
        line.Children.Add(badge);
        symbolSlots[i]=new Border{Child=glyphs};
        line.Children.Add(symbolSlots[i]);
        rows[i]=new Border{Child=line,HorizontalAlignment=left?HorizontalAlignment.Left:HorizontalAlignment.Right,
            Background=Brushes.Transparent,Visibility=Visibility.Collapsed};
        Find<StackPanel>(left?"Input1":"Input2").Children.Add(rows[i]);
        masks[i]=-1;
    }

    void DrawMask(int i,int mask){
        masks[i]=mask;
        var parts=buttons[i].Children;
        var label=new System.Text.StringBuilder();
        int slot=0;
        void Show(bool active,string caption){
            parts[slot++].Visibility=active?Visibility.Visible:Visibility.Collapsed;
            if(!active)return;
            if(label.Length>0)label.Append(" + ");
            label.Append(caption);
        }
        int move=mask&60;
        // Don't erase opposing directions recorded in the same frame.
        // Valid diagonals use one symbol, conflicting inputs keep all arrows.
        bool opposite=(move&12)==12||(move&48)==48;
        for(int j=0;j<DirectionBits.Length;j++){
            bool active=opposite?j<4&&(move&DirectionBits[j])!=0:move==DirectionBits[j];
            Show(active,T(DirRu[j],DirEn[j]));
        }
        for(int k=0;k<6;k++){
            bool active=(mask&(64<<k))!=0;
            Show(active,active?T(PowerRu[k%3]+(k<3?" удар рукой":" удар ногой"),
                                 PowerEn[k%3]+(k<3?" punch":" kick"))+" ("+Attacks[k]+")":"");
        }
        Show((mask&1)!=0,T("Монета","Coin"));
        Show((mask&2)!=0,T("Старт","Start"));
        rows[i].Tag=mask;
        inputNames[i]=label.ToString();
    }
    void ShowInput(int i,int mask,int length){
        if(masks[i]==mask&&heldFrames[i]==length)return;
        if(mask<=0){
            masks[i]=mask;
            rows[i].Visibility=mask==0?Visibility.Hidden:Visibility.Collapsed;
            rows[i].ToolTip=null;
            durations[i].Text="";
            rows[i].Tag=null;
            AutomationProperties.SetName(rows[i],"");
        }else{
            if(masks[i]!=mask)DrawMask(i,mask);
            durations[i].Text=length+T(" к."," f");
            string label=inputNames[i]+" · "+durations[i].Text;
            rows[i].ToolTip=label;
            AutomationProperties.SetName(rows[i],label);
            rows[i].Visibility=Visibility.Visible;
        }
        heldFrames[i]=length;
    }
    void DrawInputs(){
        // Retain distinct presses even when a short release is omitted.
        // Long releases separate groups, never leading or trailing the list.
        for(int p=0;p<2;p++){
            int first=p*HistoryRows, next=first, end=first+HistoryRows, pause=0;
            for(int j=0;j<ReplayBridge.HistoryRows&&next<end;j++){
                int source=p*ReplayBridge.HistoryRows+j;
                int mask=bridge.InputKeys[source], length=bridge.InputDurations[source];
                if(length<=0)break;
                if(mask==0){pause=length;continue;}
                if(pause>=GapFrames&&next>first&&next+1<end)ShowInput(next++,0,pause);
                ShowInput(next++,mask,length);
                pause=0;
            }
            while(next<end)ShowInput(next++,-1,0);
        }
    }

    // Only sample frames already drawn by this player. Keep at most 512 small
    // thumbnails in memory. An unseen position shows just the requested time.
    readonly BitmapSource[] snapshots=new BitmapSource[512];
    readonly int[] sampled=new int[512];
    readonly ushort[] pixels=new ushort[384*224],small=new ushort[128*74];
    int Bucket(int f)=>f/Math.Max(30,1+last/snapshots.Length);
    void SampleFrame(int f){
        int i=Bucket(f);
        if(snapshots[i]!=null)return;
        bridge.Image.CopyPixels(pixels,768,0);
        for(int y=0;y<74;y++)for(int x=0;x<128;x++)small[y*128+x]=pixels[(y*3+1)*384+x*3+1];
        var snapshot=BitmapSource.Create(128,74,96,96,PixelFormats.Bgr565,null,small,256);
        snapshot.Freeze();
        snapshots[i]=snapshot;sampled[i]=f;
    }
    void ShowPreview(int frame){
        var picture=Find<Image>("PreviewImage");
        int bucket=Bucket(frame);
        picture.Source=Math.Abs(frame-sampled[bucket])<=bridge.Fps*.6?snapshots[bucket]:null;
        picture.Visibility=picture.Source==null?Visibility.Collapsed:Visibility.Visible;
        Find<TextBlock>("TipLabel").Text=TimeAt(frame);
        tip.Visibility=Visibility.Visible;
        tip.Measure(new Size(160,150));
        double w=tip.DesiredSize.Width;
        Canvas.SetLeft(tip,Math.Max(0,Math.Min(rail.ActualWidth-w,X(frame)-w/2)));
        Canvas.SetTop(tip,1-tip.DesiredSize.Height);
    }
}
}
