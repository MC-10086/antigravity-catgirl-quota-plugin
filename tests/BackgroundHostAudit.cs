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
    [DllImport("user32")] static extern IntPtr GetDesktopWindow();
    [DllImport("user32")] static extern IntPtr GetParent(IntPtr window);
    internal static void Run(){
        var cls=new WindowClass{name="Chrome_WidgetWin_1",proc=DefWindowProc,instance=Marshal.GetHINSTANCE(typeof(BackgroundHostAudit).Module)};
        if(RegisterClass(ref cls)==0)throw new Exception("Could not register test host class");
        var host=IntPtr.Zero;var popup=IntPtr.Zero;
        try{
            host=CreateWindowEx(0,cls.name,"Quota test frame",0x00cf0000,-8000,-8000,700,500,IntPtr.Zero,IntPtr.Zero,cls.instance,IntPtr.Zero);
            popup=CreateWindowEx(0,"STATIC","Test popup",unchecked((int)0x80000000),-8000,-8000,20,20,host,IntPtr.Zero,cls.instance,IntPtr.Zero);
            if(host==IntPtr.Zero || popup==IntPtr.Zero)throw new Exception("Could not create background test windows");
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
                ShowWindow(popup,4);widget.FollowWindow(popup);
                if(IsWindowVisible(child.Handle))throw new Exception("Widget visible during host popup");
                ShowWindow(popup,0);
                ShowWindow(host,7);widget.FollowWindow(GetDesktopWindow());
                if(IsWindowVisible(child.Handle))throw new Exception("Widget visible while host is minimized");
                ShowWindow(host,4);widget.FollowWindow(GetDesktopWindow());
                if(!IsWindowVisible(child.Handle) || GetParent(child.Handle)!=host)throw new Exception("Background restore did not restore widget");
            }
        }finally{
            if(popup!=IntPtr.Zero)DestroyWindow(popup);
            if(host!=IntPtr.Zero)DestroyWindow(host);
            UnregisterClass(cls.name,cls.instance);GC.KeepAlive(cls.proc);
        }
    }
}
