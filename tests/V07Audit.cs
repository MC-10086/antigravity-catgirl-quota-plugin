using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

internal static class V07Audit {
    const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;

    static void Check(bool condition,string message){
        if(!condition)throw new Exception("V07Audit failed: "+message);
    }

    static string WritePaddedPng(string path,int w,int h,int x0,int y0,int x1,int y1,Color fill){
        int stride=w*4;
        byte[] pixels=new byte[stride*h];
        for(int y=y0;y<=y1;y++){
            for(int x=x0;x<=x1;x++){
                int idx=y*stride+x*4;
                pixels[idx]=fill.B;pixels[idx+1]=fill.G;pixels[idx+2]=fill.R;pixels[idx+3]=fill.A;
            }
        }
        var wb=BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,pixels,stride);
        var enc=new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(wb));
        using(var fs=File.Create(path))enc.Save(fs);
        return path;
    }

    static void TestCustomSkinsAutoCropAndLifecycle(){
        string dir=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"qb-v07-skins-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try{
            string srcIdle=WritePaddedPng(System.IO.Path.Combine(dir,"raw.png"),64,64,10,12,41,49,Colors.Orange);
            string srcPressed=WritePaddedPng(System.IO.Path.Combine(dir,"raw.pressed.png"),64,64,12,16,39,47,Colors.DeepPink);
            string skinsDir=System.IO.Path.Combine(dir,"skins");
            string err;
            var imported=CustomSkins.ImportPng(skinsDir,"橘猫测试",srcIdle,srcPressed,"*",out err);
            Check(imported!=null && err==null,"import valid transparent PNG succeeds");
            Check(imported.SourceWidth==64 && imported.SourceHeight==64,"records source dimensions");
            Check(imported.CroppedWidth==32 && imported.CroppedHeight==38,"auto Alpha crop trims transparent margins exactly (32x38)");
            Check(File.Exists(System.IO.Path.Combine(imported.FolderPath,"skin.json")),"generates skin.json manifest");

            var loaded=CustomSkins.LoadAll(skinsDir);
            Check(loaded.Count==1 && loaded[0].Name=="橘猫测试" && loaded[0].PressedPath!=null,"LoadAll discovers imported skin pack with pressed frame");

            string assets=System.IO.Path.GetFullPath(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@"..\assets"));
            var img=new Image();
            var media=new MascotMedia(assets,img);
            media.ReloadCustomSkins(skinsDir);
            Check(media.HasCustomSkin(imported.Key),"MascotMedia indexes custom skin key");
            media.Select(null,imported.Key);
            var idleSrc=img.Source as BitmapSource;
            Check(idleSrc!=null && idleSrc.PixelWidth==32 && idleSrc.PixelHeight==38,"selecting custom skin renders auto-cropped idle bitmap");
            media.SetPressed(true);
            var pressSrc=img.Source as BitmapSource;
            Check(pressSrc!=null && pressSrc.PixelWidth==32 && pressSrc.PixelHeight==38,"same-canvas pressed frame aligns to union Alpha bounds (zero jitter)");
            media.SetPressed(false);
            Check(ReferenceEquals(img.Source,idleSrc),"releasing restores custom idle bitmap");

            // Loose Chinese-named PNG dropped directly into skinsDir
            string looseCn=WritePaddedPng(System.IO.Path.Combine(skinsDir,"小橘猫.png"),48,48,8,8,31,39,Colors.Gold);
            var withCn=CustomSkins.LoadAll(skinsDir);
            Check(withCn.Any(s=>s.Name=="小橘猫" && s.IdlePath==looseCn),"LoadAll discovers loose Unicode/Chinese PNG directly in skins folder");
            Check(CustomSkins.Remove(skinsDir,"小橘猫") && !File.Exists(looseCn),"Remove deletes loose Unicode skin cleanly");

            // Invalid inputs and traversal rejection
            string badErr;
            File.WriteAllText(System.IO.Path.Combine(dir,"corrupt.png"),"not-a-png");
            Check(CustomSkins.ImportPng(skinsDir,"坏图",System.IO.Path.Combine(dir,"corrupt.png"),null,"",out badErr)==null && badErr!=null,"rejects corrupt PNG");
            Check(!CustomSkins.Remove(skinsDir,"../escape"),"rejects path traversal on Remove");
            Check(CustomSkins.Remove(skinsDir,imported.Id),"removes imported skin pack cleanly");
            Check(CustomSkins.LoadAll(skinsDir).Count==0,"skin list is empty after removal");
        }finally{
            if(Directory.Exists(dir))Directory.Delete(dir,true);
        }
    }

    static void TestMultiSessionAndBoard(){
        Check(MultiSession.ShortTitle("catgirl-plugin — Google Antigravity")=="catgirl-plugin","ShortTitle strips Google Antigravity suffix");
        Check(MultiSession.ShortTitle("my-app - Antigravity")=="my-app","ShortTitle strips Antigravity suffix");
        Check(MultiSession.ShortTitle("   ")=="Antigravity 窗口","ShortTitle handles blank title");

        string dir=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"qb-v07-turns-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try{
            var now=DateTime.UtcNow;
            string t1=System.IO.Path.Combine(dir,Guid.NewGuid().ToString("N")+".turn");
            string t2=System.IO.Path.Combine(dir,Guid.NewGuid().ToString("N")+".turn");
            string tClosed=System.IO.Path.Combine(dir,Guid.NewGuid().ToString("N")+".turn");
            File.WriteAllText(t1,"{\"Closed\":false,\"Waiting\":false,\"ServerPid\":0}");
            File.WriteAllText(t2,"{\"Closed\":false,\"Waiting\":true,\"ServerPid\":0}");
            File.WriteAllText(tClosed,"{\"Closed\":true,\"Waiting\":false,\"ServerPid\":0}");
            Check(TurnUsage.CountActiveTurns(dir,now,0)==2,"CountActiveTurns counts active open/waiting turns and ignores closed turn");
        }finally{
            if(Directory.Exists(dir))Directory.Delete(dir,true);
        }

        // Session board activation callback test
        IntPtr activated=IntPtr.Zero;
        var wins=new List<MultiSession.WindowEntry>{
            new MultiSession.WindowEntry{Handle=new IntPtr(101),Title="refactor-auth",WaitingApproval=true,IsCurrent=false},
            new MultiSession.WindowEntry{Handle=new IntPtr(202),Title="main-chat",WaitingApproval=false,IsCurrent=true}
        };
        var board=BalanceCard.BuildSessionBoard(2,wins,h=>activated=h);
        Check(board.Children.Count>=3,"SessionBoard renders header and window rows");
        var firstRow=board.Children[1] as Border;
        Check(firstRow!=null,"first window row is clickable Border");
        firstRow.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,System.Windows.Input.MouseButton.Left){
            RoutedEvent=UIElement.MouseLeftButtonUpEvent
        });
        Check(activated==new IntPtr(101),"clicking approval row triggers window activation callback with target HWND");
    }

    static void TestMiniPeekAndSettingsWindow(){
        string dir=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"qb-v07-ui-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try{
            // Persist new AlertSettings fields
            string alertsFile=System.IO.Path.Combine(dir,"alerts.txt");
            var cfg=new AlertSettings{MiniPeek=true,MultiSession=false,ShowAllModels=true};
            cfg.Save(alertsFile);
            var reloaded=AlertSettings.Load(alertsFile);
            Check(reloaded.MiniPeek && !reloaded.MultiSession && reloaded.ShowAllModels,"AlertSettings persists MiniPeek and MultiSession cleanly");

            string pref=System.IO.Path.Combine(dir,"appearance.txt");
            using(var widget=new Widget(null,w=>new Quota.Balance{Error="test"},pref)){
                var type=typeof(Widget);
                ((DispatcherTimer)type.GetField("tick",Private).GetValue(widget)).Stop();
                type.GetField("shown",Private).SetValue(widget,true);

                // Enable Mini Peek via context menu item
                var menu=(ContextMenu)type.GetField("sizeMenu",Private).GetValue(widget);
                var miniItem=menu.Items.OfType<MenuItem>().Single(m=>Equals(m.Header,"边缘迷你探头"));
                miniItem.IsChecked=true;
                miniItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

                var peek=(TranslateTransform)type.GetField("portraitPeek",Private).GetValue(widget);
                var badgeOffset=(TranslateTransform)type.GetField("workingBadgeOffset",Private).GetValue(widget);
                var btn=(Button)type.GetField("button",Private).GetValue(widget);
                var pill=(Border)type.GetField("miniQuotaPill",Private).GetValue(widget);
                var pillText=(TextBlock)type.GetField("miniQuotaText",Private).GetValue(widget);
                Check(widget.ShouldCollapseMiniPeek(),"MiniPeek collapses when idle and shown");
                Check(peek.Y>40 && badgeOffset.Y>20 && btn.ClipToBounds && pill.Visibility==Visibility.Visible,
                    "bottom-ear peek shifts portrait and working badge down with bottom clip and shows micro quota pill");

                // Top-edge dock must not flat-clip in mid-air
                var dock=(EdgeDock)type.GetField("dock",Private).GetValue(widget);
                dock.Restore("Top",0.5);
                Check(!widget.ShouldCollapseMiniPeek(),"top-edge dock suppresses bottom-ear clipping");
                dock.Restore("Right",1.0);
                Check(widget.ShouldCollapseMiniPeek(),"bottom-right dock restores mini peek");

                // Disabling MultiSession clears stale otherWaitingCount so MiniPeek isn't stuck open
                type.GetField("otherWaitingCount",Private).SetValue(widget,1);
                Check(!widget.ShouldCollapseMiniPeek(),"other window waiting approval temporarily keeps mascot visible");

                // Feed low quota -> updates micro quota pill text
                var g=new Quota.Group{Name="Gemini"};
                g.Entries.Add(new Quota.Entry{Id="5h",Window="FIVE_HOURS",Label="Five hour",Value="12%",Fraction=0.12m});
                g.Entries.Add(new Quota.Entry{Id="wk",Window="WEEKLY",Label="Weekly",Value="88%",Fraction=0.88m});
                widget.HandleQuotaGroups(new List<Quota.Group>{g});
                Check(pillText.Text=="12% | 88%","mini quota pill updates with live 5h/weekly percentages");

                // Hovering expands smoothly back to Y=0
                type.GetMethod("SetMiniHover",Private).Invoke(widget,new object[]{true});
                Check(!widget.ShouldCollapseMiniPeek() && Math.Abs(peek.Y)<0.5 && !btn.ClipToBounds && pill.Visibility==Visibility.Collapsed,
                    "hovering expands full portrait flush to corner and hides micro pill");

                // Multi-session badge updates with concurrent turn count
                widget.SetActiveTurnCount(3);
                var countTxt=(TextBlock)type.GetField("workingCountText",Private).GetValue(widget);
                var badge=(Border)type.GetField("workingBadge",Private).GetValue(widget);
                Check(countTxt.Visibility==Visibility.Visible && countTxt.Text=="3 任务" && badge.IsHitTestVisible,
                    "multi-session badge displays active count and becomes clickable");

                // Open Settings Center via context menu and test all 4 tabs + live sync
                var settingsItem=menu.Items.OfType<MenuItem>().Single(m=>Equals(m.Header,"设置中心…"));
                settingsItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                var sw=(SettingsWindow)type.GetField("settingsWindow",Private).GetValue(widget);
                Check(sw!=null && sw.IsVisible,"clicking 设置中心… opens SettingsWindow");
                for(int i=0;i<4;i++)sw.SelectTab(i);

                var chkMulti=(CheckBox)typeof(SettingsWindow).GetField("chkMultiSession",Private).GetValue(sw);
                chkMulti.IsChecked=false;
                Check((int)type.GetField("otherWaitingCount",Private).GetValue(widget)==0,"disabling MultiSession clears otherWaitingCount");

                var chkMini=(CheckBox)typeof(SettingsWindow).GetField("chkMiniPeek",Private).GetValue(sw);
                chkMini.IsChecked=false;
                Check(!AlertSettings.Load(alertsFile).MiniPeek && !miniItem.IsChecked,"toggling MiniPeek inside SettingsWindow persists and syncs menu");

                var zoom=(Slider)typeof(SettingsWindow).GetField("zoomSlider",Private).GetValue(sw);
                zoom.Value=125;
                var wZoom=(Slider)type.GetField("zoomSlider",Private).GetValue(widget);
                Check(Math.Abs(wZoom.Value-125)<0.1,"changing zoom inside SettingsWindow syncs Widget zoom");

                sw.Close();
                Check(type.GetField("settingsWindow",Private).GetValue(widget)==null,"closing SettingsWindow clears reference");
            }
        }finally{
            if(Directory.Exists(dir))Directory.Delete(dir,true);
        }
    }

    internal static void Run(){
        TestCustomSkinsAutoCropAndLifecycle();
        TestMultiSessionAndBoard();
        TestMiniPeekAndSettingsWindow();
        Console.WriteLine("PASS v0.7.0 custom skins auto-Alpha crop, bottom-ear mini peek, multi-session concurrency & SettingsWindow");
    }
}
