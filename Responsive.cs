using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Next {
internal sealed partial class Shell {
    // All fixtures are local to --preview. Never enumerate or play the user's recordings here.
    bool previewClips;
    static ReplayInfo[] PreviewReplays(bool includeTest){
        if(!includeTest)return Array.Empty<ReplayInfo>();
        var when=new DateTime(2026,12,19,19,35,0);
        return Enumerable.Range(0,32).Select(i=>{
            var left=i==1?Lang.Get("Игрок_с_длинным_именем"):Lang.Get("Игрок_")+(i%8+1);
            var right=i==1?Lang.Get("Второй_длинный_никнейм"):"Player_"+((i+5)%8+1);
            return new ReplayInfo{FilePath="preview-"+i,Test=true,When=when.AddMinutes(-4*i),
                P1=left,P2=right,Winner=i%3==0?left:right,Round=1+i%3,Frames=60*(62+13*i%101)};
        }).ToArray();
    }
    void CheckReplayPage(){
        Press("Replays");ui.UpdateLayout();
        if(BoardRows.Items.Count!=0||!Q<FrameworkElement>("EmptyBoard").IsVisible)
            throw new InvalidDataException("Replay empty state");
        previewClips=true;LoadReplays();
        BoardRows.SelectedIndex=1;ui.UpdateLayout();
        if(BoardRows.Items.Count!=32||T("ReplayWinner").Text!=recordings[1].P2)
            throw new InvalidDataException("Replay selection");
        ShowReplayStatus("Test",false);
        BoardRows.SelectedIndex=2;
        if(T("ReplayStatus").ToolTip!=null||T("ReplayStatus").Text!="")
            throw new InvalidDataException("Previous replay message");
        Press("RescanReplays");
        if(BoardRows.SelectedIndex!=2)throw new InvalidDataException("Replay rescan");
        CheckPageSizes("Board","replays");
        BoardRows.SelectedIndex=31;BoardRows.ScrollIntoView(BoardRows.SelectedItem);
        ui.UpdateLayout();CheckColumns();
        ShowReplayStatus("Test",false);previewClips=false;LoadReplays();
        ui.UpdateLayout();
        if(T("ReplayStatus").Text!=""||Q<Grid>("ReplayDetail").IsVisible||!Q<FrameworkElement>("EmptyBoard").IsVisible)
            throw new InvalidDataException("Replay filter");
    }

    static FrameworkElement FindControl(DependencyObject parent,string id){
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++){
            var child=VisualTreeHelper.GetChild(parent,i);
            if(child is FrameworkElement element&&AutomationProperties.GetAutomationId(element)==id)return element;
            var nested=FindControl(child,id);
            if(nested!=null)return nested;
        }
        return null;
    }
    static void CheckScroll(ScrollViewer view){
        if(!view.IsVisible||view.ActualHeight<400||view.ScrollableWidth>1)
            throw new InvalidDataException("Scroll area "+AutomationProperties.GetAutomationId(view));
        if(view.ScrollableHeight<=1)return;
        view.ScrollToEnd();view.UpdateLayout();
        if(Math.Abs(view.VerticalOffset-view.ScrollableHeight)>1)throw new InvalidDataException("Cannot reach bottom");
        view.ScrollToTop();view.UpdateLayout();
    }
    void CheckColumns(){
        var header=Q<Grid>("ColumnNames");
        var item=(Grid)BoardRows.SelectedItem;
        if(item==null||!item.IsVisible||item.ActualWidth<760||item.ActualWidth<BoardRows.ActualWidth-35)
            throw new InvalidDataException("Row unavailable "+page+" "+item?.ActualWidth+"/"+BoardRows.ActualWidth);
        double x=header.TranslatePoint(new Point(),ui).X, y=item.TranslatePoint(new Point(),ui).X;
        for(int i=0;i<header.ColumnDefinitions.Count;i++){
            x+=header.ColumnDefinitions[i].ActualWidth;
            y+=item.ColumnDefinitions[i].ActualWidth;
            if(Math.Abs(x-y)>2)throw new InvalidDataException("Header "+page+" "+i+" "+x+" / "+y);
        }
    }
    void CheckSections(Grid panel,bool training){
        string prefix=training?"Training_":"Emulator_";
        FrameworkElement Find(string id)=>FindControl(panel,prefix+id)??throw new InvalidDataException(prefix+id);
        void Tab(int i){
            var tab=(Button)Find("tab"+i);
            tab.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));ui.UpdateLayout();
        }
        string[] groups={"video","audio","keys","emulation","interface","client"};
        if(!training)groups=groups.Concat(new[]{"hud","accept","appearance"}).ToArray();
        for(int i=0;i<groups.Length;i++){
            Tab(i);
            if(Q<Border>("SessionView").IsVisible||
               page!=(training?"Training":"Settings")||!panel.IsVisible)
                throw new InvalidDataException("Unexpected screen for "+prefix+i);
            if(training){
                for(int j=0;j<groups.Length;j++)CheckTab((Button)Find("tab"+j),j==i);
            }else{
                CheckTab((Button)Find("tabFBNeo"),i<5,Primer.MenuActive);
                for(int j=5;j<groups.Length;j++)CheckTab((Button)Find("tab"+j),j==i,Primer.MenuActive);
                for(int j=0;j<5;j++){
                    var sub=(Button)Find("tab"+j);
                    if(i<5)CheckTab(sub,j==i);
                    else if(sub.IsVisible)throw new InvalidDataException("Leaking FBNeo tab");
                }
            }
            if(training){
                foreach(var field in new[]{"fighter1","fighter2","super1","super2","stage"}){
                    var choice=(ComboBox)Find(field);
                    if(!choice.IsVisible||choice.ActualWidth<90||choice.SelectedIndex<0)throw new InvalidDataException("Training pick "+field);
                }
                var viewport=(ScrollViewer)Find("viewport");
                if(!Find("page"+i).IsVisible||Find("page"+i).ActualWidth<790||!Find("shortcuts").IsVisible||
                   viewport.ActualWidth<panel.ActualWidth-70||!B("StartTraining").IsVisible)
                    throw new InvalidDataException("Training controls "+i);
                CheckScroll(viewport);
            }else{
                var main=(ScrollViewer)Find("content_"+groups[i]);
                var help=(ScrollViewer)Find("guide_"+groups[i]);
                if(main.ActualWidth<800||help.ActualWidth<315||main.ActualWidth+help.ActualWidth<panel.ActualWidth-10||
                   Math.Abs(main.ActualHeight-help.ActualHeight)>2||Find("launch").IsVisible!=(i<5)||
                   Find("save").IsVisible!=(i<5)||Find("hud_save").IsVisible!=(i==6))
                    throw new InvalidDataException("Settings columns "+i);
                CheckScroll(main);CheckScroll(help);
                if(i==8&&(!WallpaperList.IsVisible||!D("RosterWidth").IsVisible||!Q<ComboBox>("RosterSide").IsVisible||
                   !Q<ComboBox>("RosterIndicator").IsVisible||Q<Border>("RosterPreview").ActualWidth<205||
                   !B("AppearanceDone").IsVisible||TrackList.IsVisible||languageChoice.IsVisible))
                    throw new InvalidDataException("Appearance layout");
                if(i==7&&(!Find("autoAccept").IsVisible||Find("autoAccept").ActualWidth<500))
                    throw new InvalidDataException("Match acceptance");
                if(i==5&&(!B("Mute").IsVisible||D("Volume").ActualWidth<350||!Q<ComboBox>("TrackChoice").IsVisible))
                    throw new InvalidDataException("Audio settings");
                if(i==6&&(!D("Delay").IsVisible||D("Delay").ActualWidth<500||
                   D("Delay").TranslatePoint(new Point(D("Delay").ActualWidth,0),panel).X>T("FrameCount").TranslatePoint(new Point(),panel).X))
                    throw new InvalidDataException("Launcher sliders");
            }
        }
        Tab(training?0:5);
    }

    void CheckPageSizes(string name,string label){
        if(!Preview)throw new InvalidOperationException();
        var panel=Q<Grid>(name);
        var root=Q<Grid>("CanvasRoot");
        var initial=new Size(Width,Height);
        foreach(var size in new[]{new Size(1120,680),new Size(1280,780),new Size(1366,768),new Size(1440,880),new Size(1920,1040),initial}){
            Width=size.Width;Height=size.Height;UpdateLayout();ui.UpdateLayout();
            var pos=panel.TranslatePoint(new Point(),root);
            double content=root.RowDefinitions[1].ActualHeight;
            string line=label+" "+size+" window="+ui.RenderSize+" root="+root.RenderSize+" panel="+panel.RenderSize;
            File.AppendAllText(Path.Combine(PreviewDir,"layout.txt"),line+Environment.NewLine);
            if(!panel.IsVisible||Math.Abs(ui.ActualWidth-size.Width)>2||Math.Abs(ui.ActualHeight-size.Height)>2||
               Math.Abs(pos.X-12)>1||Math.Abs(pos.Y-root.RowDefinitions[0].ActualHeight-12)>1||
               Math.Abs(panel.ActualWidth-root.ActualWidth+24)>1||Math.Abs(panel.ActualHeight-content+24)>1||
               panel.ActualWidth<1295||panel.ActualHeight<722||Math.Abs(root.ActualWidth/root.ActualHeight-size.Width/size.Height)>.005)
                throw new InvalidDataException(line);
            if(name=="Board")CheckColumns();
            else CheckSections(panel,name=="TrainingPage");
            if(size.Width==1440)Capture(label+"-default-0919");
            if(size.Width==1920||size.Width==1280)Capture(label+(size.Width==1920?"-wide":"-normal")+"-0919");
        }
    }
}
}
