using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Next {
// GitHub Dark, variant 04 from Tab-Review. Preserve the rank and game status colors.
internal static class Primer {
    public const string Canvas="#0D1117";
    public const string Surface="#161B22";
    public const string Panel="#1B2028";
    public const string Control="#21262D";
    public const string Raised="#2A313B";
    public const string Border="#3D4652";
    public const string Subtle="#596474";
    public const string Text="#E6EDF3";
    public const string Muted="#B2BDCD";
    public const string Blue="#79C0FF";
    public const string Heading="#F0F6FC";
    public const string Line="#F78166";
    // Keep the navigation accent independent of the client logo.
    public const string MenuActive="#EAC54F";
    public const string Loss="#FF9D8F";
}
internal sealed partial class Shell {
    static readonly Brush MenuAccent=BrushOf(Primer.MenuActive),TabAccent=BrushOf(Primer.Line),
        TabLabel=BrushOf(Primer.Text),TabIcon=BrushOf(Primer.Blue);

    // Background stays transparent. A separate focus rim never replaces the selected underline.
    static void MarkTab(Button tab,bool active,Brush accent){
        tab.Background=Brushes.Transparent;
        tab.BorderBrush=active?accent:Brushes.Transparent;
        tab.Foreground=active?accent:TabLabel;
    }

    // Use this assembly explicitly. Check-Chat.ps1 also loads the shell from
    // a separate host, whose entry assembly has no application resources.
    static FontFamily ArcadeFont(string family) {
        return new FontFamily(new Uri("pack://application:,,,/"),
            "./SF3-Next;component/arcade/fonts/#"+family);
    }
    static readonly Lazy<FontFamily> rankFace = new Lazy<FontFamily>(()=>ArcadeFont("Bangers"));
    static FontFamily ArcadeRankFont() => rankFace.Value;

    static TextBlock ArcadeTitle(string text,double size){
        var title=ProfileText(text,size,Primer.Heading,false);
        title.SetResourceReference(TextBlock.FontFamilyProperty,"HeadingType");
        return title;
    }
    void ApplyArcade(){
        var grid=Q<System.Windows.Controls.Grid>("CanvasRoot");
        grid.Resources["ArcadeType"]=ArcadeRankFont();
        grid.Resources["HeadingType"]=ArcadeFont("Dela Gothic One");
        // Original two-tone lettering shared with Build-Icon.ps1.
        Brush Lettering(string start,string end)=>new LinearGradientBrush(
            (Color)ColorConverter.ConvertFromString(start),(Color)ColorConverter.ConvertFromString(end),90);
        var layers=new DrawingGroup();
        using(var dc=layers.Open()){
            dc.PushTransform(new MatrixTransform(0.315,0,-0.057,0.315,0,0));
            dc.DrawGeometry(Lettering("#FF9451","#FF2F24"),null,Geometry.Parse(
                "M 49,65 H 91 V 87 H 52 V 104 H 79 L 91,116 V 149 L 72,168 H 26 V 145 H 65 V 127 H 39 L 26,114 V 87 Z "+
                "M 100,65 H 158 V 87 H 126 V 106 H 151 V 128 H 126 V 168 H 100 Z"));
            dc.DrawGeometry(Lettering("#FF5934","#DD142B"),null,Geometry.Parse(
                "M 166,65 H 216 L 229,78 V 105 L 218,116 L 229,127 V 154 L 215,168 H 163 V 146 H 204 V 126 H 177 V 106 H 204 V 87 H 166 Z"));
            dc.PushTransform(new MatrixTransform(1.84,0,0,1.95,209,-261));
            dc.DrawGeometry(Lettering("#FF8251","#FF3525"),null,Geometry.Parse(
                "M 30,181 H 41 L 56,203 V 181 H 66 V 220 H 55 L 40,198 V 220 H 30 Z "+
                "M 73,181 H 104 V 190 H 84 V 196 H 101 V 204 H 84 V 211 H 104 V 220 H 73 Z "+
                "M 108,181 H 121 L 129,193 L 137,181 H 149 L 135,200 L 149,220 H 136 L 128,208 L 120,220 H 107 L 122,200 Z "+
                "M 151,181 H 186 V 191 H 174 V 220 H 163 V 191 H 151 Z"));
            dc.Pop();
            dc.Pop();
        }
        var image=new DrawingImage(layers);image.Freeze();
        Q<Image>("BrandMark").Source=image;
        Icon=ClientTheme.Emblem;
    }
    static void CheckTab(Button tab,bool active,string accent=Primer.Line){
        var border=tab.Template.FindName("Shell",tab) as Border;
        bool ColorIs(Brush brush,string hex)=>brush is SolidColorBrush paint&&
            paint.Color==(Color)ColorConverter.ConvertFromString(hex);
        if(!tab.IsVisible||border==null||!ColorIs(border.Background,"Transparent")||
           !ColorIs(tab.Foreground,active?accent:Primer.Text)||
           !ColorIs(border.BorderBrush,active?accent:"Transparent")||
           border.BorderThickness!=new Thickness(0,0,0,3))
            throw new InvalidDataException("Tab selection: "+tab.Name+" "+tab.Content);
    }

    void CheckRosterPanel(bool room){
        var main=Q<Grid>("Lounge");
        var panel=Q<Border>("RosterPanel");
        var center=Q<Grid>("CenterPanel");
        var divider=Q<GridSplitter>("RosterDivider");
        var side=Q<ComboBox>("RosterSide");
        var width=D("RosterWidth");
        void AssertAt(int index,int pixels){
            ui.UpdateLayout();
            int col=index==0?0:2;
            if(side.SelectedIndex!=index||Grid.GetColumn(panel)!=col||Grid.GetColumn(center)!=2-col||
                Grid.GetColumn(divider)!=1||!divider.IsVisible||Math.Abs(panel.ActualWidth-pixels)>1||
                center.ActualWidth<CenterMin-25||Math.Abs(width.Value-pixels)>1||
                !Q<Button>("FreeOnly").IsVisible||Grid.GetColumnSpan(Q<Grid>("SpaceShade"))!=3)
                throw new InvalidDataException("Roster side or width: "+index+" / "+pixels+" / "+panel.ActualWidth+" / "+center.ActualWidth);
            double split=divider.TranslatePoint(new Point(),main).X;
            double left=panel.TranslatePoint(new Point(),main).X;
            if(col==0?left+panel.ActualWidth>split+1:left<split+divider.ActualWidth-1)
                throw new InvalidDataException("Roster overlap");
        }
        AssertAt(1,RosterDefault);
        side.SelectedIndex=0;
        width.Value=RosterMin;
        AssertAt(0,RosterMin);
        side.SelectedIndex=1;
        AssertAt(1,RosterMin);
        width.Value=RosterMax;
        AssertAt(1,RosterLimit());
        if(room){
            var group=Q<StackPanel>("RoomActions");
            var discover=Q<StackPanel>("DiscoverActions");
            var invite=Q<StackPanel>("PrivateInvite");
            var bar=Q<Border>("SpaceBar");
            var saved=new[]{bar.Visibility,group.Visibility,discover.Visibility,invite.Visibility};
            string code=T("InviteValue").Text;
            bar.Visibility=group.Visibility=invite.Visibility=Visibility.Visible;
            discover.Visibility=Visibility.Collapsed;
            T("InviteValue").Text="ABCD1234";
            ui.UpdateLayout();
            var value=T("InviteValue");
            if(!value.IsVisible||value.ActualWidth<78||group.ActualWidth>center.ActualWidth-140||
                B("LeaveSpace").TranslatePoint(new Point(B("LeaveSpace").ActualWidth,0),center).X>center.ActualWidth)
                throw new InvalidDataException("No room for invitation code");
            Capture("room-code-right-0925");
            T("InviteValue").Text=code;
            bar.Visibility=saved[0];group.Visibility=saved[1];discover.Visibility=saved[2];invite.Visibility=saved[3];
        }else Capture("home-right-0925");
        main.ColumnDefinitions[2].Width=new GridLength(322);
        CommitDivider();
        AssertAt(1,322);
        side.SelectedIndex=0;
        AssertAt(0,322);
        main.ColumnDefinitions[0].Width=new GridLength(RosterDefault);
        CommitDivider();
        AssertAt(0,RosterDefault);
        if(!room)Capture("home-left-0925");
        side.SelectedIndex=1;
        AssertAt(1,RosterDefault);
    }

    void CheckFriendsPreview(){
        var savedHall=hall;
        bool savedConnection=connected;
        try{
            hall=new LobbyState{contacts=new[]{
                new ContactRow{id="a",name="Rival",relation="incoming",alias="Rival",avatar=1},
                new ContactRow{id="b",name="Parry",relation="friend",alias="Parry",avatar=3,unread=2,latest=8,hasChat=true},
                new ContactRow{id="c",name="Makoto",relation="friend",avatar=5,unread=3,latest=7,hasChat=true},
                new ContactRow{id="d",name="Arcade",relation="outgoing",avatar=7}
            }};
            connected=true;
            UpdateFriendBadge();
            Press("Friends");ui.UpdateLayout();
            var friends=Q<Grid>("FriendsPage");
            var unread=Q<Border>("UnreadAlert");
            var requests=Q<Border>("FriendAlert");
            if(!friends.IsVisible||social==null||!friends.Children.Contains(social.Shade)||social.Id!="")
                throw new InvalidDataException("Friends should open without selecting a conversation");
            if(!unread.IsVisible||!requests.IsVisible||T("UnreadCount").Text!="5"||T("FriendCount").Text!="1")
                throw new InvalidDataException("Friends unread messages or incoming requests");
            Capture("friends-0934");
            hall.contacts=Array.Empty<ContactRow>();
            UpdateFriendBadge();RefreshSocial();ui.UpdateLayout();
            if(unread.Visibility!=Visibility.Collapsed||requests.Visibility!=Visibility.Collapsed||
                T("UnreadCount").Text!="0"||T("FriendCount").Text!="0")
                throw new InvalidDataException("Friends badges should disappear at zero");
        }finally{
            hall=savedHall;connected=savedConnection;
            UpdateFriendBadge();RefreshSocial();ui.UpdateLayout();
        }
    }

    void CheckNavigation(){
        var top=Q<Border>("Top");
        if(top.BorderThickness.Bottom!=1||top.BorderBrush.ToString()!=BrushOf(Primer.Border).ToString())
            throw new InvalidDataException("Menu divider");
        foreach(string selected in NavTabs){
            if(selected=="Friends")CheckFriendsPreview();
            else{Press(selected);ui.UpdateLayout();}
            if(selected=="Tournaments"){
                if(!Q<Border>("TournamentsPage").IsVisible)throw new InvalidDataException("Tournaments");
                Capture("tournaments-0924");
            }
            if(selected=="Hall"||selected=="MainChat"){
                CheckRosterPanel(selected=="Hall");
            }
            foreach(string item in NavTabs){
                var tab=B(item);bool current=item==selected;
                CheckTab(tab,current,Primer.MenuActive);
                var icon=Q<System.Windows.Shapes.Path>(item+"Icon");
                if(tab.ActualHeight!=50||icon.Fill.ToString()!=(current?MenuAccent:TabIcon).ToString())
                    throw new InvalidDataException("Tab geometry or icon: "+item);
            }
        }
        Press("MainChat");
    }
    void CheckArcade(){
        if(!ReferenceEquals(Icon,ClientTheme.Emblem)||ReferenceEquals(Icon,neutralPortrait)||
            ui.FindName("BrandIcon")!=null||ClientTheme.Emblem.PixelWidth<64)
            throw new InvalidDataException("Client icon");
        if(!(Q<Image>("BrandMark").Source is DrawingImage logo)||logo.Width<80||logo.Height<20)
            throw new InvalidDataException("Missing wordmark");
        foreach(var family in new[]{ArcadeRankFont(),T("NewsTitle").FontFamily}){
            if(!new Typeface(family,FontStyles.Normal,FontWeights.Normal,FontStretches.Normal)
                    .TryGetGlyphTypeface(out var face) ||
               !face.FontUri.OriginalString.Contains("arcade/fonts/") ||
               !face.CharacterToGlyphMap.ContainsKey('S') ||
               (family!=ArcadeRankFont()&&!face.CharacterToGlyphMap.ContainsKey('Я')))
                throw new IOException("Missing Arcade typeface: "+family+" "+face?.FontUri);
        }
        foreach(string key in NavTabs){
            var p=Q<System.Windows.Shapes.Path>(key+"Icon");
            if(p.Data==null||p.Data.Bounds.IsEmpty)throw new IOException("Missing menu icon: "+key);
        }
        var end=B("Settings").TranslatePoint(new Point(B("Settings").ActualWidth,0),ui);
        if(end.X>B("Profile").TranslatePoint(new Point(0,0),ui).X)throw new IOException("Overlapping navigation");
    }
}
}
