# 反重力猫猫插件 v0.8.1

Windows x64 版热修复更新。彻底修复 **Windows 11 24H2 / 25H2 / 26H2（如 Build 26300）+ 新版 Antigravity（Electron / DirectComposition）下猫猫本体透明隐身（可点击但看不到画面）** 的兼容性问题，并同步加固多屏 DPI、窗口置顶、虚拟桌面切换与非焦点点击体验。

## 本版改动

- **彻底修复 Windows 11 24H2 / 25H2 / 26H2 猫猫本体全透明隐身问题（`Widget.cs`）**：
  - 将猫猫渲染载体由跨进程 `WS_CHILD + UsesPerPixelTransparency` 重构为 **Owned 独立顶层透明层（`WS_POPUP | WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE` + `GW_OWNER` 绑定 Antigravity 主窗口）**，彻底绕开新版 DWM / MPO 与 Chromium DirectComposition 吞掉跨进程分层子窗口重定向位图的问题。
  - 引入按宿主进程与线程隔离的轻量级 **`SetWinEventHook` 实时跟随**（监听位置变化、最小化/恢复、隐藏/显示与宿主销毁），窗口拖动仅走纯 `SetWindowPos` 快速路径，零多余 WPF 重排。
- **跨窗体验与边界加固（6 项审计修复）**：
  - 所有叠加层 `SetWindowPos` 统一加入 `SWP_NOOWNERZORDER`，杜绝调整猫猫 Z 序时反扰 Antigravity 宿主层级或置顶状态；完整支持宿主 `WS_EX_TOPMOST` 置顶与取消置顶双向同步，且确保无关前景软件始终正常覆盖猫猫。
  - `WM_MOUSEACTIVATE` 真实输入时机自动激活后台宿主并返回 `MA_NOACTIVATE`，点击与右键菜单均响应顺畅且不抢 Antigravity 焦点。
  - 监听 `WM_DPICHANGED` 在跨不同缩放比多显示器拖动时即时归位；新增 `DWMWA_CLOAKED` 检测，切换 Windows 虚拟桌面自动隐藏；宿主弹出对话框期间移动宿主不再误唤醒已隐藏的猫猫。
  - 严格模式 `/warn:4 /warnaserror` 零警告编译通过，全量 11 组回归测试（含新增的弹窗防误唤醒、置顶升降级与宿主销毁清理用例）全部通过。

## 包含 v0.8.0 全部核心特性

- 全 4 只内置猫猫（Gemini / Hydrogen / Carbon / Argon）低周额（`<15%`）专属「傻化」表情。
- 官方 / 提前每周额度重置主动提醒（15 分钟巡检、原生通知、4 音阶轻响与金色报喜气泡）。
- 「显示全部模型额度」顶部胶囊页签（点击 / 滚轮切换 + 低额度红点）。
- 边缘迷你探头模式（默认关闭，可按需开启）、零门槛透明 PNG 自定义皮肤、多会话并发审批切窗与统一设置中心。

## 下载与安装

下载本版的两个附件：

- `antigravity-catgirl-quota-plugin-0.8.1-windows-x64.zip` 包含运行程序、钩子、素材和 README。
- `antigravity-catgirl-quota-plugin-0.8.1-windows-x64.zip.sha256` 用于校验下载内容。

将 ZIP 解压到新建的 `antigravity-catgirl-quota-plugin` 目录，然后运行 `agy plugin install .\antigravity-catgirl-quota-plugin`。若使用 GitHub 仓库地址，也可直接运行 `agy plugin install <本仓库的 HTTPS 地址>`。重启 Antigravity 桌面应用后生效。
