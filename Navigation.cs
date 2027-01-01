using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Next {
internal sealed partial class Shell {
    static readonly string[] NavTabs={"MainChat","FindGame","Hall","Tournaments","Training","Ratings","Replays","Friends","Settings"};
    GamepadNav navPad;
    bool navMode,navController;
    string navLanguage;
    NavigationRing navRing;
    ComboBox navOpen;
    int navOption;
    Control navReturn;
    string CurrentNavTab=>page=="Hall"&&!matchesSelected?"MainChat":page=="Match"?"FindGame":page;
    bool CanNavigate=>!closing&&!quitting&&current==null&&viewSession==null&&!IsBindingControl;

    // Separate from theme templates: the focus mark also follows generated player rows.
    sealed class NavigationRing:Adorner {
        readonly Pen edge=new Pen(BrushOf("#FFDB65"),2.5);
        readonly Pen shade=new Pen(BrushOf("#15181E"),4);
        internal NavigationRing(UIElement element):base(element){
            IsHitTestVisible=false;Focusable=false;
        }
        protected override void OnRender(DrawingContext dc){
            var s=AdornedElement.RenderSize;
            if(s.Width<6||s.Height<6)return;
            var bounds=new Rect(1.5,1.5,s.Width-3,s.Height-3);
            dc.DrawRoundedRectangle(null,shade,bounds,5,5);
            dc.DrawRoundedRectangle(null,edge,bounds,5,5);
        }
    }
    void CheckMenuInput(){
        if(!Preview)return;
        void Require(bool verified,string what){
            if(!verified)throw new System.IO.InvalidDataException("menu navigation: "+what);
        }
        void Send(Key key){
            var args=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(this),0,key){
                RoutedEvent=Keyboard.PreviewKeyDownEvent
            };
            RaiseEvent(args);
            Require(args.Handled,"key "+key);
            ui.UpdateLayout();
        }
        Press("MainChat");ui.UpdateLayout();
        try{
            Navigate("Start",false);
            Require(Available(B("MainChat"))&&navMode,"first focus");
            Require(Available(Directional(ui,B("MainChat"),false,1)),"down from home");
            Send(Key.Right);
            Require(NavFocused==B("FindGame"),"right to find "+NavFocused?.Name);
            Send(Key.Enter);
            Require(page=="Match","enter search tab");
            Send(Key.Tab);
            Require(NavFocused!=null&&NavFocused!=B("FindGame"),"tab");
            Send(Key.Escape);
            Require(CurrentNavTab=="MainChat","back");
            for(int i=1;i<=NavTabs.Length;i++){
                Navigate("Next",true);
                Require(CurrentNavTab==NavTabs[i%NavTabs.Length],"next "+i);
            }
            Navigate("Prev",true);
            Require(page=="Settings","prev");
            // Items moved between tabs become interactive after WPF's Loaded pass.
            Dispatcher.Invoke(DispatcherPriority.Input,new Action(()=>{}));
            var appearance=(Button)FindControl(Q<Grid>("Options"),"Emulator_tab8");
            FocusNav(appearance);Navigate("Confirm",true);ui.UpdateLayout();
            Dispatcher.Invoke(DispatcherPriority.Input,new Action(()=>{}));
            Require(WallpaperList.IsVisible&&!TrackList.IsVisible,"appearance tab");
            var slider=D("RosterWidth");var old=slider.Value;
            FocusNav(slider);Navigate("Left",true);
            Require(slider.Value<old,"slider");
            slider.Value=old;
            var side=Q<ComboBox>("RosterSide");
            FocusNav(side);Navigate("Confirm",true);
            Require(side.IsDropDownOpen,"open side options "+side.IsLoaded+" "+Available(side)+" "+NavFocused?.Name);
            Navigate("Up",true);Navigate("Back",true);
            Require(!side.IsDropDownOpen&&side.SelectedIndex==1,"cancel");
            FocusNav(side);Navigate("Confirm",true);Navigate("Up",true);Navigate("Confirm",true);
            Require(side.SelectedIndex==0&&Grid.GetColumn(Q<Border>("RosterPreview"))==0,"select");
            Capture("appearance-left-0952");
            side.SelectedIndex=1;
            var indicator=Q<ComboBox>("RosterIndicator");
            FocusNav(indicator);Navigate("Confirm",true);Navigate("Down",true);Navigate("Confirm",true);
            Require(rosterBars&&Q<StackPanel>("RosterSample").Children.Count==1,"bars");
            Capture("appearance-bars-0952");
            Navigate("Confirm",true);Navigate("Up",true);Navigate("Confirm",true);
            Require(!rosterBars&&Q<StackPanel>("RosterSample").Children.Count==2,"link icons");
            var clientTab=(Button)FindControl(Q<Grid>("Options"),"Emulator_tab5");
            FocusNav(clientTab);Navigate("Confirm",true);ui.UpdateLayout();
            Require(TrackList.IsVisible&&!WallpaperList.IsVisible,"client tab");
            Navigate("Next",true);
            Require(CurrentNavTab=="MainChat","home after wrap");
            Navigate("Start",true);
            Require(navRing!=null&&VisualTreeHelper.GetParent(navRing) is AdornerLayer,"visible focus ring");
            Capture("pad-navigation-0929");
            Press("Hall");ui.UpdateLayout();
            Navigate("Start",false);Send(Key.Tab);Capture("keys-navigation-0929");
            Press("MainChat");ui.UpdateLayout();FocusNav(B("Smile"));
            Navigate("Confirm",true);
            Require(NavScope()!=ui&&NavScope().IsAncestorOf(NavFocused),"emoji picker");
            Navigate("Next",true);
            Require(CurrentNavTab=="MainChat","modal focus trap");
            Navigate("Back",true);
            Require(NavScope()==ui,"close picker");
            FocusNav(Talk);
            var original=Talk.Text;Talk.Text="test";Talk.CaretIndex=3;
            var arrow=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(this),0,Key.Left){
                RoutedEvent=Keyboard.PreviewKeyDownEvent
            };
            RaiseEvent(arrow);
            Require(!arrow.Handled,"editing text");Talk.Text=original;
        }finally{
            navOpen=null;HideNavigation();Press("MainChat");Keyboard.ClearFocus();ui.UpdateLayout();
        }
    }
    void InitNavigation(){
        PreviewKeyDown+=OnNavigationKey;
        PreviewMouseDown+=(s,e)=>{if(navMode)HideNavigation();};
        GotKeyboardFocus+=(s,e)=>{if(navMode)DrawFocus();};
        Deactivated+=(s,e)=>{if(navOpen?.IsDropDownOpen!=true)HideNavigation();};
        Loaded+=(s,e)=>{
            if(Normal)navPad=new GamepadNav(this,()=>CanNavigate,PadCommand);
        };
        Closed+=(s,e)=>{navPad?.Dispose();RemoveRing();};
    }
    void RemoveRing(){
        if(navRing!=null)(VisualTreeHelper.GetParent(navRing) as AdornerLayer)?.Remove(navRing);
        navRing=null;
    }
    void HideNavigation(){
        navMode=false;RemoveRing();
        Q<Border>("NavHints").Visibility=Visibility.Collapsed;
    }
    void NavigationHints(bool pad){
        if(navMode&&navController==pad&&navLanguage==Lang.Code)return;
        navMode=true;navController=pad;navLanguage=Lang.Code;
        var hint=Q<Border>("NavHints");
        var line=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,
            Margin=new Thickness(0,5,0,5)};
        void KeyLabel(string key,string text){
            var badge=new Border{Background=BrushOf("#252C37"),CornerRadius=new CornerRadius(4),
                Margin=new Thickness(12,0,6,0),Padding=new Thickness(7,1,7,2)};
            badge.Child=new TextBlock{Text=key,FontWeight=FontWeights.Bold,Foreground=BrushOf("#FFDB65"),FontSize=13};
            line.Children.Add(badge);
            line.Children.Add(new TextBlock{Text=Lang.Get(text),FontSize=13,VerticalAlignment=VerticalAlignment.Center,
                Margin=new Thickness(0,0,12,0),Foreground=BrushOf("#C9D1D9")});
        }
        KeyLabel(pad?"LB / RB":"Ctrl + Tab","Разделы");
        KeyLabel(pad?"✚  /  L":"← ↑ ↓ →  /  Tab","Перемещение");
        KeyLabel(pad?"A":"Enter","Выбор");
        KeyLabel(pad?"B":"Esc","Назад");
        if(pad)KeyLabel("Start","В начало");
        hint.Child=new Viewbox{Child=line,Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,Height=32};
        hint.Visibility=Visibility.Visible;
        ui.UpdateLayout();DrawFocus();
    }
    static DependencyObject NavParent(DependencyObject child){
        if(child is Visual)return VisualTreeHelper.GetParent(child);
        return (child as FrameworkContentElement)?.Parent;
    }
    static Control NavTarget(DependencyObject child){
        for(var e=child;e!=null;e=NavParent(e)){
            if(e is ListBoxItem item)return ItemsControl.ItemsControlFromItemContainer(item) as ListBox;
            if(e is ButtonBase||e is TextBox||e is ComboBox||e is Slider||e is ListBox)return e as Control;
        }
        return null;
    }
    Control NavFocused=>NavTarget(Keyboard.FocusedElement as DependencyObject);
    void DrawFocus(){
        var target=NavFocused;
        UIElement element=target;
        if(target is ListBox list&&list.SelectedIndex>=0)
            element=list.ItemContainerGenerator.ContainerFromIndex(list.SelectedIndex) as UIElement??list;
        if(navRing!=null&&navRing.AdornedElement==element)return;
        RemoveRing();
        if(element==null||!element.IsVisible)return;
        var layer=AdornerLayer.GetAdornerLayer(element);
        if(layer!=null){navRing=new NavigationRing(element);layer.Add(navRing);}
    }
    FrameworkElement NavScope(){
        if(InvitationOpen)return Q<Grid>("Invitation");
        if(tourPopup?.IsVisible==true)return tourPopup;
        if(demoAlert?.IsVisible==true)return demoAlert;
        if(viewerAlert?.IsVisible==true)return viewerAlert;
        if(noticesShade!=null)return noticesShade;
        if(social?.EmojiPanel.IsVisible==true)return social.EmojiPanel;
        if(social!=null&&page!="Friends")return social.Shade;
        if(card!=null)return card.Shade;
        if(profileShade!=null)return profileShade;
        if(SpaceFormVisible)return Q<Grid>("SpaceShade");
        foreach(var name in new[]{"EditBox","RoomSmileBox","SmileBox"}){
            var box=Q<FrameworkElement>(name);
            if(box.IsVisible)return box;
        }
        return ui;
    }
    static bool Available(Control control)=>control!=null&&control.Focusable&&control.IsTabStop&&
        control.IsVisible&&control.IsEnabled&&control.IsHitTestVisible&&control.ActualWidth>0&&control.ActualHeight>0;
    static IEnumerable<Control> NavItems(DependencyObject element){
        if(element is UIElement el&&(!el.IsVisible||!el.IsEnabled||!el.IsHitTestVisible))yield break;
        if(element is ButtonBase||element is TextBox||element is ComboBox||element is Slider||element is ListBox){
            var c=(Control)element;
            if(Available(c)&&!(c is RepeatButton)&&c.Name!="Min"&&c.Name!="Max"&&c.Name!="Quit")yield return c;
            yield break;
        }
        if(element is TextBlock||element is Image||element is ScrollBar||element is AdornerLayer)yield break;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(element);i++)
            foreach(var item in NavItems(VisualTreeHelper.GetChild(element,i)))yield return item;
    }
    Control InitialFocus(FrameworkElement scope){
        if(scope==ui){
            var tab=ui.FindName(CurrentNavTab) as Button;
            if(Available(tab))return tab;
        }
        if(InvitationOpen&&Available(B("InvitationYes")))return B("InvitationYes");
        return NavItems(scope).FirstOrDefault();
    }
    void FocusNav(Control item){
        if(!Available(item))return;
        if(item is ListBox list&&list.Items.Count>0){
            if(list.SelectedIndex<0)list.SelectedIndex=0;
            list.ScrollIntoView(list.SelectedItem);list.UpdateLayout();
            var row=list.ItemContainerGenerator.ContainerFromIndex(list.SelectedIndex) as ListBoxItem;
            if(row!=null){row.Focus();row.BringIntoView();DrawFocus();return;}
        }
        item.Focus();item.BringIntoView();DrawFocus();
    }
    void OnNavigationKey(object sender,KeyEventArgs e){
        if(e.Handled||IsBindingControl)return;
        if(!CanNavigate){
            if(e.Key==Key.Escape&&!closing&&!quitting){NavBack();e.Handled=true;}
            return;
        }
        if((Keyboard.Modifiers&(ModifierKeys.Alt|ModifierKeys.Windows))!=0)return;
        bool ctrl=(Keyboard.Modifiers&ModifierKeys.Control)!=0;
        bool shift=(Keyboard.Modifiers&ModifierKeys.Shift)!=0;
        var key=e.Key;
        if(NavFocused is ComboBox combo&&combo.IsDropDownOpen){
            if(key==Key.Escape){combo.IsDropDownOpen=false;e.Handled=true;}
            return;
        }
        string action=null;
        if(ctrl){
            if(key==Key.Tab)action=shift?"Prev":"Next";
            else if(key==Key.PageUp)action="Prev";
            else if(key==Key.PageDown)action="Next";
        }else if(key==Key.Tab)action=shift?"Reverse":"Tab";
        else if(key==Key.Escape)action="Back";
        else if(key==Key.Enter){
            if(NavFocused is TextBox){if(e.IsRepeat)e.Handled=true;return;}
            action="Confirm";
        }else if(key==Key.Left||key==Key.Right||key==Key.Up||key==Key.Down){
            if(NavFocused is TextBox text&&(shift||key==Key.Left||key==Key.Right||text.AcceptsReturn))return;
            action=key.ToString();
        }
        if(action==null)return;
        e.Handled=true;
        if(e.IsRepeat&&(action=="Confirm"||action=="Back"||action=="Next"||action=="Prev"))return;
        Navigate(action,false);
    }
    void PadCommand(string input){
        if(CanNavigate&&IsActive)Navigate(input,true);
    }
    void Navigate(string command,bool pad){
        if(!CanNavigate)return;
        NavigationHints(pad);
        if(navOpen!=null){
            if(navOpen.IsDropDownOpen&&navOpen.IsVisible&&navOpen.IsEnabled){
                if(command=="Confirm"||command=="Back"){
                    var box=navOpen;navOpen=null;box.IsDropDownOpen=false;
                    if(command=="Confirm"&&navOption>=0&&navOption<box.Items.Count)box.SelectedIndex=navOption;
                    FocusNav(box);
                }else if(command=="Up"||command=="Down"||command=="Left"||command=="Right"){
                    int step=command=="Up"||command=="Left"?-1:1;
                    ChooseOption(navOpen,step);
                }
                return;
            }
            navOpen=null;
        }
        var scope=NavScope();
        var focused=NavFocused;
        if(!Available(focused)||!scope.IsAncestorOf(focused))focused=null;
        if(command=="Back"){NavBack();return;}
        if(command=="Next"||command=="Prev"){
            if(scope!=ui)return;
            int index=Array.IndexOf(NavTabs,CurrentNavTab);
            for(int i=1;i<=NavTabs.Length;i++){
                string name=NavTabs[(index+NavTabs.Length+(command=="Next"?i:-i))%NavTabs.Length];
                if(!Available(B(name)))continue;
                Press(name);ui.UpdateLayout();FocusNav(B(name));break;
            }
            return;
        }
        if(command=="Start"){FocusNav(InitialFocus(scope));return;}
        if(command=="Tab"||command=="Reverse"){
            var items=NavItems(scope).ToList();
            if(items.Count==0)return;
            int index=items.IndexOf(focused);
            if(index<0){FocusNav(command=="Tab"?InitialFocus(scope):items.Last());return;}
            FocusNav(items[(index+items.Count+(command=="Tab"?1:-1))%items.Count]);return;
        }
        if(focused==null){
            focused=InitialFocus(scope);
            FocusNav(focused);
            if(focused==null||command=="Confirm"||scope!=ui)return;
        }
        if(command=="Confirm"){ActivateNav(focused,pad);return;}
        bool horizontal=command=="Left"||command=="Right";
        int dir=command=="Left"||command=="Up"?-1:1;
        if(horizontal&&focused is Slider slider){
            double step=slider.IsSnapToTickEnabled&&slider.TickFrequency>0?slider.TickFrequency:
                (slider.Maximum-slider.Minimum)/20;
            slider.Value=Math.Max(slider.Minimum,Math.Min(slider.Maximum,slider.Value+dir*step));return;
        }
        if(!horizontal&&focused is ListBox list&&list.Items.Count>0){
            int index=list.SelectedIndex+dir;
            if(index>=0&&index<list.Items.Count){
                list.SelectedIndex=index;FocusNav(list);return;
            }
        }
        var next=Directional(scope,focused,horizontal,dir);
        if(next!=null)FocusNav(next);
    }
    void ChooseOption(ComboBox box,int step){
        int next=navOption;
        for(int i=0;i<box.Items.Count;i++){
            next+=step;
            if(next<0||next>=box.Items.Count)return;
            var option=box.ItemContainerGenerator.ContainerFromIndex(next) as ComboBoxItem;
            if(option!=null&&!option.IsEnabled&&step!=0)continue;
            navOption=next;option?.BringIntoView();option?.Focus();return;
        }
    }
    Rect NavBounds(Control item)=>item.TransformToAncestor(ui).TransformBounds(new Rect(item.RenderSize));
    Control Directional(FrameworkElement scope,Control origin,bool horizontal,int sign){
        // Measure edge gaps, including wide chat fields and full-width settings rows.
        // Penalize diagonal jumps and controls behind another scrolling panel.
        var from=NavBounds(origin);
        double best=double.MaxValue;
        Control chosen=null;
        double x=from.Left+from.Width/2,y=from.Top+from.Height/2;
        foreach(var other in NavItems(scope)){
            if(other==origin)continue;
            if(!ui.IsAncestorOf(other))continue;
            var to=NavBounds(other);
            double dx=to.Left+to.Width/2-x,dy=to.Top+to.Height/2-y;
            double offset=sign*(horizontal?dx:dy);
            if(offset<2)continue;
            double cross=Math.Abs(horizontal?dy:dx);
            double crossGap=Math.Max(0,cross-(horizontal?from.Height+to.Height:from.Width+to.Width)/2);
            double forward=offset-(horizontal?from.Width+to.Width:from.Height+to.Height)/2;
            if(forward< -3&&crossGap>0)continue;
            if(forward< -4&&cross>offset)continue;
            if(!SameScrollRegion(origin,other,to))continue;
            double cost=Math.Max(0,forward)+crossGap*3.5+cross*.22+offset*.04;
            if(cost<best){best=cost;chosen=other;}
        }
        return chosen;
    }
    bool SameScrollRegion(Control currentItem,Control candidate,Rect bounds){
        for(var e=NavParent(candidate);e!=null&&e!=ui;e=NavParent(e)){
            if(!(e is ScrollViewer scroll)||scroll.IsAncestorOf(currentItem))continue;
            var viewport=scroll.TransformToAncestor(ui).TransformBounds(new Rect(scroll.RenderSize));
            if(!viewport.IntersectsWith(bounds))return false;
        }
        return true;
    }
    void ActivateNav(Control item,bool pad){
        if(!Available(item))return;
        var scope=NavScope();
        if(item is ComboBox combo){
            if(combo.Items.Count==0)return;
            combo.IsDropDownOpen=true;
            if(pad){
                navOpen=combo;navOption=Math.Max(0,combo.SelectedIndex);
                combo.DropDownClosed+=ClearNavCombo;
                Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(()=>{
                    if(navOpen==combo&&combo.IsDropDownOpen)ChooseOption(combo,0);
                }));
            }
            return;
        }
        if(item is TextBox edit){
            if(edit==Talk||edit==RoomTalk||edit==Nick||edit==Input){
                string key=edit==Talk?"Send":edit==RoomTalk?"RoomSend":edit==Nick?"EditSave":"Join";
                if(Available(B(key)))Press(key);
            }else if(SpaceFormVisible&&B("DialogApply").IsEnabled)ApplyForm();
            else if(edit==profileName&&profileSave.IsEnabled)SaveLocalProfile();
            else if(edit==social?.Message&&social.Send.IsEnabled)SendSocial();
            else Navigate("Tab",pad);
            return;
        }
        if(item==BoardRows&&page=="Replays"&&Available(B("PlaySelected"))){Press("PlaySelected");return;}
        if(item is ToggleButton toggle){
            if(!(toggle is RadioButton&&toggle.IsChecked==true))toggle.IsChecked=toggle.IsChecked!=true;
            toggle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent,toggle));
        }else if(item is Button btn){
            btn.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent,btn));
        }
        if(!CanNavigate||!navMode)return;
        ui.UpdateLayout();
        var next=NavScope();
        if(next!=scope&&next!=ui)navReturn=item;
        if(next==ui&&scope!=ui&&Available(navReturn)&&!Available(NavFocused))FocusNav(navReturn);
        if(!Available(NavFocused)||!next.IsAncestorOf(NavFocused))FocusNav(InitialFocus(next));
        else DrawFocus();
    }
    void ClearNavCombo(object s,EventArgs e){
        var box=(ComboBox)s;
        box.DropDownClosed-=ClearNavCombo;
        if(navOpen==box)navOpen=null;
    }
    void NavBack(){
        if(InvitationOpen){FocusNav(B("InvitationNo"));return;}
        if(tourPopup?.IsVisible==true){DismissTourAlert();return;}
        if(demoAlert?.IsVisible==true){DemoDismiss();return;}
        if(viewerAlert?.IsVisible==true){DismissViewerAlert();return;}
        if(CloseNotices())return;
        if(CancelEmulatorBinding())return;
        if(!(CloseSpaceForm()||CloseEmotes()||CloseSocial()||ClosePlayerCard()||CloseProfile())){
            if(Q<Grid>("EditBox").IsVisible)See("EditBox",false);
            else if(page=="Hall"&&matchesSelected&&current==null)Press("MainChat");
            else GoBack();
            navReturn=null;
        }
        if(navMode&&CanNavigate){
            ui.UpdateLayout();
            var scope=NavScope();
            FocusNav(Available(navReturn)&&scope.IsAncestorOf(navReturn)?navReturn:InitialFocus(scope));
            navReturn=null;
        }
    }
}
}
