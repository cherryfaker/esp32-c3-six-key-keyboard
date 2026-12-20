# ESP32-C3 六键输入测试

## 接线

每个按键一端接对应 GPIO，另一端接 GND。六个按键可以共用 GND。代码启用内部上拉，不需要外接电阻。

| 按键 | ESP32-C3 GPIO |
| --- | --- |
| KEY1 | GPIO0 |
| KEY2 | GPIO1 |
| KEY3 | GPIO3 |
| KEY4 | GPIO4 |
| KEY5 | GPIO5 |
| KEY6 | GPIO6 |

串口波特率为 115200。按下时输出 `KEYn PRESSED`，松开时输出 `KEYn RELEASED`。