# 反重力猫猫插件 v0.8.2

Windows x64 版体验与全版本兼容增强更新。新增 **4 只内置猫猫专属垂耳睡姿与整套轻量微动画（待机眨眼 / 工作中抖耳 / 久置 10 分钟打瞌睡 + 主题自适应 `Zzz`）**，一次性落地 **6 项跨版本 Windows（Win10 1809～22H2 / Win11 22H2～26H2 / ARM64 / N / LTSC）兼容性加固**，并彻底修复每周额度重置提醒的重复弹窗与漂移误判问题。

## 本版改动

- **全 4 只猫猫轻量微动画与久置打瞌睡（`MascotMedia.cs`、`Widget.cs`、`SettingsWindow.cs`）**：
  - 全新绘制并对齐 Gemini / Hydrogen / Carbon / Argon 四只内置猫猫的同画风垂耳闭眼睡姿素材（`assets/*.doze.png`），按需懒加载、零启动开销。
  - **待机眨眼**：空闲时每 4.2~8.8 秒自然眨眼 130ms（按需单次定时，无常驻高帧率循环）。
  - **工作中抖耳**：AI 干活期间每 3.8~7.6 秒轻抖猫耳 220ms。
  - **久置打瞌睡**：连续可见空闲 10 分钟后切换垂耳闭眼睡姿，配合 6 FPS 轻柔垂直呼吸（无左右摇晃）与 8 FPS 飘升 `Zzz`（自动跟随深/浅 IDE 主题换色，顶边停靠不裁切）；鼠标划过、点击、拖拽、窗口从最小化恢复或新任务到达即刻惊醒。
  - 表情优先级严格保持 `按压 > 低周额傻化 > 眨眼/打瞌睡 > 待机`，并在设置中心提供一键开关（默认开启，持久化 `microAnim=1`）。
- **6 项跨版本 Windows 兼容性加固（`Quota.cs`、`DesktopAlert.cs`、`Widget.cs`、`EditorWindow.cs`、`CustomSounds.cs`、`SoundEditor.cs`）**：
  - 进程路径读取由 `Process.MainModule` 替换为 `OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION) + QueryFullProcessImageNameW`，解决 Win11 ARM64 与受限权限进程识别失败。
  - Win10（Build `<22000`）Toast 通知优先复用已注册的 `electron.app.Antigravity` AUMID，并实现无锁同步/异步 `toast.Failed` 自动回退轻提示音。
  - 跨不同缩放比多显示器引入 `GetDpiForWindow` 根画布 DPI 补偿，消除混合 DPI 拖动缩放错位与抖动。
  - 设置中心新增「软件渲染兼容模式」开关，一键切换 `RenderMode.SoftwareOnly` 自救个别显卡驱动导致的透明或花屏。
  - 深色标题栏 `DwmSetWindowAttribute` / `DwmGetWindowAttribute` 兼容 `20 → 19` 回退（支持 Win10 1809–1909）。
  - 自定义音频导入直通标准 48kHz/16-bit/立体声 PCM `.wav`（无需 WinRT），并通过 `[MethodImpl(NoInlining)]` 隔离 Media Foundation，在 Windows N/KN/LTSC 精简版下给出清晰提示而非崩溃。
- **每周额度重置提醒可靠性修复与有界错误日志（`Program.cs`、`RefillMonitor.cs`、`Widget.cs`、`Quota.cs`、`ErrorLog.cs`）**：
  - 新增极轻量有界错误日志（`%LOCALAPPDATA%\QuotaBuddy\error.log`）：仅在发生未捕获异常、钩子或窗口挂载故障时写入，自动脱敏 Windows 用户名与 Token，60 秒同类错误防刷屏限流，双文件轮转（`error.log` + `error.log.1`）严格限额 `≤ 256 KB`，设置中心常规页提供一键「打开错误日志…」定位文件方便用户反馈。
  - 非 Leader 多窗口 MCP 进程不再调用 `ObserveQuota`，杜绝多开重复弹窗与竞争写 `refill-watch.txt`。
  - 增加 `±15m` 服务器 `resetTime` 漂移容忍、收紧非满额周重置判定条件、为后台周巡检失败引入 `30s → 60s → 120s → 15m` 退避，并修复超时边界竞态。
  - 回归测试套件全程接管通知与提示音 Sink，彻底杜绝跑测试时误弹桌面通知；新增 `WindowsCompatAudit` 与微动画专项回归测试，严格模式 `/warn:4 /warnaserror` 零警告全量通过。

## 下载与安装

下载本版的两个附件：

- `antigravity-catgirl-quota-plugin-0.8.2-windows-x64.zip` 包含运行程序、钩子、素材和 README。
- `antigravity-catgirl-quota-plugin-0.8.2-windows-x64.zip.sha256` 用于校验下载内容。

将 ZIP 解压到新建的 `antigravity-catgirl-quota-plugin` 目录，然后运行 `agy plugin install .\antigravity-catgirl-quota-plugin`。若使用 GitHub 仓库地址，也可直接运行 `agy plugin install <本仓库的 HTTPS 地址>`。重启 Antigravity 桌面应用后生效。
