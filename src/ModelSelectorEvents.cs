using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Automation;

internal sealed class ModelSelectorEvents {
    // The UI dispatcher queues host changes. Register and unregister serially on
    // the thread pool so a provider call cannot stall dragging or rendering.
    Task changes=Task.FromResult(0);
    AutomationElement root;
    AutomationPropertyChangedEventHandler handler;

    internal static string ModelName(string label){
        const string prefix="Select model, current:";
        return label!=null && label.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)
            ?label.Substring(prefix.Length).Trim():null;
    }
    internal Task Watch(IntPtr window,Action<string> changed){
        changes=changes.ContinueWith(previous=>{
            if(root!=null){
                try{Automation.RemoveAutomationPropertyChangedEventHandler(root,handler);}
                catch(ElementNotAvailableException){}catch(InvalidOperationException){}catch(COMException){}
                root=null;handler=null;
            }
            if(window==IntPtr.Zero)return;
            try{
                var target=AutomationElement.FromHandle(window);
                AutomationPropertyChangedEventHandler listener=(sender,e)=>{
                    string name=ModelName(e.NewValue as string);
                    if(string.IsNullOrWhiteSpace(name))return;
                    var button=sender as AutomationElement;
                    if(button==null)return;
                    try{
                        var props=button.Cached;
                        if(props.ControlType==ControlType.Button && props.IsEnabled && !props.IsOffscreen)changed(name);
                    }catch(ElementNotAvailableException){}catch(InvalidOperationException){}catch(COMException){}
                };
                var cache=new CacheRequest();
                cache.Add(AutomationElement.ControlTypeProperty);
                cache.Add(AutomationElement.IsEnabledProperty);
                cache.Add(AutomationElement.IsOffscreenProperty);
                using(cache.Activate())Automation.AddAutomationPropertyChangedEventHandler(target,
                    TreeScope.Descendants,listener,AutomationElement.NameProperty);
                root=target;handler=listener;
            }catch(ElementNotAvailableException){}catch(InvalidOperationException){}catch(ArgumentException){}catch(COMException){}
        },TaskScheduler.Default);
        return changes;
    }
}
