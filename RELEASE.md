# 反重力猫猫插件 v0.8.4

Windows x64 版「区形态」与动态精灵表巡逻引擎更新。新增右键菜单顶部 **「切换形态（好女孩 / ！？区区？！）」** 与内置 **Gemini 本体区形态**（12 FPS 手绘抖动、彩发底色零水波纹），支持**上下左右四边贴墙爬行**与默认关闭的 **「绕窗口整圈爬行」**，并为社区自定义皮肤包全面扩展**动态精灵表、工作动画、缩放表演动画与 `hitboxInset` 越界裁剪碰撞箱**能力。

## 本版改动

- **右键顶部「切换形态」与内置 Gemini 区形态（`assets/character-sheet.crawler.png`、`MascotMedia.cs`、`Widget.cs`、`DesktopAlert.cs`、`SettingsWindow.cs`）**：
  - 右键菜单最顶部新增「切换形态」→「好女孩」/「！？区区？！」，设置中心「皮肤与导入」同步联动，形态偏好自动持久化到 `alerts.txt`（`crawlerMode=0/1`）。
  - 切到「！？区区？！」时展示内置 Gemini 本体区形态（3 帧 12 FPS 纯墨线手绘抖动）及本地巡逻型自定义皮肤包；切回「好女孩」时展示原猫猫与 Claude娘及普通静态自定义皮肤。
- **四边附着爬行与「绕窗口整圈爬行」（`Widget.cs`、`EdgeDock.cs`、`DesktopAlert.cs`）**：
  - 巡逻皮肤支持拖放或通过「附着边缘」切换到底边（`0°`）、顶边（`180°`）、左边（`+90°`）、右边（`-90°`）0px 贴墙爬行，自动校正前进朝向与气泡弹位，拖起时自动回正、松手原子化贴墙；巡逻采用 60Hz `CompositionTarget.Rendering` 与纯 Win32 `SetWindowPos` 零布局快路径，悬停/点查余额/开菜单即时刹停。
  - 「巡逻速度」子菜单整合「暂停巡逻」与「慢 / 中 / 快」联动；「附着边缘」子菜单内置默认关闭的「绕窗口整圈爬行」（`patrolLoop=0/1`），开启后爬到转角自动转过 90° 顺/逆时针爬遍四边，点选单边自动退回单边折返。
- **动态精灵表与表演动画自定义皮肤引擎（`CustomSkins.cs`、`MascotMedia.cs`、`Widget.cs`）**：
  - `skin.json` 扩展支持多帧待机（`frames`/`fps`）、低周额（`low`/`lowFrames`）、AI 工作中（`working`/`workingFrames`/`workingFps`）、巡逻参数（`patrol`/`patrolSpeed`/`facesLeft`）及多组表演动画（`shows`，支持 `scale` 与 `hitboxInset` 碰撞箱缩进 + `WM_NCHITTEST` 透明穿透 + 宿主边界自然裁剪）。
  - 精灵帧解码时强制展平为 96 DPI 独立冻结 `Bgra32`、动画态自动关闭 `BitmapCache`、表演动画单驻留按需加载、自定义皮肤菜单图标内存缓存（零重复磁盘解码）。
- **代码自查加固与完整测试（`V07Audit.cs`、`Regression.cs`、`LedgerAudit.cs`）**：
  - 修复拖拽松手/失焦贴边时序、竖边快路径角落裁剪保护及极矮窗口整圈转角安全回退；补充动态巡逻皮肤、形态切换、四边贴墙与 8 转角整圈爬行专项测试，`build.ps1` 零警告重编，`tests/run.ps1` 三套回归全量通过。

## 下载与安装

下载本版的两个附件：

- `antigravity-catgirl-quota-plugin-0.8.4-windows-x64.zip` 包含运行程序、钩子、素材和 README。
- `antigravity-catgirl-quota-plugin-0.8.4-windows-x64.zip.sha256` 用于校验下载内容。

将 ZIP 解压到新建的 `antigravity-catgirl-quota-plugin` 目录，然后运行 `agy plugin install .\antigravity-catgirl-quota-plugin`。若使用 GitHub 仓库地址，也可直接运行 `agy plugin install <本仓库的 HTTPS 地址>`。重启 Antigravity 桌面应用后生效。
