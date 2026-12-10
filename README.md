# 电池模式切换 · BatteryModeSwitch

一个 **15 KB 的单文件小工具**，点一下就能在联想笔记本的三种充电模式之间切换，启动约 **0.2 秒**，**不需要管理员权限**，**不留后台进程**。

> 用联想电脑管家切一次要开软件、等加载、找菜单、跑好几个页面；这个小工具双击就开，点一下就完，然后可以随手关掉。

![界面截图](screenshot.png)

## 三种模式

| 模式 | 行为 | 什么时候用 |
| --- | --- | --- |
| 养护模式 | 电量维持在 **75%–80%**，不再往上充 | 长期插电使用（宿舍/工位），最护电池 |
| 常规模式 | 充满到 **100%** | 要带出门、一整天没电源 |
| 智能快充 | 大功率快速回血 | 临时用，赶时间 |

锂电池最怕"长期满电 + 高温"，游戏本又是高温重灾区。长期插电的场景把电量压在 80% 以下，是延长电池寿命最有效的一招，也能明显降低鼓包风险。

## 特点

- **快**：.NET Framework WinForms 编译，实测从双击到窗口可交互约 **210 ms**（首次冷启动 ~340 ms）
- **小**：exe 只有 15 KB，无安装包、无运行时依赖、无联网、无遥测
- **免管理员**：直接读写联想 `EnergyDrv` 驱动，不弹 UAC
- **不驻留**：没有托盘图标、没有服务、不写自启动项，关掉窗口就彻底退出
- **有回读校验**：切换后会回读驱动确认真的生效，失败会明确提示，不会假装成功

## 使用方法

1. 双击 `BatteryModeSwitch.exe`（建议右键 → 发送到 → 桌面快捷方式）
2. 窗口顶部显示当前模式、电量、是否接着电源
3. 点任意一行切换，蓝框和勾选实时跟随，一般 0.3–1 秒生效，无需重启

设置写进主板 EC，**关程序、拔电源、重启都不会丢**。

## 兼容性

**可用**：装了联想 `EnergyDrv` 驱动的联想消费级笔记本 —— 拯救者（Legion）、LOQ、IdeaPad Gaming、小新、多数 ThinkBook 等。这类机型通常随「联想电脑管家 / Lenovo Vantage / Legion Zone」一起装上该驱动。

**不可用**：

- **ThinkPad** —— 走的是另一套 ACPI/WMI 接口，且需要管理员权限
- **非联想机型** —— Dell 用 `smbios-battery-ctl`，华硕/惠普各家接口不同
- **Linux** —— 那边是往 sysfs 写 `conservation_mode`

**前提**：目标机器保留了 `\\.\EnergyDrv`。如果是精简系统或卸载了联想电脑管家导致驱动缺失，程序会明确报错提示，不会乱写。

不同代机型的控制码位定义可能存在差异，个别新机型可能不支持；本项目的实现覆盖 Legion / LOQ / IdeaPad Gaming 这一支。

## 实现原理

联想的充电模式由 `EnergyDrv` 驱动统一管理，程序通过 `DeviceIoControl` 与它通信：

```c
// 打开设备
CreateFile("\\\\.\\EnergyDrv", GENERIC_READ | GENERIC_WRITE, ...);

// 控制码
IOCTL_BATTERY_CHARGE_MODE = 0x831020F8

// 读取模式：发送 0xFF，读回 32 位状态（需按字节翻转）
//   bit17 = 正在充电
//     bit26 = 快充        -> 智能快充
//     bit26 = 0           -> 常规模式
//   bit17 = 0 且 bit29 = 1 -> 养护模式

// 设置模式（指令码）：
//   养护：0x3        （从快充切过来需 0x8, 0x3）
//   常规：0x5        （从养护切过来）／0x8
//   快充：0x7        （从养护切过来要先 0x5, 0x7）
```

这条路径比 WMI 好用的地方在于**不需要管理员权限**——WMI 的 `root\WMI` 联想类在非管理员下会直接"拒绝访问"，而 EnergyDrv 对普通用户开放。

## 自行编译

不需要装 Visual Studio，用系统自带的 .NET Framework 编译器即可：

```bat
# 双击 重新编译.bat，或手动执行：
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /target:winexe /optimize+ ^
  /win32icon:app.ico /out:BatteryModeSwitch.exe ^
  /reference:System.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll ^
  BatteryModeSwitch.cs
```

源码是单文件 `BatteryModeSwitch.cs`（约 470 行，纯 C# WinForms，无第三方库），想改配色、加开机自启或加热键都可以直接上手。

## 已知限制

- **不插电时读不到模式**：驱动在该状态下不上报，界面会沿用上次成功切换的记录（存在 `%LOCALAPPDATA%\BatteryModeSwitch\lastmode.txt`）。只影响显示，不影响实际模式
- **可能被其他软件覆盖**：如果同时装了 Vantage / Legion Toolkit 并让它们接管充电模式，可能被改回去
- 想改充电阈值（比如 60%）不在本工具范围内，本工具只做三档切换

## 致谢

底层协议（IOCTL 码、指令序列、状态位定义）参考了开源项目 [Lenovo Legion Toolkit](https://github.com/BartoszCichecki/LenovoLegionToolkit) 的实现，感谢作者 Bartosz Cichecki 的整理。

## 许可证

[GPL-3.0](LICENSE)