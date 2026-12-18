# MSI Gaze Dimmer · 微星视线调光

为支持 AI Care 的微星显示器设计的 Windows 11 托盘工具。默认在转头看向别处或离开座位 **2 秒**后，通过 DDC/CI 把目标屏幕亮度直接调至 **15%**。看回来时，恢复调暗前的亮度。

A Windows 11 tray app for MSI monitors with attention sensing and DDC/CI brightness control. Look away to dim, look back to restore. The tray menu is in Simplified Chinese. Launch at sign-in is enabled on first run.

**[下载 Windows x64 版](https://github.com/Tsukumi233/msi-gaze-dimmer/releases/latest)** · [反馈兼容性](https://github.com/Tsukumi233/msi-gaze-dimmer/issues)

## 快速开始

1. 把 ZIP 解压到准备长期存放的文件夹，再打开 `MsiGazeDimmer.exe`。请勿直接从压缩包内启动。发布版无需安装 SDK。
2. 在 Gaming Intelligence 或显示器菜单中，将 AI Care 设为「系统模式」。确认 USB 数据线已连接。
3. 右键任务栏通知区域的青色眼睛图标，检查「目标显示器」。如果自动识别不到，或有多台候选屏幕，手动选择需要调光的那一台。
4. 坐在屏幕前转头几秒，再看回来。默认延时 2 秒，目标亮度 15%，均可在右键菜单调整。

**首次运行默认开启「开机自启动」**，仅在当前用户登录 Windows 后生效。右键托盘图标取消勾选即可关闭，重开程序会保留选择。要更新，请先退出旧版，再在原位置替换 EXE。

## 兼容性

**已实测的机型仅有 MSI MPG 322UR QD-OLED X24。** 其他型号满足下列条件时也可以试用。欢迎通过 Issues 分享机型、连接方式及调光结果，请勿提供序列号。

支持 [MSI Gaming Intelligence](https://www.msi.com/support/technical_details/MNT_SW_MSI_Preloaded_Software) 本身不足以判断兼容性。程序直接读取 Windows 在场和注意力状态，并通过 DDC/CI 调节硬件亮度，无需让 Gaming Intelligence 常驻。详情见[微星 AI Care 系统模式说明](https://www.msi.com/blog/who-is-better-msi-ai-care-sensor-or-traditional-sensor)。

| 项目 | 要求 |
| --- | --- |
| 电脑 | Windows 11 24H2 或更新版本，x64，.NET Framework 4.8 或更新版本 |
| 显示器 | DDC/CI 支持读写亮度，范围为 0–100，且当前画面模式允许调整亮度 |
| 传感器 | Windows 默认存在传感器同时提供在场与注意力检测能力。仅能判断有无人的传感器无法检测转头 |
| 连接 | 使用显示器内置传感器时，HDMI 或 DP 配合 USB 上行线，或使用支持视频和数据的 USB-C |

自动识别会参考显示器硬件标识和 EDID 名称，例如 MSI、MPG、MAG、MEG、Optix。仅有一个候选项时才自动选择。手动选择不受机型限制，程序只调节所选屏幕。选择显示器不会切换 Windows 默认传感器。

程序按传感器报告的头部朝向判断注意力。只移动眼睛时，传感器可能仍然报告正在注视。检测、写入和回读都需要时间，因此实际调光可能略晚于设定的等待时间。

## 从源码运行

需要安装 [Windows SDK](https://developer.microsoft.com/windows/downloads/windows-sdk/) 10.0.26100.0 或更新版本。构建脚本使用 Windows 自带的 .NET Framework C# 编译器，无需安装第三方 NuGet 包。

在 PowerShell 中运行以下命令。如果下载的是源码压缩包，解压后在项目根目录直接执行最后两行。

```powershell
git clone https://github.com/Tsukumi233/msi-gaze-dimmer.git
cd msi-gaze-dimmer
.\build.ps1 -Test
.\bin\MsiGazeDimmer.exe
```

`-Test` 在临时目录测试启动快捷方式和托盘开关，使用模拟显示器测试调光，不会改动真实启动项或亮度。只编译时可以省略此参数。若 SDK 安装在自定义位置，使用 `-SdkRoot` 指定包含版本子目录的 `UnionMetadata` 文件夹。

### 托盘操作

- **右键青色眼睛图标**，调整亮度和等待时间。找不到图标时请展开任务栏的隐藏图标。
- **移开视线后等待 → 立即** 在首次收到视线移开或无人信号时就开始调光，不额外等待。传感器报告和显示器响应仍需要少量时间。已有自定义设置会在升级后保留。
- **双击图标**，暂停或继续。暂停和退出都会尝试恢复亮度。
- **开机自启动**控制当前用户 `shell:startup` 下的 `MsiGazeDimmer.lnk`。若任务管理器中另行禁用了该启动项，还需在那里重新启用。旧版手动创建的其他名称的快捷方式请自行移除。
- **退出**可使用托盘菜单的「退出并恢复亮度」，也可以运行 `.\bin\MsiGazeDimmer.exe --stop`。更新程序前先退出旧版。

## 亮度如何恢复

每次调暗前，程序都会读取当时的硬件亮度，并在写入前再次检查视线状态。

| 操作 | 结果 |
| --- | --- |
| 亮度为 50%，移开视线后再看回来 | 50% → 15% → 50% |
| 亮度已经是 10% | 保持 10% |
| 调暗期间手动改到 35% | 看回来时保留 35% |
| 调暗期间程序异常退出 | 下次启动时检查屏幕亮度，若仍等于程序写入的值，则尝试恢复 |

## 排查问题

- **一直显示「等待支持注意力检测的传感器」**。检查 USB 上行线、AI Care 模式，以及 Windows「设置 → 系统 → 电源和电池 → 存在感测」中的识别情况。
- **显示「请检查目标显示器和 DDC/CI」**。检查屏幕亮度是否可调、DDC/CI 是否可用，并尝试手动选屏。镜像模式下若无法唯一确定物理屏幕，程序会跳过该目标。更换接口后可能需要重新选屏。
- **显示「等待显示器恢复连接」**。请接回原来的屏幕和接口，待程序恢复原亮度后再更换目标，避免将保存值写给另一块屏幕。
- **视频或游戏时也会调暗**。程序直接根据传感器状态工作，需要持续亮屏时可以双击托盘图标暂停。
- **需要卸载**。连接并点亮显示器，取消勾选「开机自启动」，退出程序，确认亮度恢复后删除 EXE。如需清除设置与日志，可删除下方应用数据目录。

## 隐私和本地文件

程序仅使用传感器提供的状态，不采集图像，不上传数据。设置与诊断信息保存在 `%LOCALAPPDATA%\MsiGazeDimmer`。

- `settings.txt` 保存自定义亮度和延时。
- `display.txt` 保存手动选择的显示器连接标识哈希。自动选择时该值为空。
- `restore.txt` 临时保存需要恢复的亮度和对应的连接标识哈希。
- `startup.txt` 记录启动设置和启用时的程序路径。
- `status.log` 记录启动、调光、恢复和错误信息。分享日志前请检查时间和路径等个人信息。

## 项目结构

| 文件 | 用途 |
| --- | --- |
| [Dimmer.cs](Dimmer.cs) | 传感器读取、计时、保存与恢复亮度 |
| [DisplayTarget.cs](DisplayTarget.cs) 和 [Panel.cs](Panel.cs) | 识别目标显示器、读写和校验 DDC/CI 亮度 |
| [StartupShortcut.cs](StartupShortcut.cs) | 当前用户登录自启动和托盘开关 |
| [Tray.cs](Tray.cs) | 托盘菜单、单实例运行、会话及电源事件 |
| [tests/DimmerTests.cs](tests/DimmerTests.cs) | 模拟显示器与独立的测试配置目录 |

本项目由社区独立开发，与 MSI 无隶属关系。源码按 [MIT 许可证](LICENSE) 发布。
