using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Next {
// One local layer per spectator view. The image underneath is also the OBS
// source and must never be modified. The host stacks this over a Uniform
// Image with the same bounds, including any letterbox margins.
internal sealed class SpectatorOverlay : FrameworkElement {
    ReplayBridge source;
    int snapshot;
    bool inputs,hitboxes;
    internal int VisibleInputRows {get; private set;}
    internal int VisibleBoxes {get; private set;}

    internal SpectatorOverlay(){
        IsHitTestVisible=false;
        ClipToBounds=true;
    }
    internal void Update(ReplayBridge player,bool inputs,bool hitboxes){
        if(!inputs&&!hitboxes||player==null||player.Seeking||player.Frame<0){
            player=null;
            inputs=hitboxes=false;
        }
        int next=player?.Snapshot??0;
        if(source==player&&snapshot==next&&this.inputs==inputs&&this.hitboxes==hitboxes)return;
        source=player;snapshot=next;this.inputs=inputs;this.hitboxes=hitboxes;
        InvalidateVisual();
    }

    static Brush Ink(int rgb,byte alpha=255){
        var brush=new SolidColorBrush(Color.FromArgb(alpha,(byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb));
        brush.Freeze();
        return brush;
    }
    static Pen Line(Brush brush,double thickness){
        var pen=new Pen(brush,thickness);
        pen.Freeze();
        return pen;
    }
    // Same six colours and draw order as the training/replay canvas.
    static readonly int[] Colors={0xc96dff,0x63ff89,0x5ba3ff,0x49e8ff,0xff484f,0xffea65};
    static readonly Pen[] Outlines=Array.ConvertAll(Colors,c=>Line(Ink(c),1));
    static readonly Pen Shadow=Line(Ink(0x040913,140),1.8);
    static readonly Brush Back=Ink(0x07111e,191),Held=Ink(0x03101d,235);
    static readonly Brush[] Sides={Ink(0x68eaff),Ink(0xffcb69)};
    static readonly int[] Directions={4,8,16,32,20,36,24,40};
    static readonly DrawingImage[] Keys=BuildKeys();
    static DrawingImage[] BuildKeys(){
        var keys=new DrawingImage[16];
        int[] angles={0,180,-90,90,-45,45,-135,135};
        string[] labels={"LP","MP","HP","LK","MK","HK","C","S"};
        Brush[] strength={Ink(0x55e6ff),Ink(0xffed55),Ink(0xff686d)};
        var type=new Typeface(new FontFamily("Segoe UI"),FontStyles.Normal,FontWeights.Bold,FontStretches.Normal);
        for(int i=0;i<keys.Length;i++){
            int width=i<8||i>=14?12:17;
            var drawing=new DrawingGroup();
            using(var dc=drawing.Open()){
                dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,width,12));
                if(i<8){
                    dc.PushTransform(new RotateTransform(angles[i],6,6));
                    dc.DrawGeometry(Brushes.White,null,Geometry.Parse("M6 1 L11 6 L7.5 6 L7.5 11 L4.5 11 L4.5 6 L1 6 Z"));
                    dc.Pop();
                }else{
                    Brush ink=i<14?strength[(i-8)%3]:Brushes.White;
                    var text=new FormattedText(labels[i-8],CultureInfo.InvariantCulture,
                        FlowDirection.LeftToRight,type,10,ink,1);
                    var shape=text.BuildGeometry(new Point());
                    Rect bounds=shape.Bounds;
                    dc.PushTransform(new TranslateTransform((width-bounds.Width)/2-bounds.X,(12-bounds.Height)/2-bounds.Y));
                    dc.DrawGeometry(ink,null,shape);
                    dc.Pop();
                }
            }
            keys[i]=new DrawingImage(drawing);
            keys[i].Freeze();
        }
        return keys;
    }

    // Keep an entire chord together. Opposing directions are shown individually
    // instead of inventing a diagonal or neutral direction.
    readonly int[] chord=new int[12];
    int Decode(int mask){
        int n=0,move=mask&60;
        if((move&12)==12||(move&48)==48){
            for(int j=0;j<4;j++)if((move&Directions[j])!=0)chord[n++]=j;
        }else if(move!=0)chord[n++]=Array.IndexOf(Directions,move);
        for(int j=0;j<6;j++)if((mask&(64<<j))!=0)chord[n++]=8+j;
        if((mask&1)!=0)chord[n++]=14;
        if((mask&2)!=0)chord[n++]=15;
        return n;
    }
    void DrawInputs(DrawingContext dc,int side){
        int rows=0;
        double y=51;
        for(int j=0;j<ReplayBridge.HistoryRows&&rows<9;j++){
            int index=side*ReplayBridge.HistoryRows+j;
            if(source.InputDurations[index]<=0)break;
            int mask=source.InputKeys[index];
            if(mask==0)continue;
            int n=Decode(mask);
            double width=5;
            for(int k=0;k<n;k++)width+=Keys[chord[k]].Width;
            double x=side==0?4:380-width;
            dc.DrawRoundedRectangle(j==0?Held:Back,null,new Rect(x,y,width,12),2,2);
            if(j==0)dc.DrawRectangle(Sides[side],null,new Rect(side==0?x:x+width-2,y+1,2,10));
            x+=side==0?3:2;
            for(int k=0;k<n;k++){
                var key=Keys[chord[k]];
                dc.DrawImage(key,new Rect(x,y,key.Width,12));
                x+=key.Width;
            }
            rows++;
            y+=13.5;
        }
        VisibleInputRows+=rows;
    }
    void DrawBoxes(DrawingContext dc){
        for(int i=0;i<source.BoxCount;i++){
            var box=source.Boxes[i];
            int color=Array.IndexOf(Colors,box.Color);
            if(color<0||box.Width<=0||box.Height<=0)continue;
            var bounds=new Rect(box.X+.5,box.Y+.5,box.Width,box.Height);
            dc.DrawRectangle(null,Shadow,bounds);
            dc.DrawRectangle(null,Outlines[color],bounds);
            VisibleBoxes++;
        }
    }

    protected override void OnRender(DrawingContext dc){
        VisibleInputRows=VisibleBoxes=0;
        if(source==null||source.Seeking||source.Frame<0)return;
        double scale=Math.Min(ActualWidth/384,ActualHeight/224);
        if(scale<=0)return;
        dc.PushTransform(new MatrixTransform(scale,0,0,scale,(ActualWidth-scale*384)/2,(ActualHeight-scale*224)/2));
        dc.PushClip(new RectangleGeometry(new Rect(0,0,384,224)));
        if(hitboxes)DrawBoxes(dc);
        if(inputs){DrawInputs(dc,0);DrawInputs(dc,1);}
        dc.Pop();
        dc.Pop();
    }
}
}
