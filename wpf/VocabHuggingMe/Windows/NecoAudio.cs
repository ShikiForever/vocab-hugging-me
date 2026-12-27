using System.Runtime.InteropServices;
namespace VocabHuggingMe.Windows;

public partial class OverlayWindow
{
    double activeMs,quietMs,sampleMs;
    readonly record struct Playback(bool Audible,string? Session,bool InCall=false);
    bool inCall;
    Task<Playback>? firstSample;
    void InitializeOutfit()
    {
        var sample=firstSample ?? Task.Run(()=>OutputActive(null));
        firstSample=null;
        // Normally ready during sprite loading. Never wait indefinitely for an audio driver.
        if(!sample.IsCompleted)Task.WaitAny([sample],150);
        if(sample.IsCompletedSuccessfully){
            var state=sample.Result;
            inCall=state.InCall;
            playingSession=state.Session;
            wearingGear=wantsGear=state.Audible || inCall;
            activeMs=wantsGear?1400:0;
            quietMs=0;
            DisplayNeco(26,false);
        }else pendingPeak=sample;
    }
    string? playingSession;
    Task<Playback>? pendingPeak;
    void SampleOutput(double dt)
    {
        sampleMs+=dt;
        if(sampleMs<(inCall?850:200) || pendingPeak is {IsCompleted:false})return;
        if(pendingPeak is {IsCompletedSuccessfully:true})
        {
            var sample=pendingPeak.Result;
            playingSession=sample.Session;
            bool wasCall=inCall;
            inCall=sample.InCall;
            if(inCall)activeMs=1400;
            ObserveOutput(inCall || sample.Audible || (!wasCall && wantsGear && playingSession!=null),
                Math.Min(sampleMs,wasCall?1000:300));
        }
        else if(pendingPeak?.IsFaulted==true){
            _=pendingPeak.Exception;inCall=false;
            ObserveOutput(false,Math.Min(sampleMs,300));
        }
        var previous=playingSession;
        pendingPeak=Task.Run(()=>OutputActive(previous));
        sampleMs=0;
    }
    void ObserveOutput(bool audible,double ms)
    {
        if(audible){
            quietMs=0;
            activeMs=Math.Min(1400,activeMs+ms);
            if(activeMs>=1400)wantsGear=true;
        }else{
            quietMs+=ms;
            if(quietMs>=500)activeMs=0;
            if(quietMs>=7000)wantsGear=false;
        }
        if(wantsGear!=wearingGear && riseIndex==0)hold=0;
    }
    // A duplex app can be in a call for minutes with no audible output.
    // Compare active session PIDs only. Never open an input stream or read its meter.
    static Playback OutputActive(string? previous)
    {
        object? factory=null;
        try{
            factory=Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"))!);
            var devices=(IDevices)factory!;
            var inputs=new HashSet<uint>();
            Playback result=default;
            foreach(int flow in new[]{1,0}){
                IEndpoints? endpoints=null;
                try{
                    devices.Enumerate(flow,1,out endpoints);
                    endpoints.Count(out int count);
                    for(int i=0;i<count;i++){
                        IOutput? device=null;
                        try{
                            endpoints.Item(i,out device);
                            Playback session=default;
                            try{session=InspectSessions(device,flow==1,inputs,previous);}
                            catch(Exception e) when(e is COMException or InvalidCastException){}
                            if(flow==1)continue;
                            if(session.InCall)return session;
                            if(OutputAudible(device))result=new(true,session.Session);
                            else if(!result.Audible && session.Session==previous)result=session;
                        }catch(Exception e) when(e is COMException or InvalidCastException or UnauthorizedAccessException){}
                        finally{if(device!=null)Marshal.ReleaseComObject(device);}
                    }
                }catch(COMException){}
                finally{if(endpoints!=null)Marshal.ReleaseComObject(endpoints);}
            }
            return result;
        }catch(Exception e) when(e is COMException or InvalidCastException or UnauthorizedAccessException){return default;}
        finally{if(factory!=null)Marshal.ReleaseComObject(factory);}
    }
    static bool OutputAudible(IOutput device)
    {
        object? meter=null,volume=null;
        try{
            Guid id=typeof(IMeter).GUID;
            device.Activate(ref id,23,IntPtr.Zero,out meter);
            ((IMeter)meter).Peak(out float peak);
            if(peak<.00001f)return false;
            id=typeof(IVolume).GUID;
            device.Activate(ref id,23,IntPtr.Zero,out volume);
            var output=(IVolume)volume;
            output.Muted(out bool muted);
            output.Scalar(out float level);
            return !muted && level>0;
        }finally{
            if(volume!=null)Marshal.ReleaseComObject(volume);
            if(meter!=null)Marshal.ReleaseComObject(meter);
        }
    }
    static Playback InspectSessions(IOutput device,bool capture,HashSet<uint> inputs,string? previous)
    {
        var iid=typeof(ISessionManager).GUID;
        device.Activate(ref iid,23,IntPtr.Zero,out var manager);
        ISessions? sessions=null;
        try{
            ((ISessionManager)manager).List(out sessions);
            sessions.Count(out int count);
            string? retained=null,playing=null;
            for(int i=0;i<count;i++){
                object? raw=null;
                try{
                    sessions.Get(i,out raw);
                    var control=(ISession)raw;
                    control.State(out int state);
                    if(state!=1)continue;
                    control.Pid(out uint pid);
                    if(pid==0)continue;
                    if(capture){inputs.Add(pid);continue;}
                    if(inputs.Contains(pid))return new(false,null,true);
                    control.Instance(out string key);
                    if(key==previous)retained=key;
                    ((IMeter)control).Peak(out float level);
                    if(level>=.00001f)playing=key;
                }catch(Exception e) when(e is COMException or InvalidCastException){}
                finally{if(raw!=null)Marshal.ReleaseComObject(raw);}
            }
            return new(false,playing??retained);
        }finally{
            if(sessions!=null)Marshal.ReleaseComObject(sessions);
            Marshal.ReleaseComObject(manager);
        }
    }
    [ComImport,Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEndpoints{
        void Count(out int count);
        void Item(int index,out IOutput device);
    }
    [ComImport,Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISessionManager{
        void Control();void Volume();void List(out ISessions sessions);
    }
    [ComImport,Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISessions{
        void Count(out int count);
        void Get(int index,[MarshalAs(UnmanagedType.IUnknown)]out object raw);
    }
    [ComImport,Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISession{
        void State(out int state);
        void Name();void SetName();void Icon();void SetIcon();void Group();void SetGroup();
        void Register();void Unregister();void Identifier();
        void Instance([MarshalAs(UnmanagedType.LPWStr)]out string key);
        void Pid(out uint pid);
    }
    [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevices{
        void Enumerate(int flow,int mask,out IEndpoints devices);
        void Default(int flow,int role,out IOutput device);
    }
    [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IOutput{
        void Activate(ref Guid id,int context,IntPtr args,[MarshalAs(UnmanagedType.IUnknown)]out object obj);
    }
    [ComImport,Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMeter{void Peak(out float peak);}
    [ComImport,Guid("5CDF2C82-841E-4546-9722-0CF74078229A"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IVolume{
        void Register();void Unregister();void Channels();void SetDb();void SetScalar();void Db();
        void Scalar(out float level);
        void SetChannelDb();void SetChannelScalar();void ChannelDb();void ChannelScalar();void SetMute();
        void Muted([MarshalAs(UnmanagedType.Bool)]out bool muted);
    }
}
