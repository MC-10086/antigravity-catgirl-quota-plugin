# 反重力猫猫插件

**Antigravity Catgirl Quota Plugin** · Windows x64

一只住在 Google Antigravity 桌面窗口边缘的猫猫。点它就能在气泡中查看 Gemini 套餐的五小时和每周剩余额度，以及距离重置还有多久。它也会在需要你批准操作时提醒你。

![Gemini 猫猫显示套餐额度、Carbon 猫猫说出语录；图中使用演示数据](docs/preview.png)

## 让 Agent 安装

**从旧版升级**：如果 `agy plugin list --json` 显示旧标识 `quota-buddy` 已启用，请先运行 `agy plugin disable quota-buddy`，再安装新版，避免两份轮次钩子同时运行。新标识为 `antigravity-catgirl-quota-plugin`；原有语录、声音和固定形象仍从同一用户目录读取。

把本仓库的 GitHub 网页地址和下面这句话发给你的 Agent：

> 请在这台 Windows 电脑上安装这个 GitHub 仓库里的「反重力猫猫插件」。用我给的仓库 HTTPS 地址执行 `agy plugin install <仓库地址>`，再用 `agy plugin list --json` 确认 `antigravity-catgirl-quota-plugin` 已安装并启用。

需要 **Windows x64、Antigravity 桌面应用**，以及可运行的 `agy` 命令。仓库内含预编译的 Windows 程序，直接安装后即可使用。第一次安装 CLI 可参考 [Google 官方入门指南](https://antigravity.google/docs/getting-started?tab=cli)。

### 从仓库或 Release 安装

如果已经用 Git 克隆了本仓库，在仓库根目录运行：

```powershell
agy plugin validate --strict .
agy plugin install .
agy plugin list --json
```

也可以下载 Release 中的 Windows x64 ZIP 和同名 `.sha256` 文件。用下面的命令计算 ZIP 的 SHA-256，与校验文件中的值比对，再解压到一个新文件夹并安装：

```powershell
Get-FileHash .\antigravity-catgirl-quota-plugin-0.4.1-windows-x64.zip -Algorithm SHA256
Expand-Archive .\antigravity-catgirl-quota-plugin-0.4.1-windows-x64.zip -DestinationPath .\antigravity-catgirl-quota-plugin
agy plugin install .\antigravity-catgirl-quota-plugin
```

在 Antigravity 的 **Customizations → Installed** 中查看「反重力猫猫插件」。如已禁用，运行 `agy plugin enable antigravity-catgirl-quota-plugin`。从系统托盘退出并重开 Antigravity，打开主窗口后猫猫会出现在右下角。卸载命令为 `agy plugin uninstall antigravity-catgirl-quota-plugin`。[官方插件安装说明](https://antigravity.google/docs/marketplace)

## 怎么和猫猫互动

| 操作 | 效果 |
| --- | --- |
| 左键点猫猫 | 弹出矢量思考气泡显示额度和重置倒计时（圆角进度环按余量自动分色：充足绿、`15%～40%` 琥珀黄、`<15%` 珊瑚红胶囊预警）。再点收起，空闲 5 秒自动收起。 |
| 手动收起额度后，1 秒内再点 | 随机说一句语录。点击猫猫可收起语录，空闲 5 秒也会自动收起。语录收起后，下次点击猫猫显示额度。语录按内容避重，右键可以添加或删除。 |
| 拖动猫猫并松手 | 吸附到最近的窗口边缘，停在左侧时自动翻转，并自动记住停靠位置。 |
| 右键 → 角色形象 | 跟随当前模型（切模型自动换装并轻弹跳），或固定为 Gemini、Hydrogen、Carbon、Argon（子菜单含迷你猫猫头像）。 |
| 右键 → 自定义音效 | 分别为按下和松开选取 WAV、MP3 或 M4A。留空的一侧静音，也可以恢复默认的小黄鸭点按声。 |
| 右键 → 缩放／关闭猫猫 | 缩放范围为 50%～200%，自动保存偏好。关闭只对本次运行生效，重启反重力后会再次显示。 |

### 额度、提醒与本地数据

插件在本机通过回环连接向 Antigravity 桌面后台查询配额，复用当前登录会话。Gemini 气泡以矢量外框和弹入动效展示服务返回的额度周期与剩余时间。查询结果短时缓存，收到轮次结算信号后会刷新。地区、套餐和宿主版本都可能影响可用字段。

插件通过 Windows 辅助功能读取模型选择和审批控件（等待批准时弹出「等待确认」徽章气泡并轻弹跳提醒），通过 `PreInvocation` 和 `Stop` 钩子比较同一轮前后的余额，以高亮胶囊展示单轮扣减、当前剩余额度及重置倒计时。并行对话、额度重置或缺少起始数据时，猫猫会说明本轮用量无法单独计算。扣减反映账户余额变化，可能受其他设备或服务端延迟影响。

挂件会自动监测并恢复长时间运行、休眠唤醒、锁屏解锁或显示器切换后的子窗口层级与输入状态。形象选择（`appearance.txt`）、缩放与停靠位置（`layout.txt`）、个人语录（`quotes.txt`）、导入的声音（`sounds\`）和临时轮次状态保存在 `%LOCALAPPDATA%\QuotaBuddy`。轮次记录使用会话标识和额度快照。账户授权字段仅用于本机的配额请求。

## 开发与发布

维护入口见 [交接报告](HANDOFF.md)，包括代码入口、发版检查、旧版迁移和故障定位。

仓库根目录即插件根目录。`plugin.json` 是清单，`mcp_config.json` 启动挂件，`hooks.json` 注册轮次钩子。两者都调用随仓库分发的 `scripts/QuotaBuddy.exe`。`src/` 为 C# / WPF 源码，`assets/` 为挂件所需素材，`tests/` 为回归测试。

在 Windows x64 上使用 64 位 PowerShell，构建脚本调用 Windows 的 .NET Framework 4.x 编译器、WPF 和 WinRT 元数据。运行以下命令：

```powershell
.\build.ps1
.\tests\run.ps1
agy plugin validate --strict .
.\package.ps1
```

`package.ps1` 重新编译并在 `dist/` 生成可安装的 ZIP 和 SHA-256 文件。新版本应同步更新 `plugin.json` 和 MCP 握手版本，并将重新编译的可执行文件一并提交，以便用户直接从 GitHub URL 安装。

猫猫点击互动参考了 [DeepSeek Balance Whale Widget](https://github.com/MeteorNOX/DeepSeek-Balance-Whale-Widget)。本项目基于 Windows 原生子窗口和 WPF 实现。

## 替换角色图

默认角色使用随包的蓝发猫耳小人，人物通过 `assets\character.clip` 轮廓从原稿 `assets\character-sheet.png` 裁切显示；思考气泡则采用纯 WPF 矢量绘制，任意缩放与贴左翻转都清晰锐利。如需只替换人物，可将透明 PNG 放在已安装插件的 `assets\mascot.png`，下次加载插件生效。

### 模型角色和左键音效

`assets/mascots.json` 可配置默认素材和模型专属素材。所有路径相对于 `assets`，图片使用透明 PNG，音效使用短 PCM WAV。下面的文件名和模型 ID 均为示例。

```json
{
  "default": { "tapSound": "sounds/tap.wav", "pressSound": "sounds/press.wav", "clickSound": "sounds/release.wav" },
  "models": {
    "example-model-id": {
      "image": "characters/blue.png",
      "clickSound": "sounds/blue.wav"
    }
  }
}
```

图片和音效可分别配置。默认图片依次采用 `default.image`、`mascot.png`、内置角色。模型缺少某项素材时沿用对应的默认素材。连续点击时，每次新的左键按下都会打断上一次手势的音效并清空待播声音。按住不足 120 毫秒就松手且未拖动时播放 tapSound（默认是小黄鸭）。按住达到 120 毫秒或开始拖动时播放 pressSound，松开时播放 clickSound。未配置 tapSound 时沿用原来的两段播放方式。拖动也使用同一对按下和松开音效，右键仅打开菜单。旧配置若只有 clickSound，仍在单击完成时播放。更改配置后重新加载挂件。

挂件订阅反重力模型按钮的 Windows 辅助功能名称变更通知，收到选中模型的新名称时立即更新角色。首次挂载、按钮重建或漏发通知时，复用前台审批检查（约每 1.5 秒）校准角色。Hydrogen、Carbon、Argon 各有对应形象。Carbon 使用黑发角色，Argon 使用紫色护目镜角色。两张原稿通过同名 .clip 轮廓显示人物，沿用点击时展开的气泡。切换到没有配置角色的模型时恢复默认角色。模型名称优先完整匹配，再尝试去掉末尾的推理强度（例如 Medium）。

## 官方资料

- [Antigravity 插件构建规范](https://antigravity.google/docs/build-plugins/)
- [Antigravity 桌面设置和模型配额](https://antigravity.google/docs/settings)
- [插件 MCP 配置](https://antigravity.google/docs/mcp)
