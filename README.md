# MSI Gaze Dimmer · 微星视线调光

Windows 11 托盘工具，适用于 **MSI MPG 322UR QD-OLED X24**。当 AI Care 传感器检测到你转头看向别处或离开座位超过 **1 秒**，程序通过 DDC/CI 把外接屏亮度一次调至 **15%**。重新看向屏幕时，恢复调暗前的亮度。

A Windows 11 tray app that dims the MSI MPG 322UR QD-OLED X24 via DDC/CI when you look away and restores your previous brightness when you look back. The tray menu is in Simplified Chinese.

## 适用场景

如果 Windows 已经能感知你离开并关闭屏幕，但转头时外接屏亮度没有变化，可以尝试这个工具。程序直接读取 Windows 提供的在场和注意力状态，并向显示器发送亮度指令。息屏、锁定和唤醒仍由 Windows 管理。

| 项目 | 要求 |
| --- | --- |
| 电脑 | Windows 11 24H2 或更新版本，x64，.NET Framework 4.8 或更新版本 |
| 显示器 | 目前仅匹配 `CND4DD3`，已在 MPG 322UR QD-OLED X24 上测试 |
| 传感器 | AI Care 设为「系统模式」，Windows 默认存在传感器需匹配 `VID_36EF&PID_0620&Col02` |
| 连接 | HDMI 或 DP 配合 USB 上行线，或支持视频和数据的 USB-C。显示器需允许 DDC/CI 读写亮度，范围为 0–100 |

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

`-Test` 会运行模拟测试，不会操作真实显示器。只编译时可以省略此参数。若 SDK 安装在自定义位置，使用 `-SdkRoot` 指定包含版本子目录的 `UnionMetadata` 文件夹。

### 托盘操作

- **右键青色眼睛图标**，调整亮度和等待时间。找不到图标时请展开任务栏的隐藏图标。
- **双击图标**，暂停或继续。暂停和退出都会尝试恢复亮度。
- **开机自启动**为可选项。将生成的 EXE 放在固定位置，按 Win + R 打开 `shell:startup`，在这个文件夹中创建指向 EXE 的快捷方式。删除快捷方式即可取消自启动。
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

- **一直显示「等待微星传感器」**。检查 USB 上行线、AI Care 模式，以及 Windows「设置 → 系统 → 电源和电池 → 存在感测」中的识别情况。
- **显示「等待显示器响应」**。检查显示器菜单中亮度是否可调、DDC/CI 是否可用。程序会跳过无法明确匹配目标屏幕的镜像配置。多台同型号显示器同时连接时，仅处理第一个匹配目标。
- **视频或游戏时也会调暗**。程序直接根据传感器状态工作，需要持续亮屏时可以双击托盘图标暂停。
- **需要卸载**。连接并点亮显示器，退出程序，确认亮度恢复后删除启动快捷方式和 EXE。如需清除设置与日志，可删除下方应用数据目录。

## 隐私和本地文件

程序仅使用传感器提供的状态，不采集图像，不上传数据。设置与诊断信息保存在 `%LOCALAPPDATA%\MsiGazeDimmer`。

- `settings.txt` 保存自定义亮度和延时。
- `restore.txt` 临时保存需要恢复的亮度。
- `status.log` 记录启动、调光、恢复和错误信息。分享日志前请检查时间和路径等个人信息。

## 项目结构

| 文件 | 用途 |
| --- | --- |
| [Dimmer.cs](Dimmer.cs) | 传感器读取、计时、保存与恢复亮度 |
| [Panel.cs](Panel.cs) | 识别目标显示器、读写和校验 DDC/CI 亮度 |
| [Tray.cs](Tray.cs) | 托盘菜单、单实例运行、会话及电源事件 |
| [tests/DimmerTests.cs](tests/DimmerTests.cs) | 模拟显示器与独立的测试配置目录 |

本项目由社区独立开发，与 MSI 无隶属关系。源码按 [MIT 许可证](LICENSE) 发布。
