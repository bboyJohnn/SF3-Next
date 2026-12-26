using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Next {
internal static class ClientTheme {
    // All windows use the same icon as the executable.
    internal static readonly BitmapSource Emblem=LoadEmblem();
    static BitmapSource LoadEmblem(){
        using(var stream=typeof(ClientTheme).Assembly.GetManifestResourceStream("SF3-Next.ico")){
            var decoder=new IconBitmapDecoder(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
            var frame=decoder.Frames.OrderByDescending(x=>x.PixelWidth).First();
            frame.Freeze();
            return frame;
        }
    }

    // Vector artwork is built once on first use, then shared by the wall and its swatch.
    // No animation timer, image file or per-frame drawing while a game runs.
    static readonly Lazy<DrawingImage>[] walls={
        new Lazy<DrawingImage>(()=>Compose(Gradient)),
        new Lazy<DrawingImage>(()=>Compose(Wave))
    };
    internal static DrawingImage Wallpaper(int index)=>walls[index].Value;
    static readonly Rect Area=new Rect(0,0,1600,900);
    static DrawingImage Compose(Action<DrawingContext> paint){
        var group=new DrawingGroup();
        using(var dc=group.Open()){
            dc.PushClip(new RectangleGeometry(Area));
            dc.DrawRectangle(Fade("#0A1019","#152030",64),null,Area);
            paint(dc);
            dc.DrawRectangle(Fade("#28030B16","#88070E18",90),null,Area);
            dc.Pop();
        }
        var image=new DrawingImage(group);image.Freeze();
        return image;
    }
    static Color Ink(string hex)=>(Color)ColorConverter.ConvertFromString(hex);
    static Brush Fade(string from,string to,double angle)=>new LinearGradientBrush(Ink(from),Ink(to),angle);
    static void Glow(DrawingContext dc,double x,double y,double w,double h,string color){
        var c=Ink(color);
        dc.DrawEllipse(new RadialGradientBrush(c,Color.FromArgb(0,c.R,c.G,c.B)),null,new Point(x,y),w,h);
    }
    static void Gradient(DrawingContext dc){
        // No symbols or texture in the default chat background.
        var color=new LinearGradientBrush{StartPoint=new Point(.04,.04),EndPoint=new Point(.96,.95)};
        color.GradientStops.Add(new GradientStop(Ink("#142030"),0));
        color.GradientStops.Add(new GradientStop(Ink("#243348"),.42));
        color.GradientStops.Add(new GradientStop(Ink("#1C2436"),.75));
        color.GradientStops.Add(new GradientStop(Ink("#131821"),1));
        dc.DrawRectangle(color,null,Area);
    }
    static void Wave(DrawingContext dc){
        Glow(dc,1238,568,796,417,"#83234868");
        Glow(dc,440,360,660,402,"#511B5170");
        var ribbon=Geometry.Parse("M-160,545 C340,-82 602,1024 1092,492 S1608,220 1792,368");
        var trace=new Pen(Fade("#225EB4FA","#9384D3FF",0),1.25);
        var accent=new Pen(Fade("#00FCC354","#D1EDBD48",0),1.6);
        for(int i=0;i<37;i++){
            dc.PushTransform(new TranslateTransform(0,i*6-56));
            dc.PushTransform(new RotateTransform(i*.46-8,934,514));
            dc.DrawGeometry(null,i==5||i==8?accent:trace,ribbon);
            dc.Pop();dc.Pop();
        }
    }
}
}
