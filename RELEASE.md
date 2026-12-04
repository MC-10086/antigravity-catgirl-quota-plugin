# 反重力猫猫插件 v0.6.0

Windows x64 版。点击窗口边缘的猫猫可查看多模型套餐配额、单轮消耗和重置时间，右键可打开「用量账本与趋势」查看近 7 天消耗趋势与模型耗额排行；拖动换边支持二维竖轴纸片翻转动效，并集成 AI 工作搭档联动与额度满血回满提醒。

## 本版改动

- **新增配额消耗账本与近 7 天趋势（`UsageHistory` + `UsageWindow`）**：
  - 每轮对话结算自动以 JSONL 写入 `%LOCALAPPDATA%\QuotaBuddy\history.jsonl`，结合 transcript 尾窗（64 KB）解析真实模型名（排除工具输出内的转义 JSON），并按 60 天 / 1500 条 / 384 KB 低水位自动压缩，防止文件无限膨胀或频繁重写。
  - 右键菜单新增「用量账本与趋势」窗口：提供**今日 / 近 7 天 / 全部**三档统计 KPI、**近 7 天消耗趋势柱状图**（默认按「每周额度」展示，支持卡片右上角一键切换「五小时」额度，整列悬停显示双维度明细）、**模型耗额排行**与**近期每轮明细**，结算后自动实时刷新，完整跟随深浅主题与高对比度模式。
- **新增「显示全部模型额度」多模型分组开关**：
  - 右键菜单新增可勾选的「显示全部模型额度」（持久化于 `alerts.txt` 的 `showAllModels`），支持按需展开或隐藏 Claude / GPT 等第三方模型额度。
  - 统一联动气泡余量卡片、单轮消耗扣减、回满监测后台探测（关闭时完整跳过所有第三方周期桶）以及 MCP 工具 `get_quota_summary`（新增可选 `includeAllModels` 参数）。
- **新增左右边缘停靠「二维纸片翻转」动效**：
  - 猫猫在右侧 / 顶底边与左侧边缘之间切换停靠时，通过冻结的 WPF 关键帧动画（280ms、`cos(θ)` 二次缓入缓出、`FillBehavior.Stop`）绕竖直中轴平滑翻面，支持中途反向折返无缝衔接，动画结束即释放时钟零常驻开销。
- **修复单轮对话消耗多次弹窗 BUG**：
  - 当一轮对话触发后台任务暂停（`Stop(fullyIdle=false)`）时不再提前弹出中间消耗气泡，保留初始快照并在整轮真正完成（`fullyIdle=true`）时严格只弹出一次最终结算并清理同会话残留旧通知；切屏恢复未读消耗气泡时也不再重复播放弹入动画。
- **全量代码审计与稳定性加固**：
  - 修复 `CustomSounds.Load()` 在 `settings.txt` 遇瞬时读锁异常时误触发孤立 WAV 清理的风险。
  - 修复宿主窗口直接关闭时 `surface.Disposed` 未停止干活呼吸常驻动画的 CPU 泄漏问题。
  - 拆分 `DesktopAlert` 提示音缓存锁与播放锁，消除连续提醒对 WPF UI 线程的阻塞；修复 `mascot_say` 160 字截断劈开 UTF-16 Emoji 代理对及非法 XML 字符导致 Toast 静默丢失的问题。
  - 修复 `InvalidateSettledBalance` 消费信号后账本偶发漏刷、近 100% 余额环 `ArcTo` 退化、仅 3P 消耗时显示 `Gemini -0%`、账本跨午夜刷新以及 `.notice` / `.say` 并发竞争单文件中断遍历等问题。

## 下载与安装

下载本版的两个附件：

- `antigravity-catgirl-quota-plugin-0.6.0-windows-x64.zip` 包含运行程序、钩子、素材和 README。
- `antigravity-catgirl-quota-plugin-0.6.0-windows-x64.zip.sha256` 用于校验下载内容。

将 ZIP 解压到新建的 `antigravity-catgirl-quota-plugin` 目录，然后运行 `agy plugin install .\antigravity-catgirl-quota-plugin`。若使用 GitHub 仓库地址，也可直接运行 `agy plugin install <本仓库的 HTTPS 地址>`。重启 Antigravity 桌面应用后生效。
