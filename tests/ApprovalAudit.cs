using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;

internal static class ApprovalAudit {
    internal static void Run(){
        if(ApprovalPrompt.ActionKind("Allow (notifications)")!=0 || ApprovalPrompt.ActionKind("Allow once (Alt+Enter)")!=1 ||
           ApprovalPrompt.ActionKind("拒绝（Esc）")!=-1 || ApprovalPrompt.ActionKind("Allow for this project")!=1)
            throw new Exception("Approval actions must distinguish shortcuts from ordinary button descriptions");

        var actions=new Canvas();
        var allow=new Button{Content="Allow",Width=72,Height=25};
        var deny=new Button{Content="Deny",Width=72,Height=25};
        // The Allow half of a split control can have an extra accessible parent.
        var splitControl=new GroupBox{Content=allow};
        actions.Children.Add(splitControl);actions.Children.Add(deny);
        Canvas.SetLeft(splitControl,5);Canvas.SetLeft(deny,98);
        var window=new Window{Content=new GroupBox{Header="Actions",Content=actions},Title="Quota Buddy approval audit",
            Width=280,Height=230,ShowInTaskbar=false,ShowActivated=false,WindowStartupLocation=WindowStartupLocation.CenterScreen};
        try{
            window.Show();
            CheckModelEvent(window,allow);
            foreach(int denyRow in new[]{0,145}){
                Canvas.SetTop(deny,denyRow);
                window.UpdateLayout();
                var handle=new WindowInteropHelper(window).Handle;
                var task=Task.Run(()=>ApprovalPrompt.IsWaiting(handle));
                var limit=Stopwatch.StartNew();
                while(!task.IsCompleted && limit.ElapsedMilliseconds<5000){
                    var frame=new DispatcherFrame();
                    var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(20)};
                    timer.Tick+=(s,e)=>{timer.Stop();frame.Continue=false;};
                    timer.Start();Dispatcher.PushFrame(frame);
                }
                if(!task.IsCompleted || task.GetAwaiter().GetResult()!=(denyRow==0))
                    throw new Exception("Approval buttons in distant rows must not be paired through a shared group");
            }
        }finally{window.Close();}
    }
    static void WaitFor(Task task){
        var limit=Stopwatch.StartNew();
        while(!task.IsCompleted && limit.ElapsedMilliseconds<5000){
            var frame=new DispatcherFrame();
            var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(15)};
            timer.Tick+=(s,e)=>{timer.Stop();frame.Continue=false;};
            timer.Start();Dispatcher.PushFrame(frame);
        }
        if(!task.IsCompleted)throw new Exception("Timed out waiting for model selector event");
        task.GetAwaiter().GetResult();
    }
    static void CheckModelEvent(Window window,Button button){
        var events=new ModelSelectorEvents();
        var received=new TaskCompletionSource<string>();
        try{
            WaitFor(events.Watch(new WindowInteropHelper(window).Handle,model=>received.TrySetResult(model)));
            const string label="Select model, current: Gemini 4 Hydrogen Medium";
            var peer=System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(button);
            System.Windows.Automation.AutomationProperties.SetName(button,label);
            peer.RaisePropertyChangedEvent(System.Windows.Automation.AutomationElementIdentifiers.NameProperty,"Allow",label);
            WaitFor(received.Task);
            if(received.Task.Result!="Gemini 4 Hydrogen Medium")throw new Exception("Wrong model event");
        }finally{
            WaitFor(events.Watch(IntPtr.Zero,null));
            button.ClearValue(System.Windows.Automation.AutomationProperties.NameProperty);
        }
    }
}
