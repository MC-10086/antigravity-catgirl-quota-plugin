using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows.Input;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

internal sealed class Widget : Decorator, IDisposable {
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left,Top,Right,Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct POINT {public int X,Y;}
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr w,out RECT r);
    [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr w,ref POINT p);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    delegate bool EnumWindowCallback(IntPtr window,IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowCallback callback,IntPtr data);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr w);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out int pid);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr w,int index);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr w,int command);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr w,IntPtr z,int x,int y,int cx,int cy,uint flags);
    [StructLayout(LayoutKind.Sequential)] struct GuiThreadInfo {
        public int size,flags;
        public IntPtr active,focus,capture,menuOwner,moveSize,caret;
        public RECT caretRect;
    }
    [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint thread,ref GuiThreadInfo info);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr w);
    [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr w);
    [DllImport("user32.dll")] static extern bool EnableWindow(IntPtr w,bool enable);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr w);
    [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr w);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr w);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr w,uint relation);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr w,StringBuilder text,int capacity);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT point);
    readonly EdgeDock dock=new EdgeDock();
    readonly Button button;
    readonly MascotMedia media;
    readonly GestureAudio audio=new GestureAudio();
    readonly PointerSounds pointerSounds;
    readonly ContextMenu sizeMenu=new ContextMenu();
    readonly MenuItem appearanceMenu=new MenuItem{Header="角色形象"};
    readonly MenuItem alertsMenu=new MenuItem{Header="提醒与联动"};
    readonly MenuItem refillToastItem=new MenuItem{Header="额度回满弹窗提醒",IsCheckable=true,IsChecked=true};
    readonly MenuItem approvalAlertItem=new MenuItem{Header="审批提示音与后台通知",IsCheckable=true,IsChecked=true};
    readonly MenuItem workingPulseItem=new MenuItem{Header="干活呼吸与状态角标",IsCheckable=true,IsChecked=true};
    readonly MenuItem showAllModelsItem=new MenuItem{Header="显示全部模型额度",IsCheckable=true,IsChecked=false};
    readonly string appearancePath,layoutPath,alertsPath,refillPath,historyPath,logoPath;
    AlertSettings alerts=new AlertSettings();
    readonly RefillMonitor refillMonitor;
    readonly QuoteBook quotes;
    QuoteEditor quoteEditor;
    readonly CustomSounds customSounds;
    SoundEditor soundEditor;
    UsageWindow usageWindow;
    TimeSpan quoteDeadline;
    bool quoteBubble,loadingLayout;
    string pinnedName,currentModel,savedAppearance,savedLayout;
    readonly Slider zoomSlider=new Slider{
        Minimum=50,Maximum=200,Value=100,Width=105,TickFrequency=5,SmallChange=5,LargeChange=10,
        IsSnapToTickEnabled=true,IsMoveToPointEnabled=true,VerticalAlignment=VerticalAlignment.Center
    };
    readonly ScaleTransform portraitFacing=new ScaleTransform(1,1);
    readonly ScaleTransform pressScale=new ScaleTransform(1,1);
    readonly ScaleTransform breathScale=new ScaleTransform(1,1);
    readonly ScaleTransform bubbleScale=new ScaleTransform(1,1);
    readonly ScaleTransform workingBadgeScale=new ScaleTransform(1,1);
    readonly Border workingBadge;
    const double PressedHeight=0.84, ReboundHeight=1.025, WidthGainPerHeightLost=0.375;
    const int FlipDurationMs=280, FlipSteps=24;
    static readonly DependencyProperty PortraitHeightScaleProperty=DependencyProperty.Register(
        "PortraitHeightScale",typeof(double),typeof(Widget),new PropertyMetadata(1.0,OnPortraitHeightChanged));
    static void OnPortraitHeightChanged(DependencyObject sender,DependencyPropertyChangedEventArgs args) {
        var scale=((Widget)sender).pressScale;
        double height=(double)args.NewValue;
        scale.ScaleX=1+(1-height)*WidthGainPerHeightLost;
        scale.ScaleY=height;
    }
    Point pressAt,grab,mascotAt;
    bool pressed,dragging;
    readonly DispatcherTimer tick=new DispatcherTimer();
    static readonly TimeSpan IdleTimeout=TimeSpan.FromSeconds(5);
    readonly DispatcherTimer bubbleIdle=new DispatcherTimer { Interval=IdleTimeout };
    readonly Stopwatch lifetime=Stopwatch.StartNew();
    TimeSpan idleDeadline,interruptedDeadline;
    readonly EventWaitHandle balanceChanged;
    readonly Func<IntPtr,Quota.Balance> readQuota;
    readonly bool useBuiltInQuotaReader;
    readonly Mutex singleton=new Mutex(false,@"Local\AntigravityQuotaBuddy_v1");
    readonly Canvas layout=new Canvas();
    readonly Grid bubble=new Grid { Width=224, Height=162, HorizontalAlignment=HorizontalAlignment.Right,
        VerticalAlignment=VerticalAlignment.Bottom,Visibility=Visibility.Collapsed};
    readonly TextBlock message=new TextBlock{TextWrapping=TextWrapping.Wrap,FontSize=14,Width=BalanceCard.ContentWidth,
        FontFamily=BalanceCard.BubbleFont,Foreground=BalanceCard.Indigo,TextAlignment=TextAlignment.Center};
    readonly Viewbox bubbleContent;
    readonly Image bubbleOutline;
    readonly Grid textArea=new Grid{Height=118,VerticalAlignment=VerticalAlignment.Top};
    EdgeDock.BubbleTail bubbleTail;
    HwndSource surface;
    IntPtr host;
    int hostPid;
    bool leader,expanded,retry,shown,closedForSession;
    Task<Quota.Balance> inFlight;
    IntPtr queryHost;
    readonly Stopwatch queryAge=new Stopwatch();
    int lastX,lastY,lastWidth,lastHeight;
    Size placedClient;
    Matrix placedScale;
    Point placedAt;
    double placedZoom;
    int generation;
    bool approvalPending,checkingApproval,approvalNotified;
    bool approvalBubble,usageBubble,balanceBubble;
    bool agentWorking,breathingActive,checkingRefill,checkingActive;
    volatile bool reattachNeeded;
    bool envSubscribed;
    string interruptedUsage;
    DateTime nextCheck,nextUiaCheck,nextActiveCheck,nextBgApprovalCheck,nextSayCheck,nextRefillCheck;
    int lastCheckedPid;
    bool lastCheckedIsAntigravity;
    TimeSpan lastPidCheckAt;
    internal bool IsLeader { get { return leader; } }
    static SolidColorBrush ColorOf(string value){
        var brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
        brush.Freeze();
        return brush;
    }
    static Border BuildWorkingBadge(){
        var dots=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
        string[] hexes=new[]{"#2B6EF3","#5B90FF","#8BB9FE"};
        for(int i=0;i<hexes.Length;i++){
            dots.Children.Add(new System.Windows.Shapes.Ellipse{
                Width=4.5,Height=4.5,Fill=ColorOf(hexes[i]),Margin=new Thickness(i==0?0:2.5,0,0,0)
            });
        }
        return new Border{
            Background=ColorOf("#F2FFFFFF"),BorderBrush=ColorOf("#7AB3FF"),BorderThickness=new Thickness(1),
            CornerRadius=new CornerRadius(7),Padding=new Thickness(5.5,3,5.5,3),
            IsHitTestVisible=false,Visibility=Visibility.Collapsed,Child=dots
        };
    }
    public Widget():this(TurnUsage.BalanceChangedName,null,Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"QuotaBuddy","appearance.txt")){}
    internal Widget(string signalName,Func<IntPtr,Quota.Balance> readQuota,string appearancePath=null) {
        this.appearancePath=appearancePath;
        string dataDir=appearancePath==null?null:Path.GetDirectoryName(appearancePath);
        layoutPath=dataDir==null?null:Path.Combine(dataDir,"layout.txt");
        alertsPath=dataDir==null?null:Path.Combine(dataDir,"alerts.txt");
        refillPath=dataDir==null?null:Path.Combine(dataDir,"refill-watch.txt");
        historyPath=dataDir==null?null:Path.Combine(dataDir,"history.jsonl");
        refillMonitor=new RefillMonitor(refillPath);
        quotes=new QuoteBook(dataDir==null?null:Path.Combine(dataDir,"quotes.txt"));
        balanceChanged=new EventWaitHandle(false,EventResetMode.AutoReset,signalName);
        useBuiltInQuotaReader=readQuota==null;
        this.readQuota=readQuota??Quota.Read;
        Focusable=false;
        var assets=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@"..\assets"));
        logoPath=Path.Combine(assets,"logo.png");
        var sheet=new BitmapImage();
        sheet.BeginInit();sheet.CacheOption=BitmapCacheOption.OnLoad;
        sheet.UriSource=new Uri(Path.Combine(assets,"character-sheet.png"));sheet.EndInit();sheet.Freeze();
        RenderOptions.SetBitmapScalingMode(layout,BitmapScalingMode.HighQuality);
        var bubbleArt=new Grid{Width=224,Height=162};
        bubbleOutline=new Image{Source=BuildVectorBubble(),Stretch=Stretch.Fill};
        bubbleArt.Children.Add(bubbleOutline);
        bubbleContent=new Viewbox{Width=BalanceCard.ContentWidth,MaxHeight=83,VerticalAlignment=VerticalAlignment.Center,
            Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,Child=message};
        textArea.Children.Add(bubbleContent);bubbleArt.Children.Add(textArea);
        bubble.RenderTransformOrigin=new Point(0.5,0.85);
        bubble.RenderTransform=bubbleScale;
        bubble.Children.Add(new Viewbox{Child=bubbleArt,Stretch=Stretch.Uniform});
        var portrait=ArtPart(sheet,assets,"character");
        media=new MascotMedia(assets,portrait);
        customSounds=new CustomSounds(dataDir==null?null:Path.Combine(dataDir,"sounds"));
        pointerSounds=new PointerSounds(media,audio.Enqueue,customSounds);
        portrait.RenderTransformOrigin=new Point(0.5,1);
        var transforms=new TransformGroup();
        transforms.Children.Add(portraitFacing);
        transforms.Children.Add(pressScale);
        transforms.Children.Add(breathScale);
        portrait.RenderTransform=transforms;
        portrait.CacheMode=new BitmapCache(2.0);
        workingBadge=BuildWorkingBadge();
        workingBadge.RenderTransform=workingBadgeScale;
        button=new Button{Content=portrait,BorderThickness=new Thickness(0),Padding=new Thickness(0),
            Width=130,Height=128,VerticalAlignment=VerticalAlignment.Bottom,Focusable=false,
            Cursor=System.Windows.Input.Cursors.Hand,HorizontalAlignment=HorizontalAlignment.Right};
        var template=new ControlTemplate(typeof(Button));
        template.VisualTree=new FrameworkElementFactory(typeof(ContentPresenter));button.Template=template;
        System.Windows.Automation.AutomationProperties.SetName(button,"点击查询套餐余额");
        sizeMenu.Items.Add(CreateZoomMenuItem());
        foreach(string name in new string[]{null,"Gemini","Hydrogen","Carbon","Argon"}){
            var item=new MenuItem{Header=name??"跟随模型",Tag=name,IsCheckable=true,IsChecked=name==null,
                Icon=BuildAppearanceIcon(assets,sheet,name)};
            item.Click+=(s,e)=>ChooseAppearance(name);
            appearanceMenu.Items.Add(item);
        }
        sizeMenu.Items.Add(appearanceMenu);
        sizeMenu.Items.Add(new Separator());
        var openUsage=new MenuItem{Header="用量账本与趋势"};
        openUsage.Click+=(s,e)=>OpenUsageWindow();
        sizeMenu.Items.Add(openUsage);
        showAllModelsItem.Click+=(s,e)=>{
            alerts.ShowAllModels=showAllModelsItem.IsChecked;
            alerts.Save(alertsPath);
            inFlight=null;
            nextRefillCheck=DateTime.MinValue;
            if(balanceBubble)LoadBalance();
            else if(shown)ReadBalance();
        };
        sizeMenu.Items.Add(showAllModelsItem);
        var manageQuotes=new MenuItem{Header="管理自动语录"};
        manageQuotes.Click+=(s,e)=>OpenQuoteEditor();
        sizeMenu.Items.Add(manageQuotes);
        var manageSounds=new MenuItem{Header="自定义音效"};
        manageSounds.Click+=(s,e)=>OpenSoundEditor();
        sizeMenu.Items.Add(manageSounds);
        refillToastItem.Click+=(s,e)=>{alerts.RefillToast=refillToastItem.IsChecked;alerts.Save(alertsPath);};
        approvalAlertItem.Click+=(s,e)=>{alerts.ApprovalAlert=approvalAlertItem.IsChecked;alerts.Save(alertsPath);};
        workingPulseItem.Click+=(s,e)=>{alerts.WorkingPulse=workingPulseItem.IsChecked;alerts.Save(alertsPath);UpdateBreathingVisual();};
        var testToastItem=new MenuItem{Header="测试右下角提醒"};
        testToastItem.Click+=(s,e)=>TestRefillToast();
        alertsMenu.Items.Add(refillToastItem);
        alertsMenu.Items.Add(approvalAlertItem);
        alertsMenu.Items.Add(workingPulseItem);
        alertsMenu.Items.Add(new Separator());
        alertsMenu.Items.Add(testToastItem);
        sizeMenu.Items.Add(alertsMenu);
        sizeMenu.Items.Add(new Separator());
        var closeItem=new MenuItem{Header="关闭猫猫"};
        if(!SystemParameters.HighContrast)closeItem.SetResourceReference(Control.ForegroundProperty,"MenuCloseInk");
        closeItem.Click+=(s,e)=>CloseForSession();
        sizeMenu.Items.Add(closeItem);
        ConfigureMenu();
        button.ContextMenu=sizeMenu;
        button.PreviewMouseLeftButtonDown+=Press;
        button.PreviewMouseMove+=Move;
        button.PreviewMouseLeftButtonUp+=Release;
        button.LostMouseCapture+=(s,e)=>CancelPressState();
        button.Click+=(s,e)=>ClickMascot();
        button.MouseEnter+=(s,e)=>{if(shown && !expanded)ReadBalance();};
        bubble.MouseLeftButtonUp+=(s,e)=>{if(retry) Query();};
        bubbleIdle.Tick+=(s,e)=>{
            var remaining=idleDeadline-lifetime.Elapsed;
            if(remaining<=TimeSpan.Zero)Collapse();
            else ArmBubbleIdle(remaining);
        };
        foreach(UIElement area in new UIElement[]{this,sizeMenu}){
            area.PreviewMouseMove+=(s,e)=>ResetBubbleIdle();
            area.PreviewMouseDown+=(s,e)=>ResetBubbleIdle();
            area.PreviewMouseUp+=(s,e)=>ResetBubbleIdle();
            area.PreviewMouseWheel+=(s,e)=>ResetBubbleIdle();
            area.PreviewKeyDown+=(s,e)=>ResetBubbleIdle();
        }
        Panel.SetZIndex(bubble,1);Panel.SetZIndex(workingBadge,3);
        layout.Children.Add(button);layout.Children.Add(bubble);layout.Children.Add(workingBadge);Child=layout;
        sizeMenu.Closed+=(s,e)=>SaveLayout();
        tick.Interval=TimeSpan.FromMilliseconds(220);tick.Tick+=(s,e)=>Follow();tick.Start();
    }
    void SubscribeEnvironmentEvents(){
        if(envSubscribed)return;
        try{
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged+=OnEnvironmentChanged;
            Microsoft.Win32.SystemEvents.PowerModeChanged+=OnPowerModeChanged;
            Microsoft.Win32.SystemEvents.SessionSwitch+=OnSessionSwitch;
            envSubscribed=true;
        }catch(Exception){}
    }
    void UnsubscribeEnvironmentEvents(){
        if(!envSubscribed)return;
        envSubscribed=false;
        try{
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged-=OnEnvironmentChanged;
            Microsoft.Win32.SystemEvents.PowerModeChanged-=OnPowerModeChanged;
            Microsoft.Win32.SystemEvents.SessionSwitch-=OnSessionSwitch;
        }catch(Exception){}
    }
    void OnEnvironmentChanged(object sender,EventArgs e){reattachNeeded=true;}
    void OnPowerModeChanged(object sender,Microsoft.Win32.PowerModeChangedEventArgs e){
        if(e.Mode==Microsoft.Win32.PowerModes.Resume)reattachNeeded=true;
    }
    void OnSessionSwitch(object sender,Microsoft.Win32.SessionSwitchEventArgs e){
        if(e.Reason==Microsoft.Win32.SessionSwitchReason.SessionUnlock)reattachNeeded=true;
    }
    void CancelPressState(){
        media.SetPressed(false);
        pointerSounds.Cancel();
        if(pressed)AnimatePortrait(null);
        pressed=false;dragging=false;
        UpdateBreathingVisual();
    }
    static bool IsPrimaryButtonDown(){
        int vk=GetSystemMetrics(23)!=0?0x02:0x01; // SM_SWAPBUTTON: VK_RBUTTON vs VK_LBUTTON
        return (GetAsyncKeyState(vk)&0x8000)!=0;
    }
    static bool HasVisibleSiblingAbove(IntPtr hwnd){
        int steps=0;
        for(IntPtr prev=GetWindow(hwnd,3);prev!=IntPtr.Zero && steps<64;prev=GetWindow(prev,3),steps++){
            if(IsWindowVisible(prev))return true;
        }
        return false;
    }
    static IntPtr KeepHostActive(IntPtr hwnd,int msg,IntPtr wParam,IntPtr lParam,ref bool handled) {
        if(msg!=0x0021)return IntPtr.Zero; // WM_MOUSEACTIVATE
        // A click on an inactive host should activate it like a click on the frame.
        handled=true;return new IntPtr(GetForegroundWindow()==wParam?3:1);
    }
    // Pure WPF vector thought bubble matching bubble.clip's exact 224x162 design space
    // so all zoom levels, DPIs and left-dock rotations stay razor-sharp.
    static DrawingImage BuildVectorBubble(){
        var group=new DrawingGroup();
        group.ClipGeometry=new RectangleGeometry(new Rect(0,0,224,162));
        var outline=new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1E2452"));outline.Freeze();
        var fill=new LinearGradientBrush(Colors.White,(Color)ColorConverter.ConvertFromString("#F7F9FF"),new Point(0,0),new Point(0,1));fill.Freeze();
        var sheen=new SolidColorBrush(Color.FromArgb(145,255,255,255));sheen.Freeze();
        var dotFill=new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FDFEFF"));dotFill.Freeze();
        var mainPen=new Pen(outline,4.4){LineJoin=PenLineJoin.Round};mainPen.Freeze();
        var midPen=new Pen(outline,3.4){LineJoin=PenLineJoin.Round};midPen.Freeze();
        var smallPen=new Pen(outline,2.8){LineJoin=PenLineJoin.Round};smallPen.Freeze();

        // Symmetric soft outer glow so TopLeft / Left transforms stay balanced in every orientation.
        var halo=new SolidColorBrush(Color.FromArgb(30,7,10,20));halo.Freeze();
        group.Children.Add(new GeometryDrawing(halo,null,new EllipseGeometry(new Point(112,60.5),110.2,59.4)));
        group.Children.Add(new GeometryDrawing(halo,null,new EllipseGeometry(new Point(83,134),14.0,8.6)));
        // Main oval (exact Fig[0] bounds 0..224 x 0..123.2)
        group.Children.Add(new GeometryDrawing(fill,mainPen,new EllipseGeometry(new Point(112,60.5),108.2,57.4)));
        group.Children.Add(new GeometryDrawing(sheen,null,new EllipseGeometry(new Point(112,34),68,14)));
        // Trailing thought dots (exact Fig[1] & Fig[2] positions)
        group.Children.Add(new GeometryDrawing(dotFill,midPen,new EllipseGeometry(new Point(83,134),12.5,7.2)));
        group.Children.Add(new GeometryDrawing(dotFill,smallPen,new EllipseGeometry(new Point(109.2,154.5),8.4,5.2)));
        var image=new DrawingImage(group);image.Freeze();return image;
    }

    static UIElement BuildAppearanceIcon(string assets,BitmapSource defaultSheet,string name){
        const double size=18;
        const double r=8.2;
        double c=size/2.0;
        var visual=new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual,BitmapScalingMode.HighQuality);
        using(var dc=visual.RenderOpen()){
            dc.PushClip(new RectangleGeometry(new Rect(0,0,size,size)));
            if(name==null){
                var bg=new SolidColorBrush((Color)ColorConverter.ConvertFromString("#333B52"));bg.Freeze();
                var ring=new Pen(new SolidColorBrush((Color)ColorConverter.ConvertFromString("#8BB9FE")),1.2);ring.Freeze();
                dc.DrawEllipse(bg,ring,new Point(c,c),r,r);
                var star=new StreamGeometry();
                using(var ctx=star.Open()){
                    double sr=4.5,k=0.25;
                    ctx.BeginFigure(new Point(c,c-sr),true,true);
                    ctx.QuadraticBezierTo(new Point(c+sr*k,c-sr*k),new Point(c+sr,c),true,true);
                    ctx.QuadraticBezierTo(new Point(c+sr*k,c+sr*k),new Point(c,c+sr),true,true);
                    ctx.QuadraticBezierTo(new Point(c-sr*k,c+sr*k),new Point(c-sr,c),true,true);
                    ctx.QuadraticBezierTo(new Point(c-sr*k,c-sr*k),new Point(c,c-sr),true,true);
                }
                star.Freeze();
                var starBrush=new SolidColorBrush((Color)ColorConverter.ConvertFromString("#A8C7FA"));starBrush.Freeze();
                dc.DrawGeometry(starBrush,null,star);
            }else{
                string file=name=="Gemini"?null:(name.ToLowerInvariant()+".png");
                string bgHex=name=="Gemini"?"#E6F1FF":name=="Hydrogen"?"#FFFBE4":name=="Carbon"?"#EEEEF8":"#F1E7FF";
                string ringHex=name=="Gemini"?"#5AA9FF":name=="Hydrogen"?"#FFB84D":name=="Carbon"?"#9DA3C8":"#9D6BFF";
                BitmapSource src=defaultSheet;
                if(file!=null){
                    try{
                        string path=Path.Combine(assets,file);
                        if(File.Exists(path)){
                            var thumb=new BitmapImage();
                            thumb.BeginInit();
                            thumb.CacheOption=BitmapCacheOption.OnLoad;
                            thumb.DecodePixelWidth=128;
                            thumb.UriSource=new Uri(path);
                            thumb.EndInit();
                            thumb.Freeze();
                            src=thumb;
                        }
                    }catch(Exception){}
                }
                var bg=new SolidColorBrush((Color)ColorConverter.ConvertFromString(bgHex));bg.Freeze();
                dc.DrawEllipse(bg,null,new Point(c,c),r,r);
                if(src!=null){
                    dc.PushClip(new EllipseGeometry(new Point(c,c),r-0.4,r-0.4));
                    double scale=(r*2.45)/560.0;
                    double fx=c-865.0*scale,fy=c-825.0*scale;
                    double drawW=1254.0*scale;
                    double drawH=src.PixelWidth>0?drawW*src.PixelHeight/src.PixelWidth:drawW;
                    dc.DrawImage(src,new Rect(fx,fy,drawW,drawH));
                    dc.Pop();
                }
                var ring=new Pen(new SolidColorBrush((Color)ColorConverter.ConvertFromString(ringHex)),1.3);ring.Freeze();
                dc.DrawEllipse(null,ring,new Point(c,c),r,r);
            }
            dc.Pop();
        }
        // Rasterize once at 36x36 (200% DPI) so the full 1254x1254 source PNGs are immediately eligible for GC.
        var rtb=new RenderTargetBitmap(36,36,192,192,PixelFormats.Pbgra32);
        rtb.Render(visual);
        rtb.Freeze();
        var icon=new Image{Source=rtb,Width=size,Height=size,Stretch=Stretch.Uniform};
        RenderOptions.SetBitmapScalingMode(icon,BitmapScalingMode.HighQuality);
        return icon;
    }

    // Both pieces sample the same original artwork. WPF clips the outside background
    // and the thought bubble separately so hiding the bubble leaves the portrait intact.
    static Image ArtPart(BitmapSource sheet,string assets,string piece) {
        return new Image{Source=MascotMedia.ClipSheet(sheet,Path.Combine(assets,piece+".clip")),Stretch=Stretch.Fill};
    }
    // Called on the widget dispatcher by the host model-selection integration.
    internal void SetSelectedModel(string modelId) {
        Dispatcher.VerifyAccess();
        currentModel=modelId;
        var portrait=button.Content as Image;
        var before=portrait==null?null:portrait.Source;
        media.Select(currentModel,pinnedName);
        if(shown && !pressed && portrait!=null && !ReferenceEquals(before,portrait.Source))ReboundPortrait();
    }
    void ApplyAppearance(string name){
        pinnedName=name;
        foreach(MenuItem item in appearanceMenu.Items)item.IsChecked=Equals(item.Tag,name);
        media.Select(currentModel,pinnedName);
    }
    void LoadAppearance(){
        string name=null;
        savedAppearance=null;
        try{
            if(appearancePath!=null){
                string stored=File.ReadAllText(appearancePath).Trim();
                foreach(MenuItem item in appearanceMenu.Items)if(Equals(item.Tag,stored))name=stored;
                savedAppearance=stored;
            }
        }catch(FileNotFoundException){savedAppearance="auto";}
        catch(DirectoryNotFoundException){savedAppearance="auto";}
        catch(IOException){}catch(UnauthorizedAccessException){}
        ApplyAppearance(name);
    }
    void ChooseAppearance(string name){
        ApplyAppearance(name);
        string setting=name??"auto";
        if(appearancePath==null || savedAppearance==setting)return;
        string temporary=appearancePath+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(appearancePath));
            try{
                File.WriteAllText(temporary,setting);
                if(File.Exists(appearancePath))File.Replace(temporary,appearancePath,null);
                else File.Move(temporary,appearancePath);
                savedAppearance=setting;
            }finally{if(File.Exists(temporary))File.Delete(temporary);}
        }catch(IOException){ShowNotice("形象已切换，本次选择未能保存。");}
        catch(UnauthorizedAccessException){ShowNotice("形象已切换，本次选择未能保存。");}
    }
    string FormatLayout(){
        int zoom=(int)Math.Round(zoomSlider.Value);
        return string.Format(System.Globalization.CultureInfo.InvariantCulture,"zoom={0}\nedge={1}\nfraction={2:R}",
            zoom,dock.EdgeName,dock.Fraction);
    }
    void LoadLayout(){
        savedLayout=null;
        loadingLayout=true;
        try{
            if(layoutPath!=null && File.Exists(layoutPath)){
                string edgeName=null;
                double fraction=1.0;
                bool hasFraction=false;
                foreach(string raw in File.ReadAllLines(layoutPath)){
                    int eq=raw.IndexOf('=');
                    if(eq<=0)continue;
                    string key=raw.Substring(0,eq).Trim();
                    string val=raw.Substring(eq+1).Trim();
                    int z;
                    double f;
                    if(key.Equals("zoom",StringComparison.OrdinalIgnoreCase) && int.TryParse(val,System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out z)){
                        z=Math.Min(200,Math.Max(50,z));
                        z=(int)(Math.Round(z/5.0)*5);
                        zoomSlider.Value=z;
                    }else if(key.Equals("edge",StringComparison.OrdinalIgnoreCase)){
                        edgeName=val;
                    }else if(key.Equals("fraction",StringComparison.OrdinalIgnoreCase) && double.TryParse(val,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out f)){
                        fraction=f;hasFraction=true;
                    }
                }
                if(edgeName!=null && hasFraction && dock.Restore(edgeName,fraction)){
                    SetPortraitFacing(dock.IsLeft?-1:1);
                    placedZoom=0;
                }
            }
            savedLayout=FormatLayout();
        }catch(IOException){savedLayout=FormatLayout();}
        catch(UnauthorizedAccessException){savedLayout=FormatLayout();}
        finally{loadingLayout=false;}
    }
    void SaveLayout(){
        if(loadingLayout || layoutPath==null || (!leader && savedLayout==null))return;
        string setting=FormatLayout();
        if(savedLayout==setting)return;
        string temporary=layoutPath+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(layoutPath));
            try{
                File.WriteAllText(temporary,setting);
                if(File.Exists(layoutPath))File.Replace(temporary,layoutPath,null);
                else File.Move(temporary,layoutPath);
                savedLayout=setting;
            }finally{if(File.Exists(temporary))File.Delete(temporary);}
        }catch(IOException){}
        catch(UnauthorizedAccessException){}
    }
    void ApplyModelSnapshot(string model,int revision){
        // A rebuilt or temporarily disabled selector gives no evidence of a switch.
        if(revision==modelRevision && !string.IsNullOrWhiteSpace(model))SetSelectedModel(model);
    }
    void ResetBubbleIdle(){
        if(!expanded)return;
        if(bubbleIdle.IsEnabled)idleDeadline=lifetime.Elapsed+IdleTimeout;
        else ArmBubbleIdle(IdleTimeout);
    }
    void ArmBubbleIdle(TimeSpan remaining){
        idleDeadline=lifetime.Elapsed+remaining;
        bubbleIdle.Stop();bubbleIdle.Interval=remaining;bubbleIdle.Start();
    }
    void AnimateBubbleOpen(){
        bubble.RenderTransformOrigin=bubbleTail==EdgeDock.BubbleTail.Left?new Point(0.05,0.5)
            :(bubbleTail==EdgeDock.BubbleTail.TopLeft?new Point(0.25,0.12)
            :(bubbleTail==EdgeDock.BubbleTail.BottomLeft?new Point(0.25,0.88):new Point(0.5,0.88)));
        var ease=new BackEase{Amplitude=0.32,EasingMode=EasingMode.EaseOut};
        var pop=new DoubleAnimation(0.88,1.0,TimeSpan.FromMilliseconds(165)){EasingFunction=ease,FillBehavior=FillBehavior.Stop};
        bubbleScale.BeginAnimation(ScaleTransform.ScaleXProperty,pop);
        bubbleScale.BeginAnimation(ScaleTransform.ScaleYProperty,pop);
        bubble.BeginAnimation(OpacityProperty,new DoubleAnimation(0.0,1.0,TimeSpan.FromMilliseconds(125)){FillBehavior=FillBehavior.Stop});
    }
    void Collapse(){
        bubbleIdle.Stop();
        quoteDeadline=TimeSpan.Zero;
        if(quoteBubble){
            message.FontSize=14;message.FontWeight=FontWeights.Normal;
            quoteBubble=false;
        }
        bubbleScale.BeginAnimation(ScaleTransform.ScaleXProperty,null);
        bubbleScale.BeginAnimation(ScaleTransform.ScaleYProperty,null);
        bubble.BeginAnimation(OpacityProperty,null);
        bubble.Opacity=1.0;
        bubbleContent.Child=message;
        approvalBubble=false;usageBubble=false;balanceBubble=false;
        expanded=false;retry=false;generation++;
        message.Text=String.Empty;
        bubble.Visibility=Visibility.Collapsed;
    }
    void ClickMascot(){
        if(expanded){
            bool wasBalance=balanceBubble;
            Collapse();
            if(wasBalance)quoteDeadline=lifetime.Elapsed+TimeSpan.FromSeconds(1);
            return;
        }
        if(lifetime.Elapsed<quoteDeadline){
            quoteDeadline=TimeSpan.Zero;
            string line=null;
            try{line=quotes.Pick();}catch(IOException){}catch(UnauthorizedAccessException){}
            if(line!=null){
                ShowQuote(line);
                return;
            }
        }
        Query();
    }
    void OpenQuoteEditor(){
        sizeMenu.IsOpen=false;
        quoteDeadline=TimeSpan.Zero;
        if(quoteEditor!=null){quoteEditor.WindowState=WindowState.Normal;quoteEditor.Activate();return;}
        bool dark=RefreshMenuTheme();
        try{quoteEditor=new QuoteEditor(quotes,sizeMenu.Resources,dark);}
        catch(IOException){ShowNotice("语录读取失败，请稍后重试。");return;}
        catch(UnauthorizedAccessException){ShowNotice("没有权限读取语录文件。");return;}
        if(host!=IntPtr.Zero)new WindowInteropHelper(quoteEditor).Owner=host;
        quoteEditor.Closed+=(s,e)=>quoteEditor=null;
        quoteEditor.Show();
    }
    void OpenSoundEditor(){
        sizeMenu.IsOpen=false;quoteDeadline=TimeSpan.Zero;
        if(soundEditor!=null){soundEditor.WindowState=WindowState.Normal;soundEditor.Activate();return;}
        soundEditor=new SoundEditor(customSounds,sizeMenu.Resources,RefreshMenuTheme());
        if(host!=IntPtr.Zero)new WindowInteropHelper(soundEditor).Owner=host;
        soundEditor.Closed+=(s,e)=>soundEditor=null;
        soundEditor.Show();
    }
    void OpenUsageWindow(){
        sizeMenu.IsOpen=false;quoteDeadline=TimeSpan.Zero;
        if(usageWindow!=null){RefreshMenuTheme();usageWindow.Reload(true);usageWindow.WindowState=WindowState.Normal;usageWindow.Activate();return;}
        usageWindow=new UsageWindow(historyPath,sizeMenu.Resources,RefreshMenuTheme());
        if(host!=IntPtr.Zero)new WindowInteropHelper(usageWindow).Owner=host;
        usageWindow.Closed+=(s,e)=>usageWindow=null;
        usageWindow.Show();
    }
    void ShowBubbleNotice(string text,BalanceCard card){
        ShowBubbleNotice(text,card,IdleTimeout);
    }
    void ShowBubbleNotice(string text,BalanceCard card,TimeSpan timeout,bool animate=true){
        Collapse();expanded=true;
        ArmBubbleIdle(timeout);
        bubble.Visibility=Visibility.Visible;message.Text=text;
        if(card!=null)bubbleContent.Child=card;
        if(shown && animate)AnimateBubbleOpen();
    }
    void ShowNotice(string text){
        ShowBubbleNotice(text,BalanceCard.ForNotice(text));
    }
    void ShowQuote(string line){
        ShowBubbleNotice(line,null);
        quoteBubble=true;message.FontSize=23;message.FontWeight=FontWeights.Bold;
    }
    void LoadAlerts(){
        alerts=AlertSettings.Load(alertsPath);
        refillToastItem.IsChecked=alerts.RefillToast;
        approvalAlertItem.IsChecked=alerts.ApprovalAlert;
        workingPulseItem.IsChecked=alerts.WorkingPulse;
        showAllModelsItem.IsChecked=alerts.ShowAllModels;
        UpdateBreathingVisual();
    }
    internal void SetAgentWorking(bool active){
        if(active==agentWorking){UpdateBreathingVisual();return;}
        bool finished=agentWorking && !active;
        agentWorking=active;
        if(active)nextUiaCheck=DateTime.MinValue;
        UpdateBreathingVisual();
        if(finished && shown && !pressed && !dragging && alerts.WorkingPulse)ReboundPortrait();
    }
    void UpdateBreathingVisual(){
        bool shouldBreathe=agentWorking && alerts.WorkingPulse && shown && !pressed && !dragging && !closedForSession;
        if(shouldBreathe){
            if(!breathingActive){
                breathingActive=true;
                var ease=new SineEase{EasingMode=EasingMode.EaseInOut};
                var duration=TimeSpan.FromMilliseconds(1600);
                var animY=new DoubleAnimation(1.0,1.032,duration){
                    AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever,EasingFunction=ease
                };
                var animX=new DoubleAnimation(1.0,0.992,duration){
                    AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever,EasingFunction=ease
                };
                var animBadge=new DoubleAnimation(0.45,1.0,duration){
                    AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever,EasingFunction=ease
                };
                // Layered HWNDs copy the full surface on every tick; 8 FPS aligned across all 3 timelines
                // keeps the slow 4px breathing motion smooth while cutting UpdateLayeredWindow traffic by >60%.
                Timeline.SetDesiredFrameRate(animY,8);
                Timeline.SetDesiredFrameRate(animX,8);
                Timeline.SetDesiredFrameRate(animBadge,8);
                breathScale.BeginAnimation(ScaleTransform.ScaleYProperty,animY);
                breathScale.BeginAnimation(ScaleTransform.ScaleXProperty,animX);
                workingBadge.Visibility=Visibility.Visible;
                workingBadge.BeginAnimation(OpacityProperty,animBadge);
            }
        }else if(breathingActive || workingBadge.Visibility!=Visibility.Collapsed){
            breathingActive=false;
            breathScale.BeginAnimation(ScaleTransform.ScaleXProperty,null);
            breathScale.BeginAnimation(ScaleTransform.ScaleYProperty,null);
            breathScale.ScaleX=1.0;breathScale.ScaleY=1.0;
            workingBadge.BeginAnimation(OpacityProperty,null);
            workingBadge.Opacity=1.0;
            workingBadge.Visibility=Visibility.Collapsed;
        }
    }
    void ActivateHost(){
        Dispatcher.BeginInvoke(new Action(()=>{
            if(closedForSession || host==IntPtr.Zero || !IsWindow(host))return;
            if(IsIconic(host))ShowWindow(host,9); // SW_RESTORE
            SetForegroundWindow(host);
        }));
    }
    internal void DeliverAgentSay(TurnUsage.SayRequest request){
        if(request==null || string.IsNullOrWhiteSpace(request.Message) || closedForSession)return;
        if(leader)Dispatcher.BeginInvoke(new Action(()=>SayFromAgent(request)));
        else TurnUsage.EnqueueSay(request);
    }
    internal void SayFromAgent(TurnUsage.SayRequest request){
        if(closedForSession || request==null || string.IsNullOrWhiteSpace(request.Message))return;
        int secs=Math.Min(20,Math.Max(3,request.DurationSeconds>0?request.DurationSeconds:6));
        if(request.Toast){
            Action fallback=request.Sound?(Action)(()=>DesktopAlert.PlayChime(ChimeKind.Mascot)):null;
            DesktopAlert.ShowToastAsync("反重力猫猫",request.Message,logoPath,!request.Sound,"mascot",ActivateHost,fallback);
        }else if(request.Sound){
            DesktopAlert.PlayChime(ChimeKind.Mascot);
        }
        if(!approvalPending){
            ShowBubbleNotice(request.Message,BalanceCard.BuildAgentMessage(request.Message),TimeSpan.FromSeconds(secs));
            if(shown && !pressed && !dragging)ReboundPortrait();
        }
    }
    internal void ObserveQuota(List<Quota.Group> groups){
        if(groups==null || groups.Count==0 || closedForSession)return;
        if(Dispatcher.CheckAccess())HandleQuotaGroups(groups);
        else Dispatcher.BeginInvoke(new Action(()=>HandleQuotaGroups(groups)));
    }
    internal void HandleQuotaGroups(List<Quota.Group> groups){
        if(groups==null || groups.Count==0 || closedForSession)return;
        var refilled=refillMonitor.Observe(groups,DateTimeOffset.UtcNow);
        if(refilled.Count==0 || !alerts.RefillToast)return;
        inFlight=null;
        DesktopAlert.ShowToastAsync(RefillMonitor.FormatToastTitle(refilled),
            RefillMonitor.FormatToastBody(refilled),logoPath,false,"refill",ActivateHost,
            ()=>DesktopAlert.PlayChime(ChimeKind.Refill));
        if(shown && !pressed && !dragging && !approvalPending && host!=IntPtr.Zero && GetForegroundWindow()==host){
            if(!balanceBubble)ShowBubbleNotice(RefillMonitor.FormatBubbleText(refilled),BalanceCard.BuildRefill(refilled),TimeSpan.FromSeconds(8));
            ReboundPortrait();
        }
    }
    void TestRefillToast(){
        sizeMenu.IsOpen=false;
        var sample=new List<RefillEvent>{new RefillEvent{Period=Quota.Period.FiveHours,Label="五小时额度"}};
        DesktopAlert.ShowToastAsync(RefillMonitor.FormatToastTitle(sample),
            RefillMonitor.FormatToastBody(sample),logoPath,false,"refill",ActivateHost,
            ()=>DesktopAlert.PlayChime(ChimeKind.Refill));
        ShowBubbleNotice(RefillMonitor.FormatBubbleText(sample),BalanceCard.BuildRefill(sample),TimeSpan.FromSeconds(6));
        if(shown && !pressed)ReboundPortrait();
    }
    async void CheckRefillProbe(){
        if(!leader || closedForSession || !alerts.RefillToast || checkingRefill)return;
        var utc=DateTime.UtcNow;
        if(utc<nextRefillCheck)return;
        nextRefillCheck=utc.AddSeconds(5);
        var now=DateTimeOffset.UtcNow;
        bool includeAll=alerts.ShowAllModels;
        if(!refillMonitor.ShouldProbe(now,includeAll))return;
        checkingRefill=true;
        refillMonitor.MarkProbeStarted(now,includeAll);
        try{
            var groups=await Task.Run(()=>{
                try{
                    int session;
                    using(var self=Process.GetCurrentProcess())session=self.SessionId;
                    List<Quota.Group> parsed=null;
                    Quota.ReadForSession(session,6000,(json,serverPid)=>{parsed=Quota.Groups(json,includeAll);return "";});
                    return parsed;
                }catch(Exception){return null;}
            });
            if(!closedForSession && groups!=null && groups.Count>0)HandleQuotaGroups(groups);
        }finally{checkingRefill=false;}
    }
    async void CheckActiveTurn(){
        if(checkingActive || closedForSession)return;
        checkingActive=true;
        try{
            bool active=await Task.Run(()=>{try{return TurnUsage.HasActiveTurn();}catch(Exception){return false;}});
            if(!closedForSession)SetAgentWorking(active);
        }finally{checkingActive=false;}
    }
    async void CheckBackgroundApproval(IntPtr window){
        if(checkingApproval || closedForSession || window==IntPtr.Zero)return;
        checkingApproval=true;
        var current=surface;
        try{
            var state=await Task.Run(()=>{try{return ApprovalPrompt.ReadWindow(window);}catch(Exception){return null;}});
            if(closedForSession || current!=surface || !IsWindow(window))return;
            if(state!=null)ApprovalChanged(state.Waiting);
        }finally{checkingApproval=false;}
    }
    void RememberUsage(){
        if(!usageBubble)return;
        interruptedDeadline=idleDeadline;
        interruptedUsage=message.Text;
    }
    void SuspendBubble(){
        RememberUsage();
        if(approvalBubble)approvalPending=false;
        Collapse();
    }
    void ApprovalChanged(bool waiting){
        if(!waiting)approvalNotified=false;
        if(waiting==approvalPending)return;
        approvalPending=waiting;
        if(waiting){
            RememberUsage();
            ShowBubbleNotice("请求老大批准中...",BalanceCard.BuildApproval());approvalBubble=true;
            if(shown && !pressed)ReboundPortrait();
            if(alerts.ApprovalAlert && !approvalNotified && leader){
                approvalNotified=true;
                bool foreground=host!=IntPtr.Zero && GetForegroundWindow()==host;
                if(foreground){
                    DesktopAlert.PlayChime(ChimeKind.Approval);
                }else{
                    DesktopAlert.ShowToastAsync("反重力猫猫 · 请求老大批准",
                        "Antigravity 有操作正在等待你确认（点击返回窗口）",logoPath,false,"approval",ActivateHost,
                        ()=>DesktopAlert.PlayChime(ChimeKind.Approval));
                }
            }
        }
        else{
            approvalNotified=false;
            if(approvalBubble)Collapse();
        }
    }
    async void CheckActivity(){
        var now=DateTime.UtcNow;
        if(now<nextCheck || !shown || pressed || sizeMenu.IsOpen)return;
        nextCheck=now.AddSeconds(1.5);
        if(!approvalPending){
            if(!usageBubble){
                var remaining=interruptedDeadline-lifetime.Elapsed;
                if(remaining<=TimeSpan.Zero)interruptedUsage=null;
                bool resuming=interruptedUsage!=null;
                string notice=interruptedUsage??TurnUsage.NextNotice();
                if(notice!=null){
                    interruptedUsage=null;
                    ShowBubbleNotice(notice,BalanceCard.ForNotice(notice),resuming?remaining:IdleTimeout,!resuming);
                    usageBubble=true;
                }
            }
        }
        if(checkingApproval || now<nextUiaCheck)return;
        // Fast UIA polling while an agent turn/approval is live or before initial model discovery;
        // back off to 8s while idle so Chromium isn't continuously crawled over COM IPC.
        bool fastUia=agentWorking || approvalPending || currentModel==null;
        nextUiaCheck=now.AddSeconds(fastUia?1.5:8.0);
        checkingApproval=true;
        var current=surface;var window=host;
        int ticket=generation,modelTicket=modelRevision;
        try{
            var state=await Task.Run(()=>{try{return ApprovalPrompt.ReadWindow(window);}catch(Exception){return null;}});
            if(current!=surface || ticket!=generation || !shown || pressed || sizeMenu.IsOpen ||
               GetForegroundWindow()!=window)return;
            if(state!=null){
                ApplyModelSnapshot(state.Model,modelTicket);
                ApprovalChanged(state.Waiting);
            }
        }finally{checkingApproval=false;}
    }
    bool InvalidateSettledBalance(){
        if(!balanceChanged.WaitOne(0))return false;
        inFlight=null;
        nextCheck=DateTime.MinValue;
        nextActiveCheck=DateTime.MinValue;
        if(usageWindow!=null)usageWindow.Reload(false);
        return true;
    }
    void UpdateVisibleBalance(bool becameVisible){
        if(InvalidateSettledBalance()){
            if(balanceBubble)LoadBalance();
            else ReadBalance();
        }else if(becameVisible)ReadBalance();
    }
    Task<Quota.Balance> ReadBalance() {
        InvalidateSettledBalance();
        var target=host;
        if(queryHost==target && inFlight!=null){
            if(!inFlight.IsCompleted)return inFlight;
            if(inFlight.Status==TaskStatus.RanToCompletion && inFlight.Result.Error==null &&
                queryAge.Elapsed<TimeSpan.FromSeconds(30))return inFlight;
        }
        queryHost=target;
        queryAge.Restart();
        bool includeAll=alerts.ShowAllModels;
        inFlight=Task.Run(()=>{
            try{
                var result=useBuiltInQuotaReader?Quota.Read(target,includeAll):readQuota(target);
                if(result!=null && result.Error==null && result.Groups!=null && result.Groups.Count>0)
                    ObserveQuota(result.Groups);
                return result;
            }
            catch(Exception){return new Quota.Balance{Error="暂时没查到，请点击气泡重试。"};}
        });
        return inFlight;
    }
    void Query() {
        quoteDeadline=TimeSpan.Zero;
        bool opening=!expanded;
        expanded=true;balanceBubble=true;retry=false;
        ResetBubbleIdle();
        LoadBalance();
        if(opening && shown)AnimateBubbleOpen();
    }
    async void LoadBalance() {
        retry=false;bubbleContent.Child=message;
        bubble.Visibility=Visibility.Visible;message.Text="我看看……";
        int ticket=++generation;string error;
        try{
            Quota.Balance balance;
            do{
                balance=await ReadBalance();
                if(ticket!=generation)return;
            }while(InvalidateSettledBalance());
            if(balance.Error==null){
                bubbleContent.Child=BalanceCard.Build(balance.Groups);
                message.Text=String.Empty;
                return;
            }
            error=balance.Error;
        }
        catch(Exception){error="暂时没查到，请点击气泡重试。";}
        if(ticket!=generation) return;
        retry=true;
        message.Text=error+(!error.Contains("重试")?"\n点气泡重试":"");
    }
    internal static bool IsMainSurface(string cls,int style,int ex,bool owned,bool menuActive) {
        // Electron main frames are captioned top-level windows. Tray menus can belong
        // to the very same process, including popups created by Chromium itself.
        return !menuActive && !owned && cls=="Chrome_WidgetWin_1" && (style&0x00C00000)==0x00C00000
            && (style&0x40000000)==0 && (ex&0x80)==0;
    }
    bool Eligible(IntPtr front,out int pid) {
        pid=0;
        if(front==IntPtr.Zero || IsIconic(front) || !IsWindowVisible(front))return false;
        uint thread=GetWindowThreadProcessId(front,out pid);
        if(thread==0 || pid==0)return false;
        var gui=new GuiThreadInfo{size=Marshal.SizeOf(typeof(GuiThreadInfo))};
        if(!GetGUIThreadInfo(thread,ref gui))return false;
        var cls=new StringBuilder(64);GetClassName(front,cls,cls.Capacity);
        if(!IsMainSurface(cls.ToString(),GetWindowLong(front,-16),GetWindowLong(front,-20),
            GetWindow(front,4)!=IntPtr.Zero,(gui.flags&0x1c)!=0 || gui.menuOwner!=IntPtr.Zero))return false;
        // Reuse only the attached frame's verified process identity. Its visibility,
        // popup ownership and menu state can change between ticks and are checked above.
        if(front==host && pid==hostPid)return true;
        var elapsed=lifetime.Elapsed;
        if(pid==lastCheckedPid && elapsed-lastPidCheckAt<TimeSpan.FromSeconds(5))return lastCheckedIsAntigravity;
        bool isAntigravity=false;
        try{using(var p=Process.GetProcessById(pid))isAntigravity=p.ProcessName.Equals("Antigravity",StringComparison.OrdinalIgnoreCase);}
        catch(ArgumentException){}
        catch(InvalidOperationException){}
        catch(System.ComponentModel.Win32Exception){}
        lastCheckedPid=pid;lastCheckedIsAntigravity=isAntigravity;lastPidCheckAt=elapsed;
        return isAntigravity;
    }
    bool Metrics(out Size client,out Matrix scale) {
        client=new Size();scale=Matrix.Identity;
        RECT r;
        if(surface==null || surface.CompositionTarget==null || !GetClientRect(host,out r))return false;
        scale=surface.CompositionTarget.TransformToDevice;
        client=new Size(r.Right/scale.M11,r.Bottom/scale.M22);
        return client.Width>0 && client.Height>0;
    }
    bool Pointer(out Point pos,out Rect travel) {
        POINT cursor;Size client;Matrix scale;pos=new Point();travel=Rect.Empty;
        if(!Metrics(out client,out scale) || !GetCursorPos(out cursor) || !ScreenToClient(host,ref cursor))return false;
        pos=new Point(cursor.X/scale.M11,cursor.Y/scale.M22);
        travel=EdgeDock.Travel(client,new Size(button.Width,button.Height));return true;
    }
    void AnimatePortrait(DoubleAnimationBase animation) {
        BeginAnimation(PortraitHeightScaleProperty,animation);
    }
    void CompressPortrait() {
        AnimatePortrait(new DoubleAnimation(pressScale.ScaleY,PressedHeight,TimeSpan.FromMilliseconds(75)){
            DecelerationRatio=0.7
        });
    }
    void ReboundPortrait() {
        double current=pressScale.ScaleY;
        // Even a tap released between render frames should still show a short dip.
        var bounce=new DoubleAnimationUsingKeyFrames{FillBehavior=FillBehavior.Stop};
        bounce.KeyFrames.Add(new LinearDoubleKeyFrame(current,TimeSpan.Zero));
        bounce.KeyFrames.Add(new LinearDoubleKeyFrame(Math.Min(current,0.90),TimeSpan.FromMilliseconds(25)));
        bounce.KeyFrames.Add(new SplineDoubleKeyFrame(ReboundHeight,TimeSpan.FromMilliseconds(125),new KeySpline(.2,0,.25,1)));
        bounce.KeyFrames.Add(new SplineDoubleKeyFrame(1,TimeSpan.FromMilliseconds(220),new KeySpline(.3,0,.4,1)));
        AnimatePortrait(bounce);
    }
    void Press(object sender,MouseButtonEventArgs e) {
        Rect travel;
        if(!Pointer(out pressAt,out travel))return;
        grab=new Point(pressAt.X-mascotAt.X,pressAt.Y-mascotAt.Y);
        dragging=false;
        if(host!=IntPtr.Zero){
            IntPtr front=GetForegroundWindow();
            if(front!=host){
                int frontPid=0;
                if(front!=IntPtr.Zero)GetWindowThreadProcessId(front,out frontPid);
                if(frontPid!=hostPid)SetForegroundWindow(host);
            }
        }
        pressed=button.CaptureMouse();
        if(!pressed){
            if(Mouse.Captured!=null)Mouse.Capture(null);
            pressed=button.CaptureMouse();
        }
        if(!pressed)return;
        e.Handled=true;
        UpdateBreathingVisual();
        media.SetPressed(true);
        audio.BeginGesture();
        pointerSounds.Down(e.Timestamp);
        CompressPortrait();
    }
    void UpdateDrag(Point pos,Rect travel) {
        if(!dragging){
            if(Math.Abs(pos.X-pressAt.X)<SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(pos.Y-pressAt.Y)<SystemParameters.MinimumVerticalDragDistance)return;
            quoteDeadline=TimeSpan.Zero;
            dragging=true;pointerSounds.StartHold();AnimatePortrait(null);if(expanded)SuspendBubble();
        }
        mascotAt=EdgeDock.Clamp(new Point(pos.X-grab.X,pos.Y-grab.Y),travel);
    }
    void Move(object sender,MouseEventArgs e) {
        if(!pressed || e.LeftButton!=MouseButtonState.Pressed)return;
        Point pos;Rect travel;if(!Pointer(out pos,out travel))return;
        UpdateDrag(pos,travel);if(dragging)Place(false);
    }
    void Release(object sender,MouseButtonEventArgs e) {
        if(!pressed)return;
        media.SetPressed(false);
        Point pos;Rect travel;int pid;
        bool ok=Pointer(out pos,out travel) && GetForegroundWindow()==host && Eligible(host,out pid) && pid==hostPid;
        if(ok){
            UpdateDrag(pos,travel);
            if(dragging){SnapToEdge(mascotAt,travel);SaveLayout();}
        }
        bool click=ok && !dragging;
        if(ok)pointerSounds.Up(e.Timestamp,dragging);else pointerSounds.Cancel();
        pressed=false;dragging=false;button.ReleaseMouseCapture();e.Handled=true;
        if(click){
            ReboundPortrait();
            ClickMascot();
        }else AnimatePortrait(null);
        UpdateBreathingVisual();
        Follow();
    }
    void SetPortraitFacing(double target) {
        portraitFacing.BeginAnimation(ScaleTransform.ScaleXProperty,null);
        portraitFacing.ScaleX=target;
    }
    void FlipPortrait(double target) {
        double current=Math.Max(-1.0,Math.Min(1.0,portraitFacing.ScaleX));
        double startTheta=Math.Acos(current);
        double endTheta=target<0?Math.PI:0.0;
        double span=Math.Abs(endTheta-startTheta);
        portraitFacing.BeginAnimation(ScaleTransform.ScaleXProperty,null);
        portraitFacing.ScaleX=target;
        if(span<0.01)return;
        double durationMs=Math.Max(60.0,FlipDurationMs*(span/Math.PI));
        var flip=new DoubleAnimationUsingKeyFrames{FillBehavior=FillBehavior.Stop};
        for(int i=0;i<=FlipSteps;i++){
            double t=(double)i/FlipSteps;
            double u=t<0.5?2*t*t:1-2*(1-t)*(1-t);
            double theta=startTheta+(endTheta-startTheta)*u;
            double sx=i==FlipSteps?target:Math.Cos(theta);
            flip.KeyFrames.Add(new LinearDoubleKeyFrame(sx,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(durationMs*t))));
        }
        flip.Freeze();
        portraitFacing.BeginAnimation(ScaleTransform.ScaleXProperty,flip);
    }
    internal void SnapToEdge(Point position,Rect travel,bool animate=true) {
        bool wasLeft=dock.IsLeft;
        dock.Snap(position,travel);
        bool flipped=wasLeft!=dock.IsLeft;
        if(flipped)placedZoom=0;
        double target=dock.IsLeft?-1:1;
        if(animate && flipped && shown)FlipPortrait(target);
        else SetPortraitFacing(target);
    }
    void FaceBubble(EdgeDock.BubbleTail tail){
        if(tail==bubbleTail)return;
        bubbleTail=tail;
        bool beside=tail==EdgeDock.BubbleTail.Left;
        bool below=tail==EdgeDock.BubbleTail.TopLeft;
        // Transform only the outline in its 224 x 162 design space.
        var matrix=Matrix.Identity;
        if(beside)matrix=new Matrix(0,162.0/224,-224.0/162,0,224,0);
        else if(tail!=EdgeDock.BubbleTail.Original)matrix=new Matrix(-1,0,0,below?-1:1,224,below?162:0);
        bubbleOutline.RenderTransform=new MatrixTransform(matrix);
        textArea.VerticalAlignment=beside?VerticalAlignment.Center:(below?VerticalAlignment.Bottom:VerticalAlignment.Top);
        textArea.Margin=beside?new Thickness(60,0,0,0):new Thickness(0);
        bubbleContent.Width=beside?138:BalanceCard.ContentWidth;
    }
    [DllImport("dwmapi.dll")]
    static extern int DwmGetWindowAttribute(IntPtr window,int attribute,out int value,int size);

    void ConfigureMenu(){
        if(SystemParameters.HighContrast)return;
        using(var stream=typeof(Widget).Assembly.GetManifestResourceStream("WidgetMenu.xaml"))
            sizeMenu.Resources=(ResourceDictionary)System.Windows.Markup.XamlReader.Load(stream);
        sizeMenu.Style=(Style)sizeMenu.Resources["WidgetMenu"];
        var itemStyle=(Style)sizeMenu.Resources["WidgetItem"];
        var sepStyle=(Style)sizeMenu.Resources["WidgetSeparator"];
        foreach(var entry in sizeMenu.Items){
            var item=entry as MenuItem;
            if(item!=null)item.Style=itemStyle;
            var sep=entry as Separator;
            if(sep!=null)sep.Style=sepStyle;
        }
        foreach(MenuItem item in appearanceMenu.Items)item.Style=itemStyle;
        foreach(var entry in alertsMenu.Items){
            var item=entry as MenuItem;
            if(item!=null)item.Style=itemStyle;
            var sep=entry as Separator;
            if(sep!=null)sep.Style=sepStyle;
        }
        zoomSlider.Style=(Style)sizeMenu.Resources["WidgetSlider"];
        sizeMenu.Opened+=(s,e)=>RefreshMenuTheme();
    }
    bool? previousDark;
    bool RefreshMenuTheme(){
        if(SystemParameters.HighContrast)return false;
        int darkFrame;
        bool dark=host!=IntPtr.Zero && DwmGetWindowAttribute(host,20,out darkFrame,sizeof(int))==0
            ?darkFrame!=0:Equals(Microsoft.Win32.Registry.GetValue(
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1),0);
        ApplyMenuTheme(dark);
        return dark;
    }
    void ApplyMenuTheme(bool dark){
        if(previousDark!=dark){
            previousDark=dark;
            sizeMenu.Resources["MenuSurface"]=ColorOf(dark?"#262930":"#FFFFFF");
            sizeMenu.Resources["MenuOutline"]=ColorOf(dark?"#454A56":"#DADCE0");
            sizeMenu.Resources["MenuSeparator"]=ColorOf(dark?"#383C46":"#E8EAED");
            sizeMenu.Resources["MenuInk"]=ColorOf(dark?"#E3E5E8":"#202124");
            sizeMenu.Resources["MenuCloseInk"]=ColorOf(dark?"#F28B82":"#B3261E");
            sizeMenu.Resources["MenuMuted"]=ColorOf(dark?"#B3B7BC":"#5F6368");
            sizeMenu.Resources["MenuHover"]=ColorOf(dark?"#363B47":"#F1F3F4");
            sizeMenu.Resources["MenuAccent"]=ColorOf(dark?"#8BB9FE":"#1967D2");
            sizeMenu.Resources["MenuRail"]=ColorOf(dark?"#54585E":"#DADCE0");
            sizeMenu.Resources["EditorCanvas"]=ColorOf(dark?"#1E1F20":"#F8F9FA");
            sizeMenu.Resources["EditorSelected"]=ColorOf(dark?"#334357":"#E8F0FE");
            sizeMenu.Resources["EditorOnAccent"]=ColorOf(dark?"#17314F":"#FFFFFF");
            sizeMenu.Resources["UsageSpendInk"]=ColorOf(dark?"#FF7B86":"#D94150");
            sizeMenu.Resources["UsageZeroInk"]=ColorOf(dark?"#57D39B":"#157A4F");
            sizeMenu.Resources["UsageWarnInk"]=ColorOf(dark?"#F6B756":"#B86B00");
            sizeMenu.Resources["UsageSubtleBar"]=ColorOf(dark?"#3F577C":"#B9D2FA");
            sizeMenu.Resources["UsageTrack"]=ColorOf(dark?"#303540":"#E9EEF6");
        }
    }
    MenuItem CreateZoomMenuItem() {
        var row=new StackPanel{Orientation=Orientation.Horizontal};
        var label=new TextBlock{Text="缩放",VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,8,0)};
        var value=new TextBlock{TextAlignment=TextAlignment.Right,VerticalAlignment=VerticalAlignment.Center,Width=42};
        value.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding("Value"){Source=zoomSlider,StringFormat="{0:0}%"});
        System.Windows.Automation.AutomationProperties.SetLabeledBy(zoomSlider,label);
        zoomSlider.ValueChanged+=(s,e)=>{if(shown)Place(false);};
        row.Children.Add(label);row.Children.Add(zoomSlider);row.Children.Add(value);
        return new MenuItem{Header=row,StaysOpenOnClick=true};
    }
    readonly ModelSelectorEvents modelEvents=new ModelSelectorEvents();
    int modelRevision;
    internal void Attach(IntPtr parent,int verifiedPid=0) {
        if(surface!=null)surface.Dispose();
        var parameters=new HwndSourceParameters("额度小人"){
            ParentWindow=parent,WindowStyle=0x40000000, // WS_CHILD, initially hidden.
            ExtendedWindowStyle=0x08000000,UsesPerPixelTransparency=true,
            AcquireHwndFocusInMenuMode=false,HwndSourceHook=KeepHostActive
        };
        parameters.SetPosition(0,0);parameters.SetSize(1,1);
        surface=new HwndSource(parameters);
        surface.Disposed+=(s,e)=>{
            if(s!=surface)return;
            if(quoteEditor!=null)quoteEditor.Close();
            if(soundEditor!=null)soundEditor.Close();
            if(usageWindow!=null)usageWindow.Close();
            surface=null;host=IntPtr.Zero;hostPid=0;shown=false;
            SetPortraitFacing(dock.IsLeft?-1:1);
            UpdateBreathingVisual();
            modelEvents.Watch(IntPtr.Zero,null);
            approvalPending=false;
            sizeMenu.IsOpen=false;
            inFlight=null;queryHost=IntPtr.Zero;
            SuspendBubble();
        };
        host=parent;hostPid=verifiedPid;
        nextCheck=DateTime.MinValue;
        nextUiaCheck=DateTime.MinValue;
        SetSelectedModel(null);
        surface.SizeToContent=SizeToContent.Manual;
        surface.CompositionTarget.BackgroundColor=Colors.Transparent;
        surface.RootVisual=this;
        var attached=surface;
        modelEvents.Watch(parent,model=>{
            Dispatcher.BeginInvoke(new Action(()=>{
                if(surface!=attached)return;
                modelRevision++;
                SetSelectedModel(model);
            }));
        });
    }
    void HideChild(){
        if(!shown)return;
        shown=false;
        approvalPending=false;
        SetPortraitFacing(dock.IsLeft?-1:1);
        UpdateBreathingVisual();
        ShowWindow(surface.Handle,0);
        SuspendBubble();
    }
    void Place(bool force) {
        Size client;Matrix scale;
        if(!Metrics(out client,out scale)){HideChild();return;}
        if(shown && !IsWindowVisible(surface.Handle))force=true;
        if(!IsWindowEnabled(surface.Handle))EnableWindow(surface.Handle,true);
        double zoom=Math.Min(zoomSlider.Value/100.0,Math.Min(client.Width/130,client.Height/128));
        var mascot=new Size(130*zoom,128*zoom);
        var range=EdgeDock.Travel(client,mascot);
        mascotAt=dragging?EdgeDock.Clamp(mascotAt,range):dock.Position(range);
        if(shown && !force && client==placedClient && scale==placedScale && zoom==placedZoom && mascotAt==placedAt){
            if(HasVisibleSiblingAbove(surface.Handle))
                SetWindowPos(surface.Handle,IntPtr.Zero,0,0,0,0,0x0013); // SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE
            return;
        }
        button.Width=mascot.Width;button.Height=mascot.Height;
        Rect bounds=new Rect(mascotAt,mascot);
        // Reserve space for the bulge on each side and the upward rebound.
        double sideRoom=mascot.Width*(1-PressedHeight)*WidthGainPerHeightLost/2;
        double headRoom=mascot.Height*(ReboundHeight-1);
        bounds=new Rect(bounds.X-sideRoom,bounds.Y-headRoom,bounds.Width+2*sideRoom,bounds.Height+headRoom);
        bounds.Intersect(new Rect(client));
        // Reserve the transparent bubble area even while it is hidden. Moving or
        // resizing a layered HWND on click can expose a frame without the portrait.
        var size=new Size(Math.Min(224*zoom,client.Width),Math.Min(162*zoom,client.Height));
        bubble.Width=size.Width;bubble.Height=size.Height;
        EdgeDock.BubbleTail tail;
        var speech=dock.PlaceBubble(mascotAt,client,mascot,size,out tail);
        FaceBubble(tail);
        // Keep the portrait clickable where the thought-bubble tail overlaps it.
        Panel.SetZIndex(button,speech.Y<mascotAt.Y && speech.Y+size.Height<=mascotAt.Y+mascot.Height/4+0.001?2:0);
        bounds.Union(new Rect(speech,size));
        Canvas.SetLeft(button,mascotAt.X-bounds.X);Canvas.SetTop(button,mascotAt.Y-bounds.Y);
        Canvas.SetLeft(bubble,speech.X-bounds.X);Canvas.SetTop(bubble,speech.Y-bounds.Y);
        double badgeX=dock.IsLeft?(mascotAt.X-bounds.X+mascot.Width-30*zoom):(mascotAt.X-bounds.X+6*zoom);
        double badgeY=mascotAt.Y-bounds.Y+6*zoom;
        double badgeZoom=Math.Max(0.75,Math.Min(1.25,zoom));
        workingBadgeScale.ScaleX=badgeZoom;workingBadgeScale.ScaleY=badgeZoom;
        Canvas.SetLeft(workingBadge,Math.Max(0,badgeX));Canvas.SetTop(workingBadge,Math.Max(0,badgeY));
        int x=(int)Math.Round(bounds.X*scale.M11),y=(int)Math.Round(bounds.Y*scale.M22);
        int w=(int)Math.Ceiling(bounds.Width*scale.M11),h=(int)Math.Ceiling(bounds.Height*scale.M22);
        if(!shown || force || x!=lastX || y!=lastY || w!=lastWidth || h!=lastHeight){
            if(!SetWindowPos(surface.Handle,IntPtr.Zero,x,y,w,h,0x0050)){placedZoom=0;return;} // SWP_NOACTIVATE | SWP_SHOWWINDOW
            shown=true;
            lastX=x;lastY=y;lastWidth=w;lastHeight=h;
        }else if(HasVisibleSiblingAbove(surface.Handle)){
            SetWindowPos(surface.Handle,IntPtr.Zero,0,0,0,0,0x0013);
        }
        placedClient=client;placedScale=scale;placedAt=mascotAt;placedZoom=zoom;
    }
    TimeSpan nextDiscovery;
    IntPtr SelectHost(IntPtr front,out int pid){
        if(Eligible(front,out pid))return front;
        int frontPid=pid;
        if(host!=IntPtr.Zero && Eligible(host,out pid))
            return frontPid==pid && front!=host?IntPtr.Zero:host;
        // Discover an already visible main window even when another app has focus.
        // Enumerate in Z order only while no usable attachment is available.
        if(lifetime.Elapsed<nextDiscovery)return IntPtr.Zero;
        nextDiscovery=lifetime.Elapsed+TimeSpan.FromSeconds(2);
        IntPtr found=IntPtr.Zero;int foundPid=0;
        EnumWindows((window,data)=>{
            int candidatePid;
            if(!Eligible(window,out candidatePid) || (candidatePid==frontPid && window!=front))return true;
            found=window;foundPid=candidatePid;return false;
        },IntPtr.Zero);
        pid=foundPid;return found;
    }
    void Follow() {
        if(!leader){
            try{leader=singleton.WaitOne(0);}catch(AbandonedMutexException){leader=true;}
            if(!leader)return;
            SubscribeEnvironmentEvents();
            LoadAppearance();
            LoadLayout();
            LoadAlerts();
            customSounds.Load();
        }
        FollowWindow(GetForegroundWindow());
    }
    internal void FollowWindow(IntPtr front){
        if(closedForSession)return;
        if(leader){
            CheckRefillProbe();
            var nowUtc=DateTime.UtcNow;
            if(nowUtc>=nextActiveCheck){
                nextActiveCheck=nowUtc.AddSeconds(agentWorking?1.5:3.0);
                CheckActiveTurn();
            }
        }
        if(sizeMenu.IsOpen){
            var popup=PresentationSource.FromVisual(sizeMenu) as HwndSource;
            var subPopup=appearanceMenu.IsSubmenuOpen?PresentationSource.FromVisual((MenuItem)appearanceMenu.Items[0]) as HwndSource:null;
            var alertPopup=alertsMenu.IsSubmenuOpen?PresentationSource.FromVisual((MenuItem)alertsMenu.Items[0]) as HwndSource:null;
            if((surface!=null && front==surface.Handle) || (popup!=null && front==popup.Handle) ||
                (subPopup!=null && front==subPopup.Handle) || (alertPopup!=null && front==alertPopup.Handle))front=host;
        }
        int pid;
        var target=SelectHost(front,out pid);
        if(front!=target || target==IntPtr.Zero){
            if(sizeMenu.IsOpen)sizeMenu.IsOpen=false;
            if(button.IsMouseCaptured)button.ReleaseMouseCapture();
        }
        if(pressed && (!button.IsMouseCaptured || !IsPrimaryButtonDown())){
            if(button.IsMouseCaptured)button.ReleaseMouseCapture();
            CancelPressState();
        }
        if(target==IntPtr.Zero){
            HideChild();
            return;
        }
        bool brokenSurface=surface==null || surface.IsDisposed || !IsWindow(surface.Handle) || GetParent(surface.Handle)!=target;
        bool refreshSurface=reattachNeeded && !pressed && !sizeMenu.IsOpen && quoteEditor==null && soundEditor==null && usageWindow==null;
        if(refreshSurface)reattachNeeded=false;
        bool sameHost=target==host && pid==hostPid;
        bool changed=!sameHost || brokenSurface || refreshSurface;
        if(changed){
            string preservedModel=sameHost?currentModel:null;
            if(sizeMenu.IsOpen)sizeMenu.IsOpen=false;
            if(button.IsMouseCaptured)button.ReleaseMouseCapture();
            // The host can close between foreground discovery and child creation.
            try { Attach(target,pid); } catch(System.ComponentModel.Win32Exception) { return; }
            if(preservedModel!=null){currentModel=preservedModel;media.Select(currentModel,pinnedName);}
        }
        bool wasShown=shown;
        Place(changed);
        if(shown){
            UpdateBreathingVisual();
            UpdateVisibleBalance(!wasShown);
            if(leader && !pressed && !sizeMenu.IsOpen && DateTime.UtcNow>=nextSayCheck){
                nextSayCheck=DateTime.UtcNow.AddMilliseconds(500);
                var say=TurnUsage.NextSay();
                if(say!=null)SayFromAgent(say);
            }
            var card=bubbleContent.Child as BalanceCard;
            if(card!=null)card.UpdateCountdowns(DateTimeOffset.UtcNow);
        }
        if(target==front){
            CheckActivity();
        }else if(leader && (agentWorking || approvalPending) && alerts.ApprovalAlert && !checkingApproval && DateTime.UtcNow>=nextBgApprovalCheck){
            nextBgApprovalCheck=DateTime.UtcNow.AddSeconds(2.5);
            CheckBackgroundApproval(target);
        }
    }
    void CloseForSession(){
        if(closedForSession)return;
        SaveLayout();
        closedForSession=true;
        SetPortraitFacing(dock.IsLeft?-1:1);
        UpdateBreathingVisual();
        UnsubscribeEnvironmentEvents();
        tick.Stop();
        if(quoteEditor!=null)quoteEditor.Close();
        if(soundEditor!=null)soundEditor.Close();
        if(usageWindow!=null)usageWindow.Close();
        sizeMenu.IsOpen=false;
        if(button.IsMouseCaptured)button.ReleaseMouseCapture();
        pointerSounds.Cancel();
        audio.Dispose();
        Collapse();
        modelEvents.Watch(IntPtr.Zero,null);
        if(surface!=null)surface.Dispose();
    }
    public void Dispose(){CloseForSession();balanceChanged.Dispose();if(leader) singleton.ReleaseMutex();singleton.Dispose();}
}
