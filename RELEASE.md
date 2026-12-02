# 反重力猫猫插件 v0.5.0

Windows x64 版。点击窗口边缘的猫猫可查看 Gemini 配额、单轮消耗和重置时间；支持 AI 工作搭档联动（MCP 播报与余额读取、干活呼吸陪伴、后台审批与额度满血回满 Windows 右下角原生弹窗），右键可管理角色、语录、缩放、提醒联动与按下／松开音效。

## 本版改动

- **新增工作搭档联动（MCP 工具 + 陪伴动效 + 后台审批通知）**：
  - 向 Antigravity 暴露 `mascot_say`（主动冒泡播报、轻提示音、可选右下角 Windows 通知，支持跨进程中继到挂件）与 `get_quota_summary`（读取五小时与每周剩余额度及重置时间）两个 MCP 工具。
  - AI 干活期间猫猫自动轻呼吸并亮起三点状态角标，回合结束时轻弹跳提示。
  - 等待审批时：前台播放内置柔和提示音，切屏后台时在右下角弹出 Windows 10/11 原生通知（点击即可切回 Antigravity 主窗口）。
  - 右键菜单新增「提醒与联动」子菜单（可分别开关回满弹窗、审批通知、干活呼吸，并支持「测试右下角提醒」），设置保存在 `%LOCALAPPDATA%\QuotaBuddy\alerts.txt`。
- **新增额度满血回满右下角 Windows 弹窗**：
  - 本地持久化记录未满额度窗口（`%LOCALAPPDATA%\QuotaBuddy\refill-watch.txt`），窗口最小化或切屏时也会在到达重置时间后按退避间隔（8s/30s/60s/120s/300s/600s）后台低频探测。
  - 五小时或每周额度恢复 100% 时立即在右下角弹出 Windows 原生通知（前台同步弹出「满血复活」庆祝气泡），同时修复退避耗尽误重启与无 `resetTime` 桶被永久去重的问题。
- **重做单轮对话消耗气泡视觉（无边框双色圆环风格）**：
  - 改为贴合 Antigravity 原生美术风格的无边框布局（1:1 渲染不缩放）、Gemini 渐变四角星标题、发丝级分割线与温暖珊瑚红扣减数字，会话 ID 移至悬停 `ToolTip`。
  - 圆环升级为平口端点的按比例双色进度环（剩余额度绿/黄/红 + 本轮扣减珊瑚红，极小扣减仅保留约 1px 可见下限，不再虚胖）。
  - 「本轮无扣减」「并行对话中」「窗口已刷新」「暂无对比基线」四类状态同步升级为原生风格状态卡。
- **修复单轮消耗与并发判定 BUG**：
  - 兼容 Antigravity 2.x 钩子负载（`transcript_full.jsonl`、proto3 零值字段省略与 `artifactDirectoryPath` 兜底），修复新版本下无法记录单轮消耗的问题。
  - 修复单对话误报「同时开启多个对话并行」的两类根因：一是后台任务/命令完成后 Antigravity 2.x 唤醒同一对话触发新 `PreInvocation` 时误被 `selfWaiting` 判为并行（现无缝延续原始基线累计结算）；二是回退对话残留 `.turn` 长期污染后续轮次（记录 `language_server` PID、将并行活跃窗收紧为 5 分钟、标记共享时保留对端原始时间戳，且不再误续命已关闭的 `.turn` 文件）。
- **深度性能优化与全量代码审计修复**：
  - 根治重启插件后 UI 线程高频扫盘抛异常导致的 ~25% CPU 卡顿（直接定位存活 `language_server` 进程 + 活跃轮次检测异步化 + 15 秒 PID 缓存）。
  - 为立绘启用 `BitmapCache(2.0)` 并将呼吸与角标动画对齐降至 8 FPS，大幅降低分层窗口 `UpdateLayeredWindow` 内核态 CPU 占用；移除 `ModelSelectorEvents` 全局 `NameProperty` 监听的 `CacheRequest`，消除流式输出期间的跨进程 COM 属性拉取风暴。
  - 实现空闲时 UIA 轮询自适应退避（1.5s → 8s）、非宿主 Chromium 进程 PID 5 秒缓存、WinRT Toast 线程池异步化、`NextSay` 零分配空轮询、启动菜单图标 `DecodePixelWidth=128` 减内存（私有内存降低约 18–20 MB），并新增 `CustomSounds` 孤立转码 WAV 自动清理与 `XHigh` 推理挡位后缀识别。

## 下载与安装

下载本版的两个附件：

- `antigravity-catgirl-quota-plugin-0.5.0-windows-x64.zip` 包含运行程序、钩子、素材和 README。
- `antigravity-catgirl-quota-plugin-0.5.0-windows-x64.zip.sha256` 用于校验下载内容。

将 ZIP 解压到新建的 `antigravity-catgirl-quota-plugin` 目录，然后运行 `agy plugin install .\antigravity-catgirl-quota-plugin`。若使用 GitHub 仓库地址，也可直接运行 `agy plugin install <本仓库的 HTTPS 地址>`。重启 Antigravity 桌面应用后生效。
