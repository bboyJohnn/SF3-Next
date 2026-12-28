using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Markup;

namespace Next {
internal sealed partial class Shell {
    ComboBox languageChoice;
    static FrameworkElement ReadView(Stream stream){
        var view=(FrameworkElement)XamlReader.Load(stream);
        RefreshLabels(view,true);
        return view;
    }

    // Translate the display template, never the values. The native settings
    // and callbacks keep the same selected indices and unsaved draft.
    sealed class OptionText : IValueConverter {
        public object Convert(object value,Type type,object parameter,CultureInfo culture)
            =>value is string text?Lang.Refresh(text):value;
        public object ConvertBack(object value,Type type,object parameter,CultureInfo culture)
            =>Binding.DoNothing;
    }
    internal static void RefreshLabels(DependencyObject node,bool fromXaml=false){
        void Replace(DependencyProperty property){
            if(!(node.ReadLocalValue(property) is string label))return;
            string translated=fromXaml?Lang.Get(label):Lang.Refresh(label);
            if(!ReferenceEquals(label,translated))node.SetValue(property,translated);
        }
        Replace(AutomationProperties.NameProperty);
        Replace(ToolTipService.ToolTipProperty);
        if(node is TextBlock text){
            if(text.Name=="BuildTag"){
                text.Text=Lang.Get("3RD STRIKE    /    АЛЬФА")+"  "+typeof(Shell).Assembly.GetName().Version.ToString(3);
                return;
            }
            Replace(TextBlock.TextProperty);
            return;
        }
        if(node is TextBox)return;
        if(node is ContentControl)Replace(ContentControl.ContentProperty);
        if(node is ComboBox combo&&combo.ItemsSource is string[] choices){
            if(!fromXaml&&choices.Any(Lang.IsLabel)){
                var label=new FrameworkElementFactory(typeof(TextBlock));
                label.SetBinding(TextBlock.TextProperty,new Binding{Converter=new OptionText()});
                combo.ItemTemplate=new DataTemplate{VisualTree=label};
            }
            return;
        }
        foreach(var child in LogicalTreeHelper.GetChildren(node).OfType<DependencyObject>().ToArray())
            RefreshLabels(child,fromXaml);
    }

    internal static ComboBox LanguageMenu(string id){
        var menu=new ComboBox{Style=(Style)XamlReader.Parse(PracticePanel.ChoiceTemplate),
            Height=34,MaxDropDownHeight=330};
        AutomationProperties.SetName(menu,Lang.Get("Язык клиента"));
        AutomationProperties.SetAutomationId(menu,id);
        foreach(var pair in Lang.Names){
            var option=new ComboBoxItem{Content=pair.Value,Tag=pair.Key};
            menu.Items.Add(option);
            if(pair.Key==Lang.Code)menu.SelectedItem=option;
        }
        return menu;
    }

    void AddLanguageSelector(StackPanel panel){
        var caption=new TextBlock{Text=Lang.Get("Язык клиента"),FontSize=14,FontWeight=FontWeights.SemiBold};
        panel.Children.Add(caption);
        languageChoice=LanguageMenu("ClientLanguage");
        languageChoice.Margin=new Thickness(0,5,0,0);
        panel.Children.Add(languageChoice);
        var hint=new TextBlock{FontSize=13,Foreground=BrushOf(Primer.Muted),Margin=new Thickness(0,5,0,0),
            TextWrapping=TextWrapping.Wrap,Visibility=Visibility.Collapsed};
        panel.Children.Add(hint);
        languageChoice.SelectionChanged+=(s,e)=>{
            if(!(languageChoice.SelectedItem is ComboBoxItem chosen)||(string)chosen.Tag==Lang.Code)return;
            try{
                Lang.Change((string)chosen.Tag,Normal);
            }catch(Exception ex)when(ex is IOException||ex is UnauthorizedAccessException){
                languageChoice.SelectedItem=languageChoice.Items.Cast<ComboBoxItem>().First(o=>(string)o.Tag==Lang.Code);
                hint.Text=Lang.Get("Не удалось сохранить язык.");
                hint.Visibility=Visibility.Visible;
                return;
            }
            hint.Visibility=Visibility.Collapsed;
            Countries.Reload();
            RefreshLabels(ui);
            ShowHealth();
            BannerPage(news);
            DrawRosterPreview();
            FrameLabel();
            emulatorPane?.RefreshDeviceLabels();
            RefreshEmulatorHealth();
            // The lobby refreshes computed text (counts, flags, ping) on its next poll.
            rosterStamp=spaceListStamp=rankKey="";
            LayoutUpdate();
        };
    }

    void CheckLanguage(){
        if(languageChoice==null||((ComboBoxItem)languageChoice.SelectedItem)?.Tag as string!=Lang.Code||
            Lang.Get("Главная")=="Главная"||Lang.Get("Настройки")=="Настройки")throw new InvalidDataException("Translation");
        foreach(var tab in NavTabs){
            Press(tab);ui.UpdateLayout();
            if(!B(tab).IsVisible||B(tab).ActualWidth<10)throw new InvalidDataException(tab);
            if(tab=="FindGame"||tab=="MainChat"||tab=="Training")Capture("locale-"+Lang.Code+"-"+tab);
        }
        var button=(Button)FindControl(Q<Grid>("Options"),"Emulator_tab5");
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Capture("locale-"+Lang.Code+"-Settings");
        var appearance=(Button)FindControl(Q<Grid>("Options"),"Emulator_tab8");
        appearance.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));ui.UpdateLayout();
        if(!appearance.IsVisible||!WallpaperList.IsVisible||!Q<ComboBox>("RosterIndicator").IsVisible||
           (string)appearance.Content!=Lang.Get("Оформление")||Lang.Get("Оформление")=="Оформление")
            throw new InvalidDataException("Appearance tab "+Lang.Code);
        Capture("locale-"+Lang.Code+"-Appearance");
        var hud=(Button)FindControl(Q<Grid>("Options"),"Emulator_tab6");
        hud.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));ui.UpdateLayout();
        var options=Q<Grid>("Options");
        var accept=FindControl(options,"Emulator_tab7");
        if(!hud.IsVisible||!accept.IsVisible||accept.TranslatePoint(new Point(accept.ActualWidth,0),options).X>options.ActualWidth)
            throw new InvalidDataException("HUD tab "+Lang.Code);
        Capture("locale-"+Lang.Code+"-Hud");
        CheckInvitationPreview();
        if(Lang.Code=="en"){
            Press("MainChat");ui.UpdateLayout();
            CaptureEnglishMatch();
        }
        Environment.ExitCode=0;Close();
    }
}
}
