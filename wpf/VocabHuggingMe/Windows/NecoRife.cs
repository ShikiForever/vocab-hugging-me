using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;

namespace VocabHuggingMe.Windows;

public partial class OverlayWindow
{
    // Strips contain 25%, 50%, 75% on a transparent canvas. Keep a bounded working set.
    readonly Dictionary<string,BitmapSource[]> strips=new();
    readonly Queue<string> loadedStrips=new();
    readonly HashSet<string> missingStrips=new();
    BitmapSource[]? rifeStrip;
    BitmapSource? destinationPose;
    bool reverseStrip,mirrorStrip;
    double rifeElapsed,rifeDuration;

    BitmapSource[]? ReadStrip(string key)
    {
        if(strips.TryGetValue(key,out var hit))return hit;
        if(missingStrips.Contains(key))return null;
        try{
            string path=Path.Combine(AppContext.BaseDirectory,"Assets","Rife",key+".png");
            if(File.Exists(path)){
                using var stream=File.OpenRead(path);
                var bmp=BitmapFrame.Create(stream,BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.OnLoad);
                if(bmp.PixelWidth==270 && bmp.PixelHeight==630){
                    var frames=new BitmapSource[3];
                    for(int i=0;i<3;i++){
                        var frame=new CroppedBitmap(bmp,new Int32Rect(0,i*210,270,210));
                        frame.Freeze();frames[i]=frame;
                    }
                    if(loadedStrips.Count>=48)strips.Remove(loadedStrips.Dequeue());
                    loadedStrips.Enqueue(key);
                    return strips[key]=frames;
                }
            }
        }catch(Exception e) when(e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException or System.Runtime.InteropServices.COMException){}
        missingStrips.Add(key);
        return null;
    }

    bool StartRife(int next)
    {
        if(_config.RifeFactor is not (2 or 4))return false;
        int from=currentFrame,to=next;
        string suit=wearingGear || from>=156 || to>=156 ? "h":"a";
        // Mirrored arm poses in the giggle clip already face the intended direction.
        mirrorStrip=(from<0 || to<0) && Math.Abs(from) is not (>=109 and <=113)
            && Math.Abs(to) is not (>=109 and <=113);
        if(mirrorStrip){from=Math.Abs(from); to=Math.Abs(to);}
        rifeStrip=ReadStrip($"{suit}{from}_{to}");
        reverseStrip=rifeStrip==null;
        if(reverseStrip)rifeStrip=ReadStrip($"{suit}{to}_{from}");
        if(rifeStrip==null)return false;
        rifeElapsed=0;
        rifeDuration=walking ? Math.Clamp(5.8/Math.Max(.05,walkSpeed),54,105)
            : Math.Abs(to) is >=26 and <=31 ? 105 : 60;
        return true;
    }

    bool SelectSubframe()
    {
        if(rifeStrip!=null){
            int factor=_config.RifeFactor;
            int step=1+(int)(rifeElapsed*factor/rifeDuration);
            if(factor is 2 or 4 && step<factor){
                int idx=factor==2?1:reverseStrip?3-step:step-1;
                Companion.Source=rifeStrip[idx];
                return mirrorStrip;
            }
            rifeStrip=null;
            Companion.Source=destinationPose;
        }
        return currentFrame<0;
    }
}
