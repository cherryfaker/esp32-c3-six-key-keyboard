# C3 Six Keys：USB 改键工具

**只需首次刷一次可配置版。** 后续用 USB 改设置，日常打字仍走原来的蓝牙键盘 `C3 Six Keys`。接线不变，配置保存在板载存储中。首次刷好默认仍是 `1`–`6`。

**v3 新功能：** [板载灯与空闲休眠](灯光与休眠.md)。本机已刷入支持这两项功能的新固件，改键照常使用。

## Windows 上位机

仓库不包含可执行文件。先按下文「开发和回退」编译 `KeyMapper.exe`，再双击运行。它使用 Windows 的 .NET Framework，运行时不需要从命令行启动。用 USB 数据线连接板子，关闭串口监视器，选择设备实际出现的串口，再点「读取当前键位」。

## 给另一块板子首次安装

1. 用 USB 数据线连接板子，松开实体按键，关闭串口监视器。
2. 在 Arduino IDE 打开 `c3_six_key_power/c3_six_key_power.ino`。用 Arduino-ESP32 `3.3.12`，开发板 `ESP32C3 Dev Module`，Flash `DIO / 40 MHz / 4 MB`，保持默认分区，不开启全片擦除。选择实际串口，然后上传。旧的 BLE 固件不能用本工具改键。
3. 在资源管理器双击编译后的 `KeyMapper.exe`。
4. 选串口，点「读取当前键位」。给每个实体键选一个主键，按需勾选 Ctrl、Shift、Alt、Win。
5. 松开六个实体键，点「保存到键盘」。看到保存确认后即可关闭工具。点「填入默认 1–6」只改窗口，需要再点保存才写入板子。

| 想要的动作 | 勾选 | 主键 |
| --- | --- | --- |
| 复制 | Ctrl | C |
| 粘贴 | Ctrl | V |
| 打开任务管理器 | Ctrl、Shift | Esc |
| 关闭当前窗口 | Alt | F4 |
| 普通回车 | 无 | Enter |

每个实体键对应「零到四个修饰键 + 一个主键」，是同时按住的组合，不是依次执行的宏。例如按住 `Ctrl+C` 的实体键时，Ctrl 和 C 随实体键一同保持；松开后释放。如果同时按多个实体键，修饰键会合并，这是普通键盘的行为。此版不支持媒体键（音量等）或宏序列。

## 验收和回退

- 先在记事本做安全测试：设置两个键为 `Ctrl+C` 和 `Ctrl+V`，选中一段自备测试文字后依次复制、粘贴。松开后用普通键确认 Ctrl 没有残留。
- 拔掉 USB，再给板子供电并连接蓝牙。点「读取当前键位」复查，或在蓝牙重连后再测试一次，确认断电保留。
- 蓝牙设备名称和键盘描述不变。若 Windows 没有连上，先尝试重新连接；仍失败可在 Windows 移除该设备后重新配对。
- 如需回到只发 `1`–`6` 的蓝牙固件，使用 [原版固件记录](../firmware_archive/README.md)。旧版归档不受此工具影响；可配置版的键位存储不属于旧版程序镜像。

当前验证：可配置版已经通过 USB 串口刷入，写入校验通过。串口确认 `C3 Six Keys` 开始广播并进入键盘就绪状态，USB 查询回读为默认 `1`–`6`。独立 EXE 已通过界面、键位转换、模拟保存及串口回复自检，并使用该 EXE 通过 USB 串口成功读取实机当前键位（只读）。未用 EXE 改写板上配置；实际组合键输出和断电保留仍由使用者验收。

## 开发和回退

- `windows/KeyMapper.cs` 和 `windows/PowerSettings.cs` 是 EXE 的源码，通信协议与原脚本一致。旧的 `Start-KeyMapper.cmd` 和 `KeyMapper.ps1` 仅保留作备用。
- 在此目录用 PowerShell 7 运行下面的命令可重建 EXE。`/target:winexe` 使双击只打开图形窗口。

```powershell
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $csc /nologo /noconfig /codepage:65001 /target:winexe /optimize+ /platform:anycpu `
    '/r:System.dll,System.Core.dll,System.Drawing.dll,System.Windows.Forms.dll' `
    /win32manifest:windows\KeyMapper.manifest /out:KeyMapper.exe windows\KeyMapper.cs windows\PowerSettings.cs
```
