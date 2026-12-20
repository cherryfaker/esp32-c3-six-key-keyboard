# ESP32-C3 固件记录

**当前板载固件已升级为灯光与休眠版** `c3_six_key_power`，见 [本次刷写与验证记录](../c3_key_mapper/灯光与休眠.md)。下方是之前用于回退的固件归档。

## 归档：原版六键 BLE 键盘

- 旧版应用：`c3_six_key_ble_keyboard`，固定键位为 `1`–`6`，不能通过上位机改键，目前不在板上运行。
- 通过 `COM3` 刷入 ESP32-C3，写入校验通过。重启后在 115200 波特率串口看到 `BLE keyboard advertising: C3 Six Keys`。
- Windows 蓝牙显示名称：`C3 Six Keys`。归档此旧版时已确认板子启动广播，未检查实际键盘输入。
- 源码快照：[c3_six_key_ble_keyboard.ino](c3_six_key_ble_keyboard/source/c3_six_key_ble_keyboard/c3_six_key_ble_keyboard.ino)。刷机文件、地址和校验值：[flash_args](c3_six_key_ble_keyboard/flash_args)、[SHA256SUMS.txt](c3_six_key_ble_keyboard/SHA256SUMS.txt)。
- 使用 Arduino-ESP32 `3.3.12` 自带 BLE 库（ESP32-C3 使用 NimBLE）。长按或同时按多个键由键盘报告处理，输入是主键区数字，不是数字小键盘。

## 上一版：六键串口测试（可回退，当前未运行）

- 应用：`gpio0_six_button_test`。接线相同，不提供蓝牙键盘功能。
- 在 `115200` 波特率下，按下输出 `KEYn PRESSED`，松开输出 `KEYn RELEASED`。此前六个实体按键均已验证响应。
- 源码快照：[gpio0_six_button_test.ino](gpio0_six_button_test/source/gpio0_six_button_test/gpio0_six_button_test.ino)。刷机文件、地址和校验值：[flash_args](gpio0_six_button_test/flash_args)、[SHA256SUMS.txt](gpio0_six_button_test/SHA256SUMS.txt)。

## 接线和键位
每个按键一端接对应 GPIO，另一端接共用 GND。固件启用内部上拉。

| 按键 | ESP32-C3 引脚 | BLE 输入 |
| --- | --- | --- |
| KEY1 | GPIO0 | 1 |
| KEY2 | GPIO1 | 2 |
| KEY3 | GPIO3 | 3 |
| KEY4 | GPIO4 | 4 |
| KEY5 | GPIO5 | 5 |
| KEY6 | GPIO6 | 6 |

## 恢复时使用的配置

- Arduino IDE 开发板：`ESP32C3 Dev Module`。Arduino CLI FQBN：`esp32:esp32:esp32c3:FlashFreq=40,FlashMode=dio`。
- Flash 使用 `DIO / 40 MHz / 4 MB`，沿用默认分区，不使用全片擦除。
- Git 仓库只保存源码、烧录参数和校验记录，不包含原始 `.bin` 文件。从 GitHub 获取源码时，用 Arduino IDE 重新编译和上传即可。若在本机另有原始二进制备份，可在对应版本目录中按 `flash_args` 烧录；不要混用不同版本的文件。重新刷机前确认实际串口并关闭占用串口的软件。

| 写入地址 | 文件 |
| --- | --- |
| `0x0000` | 对应版本的 `*.ino.bootloader.bin` |
| `0x8000` | 对应版本的 `*.ino.partitions.bin` |
| `0xE000` | `boot_app0.bin` |
| `0x10000` | 对应版本的 `*.ino.bin` |

原始备份是程序镜像，不是整片 Flash 转储；不包含蓝牙配对记录等运行时数据。归档操作没有再次刷机或改动接线。
