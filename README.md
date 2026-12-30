<p align="center">
  <img src="Assets/HardwareHubIcon.svg" width="80" height="80" alt="驱动管理器图标">
</p>

# 驱动管理器 · Driver Manager

**v1.0.0** · Windows 10 / 11 x64 · 简体中文 · 离线安装

桌面上放满了各个厂商的快捷方式？驱动管理器把显卡、主板、键鼠和音频设备的控制软件放在同一个窗口里。想调鼠标 DPI 时，打开驱动管理器直接选择鼠标驱动，不必满电脑找驱动。

[下载安装](#install) · [使用指南](#usage) · [软件识别库](Database/README.md) · [从源码构建](#build) · [首版说明](docs/releases/v1.0.0.md)

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/main-dark.png">
    <img src="docs/images/main-light.png" alt="驱动管理器主界面，展示软件搜索、扫描、手动添加和硬件标签" width="886">
  </picture>
</p>

<p align="center">
  <a href="docs/images/main-light.png">浅色界面</a> · <a href="docs/images/main-dark.png">深色界面</a> · 图中为示例软件列表
</p>

> 驱动管理器负责查找和启动电脑上已安装的硬件控制软件。具体设置仍在厂商应用中完成。它不会下载、安装、更新或卸载系统驱动。

<a name="install"></a>

## 下载安装

1. 打开本仓库的 [**最新发布页**](https://github.com/BlackWhiteYwXc/DriverManager/releases/latest)，在版本下方的 **Assets** 中下载 **`DriverManager-Setup.exe`**。安装只需这一个文件，`Source code` 压缩包供开发者使用。
2. 运行安装包，选择安装目录，按需勾选「创建桌面快捷方式」。例如，选择 `E:\Apps` 后，新安装的文件会放进 `E:\Apps\驱动管理器`。
3. 点击「开始安装」，完成后点击「启动应用」。以后可以从桌面快捷方式或安装目录中的 `驱动管理器.exe` 打开。

适用于 64 位 Windows 10 / 11。安装器使用 .NET Framework 4.8，主程序自带 .NET 运行时、Windows App SDK 和离线识别库。安装后请保留整个程序目录，单独复制主程序 EXE 会缺少依赖。

**手动升级**时，先退出驱动管理器，运行新版安装包，选择原安装目录并确认更新。

<details>
<summary>如何核对安装包的 SHA-256？</summary>

在下载目录打开 PowerShell，运行以下命令，将结果与同一版本发布附件中 `SHA256SUMS.txt` 的安装包记录对照。如果结果不同，请勿运行该文件。

```powershell
Get-FileHash -LiteralPath '.\DriverManager-Setup.exe' -Algorithm SHA256
```

v1.0.0 的安装包未使用代码签名证书。校验值可用于比对文件内容，不能证明发布者身份。

</details>

### 软件更新

**v1.0.0 的离线安装包尚未绑定更新源。** 点击左下角的黄色循环箭头可查看版本并设置检查偏好，此时不会发起更新请求。首次接入时需手动安装一次已配置的版本。

- 接入 GitHub Releases 的版本默认在启动后后台检查。只有点击「立即更新」才会下载、校验和安装，完成后自动重启。
- 「稍后提醒」会暂停该版本的自动提示 24 小时。「跳过此版本」只忽略这一版。手动检查仍可查看它。
- 可以关闭「启动时自动检查更新」。应用更新只涉及驱动管理器及随包提供的识别库。

维护者可参考[接入更新源和发布新版](docs/updates.md)。

<a name="usage"></a>

## 使用指南

首次打开且没有本地列表时，驱动管理器会自动扫描。之后可以随时点击「扫描驱动软件」查找新安装的工具。

| 想做什么 | 操作 |
| --- | --- |
| 添加扫描结果 | 在「确认扫描结果」里勾选需要的软件，点击「加入已选项目」。 |
| 添加漏扫的软件 | 点击「手动添加」，选择主程序 `.exe` 或快捷方式 `.lnk`。如果准备删除桌面快捷方式，建议直接选主程序。 |
| 给软件打标签 | 点击「选择硬件」，可多选。例如给 Armoury Crate 同时标上「主板」和「灯效」。 |
| 查找并打开 | 输入软件名、厂商或自己设置的硬件标签，点击对应卡片。 |
| 修改或移除 | 点击卡片右侧的「⋯」，修改名称、厂商或启动路径。「移除入口」只删除列表中的记录。 |
| 切换外观 | 点击右上角的「切换主题」，在浅色和深色之间切换。 |

### 扫描能找到什么

驱动管理器会检查开始菜单、Windows 应用列表、已安装软件的注册信息，以及本机固定磁盘上的常见厂商目录。它不依赖桌面图标，也不会为了验证候选项而逐个启动软件。

扫描会按目标路径和软件名去重，并尽量过滤安装器、更新器、后台服务等组件。识别库随安装包提供，扫描时无需联网或安装 WinGet。

| 识别来源 | 内容 |
| --- | --- |
| [WinGet 社区索引](Database/winget.json) | 129 个产品系列，包含硬件厂商软件和第三方工具。 |
| [国产外设补充](Database/domestic.json) | 23 个品牌的记录，其中 22 条用于本地匹配，1 条仅提供网页配置资料。 |
| [内置规则](MainPage.xaml.cs) | 补充识别 AMD Software、NVIDIA App、Armoury Crate、Logitech G HUB 等常见软件。 |

不同版本的软件可能使用不同的名称或安装路径。识别库记录数不代表在每台电脑上都能找到的应用数量。详见[识别规则与来源](Database/README.md)。

## 常见问题

### 软件已经安装，为什么没有出现在扫描结果里？

已加入列表的入口不会再次列出。先清空搜索框检查现有列表，再尝试「手动添加」。如果厂商只提供网页配置工具，扫描不会自动创建网页入口。

### 软件已经启动，为什么仍然提示「无法打开驱动」？

驱动管理器通过检测目标窗口来判断启动是否完成。**10 秒内未检测到窗口**时，软件可能仍在启动，也可能只出现在系统托盘。先查看托盘，避免重复启动。

如果提示文件不存在，点击「编辑入口」修正路径。以 Logitech G HUB 为例，应选择 `lghub.exe`，避开后台代理和更新程序。等待期间按 `Esc` 只会停止等待，已启动的软件会继续运行。

### 如何备份列表？

退出驱动管理器，在文件资源管理器地址栏输入 `%LOCALAPPDATA%\HardwareHub`，备份其中的 `entries.json`。它保存软件名称、厂商、启动路径和硬件标签。换电脑后，安装路径可能需要重新指定。

同一目录下的 `launch.log` 用于排查 Logitech G HUB 启动问题。公开反馈时，请隐去用户名、个人目录等信息。

<a name="build"></a>

## 从源码构建

在 Windows x64 上安装 **.NET 10 SDK**，下载或克隆完整仓库，在包含 `HardwareHub.csproj` 的根目录打开 PowerShell。首次构建需要联网还原 NuGet 依赖。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Installer\build-installer.ps1
```

[构建脚本](Installer/build-installer.ps1) 会先发布 WinUI 3 主程序，再把应用文件和识别库打包进 WPF 安装器。

| 输出路径 | 用途 |
| --- | --- |
| `release\驱动管理器-Setup.exe` | 离线安装包。发布到 GitHub Releases 前将副本命名为 `DriverManager-Setup.exe`，避免上传时丢失中文文件名。 |
| `release\驱动管理器\` | 完整的多文件发布目录，可直接运行其中的 `驱动管理器.exe`。 |

## 反馈与贡献

如果某款软件漏扫、重复出现或被误识别，欢迎提交 Issue。请附上 **Windows 版本、驱动管理器版本、软件全名、厂商、主程序文件名**，以及预期结果和实际表现。可以附上已隐去个人信息的截图。

补充识别规则时，请先阅读[软件识别库说明](Database/README.md)，提供厂商产品页或 WinGet 包 ID，并说明如何区分主程序和后台组件。匹配逻辑见 [ControllerCatalog.cs](ControllerCatalog.cs)，启动与窗口检测逻辑见 [SoftwareLauncher.cs](SoftwareLauncher.cs)。

## 开发说明

本应用由 ChatGPT 实现。感谢 WinGet 社区维护软件包信息，也欢迎用户反馈不同硬件型号和客户端版本的识别情况。
