using System;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;

internal static class BackgroundHostAudit {
    delegate IntPtr WndProc(IntPtr window,uint message,IntPtr wParam,IntPtr lParam);
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct WindowClass {
        public uint style;public WndProc proc;public int classBytes,windowBytes;
        public IntPtr instance,icon,cursor,background;public string menu,name;
    }
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern ushort RegisterClass(ref WindowClass cls);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern bool UnregisterClass(string cls,IntPtr instance);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern IntPtr DefWindowProc(IntPtr w,uint m,IntPtr a,IntPtr b);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern IntPtr CreateWindowEx(int ex,string cls,string title,int style,
        int x,int y,int width,int height,IntPtr owner,IntPtr menu,IntPtr instance,IntPtr param);
    [DllImport("user32")] static extern bool DestroyWindow(IntPtr window);
    [DllImport("user32")] static extern bool ShowWindow(IntPtr window,int command);
    [DllImport("user32")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32")] static extern bool IsWindowEnabled(IntPtr window);
    [DllImport("user32")] static extern bool EnableWindow(IntPtr window,bool enable);
    [DllImport("user32")] static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int cx,int cy,uint flags);
    [DllImport("user32")] static extern IntPtr GetWindow(IntPtr window,uint relation);
    [DllImport("user32")] static extern IntPtr GetDesktopWindow();
    [DllImport("user32")] static extern IntPtr GetParent(IntPtr window);
    internal static void Run(){
        var cls=new WindowClass{name="Chrome_WidgetWin_1",proc=DefWindowProc,instance=Marshal.GetHINSTANCE(typeof(BackgroundHostAudit).Module)};
        if(RegisterClass(ref cls)==0)throw new Exception("Could not register test host class");
        var host=IntPtr.Zero;var popup=IntPtr.Zero;var sibling=IntPtr.Zero;var hiddenSibling=IntPtr.Zero;
        try{
            host=CreateWindowEx(0,cls.name,"Quota test frame",0x00cf0000,-8000,-8000,700,500,IntPtr.Zero,IntPtr.Zero,cls.instance,IntPtr.Zero);
            popup=CreateWindowEx(0,"STATIC","Test popup",unchecked((int)0x80000000),-8000,-8000,20,20,host,IntPtr.Zero,cls.instance,IntPtr.Zero);
            sibling=CreateWindowEx(0,"STATIC","Render child",0x50000000,0,0,700,500,host,IntPtr.Zero,cls.instance,IntPtr.Zero);
            hiddenSibling=CreateWindowEx(0,"STATIC","Hidden child",0x40000000,0,0,10,10,host,IntPtr.Zero,cls.instance,IntPtr.Zero);
            if(host==IntPtr.Zero || popup==IntPtr.Zero || sibling==IntPtr.Zero || hiddenSibling==IntPtr.Zero)
                throw new Exception("Could not create background test windows");
            ShowWindow(host,4);
            using(var widget=new Widget(null,w=>new Quota.Balance{Error="test"}))
            using(var process=Process.GetCurrentProcess()){
                const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
                ((DispatcherTimer)typeof(Widget).GetField("tick",flags).GetValue(widget)).Stop();
                typeof(Widget).GetField("nextDiscovery",flags).SetValue(widget,TimeSpan.MaxValue);
                widget.Attach(host,process.Id);
                var child=HwndSource.FromVisual(widget) as HwndSource;
                widget.FollowWindow(GetDesktopWindow());
                if(!IsWindowVisible(child.Handle) || GetParent(child.Handle)!=host)throw new Exception("Lost attached widget on desktop click");
                // Simulate Chromium raising Chrome_RenderWidgetHostHWND above our child window.
                SetWindowPos(sibling,IntPtr.Zero,0,0,0,0,0x0013);
                if(GetWindow(child.Handle,3)==IntPtr.Zero)throw new Exception("Test setup failed to bury widget below sibling");
                widget.FollowWindow(GetDesktopWindow());
                if(GetWindow(child.Handle,3)!=IntPtr.Zero)throw new Exception("Buried widget did not recover top Z-order");
                // Hidden siblings above the widget do not intercept clicks and need not be reordered.
                SetWindowPos(hiddenSibling,IntPtr.Zero,0,0,0,0,0x0013);
                widget.FollowWindow(GetDesktopWindow());
                if(GetWindow(child.Handle,3)!=hiddenSibling)throw new Exception("Hidden sibling above widget triggered unnecessary Z-order churn");
                // Externally disabled or hidden surface must self-heal.
                EnableWindow(child.Handle,false);
                ShowWindow(child.Handle,0);
                widget.FollowWindow(GetDesktopWindow());
                if(!IsWindowEnabled(child.Handle) || !IsWindowVisible(child.Handle))throw new Exception("Disabled or externally hidden widget did not self-heal");
                // Stuck pressed state without capture must clear automatically.
                typeof(Widget).GetField("pressed",flags).SetValue(widget,true);
                typeof(Widget).GetField("dragging",flags).SetValue(widget,true);
                widget.FollowWindow(GetDesktopWindow());
                if((bool)typeof(Widget).GetField("pressed",flags).GetValue(widget) ||
                   (bool)typeof(Widget).GetField("dragging",flags).GetValue(widget))
                    throw new Exception("Stuck pressed state did not self-heal");
                // Environment wake/unlock/display change must cleanly reattach the layered child surface
                // while preserving the active model skin on the same host.
                widget.SetSelectedModel("Gemini 4 Argon High");
                var portrait=(System.Windows.Controls.Image)((System.Windows.Controls.Button)((System.Windows.Controls.Canvas)widget.Child).Children[0]).Content;
                var argonSource=portrait.Source;
                typeof(Widget).GetField("reattachNeeded",flags).SetValue(widget,true);
                widget.FollowWindow(GetDesktopWindow());
                var refreshed=HwndSource.FromVisual(widget) as HwndSource;
                if(refreshed==null || refreshed==child || !child.IsDisposed || !IsWindowVisible(refreshed.Handle) ||
                   GetParent(refreshed.Handle)!=host || GetWindow(refreshed.Handle,3)!=IntPtr.Zero)
                    throw new Exception("Environment recovery did not recreate a healthy topmost child");
                if(!ReferenceEquals(portrait.Source,argonSource) ||
                   !Equals(typeof(Widget).GetField("currentModel",flags).GetValue(widget),"Gemini 4 Argon High"))
                    throw new Exception("Same-host environment reattach must preserve the current model skin");
                child=refreshed;
                ShowWindow(popup,4);widget.FollowWindow(popup);
                if(IsWindowVisible(child.Handle))throw new Exception("Widget visible during host popup");
                ShowWindow(popup,0);
                ShowWindow(host,7);widget.FollowWindow(GetDesktopWindow());
                if(IsWindowVisible(child.Handle))throw new Exception("Widget visible while host is minimized");
                ShowWindow(host,4);widget.FollowWindow(GetDesktopWindow());
                if(!IsWindowVisible(child.Handle) || GetParent(child.Handle)!=host)throw new Exception("Background restore did not restore widget");
            }
        }finally{
            if(hiddenSibling!=IntPtr.Zero)DestroyWindow(hiddenSibling);
            if(sibling!=IntPtr.Zero)DestroyWindow(sibling);
            if(popup!=IntPtr.Zero)DestroyWindow(popup);
            if(host!=IntPtr.Zero)DestroyWindow(host);
            UnregisterClass(cls.name,cls.instance);GC.KeepAlive(cls.proc);
        }
    }
}
