param([switch]$SelfTest)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
Add-Type -AssemblyName System.Windows.Forms,System.Drawing
if ([Threading.Thread]::CurrentThread.GetApartmentState() -ne 'STA') {
    throw '请用 Start-KeyMapper.cmd 启动，或用 pwsh -STA -File 打开此工具。'
}
[Windows.Forms.Application]::EnableVisualStyles()

$defaultMap = '001E001F0020002100220023'
$catalog = [ordered]@{}
foreach ($i in 0..25) { $catalog.Add((4 + $i), [string][char](65 + $i)) }
foreach ($i in 0..9) { $catalog.Add((0x1E + $i), [string]((1 + $i) % 10)) }
foreach ($i in 0..11) { $catalog.Add((0x3A + $i), ('F' + (1 + $i))) }
$extra = @(
    @(0x28, 'Enter（回车）'), @(0x29, 'Esc'), @(0x2A, 'Backspace（退格）'), @(0x2B, 'Tab'), @(0x2C, 'Space（空格）'),
    @(0x4F, '右方向键'), @(0x50, '左方向键'), @(0x51, '下方向键'), @(0x52, '上方向键'),
    @(0x49, 'Insert'), @(0x4A, 'Home'), @(0x4B, 'Page Up'), @(0x4C, 'Delete'), @(0x4D, 'End'), @(0x4E, 'Page Down'),
    @(0x2D, '-'), @(0x2E, '='), @(0x2F, '['), @(0x30, ']'), @(0x31, '\'), @(0x33, ';'), @(0x34, "'"),
    @(0x35, '反引号'), @(0x36, ','), @(0x37, '.'), @(0x38, '/')
)
foreach ($item in $extra) { $catalog.Add([int]$item[0], [string]$item[1]) }

function Read-Keymap([string]$Hex) {
    if ($Hex -cnotmatch '\A[0-9A-Fa-f]{24}\z') { throw '键位格式无效。' }
    for ($i = 0; $i -lt 6; $i++) {
        $mod = [Convert]::ToInt32($Hex.Substring($i * 4, 2), 16)
        $key = [Convert]::ToInt32($Hex.Substring($i * 4 + 2, 2), 16)
        if ($mod -gt 15 -or $key -lt 4 -or $key -gt 0x65) { throw '键位超出支持范围。' }
        [pscustomobject]@{ Mod = $mod; Key = $key }
    }
}
function Read-MapReply($Port) {
    $elapsed = [Diagnostics.Stopwatch]::StartNew()
    while ($elapsed.ElapsedMilliseconds -lt 1800) {
        try { $line = $Port.ReadLine().TrimEnd("`r") } catch [TimeoutException] { continue }
        if ($line -cmatch '\AC3K1 MAP ([0-9A-Fa-f]{24})\z') {
            $hex = $Matches[1].ToUpperInvariant()
            $null = Read-Keymap $hex
            return $hex
        }
        if ($line -cmatch '\AC3K1 ERR ([A-Z]+)\z') {
            switch -CaseSensitive ($Matches[1]) {
                'HELD' { throw '有按键仍按着，请松开六个实体键后再保存。' }
                'STORAGE' { throw '键盘未能保存到板载存储，当前键位没有更改。' }
                'FORMAT' { throw '键盘不接受这组键位，请检查固件版本。' }
                default { throw '键盘返回未知错误。' }
            }
        }
    }
    throw '没有收到配置固件的回复。请确认串口选对、已刷可配置版，并关闭其他串口工具。'
}
function Invoke-Keymap([string]$PortName, [string]$NewMap, [string]$ExpectedMap) {
    $serial = [IO.Ports.SerialPort]::new($PortName, 115200)
    try {
        $serial.DtrEnable = $false
        $serial.RtsEnable = $false
        $serial.WriteTimeout = 500
        $serial.ReadTimeout = 150
        $serial.NewLine = "`n"
        $serial.Open()
        Start-Sleep -Milliseconds 550
        $serial.DiscardInBuffer()
        $serial.WriteLine('C3K1 GET')
        $current = Read-MapReply $serial
        if (!$NewMap) { return $current }
        if ($current -cne $ExpectedMap) { throw '板上键位和刚读取的不一致。请重新读取后再编辑。' }
        if ($current -ceq $NewMap) { return $current }
        $serial.WriteLine('C3K1 SET ' + $NewMap)
        $confirmed = Read-MapReply $serial
        if ($confirmed -cne $NewMap) { throw '保存后的回读不一致，请重新读取确认。' }
        return $confirmed
    } finally { $serial.Dispose() }
}

$form = [Windows.Forms.Form]::new()
$form.Text = 'C3 Six Keys · 键位设置'
$form.ClientSize = [Drawing.Size]::new(600, 435)
$form.FormBorderStyle = 'FixedDialog'
$form.MaximizeBox = $false
$form.StartPosition = 'CenterScreen'
$form.AutoScaleMode = 'Dpi'
$form.Font = [Drawing.Font]::new('Microsoft YaHei UI', 10)
function Add-Widget([Windows.Forms.Control]$Control, [int]$Left, [int]$Top, [int]$Width, [int]$Height, [string]$Text = '') {
    $Control.SetBounds($Left, $Top, $Width, $Height)
    if ($Text) { $Control.Text = $Text }
    $form.Controls.Add($Control)
    return $Control
}
$null = Add-Widget ([Windows.Forms.Label]::new()) 20 18 88 32 'USB 串口'
$ports = Add-Widget ([Windows.Forms.ComboBox]::new()) 108 14 118 32
$ports.DropDownStyle = 'DropDownList'
$refresh = Add-Widget ([Windows.Forms.Button]::new()) 238 12 95 34 '刷新串口'
$read = Add-Widget ([Windows.Forms.Button]::new()) 343 12 150 34 '读取当前键位'
$null = Add-Widget ([Windows.Forms.Label]::new()) 20 56 560 26 '按住实体键会保持组合；松开后解除。以下为按键发送的修饰键和主键。'
$null = Add-Widget ([Windows.Forms.Label]::new()) 20 93 73 26 '按键'
$null = Add-Widget ([Windows.Forms.Label]::new()) 341 93 110 26 '主键'

$rows = @(for ($i = 0; $i -lt 6; $i++) {
    $y = 118 + 33 * $i
    $null = Add-Widget ([Windows.Forms.Label]::new()) 20 ($y + 2) 76 26 ('KEY' + ($i + 1))
    $mods = @(for ($j = 0; $j -lt 4; $j++) {
        Add-Widget ([Windows.Forms.CheckBox]::new()) (94 + 59 * $j) $y 59 26 (@('Ctrl','Shift','Alt','Win')[$j])
    })
    $combo = Add-Widget ([Windows.Forms.ComboBox]::new()) 341 ($y - 1) 238 27
    $combo.DropDownStyle = 'DropDownList'
    $combo.MaxDropDownItems = 16
    $codes = [Collections.Generic.List[int]]::new()
    foreach ($entry in $catalog.GetEnumerator()) {
        $codes.Add([int]$entry.Key)
        $null = $combo.Items.Add([string]$entry.Value)
    }
    [pscustomobject]@{ Mods = $mods; Main = $combo; Codes = $codes }
})
$reset = Add-Widget ([Windows.Forms.Button]::new()) 20 326 167 37 '填入默认 1–6'
$save = Add-Widget ([Windows.Forms.Button]::new()) 415 326 164 37 '保存到键盘'
$status = Add-Widget ([Windows.Forms.Label]::new()) 20 377 559 44
$script:loadedMap = $null

function Set-Status([string]$Message, [switch]$Failure) {
    $status.ForeColor = if ($Failure) { [Drawing.Color]::Firebrick } else { [Drawing.Color]::DarkSlateGray }
    $status.Text = $Message
    $status.Refresh()
}
function Set-EditorEnabled([bool]$Enabled) {
    foreach ($row in $rows) {
        foreach ($check in $row.Mods) { $check.Enabled = $Enabled }
        $row.Main.Enabled = $Enabled
    }
    $reset.Enabled = $Enabled
    $save.Enabled = $Enabled
}
function Set-EditorMap([string]$Hex) {
    $items = @(Read-Keymap $Hex)
    for ($i = 0; $i -lt 6; $i++) {
        $row = $rows[$i]
        $m = $items[$i]
        for ($j = 0; $j -lt 4; $j++) { $row.Mods[$j].Checked = [bool]($m.Mod -band (1 -shl $j)) }
        $idx = $row.Codes.IndexOf([int]$m.Key)
        if ($idx -lt 0) {
            $row.Codes.Add([int]$m.Key)
            $idx = $row.Main.Items.Add(('其他按键 (HID 0x{0:X2})' -f $m.Key))
        }
        $row.Main.SelectedIndex = $idx
    }
}
function Get-EditorMap {
    $hex = [Text.StringBuilder]::new(24)
    foreach ($row in $rows) {
        $mask = 0
        for ($j = 0; $j -lt 4; $j++) { if ($row.Mods[$j].Checked) { $mask = $mask -bor (1 -shl $j) } }
        if ($row.Main.SelectedIndex -lt 0) { throw '每个按键都要选一个主键。' }
        $key = $row.Codes[$row.Main.SelectedIndex]
        $null = $hex.Append(('{0:X2}{1:X2}' -f $mask, $key))
    }
    return $hex.ToString()
}
function Reset-ReadState {
    $script:loadedMap = $null
    Set-EditorEnabled $false
    $read.Enabled = $null -ne $ports.SelectedItem
}
function Find-Ports {
    $selected = $ports.SelectedItem
    $available = @([IO.Ports.SerialPort]::GetPortNames() | Sort-Object -Unique)
    $ports.Items.Clear()
    foreach ($name in $available) { $null = $ports.Items.Add($name) }
    if ($selected -in $available) { $ports.SelectedItem = $selected }
    elseif ('COM3' -in $available) { $ports.SelectedItem = 'COM3' }
    elseif ($available.Count -eq 1) { $ports.SelectedIndex = 0 }
    Reset-ReadState
    if ($available.Count) { Set-Status '选择 ESP32-C3 的串口后，点「读取当前键位」。' }
    else { Set-Status '没有发现串口。用 USB 数据线连接 ESP32-C3，再点「刷新串口」。' }
}
$ports.add_SelectedIndexChanged({ Reset-ReadState; Set-Status '串口已更换，请重新读取键位。' })
$refresh.add_Click({ Find-Ports })
$read.add_Click({
    Reset-ReadState
    Set-Status '正在读取键盘…'
    try {
        $hex = Invoke-Keymap ([string]$ports.SelectedItem)
        Set-EditorMap $hex
        $script:loadedMap = $hex
        Set-EditorEnabled $true
        Set-Status '已读取。修改后点「保存到键盘」。'
    } catch { Set-Status ($_.Exception.Message) -Failure }
})
$reset.add_Click({ Set-EditorMap $defaultMap; Set-Status '已填入默认键位，点「保存到键盘」才会写入。' })
$save.add_Click({
    Set-Status '正在保存，请松开六个实体键…'
    try {
        $hex = Get-EditorMap
        $before = $script:loadedMap
        $script:loadedMap = Invoke-Keymap ([string]$ports.SelectedItem) $hex $before
        if ($before -ceq $hex) { Set-Status '键位没有变化，无需重写。' }
        else { Set-Status '已保存并收到键盘确认。现在可以测试，断电后仍保留。' }
    } catch { Set-Status ($_.Exception.Message + ' 如果结果不确定，请重新读取。') -Failure }
})

if ($SelfTest) {
    try {
        if ($rows.Count -ne 6) { throw 'Expected six rows.' }
        $cases = @($defaultMap, '0106011903290C52001E004F', '0F650605024F080400640122')
        foreach ($testMap in $cases) {
            Set-EditorMap $testMap
            if ((Get-EditorMap) -cne $testMap) { throw "Round trip failed: $testMap" }
        }
        foreach ($invalid in @('', ('F' * 24), ('0' * 24), ('0004' * 5))) {
            $caught = $false
            try { $null = Read-Keymap $invalid } catch { $caught = $true }
            if (!$caught) { throw "Accepted an invalid keymap: $invalid" }
        }
        $mock = [pscustomobject]@{ Lines = [Collections.Generic.Queue[string]]::new() }
        $mock | Add-Member ScriptMethod ReadLine { $this.Lines.Dequeue() }
        $mock.Lines.Enqueue('BLE connected')
        $mock.Lines.Enqueue('C3K1 MAP 0106011903290c52001e004f')
        if ((Read-MapReply $mock) -cne $cases[1]) { throw 'Reply parsing failed.' }
        foreach ($code in @('HELD','STORAGE','FORMAT','OTHER')) {
            $mock.Lines.Enqueue('C3K1 ERR ' + $code)
            $caught = $false
            try { $null = Read-MapReply $mock } catch { $caught = $true }
            if (!$caught -or $mock.Lines.Count -ne 0) { throw "Protocol error test failed: $code" }
        }
        'PASS: WinForms controls, shortcut round-trip, validation, and protocol replies.'
    } finally { $form.Dispose() }
    return
}
Set-EditorMap $defaultMap
Find-Ports
try { $null = $form.ShowDialog() } finally { $form.Dispose() }
