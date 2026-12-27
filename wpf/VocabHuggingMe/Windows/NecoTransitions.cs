using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Vector=System.Windows.Vector;

namespace VocabHuggingMe.Windows;

public partial class OverlayWindow
{
    // Registration points in display units, shared by forward and reverse playback.
    readonly Dictionary<BitmapSource,Vector> headCenters=new();
    readonly MatrixTransform outgoingTransform=new();
    double transitionLeft,transitionDuration;
    Vector registration;
    bool previousRight;

    Vector HeadCenter(BitmapSource image,bool flipped)
    {
        if(!headCenters.TryGetValue(image,out var center)){
            // Average the light hair above the collar. Ignore the tail and transparent margins.
            BitmapSource pixels=image.Format==PixelFormats.Bgra32 ? image :
                new FormatConvertedBitmap(image,PixelFormats.Bgra32,null,0);
            int width=image.PixelWidth,height=image.PixelHeight;
            int pitch=4*width;
            var data=System.Buffers.ArrayPool<byte>.Shared.Rent(pitch*height);
            try{
                pixels.CopyPixels(data,pitch,0);
                double sx=0,sy=0,count=0,ex=0,ey=0,red=0;
                int step=width/135;
                for(int y=0;y<height;y+=step)
                for(int x=width/10;x<width*.56;x+=step){
                    int i=y*pitch+x*4;
                    int b=data[i],g=data[i+1],r=data[i+2];
                    if(data[i+3]>220 && r>95 && r>2*g && r>2*b && r<213){
                        ex+=x;ey+=y;red++;
                    }
                    if(data[i+3]<210 || r<205 || r-g<17 || g-b<22)continue;
                    sx+=x;sy+=y;count++;
                }
                center=count<20 ? new Vector(60,42) : new Vector(sx/count*180/width,sy/count*140/height);
                // Pupil position is a better anchor than the bangs when both eyes are open.
                if(red>=12 && ey/red<height*.76 && center.Y<85)
                    center=.65*center+.35*new Vector(ex/red*180/width,ey/red*140/height-18);
                headCenters.Add(image,center);
            }finally{System.Buffers.ArrayPool<byte>.Shared.Return(data);}
        }
        return flipped?new Vector(120-center.X,center.Y):center;
    }

    void BeginPoseTransition(BitmapSource old,BitmapSource next,int frame)
    {
        EndPoseTransition();
        previousRight=currentFrame<0;
        registration=HeadCenter(next,frame<0)-HeadCenter(old,previousRight);
        double shift=registration.Length;
        // Protect fast head turns from double outlines. Feet stay within a few pixels of the ledge.
        double limit=frame is >=3 and <=9 or >=144 and <=149 ? 8 : 4;
        if(shift>limit)registration*=limit/shift;
        transitionDuration=previousRight!=(frame<0) || shift>9 ? 40 : 52;
        transitionLeft=transitionDuration;
        PreviousPose.RenderTransform=outgoingTransform;
        PreviousPose.Source=old;
        PreviousPose.Visibility=Visibility.Visible;
    }

    void ApplyPoseTransition(ref Matrix incoming)
    {
        double t=1-transitionLeft/transitionDuration;
        double progress=t*t*(3-2*t);
        double x=registration.X,y=registration.Y;
        incoming.Translate(-x*(1-progress),-y*(1-progress));
        Canvas.SetLeft(PreviousPose,Home-60);
        outgoingTransform.Matrix=new Matrix(previousRight?-1:1,0,0,1,
            (previousRight?120:0)-distance+x*progress,y*progress);
        // Hand off at the matched position. A dissolve here would duplicate eyes and paws.
        bool incomingVisible=progress>=.42;
        Companion.Opacity=incomingVisible?1:0;
        PreviousPose.Opacity=incomingVisible?0:1;
    }

    void EndPoseTransition()
    {
        transitionLeft=0;
        Companion.Opacity=1;
        PreviousPose.Visibility=Visibility.Collapsed;
        PreviousPose.Source=null;
    }
}
