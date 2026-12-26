using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace Next {
internal sealed partial class Shell : Window {
    const string NoticeArchive="SF3-Sources.zip";
    static readonly string[] NoticeFiles={"UI-NOTICES.txt","THIRD-PARTY-NET.txt","THIRD-PARTY-FBNEO.txt"};
    static readonly string[] NoticeTabs={"SF3 Next + UI","sf3-net","FBNeo + GGPO"};
    Grid noticesShade;
    bool noticeExporting;

    static Stream OpenNoticeResource(string name){
        return typeof(Shell).Assembly.GetManifestResourceStream("licenses/"+name)
            ??throw new InvalidDataException(name);
    }

    // Only the current page is bound to WPF. Preserve line boundaries when
    // possible and never split a UTF-16 surrogate pair or a CRLF.
    sealed class NoticeDocument {
        readonly string contents;
        readonly List<int> starts=new List<int>{0};
        internal int Count=>starts.Count-1;
        internal string ReadPage(int index)=>contents.Substring(starts[index],starts[index+1]-starts[index]);
        internal NoticeDocument(string name){
            using(var source=OpenNoticeResource(name))
            using(var reader=new StreamReader(source,new UTF8Encoding(false,true),true,16384))
                contents=reader.ReadToEnd();
            if(string.IsNullOrWhiteSpace(contents))throw new InvalidDataException(name);
            const int maximum=8192;
            for(int at=0;at<contents.Length;){
                int end=Math.Min(contents.Length,at+maximum);
                if(end<contents.Length){
                    int newline=contents.LastIndexOf('\n',end-1,maximum/2);
                    if(newline>=at)end=newline+1;
                    else if(char.IsHighSurrogate(contents[end-1])||contents[end-1]=='\r')end--;
                }
                starts.Add(end);
                at=end;
            }
        }
    }

    static void CopyNoticeArchive(Stream output){
        using(var archive=OpenNoticeResource(NoticeArchive))archive.CopyTo(output);
    }

    // Write next to the destination and commit only a complete file. Never
    // unpack or run anything from the source distribution.
    static void ExportNoticeArchive(string path,bool replacing){
        if(!string.Equals(Path.GetExtension(path),".zip",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(NoticeArchive);
        string temporary=Path.Combine(Path.GetDirectoryName(path),Path.GetRandomFileName());
        bool owned=false;
        try{
            using(var output=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                owned=true;
                CopyNoticeArchive(output);
                output.Flush(true);
            }
            if(replacing)File.Replace(temporary,path,null);
            else File.Move(temporary,path);
            owned=false;
        }finally{
            if(owned)File.Delete(temporary);
        }
    }

    async void SaveNotices(Button save,TextBlock status){
        if(Preview||noticeExporting)return;
        noticeExporting=true;
        save.IsEnabled=false;
        try{
            var dialog=new SaveFileDialog{
                Title=Lang.Get("Сохранить исходники"),FileName=NoticeArchive,
                DefaultExt=".zip",Filter="ZIP (*.zip)|*.zip",AddExtension=true,
                CheckPathExists=true,OverwritePrompt=true,RestoreDirectory=true
            };
            if(dialog.ShowDialog(this)!=true)return;
            string path=dialog.FileName;
            bool replacing=File.Exists(path);
            status.Text="…";status.Foreground=BrushOf(Primer.Muted);
            await Task.Run(()=>ExportNoticeArchive(path,replacing));
            status.Text="✓  "+Path.GetFileName(path);
            status.Foreground=BrushOf(Primer.Blue);
        }catch(Exception ex) when (ex is IOException||ex is UnauthorizedAccessException||
            ex is InvalidDataException||ex is ArgumentException||ex is InvalidOperationException||
            ex is NotSupportedException||ex is System.Security.SecurityException||
            ex is System.Runtime.InteropServices.COMException||ex is System.ComponentModel.Win32Exception){
            status.Text=Lang.Get("Ошибка")+"  ·  ZIP";
            status.Foreground=BrushOf(Primer.Loss);
        }finally{
            noticeExporting=false;
            save.IsEnabled=true;
        }
    }

    bool CloseNotices(){
        if(noticesShade==null)return false;
        Q<Grid>("CanvasRoot").Children.Remove(noticesShade);
        noticesShade=null;
        if(!InvitationOpen&&page=="Settings")FocusNav(B("OpenNotices"));
        return true;
    }

    void ShowNotices(){
        if(noticesShade!=null||closing||quitting||page!="Settings"||InvitationOpen)return;
        var stage=Q<Grid>("CanvasRoot");
        var shade=new Grid{Background=BrushOf("#C0050A11")};
        Grid.SetRowSpan(shade,Math.Max(1,stage.RowDefinitions.Count));
        Panel.SetZIndex(shade,475);
        KeyboardNavigation.SetTabNavigation(shade,KeyboardNavigationMode.Cycle);
        var panel=new Grid{Margin=new Thickness(24,18,24,20)};
        panel.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        panel.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        panel.RowDefinitions.Add(new RowDefinition());
        panel.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        var frame=new Border{Child=panel,Margin=new Thickness(34,40,34,40),MaxWidth=1080,MaxHeight=750,
            Background=BrushOf(Primer.Surface),BorderBrush=BrushOf(Primer.Border),BorderThickness=new Thickness(1),
            CornerRadius=new CornerRadius(8)};
        shade.Children.Add(frame);
        Button ActionButton(string name,string label,string style){
            var b=new Button{Name=name,Content=label,Style=(Style)stage.FindResource(style),
                Height=36,FontSize=14,Padding=new Thickness(15,0,15,0)};
            AutomationProperties.SetAutomationId(b,name);
            AutomationProperties.SetName(b,label);
            return b;
        }
        var header=new DockPanel{Margin=new Thickness(0,0,0,14)};
        var close=ActionButton("CloseNotices",Lang.Get("Закрыть"),"Secondary");
        close.Click+=(s,e)=>CloseNotices();
        DockPanel.SetDock(close,Dock.Right);header.Children.Add(close);
        var title=new TextBlock{Text=Lang.Get("Лицензии и исходники"),FontSize=21,
            Foreground=BrushOf(Primer.Heading),VerticalAlignment=VerticalAlignment.Center,
            TextTrimming=TextTrimming.CharacterEllipsis,Margin=new Thickness(0,0,16,0)};
        title.SetResourceReference(TextBlock.FontFamilyProperty,"HeadingType");
        header.Children.Add(title);panel.Children.Add(header);

        var menu=new DockPanel{Margin=new Thickness(0,0,0,10)};
        Grid.SetRow(menu,1);panel.Children.Add(menu);
        var strip=new StackPanel{Orientation=Orientation.Horizontal};menu.Children.Add(strip);
        var filename=new TextBlock{Foreground=BrushOf(Primer.Muted),FontSize=12,TextAlignment=TextAlignment.Right,
            VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
        menu.Children.Add(filename);
        var tabs=new Button[NoticeFiles.Length];
        var docs=new NoticeDocument[tabs.Length];
        var positions=new int[tabs.Length];
        int selected=-1;
        var viewer=new TextBox{Name="NoticeText",Style=null,IsReadOnly=true,IsUndoEnabled=false,
            AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,FontFamily=new FontFamily("Consolas"),
            FontSize=14,Padding=new Thickness(18,12,16,12),Background=BrushOf(Primer.Canvas),
            Foreground=BrushOf(Primer.Text),BorderBrush=BrushOf(Primer.Border),
            VerticalContentAlignment=VerticalAlignment.Top,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,SelectionBrush=BrushOf(Primer.Blue),
            FlowDirection=FlowDirection.LeftToRight};
        Grid.SetRow(viewer,2);panel.Children.Add(viewer);
        var foot=new DockPanel{Margin=new Thickness(0,16,0,0)};
        Grid.SetRow(foot,3);panel.Children.Add(foot);
        var save=ActionButton("SaveSources",Lang.Get("Сохранить исходники"),"Primary");
        save.IsEnabled=!noticeExporting;
        DockPanel.SetDock(save,Dock.Right);foot.Children.Add(save);
        var back=ActionButton("NoticePrevious","←","Secondary");
        var forward=ActionButton("NoticeNext","→","Secondary");
        back.Padding=forward.Padding=new Thickness(0);
        back.Width=forward.Width=42;
        var counter=new TextBlock{MinWidth=94,TextAlignment=TextAlignment.Center,Foreground=BrushOf(Primer.Text),
            FontSize=14,VerticalAlignment=VerticalAlignment.Center,FlowDirection=FlowDirection.LeftToRight};
        var scrub=new Slider{Name="NoticePage",Width=180,Margin=new Thickness(14,0,12,0),
            Minimum=1,Maximum=1,SmallChange=1,LargeChange=5,TickFrequency=1,IsSnapToTickEnabled=true,
            IsMoveToPointEnabled=true,VerticalAlignment=VerticalAlignment.Center};
        foot.Children.Add(back);foot.Children.Add(counter);foot.Children.Add(forward);foot.Children.Add(scrub);
        var status=new TextBlock{Text=NoticeArchive,Foreground=BrushOf(Primer.Muted),FontSize=13,
            VerticalAlignment=VerticalAlignment.Center,TextAlignment=TextAlignment.Right,
            Margin=new Thickness(10,0,14,0),TextTrimming=TextTrimming.CharacterEllipsis};
        foot.Children.Add(status);
        save.Click+=(s,e)=>SaveNotices(save,status);

        AutomationProperties.SetAutomationId(viewer,"NoticeText");
        bool syncing=false;
        void Render(int requested){
            var doc=docs[selected];
            int total=doc?.Count??1;
            int pos=Math.Max(0,Math.Min(total-1,requested));
            positions[selected]=pos;
            syncing=true;
            try{scrub.Maximum=total;scrub.Value=pos+1;}finally{syncing=false;}
            scrub.IsEnabled=total>1;
            back.IsEnabled=pos>0;
            forward.IsEnabled=pos+1<total;
            counter.Text=(pos+1)+" / "+total;
            viewer.Text=doc?.ReadPage(pos)??Lang.Get("Ошибка");
            viewer.CaretIndex=0;
            viewer.ScrollToHome();
        }
        void SelectNotice(int index){
            selected=index;
            filename.Text=NoticeFiles[index];
            AutomationProperties.SetName(viewer,filename.Text);
            AutomationProperties.SetName(scrub,filename.Text);
            for(int j=0;j<tabs.Length;j++)MarkTab(tabs[j],j==index,MenuAccent);
            try{
                if(docs[index]==null)docs[index]=new NoticeDocument(NoticeFiles[index]);
            }catch(Exception ex) when (ex is IOException||ex is InvalidDataException||ex is DecoderFallbackException){
                if(Preview)throw;
            }
            Render(positions[index]);
        }
        for(int i=0;i<tabs.Length;i++){
            int index=i;
            var tab=ActionButton("NoticeTab"+i,NoticeTabs[i],"Nav");
            tab.MinWidth=84;
            tab.Click+=(s,e)=>SelectNotice(index);
            strip.Children.Add(tab);tabs[i]=tab;
        }
        back.Click+=(s,e)=>Render(positions[selected]-1);
        forward.Click+=(s,e)=>Render(positions[selected]+1);
        scrub.ValueChanged+=(s,e)=>{if(!syncing&&selected>=0)Render((int)Math.Round(e.NewValue)-1);};
        shade.PreviewKeyDown+=(s,e)=>{
            if(Keyboard.Modifiers!=ModifierKeys.None)return;
            if(e.Key==Key.PageUp&&back.IsEnabled&&(!viewer.IsKeyboardFocused||viewer.VerticalOffset<1)){
                e.Handled=true;Render(positions[selected]-1);
            }else if(e.Key==Key.PageDown&&forward.IsEnabled&&
                (!viewer.IsKeyboardFocused||viewer.VerticalOffset+viewer.ViewportHeight+1>=viewer.ExtentHeight)){
                e.Handled=true;Render(positions[selected]+1);
            }
        };
        shade.MouseLeftButtonDown+=(s,e)=>{if(e.OriginalSource==shade){e.Handled=true;CloseNotices();}};
        noticesShade=shade;
        stage.Children.Add(shade);
        SelectNotice(0);
        ui.UpdateLayout();
        FocusNav(tabs[0]);
    }

    void CheckNotices(){
        if(!Preview)return;
        var open=B("OpenNotices");
        open.BringIntoView();
        ui.UpdateLayout();
        if(!Available(open))throw new InvalidDataException("OpenNotices unavailable");
        Capture("settings-licenses-entry-0929");
        Press("OpenNotices");
        try{
            ui.UpdateLayout();
            if(noticesShade==null||!noticesShade.IsVisible||
               !(FindControl(noticesShade,"SaveSources") is Button save)||!Available(save)||
               !(FindControl(noticesShade,"NoticeText") is TextBox viewer)||!viewer.IsVisible)
                throw new InvalidDataException("Notices dialog");
            void Click(string id){
                var button=FindControl(noticesShade,id) as Button;
                if(!Available(button))throw new InvalidDataException(id);
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                ui.UpdateLayout();
            }
            for(int i=0;i<NoticeFiles.Length;i++){
                Click("NoticeTab"+i);
                if(string.IsNullOrWhiteSpace(viewer.Text)||viewer.Text.Length>8192||
                   AutomationProperties.GetName(viewer)!=NoticeFiles[i])
                    throw new InvalidDataException(NoticeFiles[i]);
                if(i==1){
                    string first=viewer.Text;
                    Capture("settings-licenses-0929");
                    Click("NoticeNext");
                    if(viewer.Text==first)throw new InvalidDataException("Notice paging");
                    Click("NoticePrevious");
                    if(viewer.Text!=first)throw new InvalidDataException("Notice return");
                }
            }
            // Exercise the same export pipeline without dialogs or writes to disk.
            using(var output=new MemoryStream()){
                CopyNoticeArchive(output);
                output.Position=0;
                using(var archive=new ZipArchive(output,ZipArchiveMode.Read)){
                    if(archive.Entries.Count==0)throw new InvalidDataException(NoticeArchive);
                    long bytes=0;
                    foreach(var entry in archive.Entries){
                        if(entry.Length==0)continue;
                        using(var source=entry.Open())source.CopyTo(Stream.Null);
                        bytes+=entry.Length;
                    }
                    if(bytes==0)throw new InvalidDataException(NoticeArchive);
                }
            }
        }finally{CloseNotices();ui.UpdateLayout();}
    }
}
}

