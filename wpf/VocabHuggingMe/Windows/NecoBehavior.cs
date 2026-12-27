using System.Windows;
using Point = System.Windows.Point;

namespace VocabHuggingMe.Windows;

public partial class OverlayWindow
{
    enum Mood { Nap, Explore, Watch, Retreat, Return }
    Mood mood;
    double restMs, outingMs, attentionMs, nextMs, target, ignoreMs, heartMs, cooldown;
    bool petting, near, onHead;
    int insideSamples;
    Point pointer, previous;
    int nearSamples, direction;
    double turnX, strokeMs;
    bool stroked;
    double Delta => pointer.X-(Home-distance);
    void ResetBehavior()
    {
        mood=Mood.Nap; restMs=650;
        outingMs=attentionMs=nextMs=ignoreMs=heartMs=cooldown=strokeMs=0;
        petting=near=onHead=stroked=false; insideSamples=0;
        nearSamples=direction=0;
        Affection.Visibility=Visibility.Collapsed;
    }

    // No global hook. The app already polls the pointer for click-through hover.
    public void SensePointer(Point screen,bool inside)
    {
        if(!_config.NecoEnabled || !IsVisible || art[26]==null)return;
        ObservePointer(PointFromScreen(screen),inside);
    }

    void ObservePointer(Point local,bool inside)
    {
        previous=pointer;
        pointer=local;
        double dx=Math.Abs(Delta);
        bool close=dx<150 && pointer.Y is >=-8 and <=135;
        nearSamples=close ? Math.Min(3,nearSamples+1) : 0;
        near=nearSamples>=2;
        bool moving=(pointer-previous).Length>3;
        insideSamples=inside? Math.Min(3,insideSamples+1):0;
        if((insideSamples==2) || (near && (nearSamples==2 || moving))){
            attentionMs=2600;
            if(!awake) {restMs=0; hold=0;}
        }
        bool head=riseIndex==riseFrames.Length-1 && dx<=39 && pointer.Y is >=5 and <=72;
        if(!head || !onHead || strokeMs<=0){
            direction=0; turnX=pointer.X; stroked=false; strokeMs=1050;
        }else{
            double travel=pointer.X-turnX;
            if(direction==0 && Math.Abs(travel)>=14){
                direction=Math.Sign(travel); turnX=pointer.X;
            }else if(direction!=0){
                if(travel*direction>0)turnX=pointer.X;
                else if(travel*direction<=-14){
                    stroked=true; turnX=pointer.X; direction=-direction;
                }
            }
        }
        onHead=head;
        if(stroked && !changing && !nodPending && !nodding && cooldown<=0){
            Settle();
            Play(gestures[1] with {Body=[44,45,46,47,48,49,50,49,48,47,46,45,44]});
            heartMs=1550; cooldown=2250; petting=true; stroked=false;
            nextMs=0; ignoreMs=0; mood=Mood.Watch;
            SetRenderClock(true);
        }
    }

