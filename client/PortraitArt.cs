using System;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Media;

namespace Next {
internal sealed partial class Shell {
    // The local WebP and PNG files and the embedded PNGs use the same source rectangles.
    // Order matches Fighters, the signed score payload and the server's counters.
    static readonly Int32Rect[] Faces={
        new Int32Rect(284,0,410,410),new Int32Rect(241,0,400,400), // Ryu, Makoto
        new Int32Rect(108,20,525,525),new Int32Rect(293,0,390,390), // Q, Chun-Li
        new Int32Rect(78,66,463,463),new Int32Rect(205,0,410,410), // Akuma, Alex
        new Int32Rect(211,0,370,370),new Int32Rect(173,0,421,421), // Dudley, Elena
        new Int32Rect(150,0,420,420),new Int32Rect(122,0,477,477), // Gill, Hugo
        new Int32Rect(51,62,490,490),new Int32Rect(214,0,432,432), // Ibuki, Ken
        new Int32Rect(0,0,410,410),new Int32Rect(58,0,461,461), // Necro, Oro
        new Int32Rect(165,0,415,415),new Int32Rect(161,20,411,411), // Remy, Sean
        new Int32Rect(69,0,478,478),new Int32Rect(80,0,440,440), // Twelve, Urien
        new Int32Rect(50,2,520,520),new Int32Rect(62,0,462,462) // Yang, Yun
    };
    // The white canvas starts at the viewport edges and known enclosed gaps.
    // A dark outline isolates highlights, eyes, clothing and white gloves.
    static BitmapSource Matte(BitmapSource view,int index){
        var pixels=new FormatConvertedBitmap(view,PixelFormats.Bgra32,null,0);
        int w=pixels.PixelWidth,h=pixels.PixelHeight;
        var bytes=new byte[w*h*4];
        pixels.CopyPixels(bytes,w*4,0);
        var queue=new int[w*h];
        int tail=0;
        void Visit(int cell){
            int offset=cell*4;
            if(bytes[offset+3]==0)return;
            int low=Math.Min(bytes[offset],Math.Min(bytes[offset+1],bytes[offset+2]));
            if(low<242)return;
            bytes[offset+3]=0;queue[tail++]=cell;
        }
        void Neighbors(int cell,Action<int> next){
            if(cell%w>0)next(cell-1);
            if(cell%w<w-1)next(cell+1);
            if(cell>=w)next(cell-w);
            if(cell<w*(h-1))next(cell+w);
        }
        for(int x=0;x<w;x++){Visit(x);Visit(w*(h-1)+x);}
        bool yun=Fighters[index]=="Yun";
        for(int y=1;y<h-1;y++){
            Visit(y*w);
            // The right edge of this crop cuts across the white shirt below the braid.
            if(!yun||y*Faces[index].Height<300*h)Visit(y*w+w-1);
        }
        // Yun has a second piece of background enclosed by his hand, chin and shoulder.
        // Seed that white region in crop coordinates. Keep the cap, eyes and shirt opaque.
        if(yun){
            var crop=Faces[index];
            int x=(230-crop.X)*w/crop.Width,y=(350-crop.Y)*h/crop.Height;
            if(x>=0&&x<w&&y>=0&&y<h)Visit(y*w+x);
        }
        Action<int> flood=Visit;
        for(int n=0;n<tail;n++)Neighbors(queue[n],flood);
        // Remove white fringing from antialiased boundary pixels before WPF scales them.
        Action<int> soften=cell=>{
            int i=cell*4;
            if(bytes[i+3]!=255)return;
            int low=Math.Min(bytes[i],Math.Min(bytes[i+1],bytes[i+2]));
            int high=Math.Max(bytes[i],Math.Max(bytes[i+1],bytes[i+2]));
            if(low<100||high-low>39)return;
            int matte=Math.Min(low,(low-100)*255/142);
            if(matte==0)return;
            int alpha=255-matte;
            for(int c=0;c<3;c++)bytes[i+c]=(byte)((bytes[i+c]-matte)*255/alpha);
            bytes[i+3]=(byte)alpha;
        };
        for(int n=0;n<tail;n++)Neighbors(queue[n],soften);
        var source=BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,bytes,w*4);
        var output=new FormatConvertedBitmap(source,PixelFormats.Pbgra32,null,0);
        output.Freeze();
        return output;
    }
    static string PortraitStem(int index)=>index==17?"UrienPortraitSFIII3rd":(index==3?"Chunny":Fighters[index])+"-3rd";
    static BitmapSource CustomPortrait(int index){
        if(index<0||index>=Fighters.Length||index>=Faces.Length)return null;
        string stem=PortraitStem(index);
        // A user's local set can be shared by multiple installations, outside update archives.
        // A portable PNG needs no optional WebP codec. Keep the original per-folder priority
        // and fall through for missing, corrupt or unsupported images, one fighter at a time.
        foreach(string dir in new[]{Path.Combine(Root,@"art-library\User\Portraits"),
            Path.Combine(Session.Local,@"art-library\User\Portraits"),Path.Combine(Session.Local,"Portraits")}){
            var image=ReadPortrait(Path.Combine(dir,stem+".png"),index)
                    ??ReadPortrait(Path.Combine(dir,stem+".webp"),index);
            if(image!=null)return image;
        }
        return null;
    }
    // A clean install or a three-EXE update may have no art folder at all.
    static BitmapSource BundledPortrait(int index)=>ReadPortrait(null,index);
    static BitmapSource ReadPortrait(string full,int index){
        try {
            if(full!=null){
                var file=new FileInfo(full);
                if(!file.Exists||file.Length>4096*1024||(file.Attributes&FileAttributes.ReparsePoint)!=0)return null;
            }
            using(var data=full!=null?File.OpenRead(full):
                typeof(Shell).Assembly.GetManifestResourceStream("portraits."+PortraitStem(index)+".png")){
                if(data==null)return null;
                var bitmap=new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption=BitmapCacheOption.OnLoad;
                bitmap.StreamSource=data;
                bitmap.SourceRect=Faces[index];
                bitmap.DecodePixelWidth=228;
                bitmap.EndInit();
                bitmap.Freeze();
                return Matte(bitmap,index);
            }
        }catch(Exception e)when(e is IOException||e is UnauthorizedAccessException||e is NotSupportedException||
            e is FormatException||e is ArgumentException||e is InvalidOperationException||e is System.Runtime.InteropServices.COMException){
            return null;
        }
    }
}
}
