using System;
using System.Windows.Threading;

internal sealed class PointerSounds {
    internal const int HoldMilliseconds=120;
    readonly DispatcherTimer hold=new DispatcherTimer(DispatcherPriority.Input);
    readonly Action<string,string> play;
    readonly MascotMedia media;
    readonly CustomSounds sounds;
    bool customGesture;
    string tap,press,release;
    int started;
    bool active,holding;

    internal PointerSounds(MascotMedia media,Action<string,string> play,CustomSounds sounds=null){
        this.media=media;this.play=play;this.sounds=sounds;
        hold.Tick+=(s,e)=>StartHold();
    }
    internal void Down(int timestamp){
        Cancel();
        active=true;started=timestamp;
        customGesture=sounds!=null && sounds.Enabled;
        if(customGesture){
            release=sounds.Release==null?null:sounds.Release.Path;
            if(sounds.Press!=null)play(sounds.Press.Path,null);
            return;
        }
        tap=media.TapSoundPath;press=media.PressSoundPath;release=media.ClickSoundPath;
        if(tap==null)StartHold();
        else{
            // Measure from the Windows input event, including time already spent dispatching it.
            uint elapsed=unchecked((uint)(Environment.TickCount-timestamp));
            hold.Interval=TimeSpan.FromMilliseconds(elapsed>=HoldMilliseconds?1:HoldMilliseconds-(int)elapsed);
            hold.Start();
        }
    }
    internal void StartHold(){
        hold.Stop();
        if(!active || holding || customGesture)return;
        holding=true;
        if(press!=null)play(press,media.DefaultPressSound);
    }
    internal void Up(int timestamp,bool dragging){
        if(!active)return;
        if(customGesture){
            if(release!=null)play(release,null);
            Cancel();return;
        }
        if(dragging || unchecked((uint)(timestamp-started))>=HoldMilliseconds)StartHold();
        if(!holding)play(tap,media.DefaultTapSound);
        else if(release!=null && (!dragging || press!=null))play(release,media.DefaultClickSound);
        Cancel();
    }
    internal void Cancel(){
        hold.Stop();active=false;holding=false;
    }
}
