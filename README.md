# ATK 鼠标电量托盘

在 Windows 任务栏通知区域直接显示 **ATK A9 Plus 2.0 鼠标剩余电量**的轻量小工具。
不需要安装 ATK 官方驱动或软件，电量直接从鼠标/接收器的 HID 厂商通道读取，**2.4 GHz 无线和 USB 有线都支持**。

![图标样式对比：圆圈 + 数字 / 竖向电池](dist/preview/样式对比.png)

## 功能

- 托盘图标直接显示整数电量（圆圈 + 数字，或竖向电池）。
- 2.4 GHz 接收器（`VID_373B&PID_1216`）和 USB 有线（`PID_1263`）均可读取电量、电压和充电状态。
- 鼠标休眠 / 无回复时保留上一次成功读数，图标变灰；接收器返回的 `0%` 且无电压的占位回复会被忽略。
- 右键菜单：立即刷新、开机自启、图标样式（圆圈 + 数字 / 竖向电池）、退出。
- 单文件安装包：按当前用户安装到 `%LOCALAPPDATA%\Programs\AtkMouseBatteryTray`，写入「设置 → 应用」卸载入口，**不需要管理员权限，不弹 UAC**。
- 资源管理器重启后自动把图标重新加回通知区域。

## 快速开始

**普通使用（推荐）**：双击 [`dist/ATK鼠标电量-安装包.exe`](dist/ATK鼠标电量-安装包.exe)。

也可以从源码目录运行：双击 [`安装鼠标电量.cmd`](安装鼠标电量.cmd)。
卸载：Windows **设置 → 应用 → 已安装的应用 → ATK 鼠标电量托盘**，或双击 [`卸载鼠标电量.cmd`](卸载鼠标电量.cmd)。

> 安装包与主程序目前没有商业代码签名证书。从浏览器或聊天软件下载后首次运行，Windows SmartScreen 可能提示
> 「Windows 已保护你的电脑」；点「更多信息 → 仍要运行」即可，或在文件属性里勾选「解除锁定」。
> 自带编译版本面向 Windows 10/11 x64（依赖系统自带的 .NET Framework 4.x）。

更详细的说明（图标含义、右键菜单、日志排错、协议细节、手动编译与打包）见 **[使用说明.md](使用说明.md)**。

## 已知限制

- 目前版本主要针对 **ATK A9 Plus 2.0** 验证，使用 HID Usage Page `0xFF05` 的 64 字节 BITMOUSE 帧，
  并已适配其 USB 有线模式（目标字节 `0x00`）。
- 其它共用同一协议的 ATK / VXE / VGN 鼠标（如 `2.4G-battery-viewer` 中列出的型号）可能可以读取电量，
  但界面名称固定显示为 `ATK A9 Plus 2.0`，且其它协议（例如 `0xFF02` 的 17 字节协议）与其它接收器 PID 尚未做完整适配，不保证可用。
- 仅支持 Windows 10/11 x64。

## 从源码构建

需要 Windows 自带的 .NET Framework 4.x `csc.exe`，在仓库根目录运行：

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

会重新生成 `dist/鼠标电量.exe`（托盘程序）、`dist/诊断读取.exe`（命令行自检版）、
`installer/build/payload-uninstaller.exe` 与 `dist/ATK鼠标电量-安装包.exe`（单文件安装包）。

## 目录结构

| 路径 | 说明 |
| --- | --- |
| `src/MouseBatteryTray.cs` | 托盘程序全部源码（WinForms，P/Invoke HID） |
| `installer/Installer.cs`、`installer/Uninstaller.cs`、`installer/app.manifest` | 安装包、卸载程序与清单源码 |
| `dist/` | 可直接使用的托盘程序、安装包、诊断读取程序与图标预览 |
| `autostart/` | `安装鼠标电量.cmd` / `卸载鼠标电量.cmd` 调用的部署与卸载脚本（PowerShell） |
| `使用说明.md` | 完整使用、排错与构建说明 |
| `tools/probes/` | 开发阶段的 HID 探测与协议验证脚本（Python，仅作参考） |
| `build.ps1` | 一键编译脚本 |

## 协议参考与致谢

协议信息来自以下开源项目对 ATK / VXE 鼠标的逆向与分析：

- `yszyszysz233/2.4G-battery-viewer`
- `noosxe/atk-tool`
- `ferloom/Wireless-Device-Battery-Monitor` / `krisgfx9/Wireless-Device-Battery-Monitor`
- `HaloBattery`、`dsh-peripheral-battery` 及相关 Linux `hid-pulsar` 讨论

本仓库中的代码为独立实现。
