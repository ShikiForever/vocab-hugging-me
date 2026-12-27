using System.Buffers;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace VocabHuggingMe.Windows;

public partial class OverlayWindow
{
    // The animation sheets have different white balances. Measure midtones in the
    // head region, then match the peach-blond palette once, before caching the pose.
    static BitmapSource MatchHair(BitmapSource source,int pose)
    {
        var pixels=source.Format==PixelFormats.Bgra32 ? source :
            new FormatConvertedBitmap(source,PixelFormats.Bgra32,null,0);
        int w=pixels.PixelWidth,h=pixels.PixelHeight,pitch=w*4;
        var data=ArrayPool<byte>.Shared.Rent(h*pitch);
        try{
            pixels.CopyPixels(data,pitch,0);
            int rSum=0,gSum=0,bSum=0,count=0;
            int bottom=pose is >=3 and <=9 or >=26 and <=31 or >=144 and <=146 ? h : h*2/3;
            for(int y=0;y<bottom;y+=2)
            for(int x=w/10;x<w*56/100;x+=2){
                int i=y*pitch+x*4;
                int r=data[i+2],g=data[i+1],b=data[i];
                if(data[i+3]<245 || r<225 || r-b<56 || g-b<13 || g<160)continue;
                rSum+=r;gSum+=g;bSum+=b;count++;
            }
            if(count<20)return source;
            double dr=248-rSum/(double)count,dg=202-gSum/(double)count,db=169-bSum/(double)count;
            for(int y=0;y<bottom;y++)
            for(int x=0;x<w;x++){
                int i=y*pitch+x*4;
                int r=data[i+2],g=data[i+1],b=data[i];
                // Feather the boundary with the lighter skin, highlights and dark outlines.
                if(r-b<=43 || g-b<=6 || r<=169 || g<=116 || data[i+3]<64)continue;
                double weight=Math.Min(1,Math.Min((r-b-43)/15d,(g-b-6)/10d));
                weight*=Math.Min(1,Math.Min((r-169)/56d,(g-116)/44d));
                data[i+2]=(byte)Math.Clamp(Math.Round(r+weight*dr),0,255);
                data[i+1]=(byte)Math.Clamp(Math.Round(g+weight*dg),0,255);
                data[i]=(byte)Math.Clamp(Math.Round(b+weight*db),0,255);
            }
            var result=BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,data,pitch);
            result.Freeze();
            return result;
        }finally{ArrayPool<byte>.Shared.Return(data);}
    }
}
