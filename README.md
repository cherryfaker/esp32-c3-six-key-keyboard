# ESP32-C3 六键蓝牙键盘

一块带六个实体按键的 ESP32-C3 BLE 键盘。通过 USB 串口在 Windows 上设置键位，日常通过蓝牙工作。支持普通键和 `Ctrl`、`Shift`、`Alt`、`Win` 与一个主键组成的快捷键。

| 内容 | 入口 |
| --- | --- |
| 当前使用的固件（含板载灯和空闲休眠设置） | [c3_six_key_power](outputs/c3_key_mapper/c3_six_key_power/) |
| Windows 改键工具源码（C# / WinForms） | [Windows 源码](outputs/c3_key_mapper/windows/) |
| 改键工具使用和编译 | [使用说明](outputs/c3_key_mapper/README.md) |
| 灯型、休眠设置和当前验证状态 | [灯光与休眠](outputs/c3_key_mapper/灯光与休眠.md) |
| 固件历史和回退 | [固件记录](outputs/firmware_archive/README.md) |

## 硬件与使用

- 六键分别接 GPIO `0、1、3、4、5、6`。每键另一端接 GND，使用固件内置上拉。
- Arduino-ESP32 `3.3.12`，选择 `ESP32C3 Dev Module`、`DIO / 40 MHz / 4 MB` 和默认分区。选择你电脑上实际出现的串口。正常升级不用全片擦除。
- Windows 蓝牙设备名为 `C3 Six Keys`。用 USB 连接后，在改键工具中先读取，再编辑并保存。默认是 `1`–`6`，设置保存在板上。
- 空闲休眠默认关闭，可选 1–120 分钟。深度休眠会断开蓝牙；按 `KEY1`–`KEY5` 唤醒并等待蓝牙重连。软件只控制确认接在对应 GPIO 的板载用户灯，不能关闭直接接电源的指示灯。

仓库主要保存源码和说明。编译产物（Windows EXE、固件二进制）不纳入源码版本控制，可自行编译或另随 GitHub Release 发布。旧固件归档中的二进制镜像仅留在本机；归档保留的源码可用于重新构建。

## 许可

本项目的原创代码和文档采用[自定义非商用许可](LICENSE)，并保留原先的 Claude 贡献限制。可出于非商用目的使用、修改和分享，分发时须保留版权声明及完整许可。未经版权方另行书面授权，不得出售、用于商业产品或服务，也不得用于企业内部经营。不得将 Claude、Claude Code 或其他由 Anthropic 开发的工具生成的实质性贡献纳入项目。

这是公开源码的项目，但不是标准 MIT 或原版 MITNC-1.0。第三方依赖仍适用各自的许可。