    void UpdateBehavior(double dt,double limit)
    {
        attentionMs-=dt; nextMs-=dt; ignoreMs-=dt; cooldown-=dt; strokeMs-=dt;
        if(heartMs>0){
            heartMs-=dt;
            double t=1-Math.Max(0,heartMs)/1550;
            Affection.Visibility=heartMs>0?Visibility.Visible:Visibility.Collapsed;
            Affection.Opacity=Math.Clamp(Math.Min(t*7,(1-t)*4),0,1);
            HeartOffset.X=Home-distance+34+4*Math.Sin(t*6);
            HeartOffset.Y=35-33*t;
        }
        if(mood==Mood.Nap && (restMs-=dt)<=0){
            mood=Mood.Explore; outingMs=Random.Shared.Next(11500,16500); hold=0;
        }
        if(mood!=Mood.Nap)outingMs-=dt;
        awake=mood!=Mood.Nap;
        if(!awake || changing || nodPending || nodding || riseIndex<riseFrames.Length-1)return;
        if(petting && sequence.Count==0 && hold<=0)petting=false;
        if(petting)return;
        if(outingMs<=0 && attentionMs<=0 && mood!=Mood.Return){
            Settle(); mood=Mood.Return; nextMs=0;
        }
        if(mood==Mood.Return && attentionMs>0){Settle(); mood=Mood.Watch;}
        if(!walking || ignoreMs>0 || !near || mood==Mood.Return)return;
        double ahead=Delta*(outbound?-1:1);
        if(ahead is >=-10 and <=56 && pointer.Y<=129){
            bool left=outbound;
            Settle();
            if(onHead || ahead<25){
                ignoreMs=1350;
                mood=Mood.Watch; nextMs=320;
            }else{
                mood=Mood.Retreat; ignoreMs=2850;
                target=Math.Clamp(distance+(left?-1:1)*Random.Shared.Next(38,76),0,limit);
                int sign=left?1:-1;
                foreach(int id in new[]{150,151,152,153,154,153,152,151,150})
                    sequence.Enqueue((sign*id,id==154?300:75));
                sequence.Enqueue((10,170));
            }
        }
    }

    void Go(double destination,double limit)
    {
        target=Math.Clamp(destination,0,limit);
        if(Math.Abs(target-distance)<1){distance=target; PositionNeco(); nextMs=200;return;}
        walking=true; outbound=target>distance; stride=walkSpeed=hold=0;
    }

    void Decide(double limit)
    {
        if(nextMs>0){PositionNeco();return;}
        if(mood==Mood.Return){
            if(distance>0){Go(0,limit);return;}
            awake=false; mood=Mood.Nap; restMs=Random.Shared.Next(12000,23000);
            DisplayNeco(10);hold=320;return;
        }
        if(mood==Mood.Retreat){mood=Mood.Explore; Go(target,limit);return;}
        if(near && attentionMs>0 && (ignoreMs<=0 || onHead)){
            mood=Mood.Watch;
            if(Math.Abs(Delta)>82 && (pointer-previous).Length<32){
                double goal=Math.Clamp(distance-Delta+Math.Sign(Delta)*42,0,limit);
                if(Math.Abs(goal-distance)>6){Go(goal,limit);return;}
            }
            int pose=Math.Abs(Delta)<24 ? 10 : Delta<0 ? 132 : -132;
            if(currentFrame!=pose)DisplayNeco(pose);
            nextMs=110; return;
        }
        if(mood==Mood.Watch){
            mood=Mood.Explore; DisplayNeco(10); nextMs=550;return;
        }
        if(distance>0 && Random.Shared.Next(5)==0){
            Play(gestures[Random.Shared.Next(gestures.Length)]);return;
        }
        double fraction=.62+.36*Random.Shared.NextDouble();
        Go(limit*(distance<limit*.5?fraction:1-fraction),limit);
    }

    void Walk(double dt,double limit)
    {
        target=Math.Clamp(target,0,limit);
        double remaining=Math.Abs(target-distance);
        double speed=near && ignoreMs<=0 && Math.Abs(Delta)<90 ? .050 : .092;
        walkSpeed=Math.Min(Math.Min(speed,walkSpeed+dt*.00072),Math.Sqrt(2*.00072*remaining));
        double step=Math.Clamp(target-distance,-dt*walkSpeed,dt*walkSpeed);
        distance+=step; stride+=Math.Abs(step); hold=0;
        if(Math.Abs(target-distance)<.01){
            walkSpeed=stride=0;distance=target;walking=false;
            DisplayNeco(outbound?142:-142);hold=65;
            sequence.Enqueue((outbound?132:-132,78));
            sequence.Enqueue((120,72));sequence.Enqueue((10,150));
            nextMs=mood==Mood.Return?0:Random.Shared.Next(690,1430);
        }else DisplayNeco((133+(int)(stride/5.8)%9)*(step<0?-1:1));
    }
}
