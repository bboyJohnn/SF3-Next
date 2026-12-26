using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Next {
internal sealed partial class Shell {
    // The wire, drafts, selection and character limits all operate on the original UTF-16.
    // Only the rendered message and the picker substitute locally embedded Noto artwork.
    static readonly string[] Reactions={
        "😀","😅","😂","🤣","😉","😎","😍","😮","😢","😡","🤔","🙃",
        "👍","👎","👏","💪","👊","✌","🔥","⚡","🏆","🎮","❤","⭐"
    };
    static readonly string[] ReactionLabels={
        Lang.Get("Улыбка"),Lang.Get("Улыбка с каплей пота"),Lang.Get("Слёзы радости"),Lang.Get("Хохот"),Lang.Get("Подмигивание"),Lang.Get("Круто"),
        Lang.Get("Восторг"),Lang.Get("Удивление"),Lang.Get("Грусть"),Lang.Get("Злость"),Lang.Get("Раздумье"),Lang.Get("Вверх ногами"),
        Lang.Get("Нравится"),Lang.Get("Не нравится"),Lang.Get("Аплодисменты"),Lang.Get("Сила"),Lang.Get("Кулак"),Lang.Get("Победа"),
        Lang.Get("Огонь"),Lang.Get("Молния"),Lang.Get("Кубок"),Lang.Get("Геймпад"),Lang.Get("Сердце"),Lang.Get("Звезда")
    };
    static readonly Dictionary<int,BitmapImage> NotoImages=LoadNoto();
    static Dictionary<int,BitmapImage> LoadNoto(){
        var images=new Dictionary<int,BitmapImage>();
        foreach(var symbol in Reactions){
            int code=char.ConvertToUtf32(symbol,0);
            using(var data=typeof(Shell).Assembly.GetManifestResourceStream("arcade.noto."+code.ToString("X")+".png")){
                if(data==null)continue;
                var image=new BitmapImage();
                image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;
                image.StreamSource=data;image.EndInit();image.Freeze();
                images.Add(code,image);
            }
        }
        return images;
    }
    static Image ReactionImage(BitmapImage bitmap,double size,string name){
        var view=new Image{Source=bitmap,Width=size,Height=size,Stretch=Stretch.Uniform};
        RenderOptions.SetBitmapScalingMode(view,BitmapScalingMode.HighQuality);
        AutomationProperties.SetName(view,name);
        return view;
    }
    static void SetSmileIcon(Button button,string title){
        if(NotoImages.TryGetValue(0x1F600,out var icon))
            button.Content=ReactionImage(icon,22,title);
        AutomationProperties.SetName(button,title);
    }
    void FillReactions(UniformGrid panel,TextBox input,bool compact){
        DraftReactions.Attach(input);
        for(int i=0;i<Reactions.Length;i++){
            string symbol=Reactions[i],label=ReactionLabels[i];
            var button=new Button{Width=compact?38:44,Height=compact?31:39,Padding=new Thickness(1),
                ToolTip=label+"  "+symbol,Content=symbol,FontFamily=new FontFamily("Segoe UI Emoji"),FontSize=21};
            if(NotoImages.TryGetValue(char.ConvertToUtf32(symbol,0),out var art))
                button.Content=ReactionImage(art,compact?23:27,label);
            AutomationProperties.SetName(button,Lang.Get("Вставить смайлик «")+label+"»");
            button.Click+=(s,e)=>{
                if(input.IsReadOnly)return;
                int at=input.SelectionStart;
                if(input.Text.Length-input.SelectionLength+symbol.Length>input.MaxLength){
                    Info(Lang.Get("В сообщении нет места для смайлика."));return;
                }
                input.SelectedText=symbol;input.CaretIndex=at+symbol.Length;
                CloseEmotes();input.Focus();
            };
            panel.Children.Add(button);
        }
    }
    static int CodeAt(string value,int index)=>char.IsSurrogatePair(value,index)
        ?char.ConvertToUtf32(value,index):value[index];

    static BitmapImage ReactionAt(string message,int start,out int after){
        int code=CodeAt(message,start);
        after=start+(code>0xffff?2:1);
        if(!NotoImages.TryGetValue(code,out var image))return null;
        if(after<message.Length&&message[after]=='\uFE0F')after++;
        // Leave text variants, skin tones and joined sequences intact for system fallback.
        int next=after<message.Length?CodeAt(message,after):0;
        if(next==0xFE0E||next==0x200D||(next>=0x1F3FB&&next<=0x1F3FF)||
           (start>0&&message[start-1]=='\u200D'))return null;
        return image;
    }

    // Keep the native TextBox caret, IME, clipboard, selection and scrolling.
    // Paint only the occupied glyph cells, using the same artwork as the feed.
    sealed class DraftReactions : FrameworkElement {
        readonly TextBox input;
        public int VisibleCount{get;private set;}
        DraftReactions(TextBox box){
            input=box; IsHitTestVisible=false; Focusable=false;
            RenderOptions.SetBitmapScalingMode(this,BitmapScalingMode.HighQuality);
        }
        public static void Attach(TextBox box){
            void Install(){
                if(!(box.Template?.FindName("DraftLayer",box) is Grid host)||host.Children.Count>0)return;
                var layer=new DraftReactions(box);
                host.Children.Add(layer);
                // TextBoxView publishes the new character rectangles after arrange.
                bool dirty=true;
                void Refresh(){dirty=true;layer.InvalidateVisual();}
                box.TextChanged+=(s,e)=>Refresh();
                box.SelectionChanged+=(s,e)=>Refresh();
                box.IsVisibleChanged+=(s,e)=>Refresh();
                box.AddHandler(ScrollViewer.ScrollChangedEvent,new ScrollChangedEventHandler((s,e)=>Refresh()));
                layer.LayoutUpdated+=(s,e)=>{
                    if(!dirty||!box.IsVisible)return;
                    dirty=false;layer.InvalidateVisual();
                };
            }
            // Collapsed tabs can be loaded before their control template is built.
            box.Loaded+=(s,e)=>Install();
            box.IsVisibleChanged+=(s,e)=>{if(box.IsVisible){box.ApplyTemplate();Install();}};
            box.ApplyTemplate();
            Install();
        }
        protected override void OnRender(DrawingContext dc){
            VisibleCount=0;
            string text=input.Text;
            if(text.Length==0||!input.IsVisible)return;
            var origin=input.TranslatePoint(new Point(),this);
            var pad=input.Padding;
            double width=ActualWidth-pad.Left-pad.Right;
            if(width<=0)return;
            dc.PushClip(new RectangleGeometry(new Rect(pad.Left,0,width,ActualHeight)));
            for(int i=0;i<text.Length;){
                int first=i;
                var image=ReactionAt(text,first,out i);
                if(image==null)continue;
                var a=input.GetRectFromCharacterIndex(first,false);
                var b=input.GetRectFromCharacterIndex(i-1,true);
                if(a.IsEmpty||b.IsEmpty)continue;
                double x=Math.Min(a.X,b.X)+origin.X,w=Math.Abs(b.X-a.X);
                if(w<5||x+w<pad.Left||x>pad.Left+width)continue;
                bool selected=input.SelectionLength>0&&first<input.SelectionStart+input.SelectionLength&&i>input.SelectionStart;
                var bounds=new Rect(x,a.Y+origin.Y,w,a.Height);
                dc.DrawRectangle(selected?input.SelectionBrush:input.Background,null,bounds);
                double size=Math.Min(w,a.Height);
                dc.DrawImage(image,new Rect(x+(w-size)*.5,bounds.Y+(bounds.Height-size)*.5,size,size));
                VisibleCount++;
            }
            dc.Pop();
        }
    }

    static void AppendMessage(TextBlock line,string message,string prefix=""){
        message=message??"";
        line.FontFamily=new FontFamily("Segoe UI, Segoe UI Emoji");
        line.TextWrapping=TextWrapping.Wrap;
        AutomationProperties.SetName(line,prefix+message);
        int plain=0;
        for(int i=0;i<message.Length;){
            int start=i;
            var image=ReactionAt(message,start,out i);
            if(image==null)continue;
            if(start>plain)line.Inlines.Add(new Run(message.Substring(plain,start-plain)));
            var view=ReactionImage(image,Math.Round(line.FontSize*1.4),message.Substring(start,i-start));
            line.Inlines.Add(new InlineUIContainer(view){BaselineAlignment=BaselineAlignment.Center});
            plain=i;
        }
        if(plain<message.Length)line.Inlines.Add(new Run(message.Substring(plain)));
    }

    void CheckNoto(){
        foreach(var key in new[]{"Emotes","RoomEmotes"}){
            var buttons=Q<UniformGrid>(key).Children.OfType<Button>().ToArray();
            if(!(B(key=="Emotes"?"Smile":"RoomSmile").Content is Image)||buttons.Length!=24||
                buttons.Any(b=>!(b.Content is Image image)||image.Source==null||
                string.IsNullOrEmpty(AutomationProperties.GetName(b))))throw new InvalidDataException("Noto picker "+key);
        }
        var all=new TextBlock{FontSize=14};
        AppendMessage(all,string.Join(" ",Reactions));
        all.Measure(new Size(140,double.PositiveInfinity));
        if(all.Inlines.OfType<InlineUIContainer>().Count()!=24||all.DesiredSize.Height<=20)
            throw new InvalidDataException("Noto wrapping");
        const string text="Привет ❤\uFE0F👊! 👍🏽 ❤\uFE0E ❤️‍🔥 🚀";
        var bubble=SocialBubble(new DirectLine{text=text});
        var line=(TextBlock)((StackPanel)bubble.Child).Children[0];
        if(line.Inlines.OfType<InlineUIContainer>().Count()!=2||
           AutomationProperties.GetName(line)!=text||
           string.Concat(line.Inlines.OfType<Run>().Select(r=>r.Text))!="Привет ! 👍🏽 ❤\uFE0E ❤️‍🔥 🚀")
            throw new InvalidDataException("Noto message fallback");
    }
}
}
