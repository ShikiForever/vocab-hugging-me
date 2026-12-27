using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace VocabHuggingMe.Windows;

public partial class OverlayWindow
{
    const double NecoHeight = 130;
    public double NecoLift { get; private set; }
    readonly BitmapSource[] art = new BitmapSource[156];
    // All poses use the same 540 x 420 registration, with feet at y=390.
    static readonly int[] riseFrames = [26,3,4,5,6,7,8,9,144,145,146,147,148,149,10];
    static readonly int[] riseTimes = [75,104,96,66,52,58,58,58,58,58,58,58,66,82,100];
    static readonly (int id,int ms)[] sleeping = [(26,2300),(27,150),(28,135),(29,135),(30,170),(31,480),(30,185),(29,135),(28,135),(27,150)];
    // Negative frame numbers face the other way. Each gesture starts and ends at rest.
    sealed record Gesture(int[] Entry,int[] Body,int Duration,int[] Exit);
    static int[] Range(int first,int count,int repeats=1) =>
        Enumerable.Range(0,count*repeats).Select(i=>first+i%count).ToArray();
    static readonly Gesture[] gestures=[
        new([115,116,117,118,119],Range(32,12,2),64,[119,118,117,116,115]),
        new([-109,-110,-111,-112,-113],Range(44,12,2),60,[-113,-112,-111,-110,-109]),
        new([121,122,123,124,125],Range(56,40),67,[124,123,122,121]),
        new([150,151],[152,153,154,152,151,150,132,-150,-151,-152,-153,-154,-152,-151,-150],65,[132]),
        new([121,122,123,124,125],[56,57,58,59,58,57,56,57,58,59,58,57,56],70,[125,124,123,122,121])
    ];
    static readonly Gesture learned=new([127,128,129,130,131],Range(96,12),86,[131,130,129,128,127]);
    readonly MatrixTransform poseTransform = new();
    readonly Queue<(int id,int ms)> sequence=new();
    int riseIndex,sleepPhase,currentFrame;
    double hold,distance,stride,walkSpeed;
    bool awake,walking,outbound,nodPending,nodding;
    readonly BitmapSource[] gearArt=new BitmapSource[172];
    bool wearingGear, wantsGear, changing;
    static BitmapSource LoadPose(int i,bool gear)
    {
        bool eyes=i is >=26 and <=55 || (!gear && i is 113 or 119);
        var bmp=new BitmapImage();
        bmp.BeginInit();
        var name=i is >=6 and <=9 ? $"rise{i}" : $"{i:D2}";
        bmp.UriSource=new Uri($"pack://application:,,,/VocabHuggingMe;component/Assets/Neco/{(gear?"h":"f")}{name}.png");
        if(!eyes)bmp.DecodePixelWidth=270;
        bmp.CacheOption=BitmapCacheOption.OnLoad;
        bmp.EndInit();bmp.Freeze();
        return MatchHair(bmp,i);
    }
    void StartNeco()
    {
        firstSample=Task.Run(()=>OutputActive(null));
        // The two endpoints of the outfit change look straight at the viewer.
        // Slot 10 is the common resting pose for every gesture, including walking.
        for(int i=0;i<art.Length;i++)art[i]??=i==10 ? LoadPose(156,true) : LoadPose(i,false);
        for(int i=3;i<gearArt.Length;i++)
            if(i<=9 || i>=26)gearArt[i]??=LoadPose(i,true);
        gearArt[10]=gearArt[167];
        Companion.RenderTransform=poseTransform;
        Companion.Visibility=Visibility.Visible;
        Companion.Width=180;Companion.Height=140;Canvas.SetTop(Companion,0);
        ResetNeco();
    }
    void ResetNeco()
    {
        EndPoseTransition();
        sequence.Clear();
        changing=false; ResetBehavior();
        wearingGear=wantsGear;
        activeMs=quietMs=sampleMs=0;
        pendingPeak=null;
        nodPending=nodding=awake=walking=outbound=false;
        riseIndex=sleepPhase=0;
        distance=stride=walkSpeed=hold=0;
        if(art[26]!=null)DisplayNeco(26,false);
    }
    double Home=>Math.Max(110,Math.Min(Width*.70,Width-135));
    void DisplayNeco(int frame,bool animate=true)
    {
        var next=(wearingGear || frame>=156?gearArt:art)[Math.Abs(frame)];
        if(!animate || currentFrame!=frame || destinationPose!=next){
            rifeStrip=null;
            EndPoseTransition();
            if(animate && destinationPose is BitmapSource old && old!=next && !StartRife(frame))
                BeginPoseTransition(old,next,frame);
            currentFrame=frame;
            destinationPose=next;
            Companion.Source=next;
        }
        PositionNeco();
    }
    void PositionNeco()
    {
        // Move in composition space so walking never invalidates the entire Canvas layout.
        if(Canvas.GetLeft(Companion)!=Home-60)Canvas.SetLeft(Companion,Home-60);
        bool right=SelectSubframe();
        var matrix=new Matrix(right?-1:1,0,0,1,(right?120:0)-distance,0);
        if(transitionLeft>0)ApplyPoseTransition(ref matrix);
        if(poseTransform.Matrix!=matrix)poseTransform.Matrix=matrix;
    }
    public bool InHoverArea(double x,double y)
    {
        if(!_config.NecoEnabled || y>=NecoHeight-2)return true;
        double center=Home-distance;
        return y>=NecoHeight-(riseIndex==0?66:127) &&
            (x>=center-42 && x<=center+48 || x>=Home-38 && x<=Home+86);
    }
    static int EaseTime(int index,int count) =>
        index==0 || index==count-1 ? 76 : 54;
    void Play(Gesture gesture)
    {
        for(int i=0;i<gesture.Entry.Length;i++)
            sequence.Enqueue((gesture.Entry[i],EaseTime(i,gesture.Entry.Length)));
        foreach(int id in gesture.Body)sequence.Enqueue((id,gesture.Duration));
        for(int i=0;i<gesture.Exit.Length;i++)
            sequence.Enqueue((gesture.Exit[i],EaseTime(i,gesture.Exit.Length)));
        // Pass through the hands-down pose before settling into eye contact.
        sequence.Enqueue((gesture==learned ? 126 : 120,76));
        sequence.Enqueue((10,105));
    }
    // On interruption, let the hands come down before walking or responding.
    void Settle()
    {
        sequence.Clear();walking=outbound=false;walkSpeed=hold=0;
        if(riseIndex<riseFrames.Length-1)return;
        int f=Math.Abs(currentFrame);
        int[] exit=f switch {
            >=32 and <=43=>gestures[0].Exit,
            >=44 and <=55=>gestures[1].Exit,
            >=56 and <=95=>f<=63 || f>=92?[124,123,122,121]:[122,121],
            >=109 and <=125=>Enumerable.Range(0,(f-108)%6).Select(i=>Math.Sign(currentFrame)*(f-i-1)).ToArray(),
            >=133 and <=142=>[Math.Sign(currentFrame)*132,120],
            >=151 and <=154=>Enumerable.Range(150,Math.Min(f-150,3)).Reverse()
                .Select(i=>Math.Sign(currentFrame)*i).ToArray(),
            _=>[]
        };
        foreach(var id in exit)sequence.Enqueue((id,42));
        if(f!=10)sequence.Enqueue((10,65));
    }
    public void MarkLearnedAnimation()
    {
        if(!_config.NecoEnabled || !IsVisible || art[96]==null)return;
        if(!nodding && !changing){ Settle(); petting=false; nextMs=0; }
        nodPending=true;
        SetRenderClock(true);
    }
    void AnimateNeco(double dt)
    {
        // Slow the choreography without reducing render frequency or delaying audio detection.
        dt*=.91;
        if(rifeStrip!=null){rifeElapsed+=dt; PositionNeco();}
        if(transitionLeft>0 && (transitionLeft-=dt)<=0)EndPoseTransition();
        // Mirror the standing anchor, not the asymmetric transparent sprite bounds.
        double limit=Math.Max(0,Home-78);
        distance=Math.Clamp(distance,0,limit);
        UpdateBehavior(dt,limit);
        hold=Math.Max(-32,hold-dt);
        if(hold>0){PositionNeco();return;}
        if(sequence.Count==0){
            if(changing){wearingGear=!wearingGear;changing=false;}
            nodding=false;
            if(nodPending && riseIndex==riseFrames.Length-1){
                nodPending=false;nodding=true;Play(learned);
            }else if(wantsGear!=wearingGear && !walking && riseIndex==riseFrames.Length-1){
                changing=true;
                int[] dress=[156,157,158,159,160,161,162,163,164,165,166,168,169,170,171,167];
                if(wearingGear)Array.Reverse(dress);
                foreach(int pose in dress)sequence.Enqueue((pose,pose is 164 or 166?125:72));
            }
        }
        if(sequence.TryDequeue(out var frame)){
            DisplayNeco(frame.id);hold+=frame.ms;return;
        }
        if(walking){ Walk(dt,limit); return; }
        bool stand=awake || nodPending || wantsGear!=wearingGear;
        if(!stand && riseIndex==0){
            var idle=sleeping[sleepPhase++%sleeping.Length];
            DisplayNeco(idle.id);hold=idle.ms;return;
        }
        if(!stand || riseIndex<riseFrames.Length-1){
            riseIndex+=stand?1:-1;
            DisplayNeco(riseFrames[riseIndex]);hold+=nodPending?48:riseTimes[riseIndex];
            if(riseIndex==0)sleepPhase=0;
            if(awake && !nodPending && riseIndex==riseFrames.Length-1)
                hold+=Random.Shared.Next(350,601);
            return;
        }
        Decide(limit);
    }
}
