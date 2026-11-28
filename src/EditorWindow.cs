using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

internal class EditorWindow : Window {
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);
    protected EditorWindow(ResourceDictionary theme,bool dark){
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        FontFamily=new FontFamily("Segoe UI, Microsoft YaHei UI");FontSize=13;
        UseLayoutRounding=true;
        if(SystemParameters.HighContrast)return;
        Resources.MergedDictionaries.Add(theme);
        SetResourceReference(BackgroundProperty,"EditorCanvas");
        SetResourceReference(ForegroundProperty,"MenuInk");
        SourceInitialized+=(s,e)=>{
            int value=dark?1:0;
            DwmSetWindowAttribute(new WindowInteropHelper(this).Handle,20,ref value,sizeof(int));
        };
    }
}
