# 反重力猫猫插件 v0.3.36

Windows x64 版。点击窗口边缘的猫猫可查看 Gemini 配额和重置时间，右键可管理角色、语录和按下／松开音效。

## 本版改动

- 项目英文名定为 **Antigravity Catgirl Quota Plugin**。插件清单、MCP 握手和安装包统一使用 `antigravity-catgirl-quota-plugin`。
- 维护交接报告改为 Markdown，见仓库根目录和安装包中的 `HANDOFF.md`。
- 升级已启用的 `quota-buddy` 时，先执行 `agy plugin disable quota-buddy`，再安装新版。个人语录、音效和形象设置沿用原目录。

## 随本版发布的审计修复

- 按下和松开选择同一音频时只导入一次。清空其中一个动作，另一个动作仍可播放。
- 清理过期轮次记录时，只处理符合插件命名规则的状态文件。暂时被占用的旧文件不会阻断新一轮结算。
- 整理为可从 GitHub 仓库根目录直接安装的 Antigravity 插件，附带猫猫图标、预编译程序和中文使用说明。

## 下载与安装

下载本版的两个附件：

- `antigravity-catgirl-quota-plugin-0.3.36-windows-x64.zip` 包含运行程序、钩子、素材和 README。
- `antigravity-catgirl-quota-plugin-0.3.36-windows-x64.zip.sha256` 用于校验下载内容。

将 ZIP 解压到新建的 `antigravity-catgirl-quota-plugin` 目录，然后运行 `agy plugin install .\antigravity-catgirl-quota-plugin`。若使用 GitHub 仓库地址，也可直接运行 `agy plugin install <本仓库的 HTTPS 地址>`。重启 Antigravity 桌面应用后生效。
