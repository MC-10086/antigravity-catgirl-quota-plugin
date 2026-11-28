using System;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

internal static class BubbleIdleAudit {
    const BindingFlags Private=BindingFlags.NonPublic|BindingFlags.Instance;
    static void Pump(int milliseconds){
        var frame=new DispatcherFrame();
        var stop=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(milliseconds)};
        stop.Tick+=(s,e)=>{stop.Stop();frame.Continue=false;};
        stop.Start();Dispatcher.PushFrame(frame);
    }
    static void Until(Func<bool> done){
        var clock=Stopwatch.StartNew();
        while(!done() && clock.ElapsedMilliseconds<3000)Pump(15);
        if(!done())throw new Exception("Expected updated balance did not appear");
    }
    internal static void Run(){
        var type=typeof(Widget);
        int reads=0;
        string signalName=@"Local\QuotaBuddy-Test-"+Guid.NewGuid().ToString("N");
        using(var finishOld=new ManualResetEventSlim())
        using(var widget=new Widget(signalName,window=>{
            int read=Interlocked.Increment(ref reads);
            if(read==1)finishOld.Wait(3000);
            return new Quota.Balance{Groups=Quota.Groups("{\"response\":{\"buckets\":[{\"bucketId\":\"weekly\",\"remainingAmount\":"+read+"}]}}")};
        }))
        using(var signal=EventWaitHandle.OpenExisting(signalName)){
            ((DispatcherTimer)type.GetField("tick",Private).GetValue(widget)).Stop();
            var idle=(DispatcherTimer)type.GetField("bubbleIdle",Private).GetValue(widget);
            if(idle.Interval!=TimeSpan.FromSeconds(5))throw new Exception("Idle duration");
            var bubble=(Grid)type.GetField("bubble",Private).GetValue(widget);
            var content=(Viewbox)type.GetField("bubbleContent",Private).GetValue(widget);
            var query=type.GetMethod("Query",Private);
            Func<string> amount=()=>{
                var card=content.Child as StackPanel;
                if(card==null)return null;
                var rows=(StackPanel)card.Children[1];
                return ((TextBlock)((DockPanel)rows.Children[0]).Children[0]).Text;
            };
            query.Invoke(widget,null);
            Until(()=>Volatile.Read(ref reads)==1);
            signal.Set();
            type.GetMethod("UpdateVisibleBalance",Private).Invoke(widget,new object[]{false});
            Until(()=>amount()=="2");
            finishOld.Set();Pump(80);
            if(amount()!="2")throw new Exception("Late query replaced post-turn balance");
            type.GetMethod("Collapse",Private).Invoke(widget,null);
            signal.Set();
            query.Invoke(widget,null); // Click before the next foreground tick.
            Until(()=>amount()=="3");
            type.GetMethod("ShowNotice",Private).Invoke(widget,new object[]{"通知"});
            signal.Set();
            type.GetMethod("UpdateVisibleBalance",Private).Invoke(widget,new object[]{false});
            Until(()=>Volatile.Read(ref reads)==4);
            Pump(50);
            if(!(content.Child is TextBlock) || ((TextBlock)content.Child).Text!="通知")
                throw new Exception("A background balance refresh overwrote a status notice");
            type.GetMethod("ArmBubbleIdle",Private).Invoke(widget,new object[]{TimeSpan.FromMilliseconds(600)});
            Pump(250);
            bubble.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice,Environment.TickCount,120){RoutedEvent=Mouse.PreviewMouseWheelEvent});
            Pump(450);
            var lifetime=(Stopwatch)type.GetField("lifetime",Private).GetValue(widget);
            var remaining=(TimeSpan)type.GetField("idleDeadline",Private).GetValue(widget)-lifetime.Elapsed;
            if(bubble.Visibility!=Visibility.Visible || remaining<TimeSpan.FromSeconds(3) || remaining>TimeSpan.FromSeconds(5))
                throw new Exception("Scroll must extend the idle deadline");
            type.GetField("usageBubble",Private).SetValue(widget,true);
            type.GetMethod("ArmBubbleIdle",Private).Invoke(widget,new object[]{TimeSpan.FromMilliseconds(500)});
            type.GetMethod("SuspendBubble",Private).Invoke(widget,null);
            type.GetField("shown",Private).SetValue(widget,true);
            type.GetField("checkingApproval",Private).SetValue(widget,true);
            type.GetMethod("CheckActivity",Private).Invoke(widget,null);
            if(bubble.Visibility!=Visibility.Visible || idle.Interval>TimeSpan.FromMilliseconds(500))
                throw new Exception("Resumed notice must keep its remaining idle time");
            Until(()=>bubble.Visibility==Visibility.Collapsed);
            if(idle.IsEnabled)throw new Exception("Collapsed bubble should stop its timer");
        }
    }
}
