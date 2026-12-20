using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using System.Threading.Tasks;

internal struct BoardPower
{
    internal const int MaxMinutes = 120;
    internal readonly int LedMode, IdleMinutes;
    internal readonly bool LedOn;
    internal BoardPower(int mode, bool ledOn, int minutes) { LedMode = mode; LedOn = ledOn; IdleMinutes = minutes; }

    internal string Encode() { return String.Format(CultureInfo.InvariantCulture, "{0:X2}{1:X2}{2:X4}", LedMode, LedOn ? 1 : 0, IdleMinutes); }

    internal static BoardPower Parse(string hex)
    {
        int mode, on, minutes;
        if (hex.Length != 8
            || !Int32.TryParse(hex.Substring(0, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out mode)
            || !Int32.TryParse(hex.Substring(2, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out on)
            || !Int32.TryParse(hex.Substring(4, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out minutes)
            || mode > 3 || on > 1 || (mode == 0 && on == 1) || minutes > MaxMinutes)
            throw new FormatException("设备设置格式无效。请确认固件版本。");
        return new BoardPower(mode, on == 1, minutes);
    }

    internal static void CheckProtocol()
    {
        const string initial = "00000000", changed = "03010078";
        var replies = new Queue<string>(new[] { "C3K1 MAP " + Protocol.DefaultMap, "C3P1 OPT " + initial, "C3P1 OPT " + changed });
        var commands = new List<string>();
        if (Protocol.Transact(commands.Add, replies.Dequeue, changed, initial, true) != changed || commands.Count != 2
            || commands[0] != "C3P1 GET" || commands[1] != "C3P1 SET " + changed || Parse(changed).Encode() != changed)
            throw new Exception("Power settings round trip failed.");
        foreach (var invalid in new[] { "00010000", "04000000", "01020000", "01000079", "0100000?", "0100000" })
        {
            bool rejected = false;
            try { Parse(invalid); } catch (FormatException) { rejected = true; }
            if (!rejected) throw new Exception("Invalid power setting accepted.");
        }
        foreach (var error in new[] { "HELD", "FORMAT", "STORAGE" })
        {
            bool rejected = false;
            try { Protocol.Transact(_ => { }, () => "C3P1 ERR " + error, null, null, true); } catch (InvalidOperationException) { rejected = true; }
            if (!rejected) throw new Exception("Power error not handled: " + error);
        }
        Console.WriteLine("PASS: Power settings read, simulated save, and validation.");
    }
}

internal sealed class PowerForm : Form
{
    private readonly string port;
    private readonly Panel viewport = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
    private readonly TableLayoutPanel rows = new TableLayoutPanel { Padding = new Padding(14, 12, 14, 8), ColumnCount = 1 };
    private readonly ComboBox mode = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly CheckBox led = new CheckBox { Text = "开启板载灯", AutoSize = true };
    private readonly NumericUpDown idle = new NumericUpDown { Minimum = 0, Maximum = BoardPower.MaxMinutes, Width = 85 };
    private readonly Button read = ButtonWithText("读取设备设置"), save = ButtonWithText("保存灯光与休眠");
    private readonly Label status = LabelWithText("请先读取设备设置。需要支持灯光与休眠的固件。");
    private readonly List<Control> wrapping = new List<Control>();
    private string loaded;
    private bool busy, initialized, resizing;

    internal PowerForm(string port)
    {
        this.port = port;
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "C3 Six Keys · 灯光与休眠 · " + port;
        ClientSize = new Size(520, 415);
        MinimumSize = new Size(310, 180);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        Font = new Font("Microsoft YaHei UI", 10);
        Controls.Add(viewport);
        viewport.Controls.Add(rows);
        rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        AddRow(LabelWithText("板载灯类型（确认板款后再选择）"), true);
        mode.AccessibleName = "板载灯类型";
        mode.Items.AddRange(new object[] { "未配置（不驱动引脚）", "GPIO8 普通灯 · 低电平亮", "GPIO8 普通灯 · 高电平亮", "GPIO8 可编程 RGB 灯" });
        mode.SelectedIndex = 0;
        AddRow(mode, false);
        AddRow(led, false);
        AddRow(LabelWithText("只控制可编程用户灯。一直亮的电源指示灯通常不能用软件关闭。"), true);
        idle.AccessibleName = "空闲休眠分钟数";
        var timer = Flow(LabelWithText("空闲休眠（分钟）"), idle, LabelWithText("0 = 不休眠"));
        AddRow(timer, true);
        AddRow(LabelWithText("休眠会断开蓝牙。按 KEY1–KEY5 唤醒，再等蓝牙重连；唤醒键不发送快捷键。KEY6 不能单独唤醒。"), true);
        AddRow(Flow(read, save), true);
        AddRow(status, true);
        mode.SelectedIndexChanged += delegate { UpdateEnabled(); };
        read.Click += async delegate { await Run(false); };
        save.Click += async delegate { await Run(true); };
        viewport.SizeChanged += delegate { Reflow(); };
        FontChanged += delegate { Reflow(); };
        UpdateEnabled();
        ResumeLayout(true);
        initialized = true;
        Reflow();
    }

    private static Label LabelWithText(string text)
    {
        return new Label { Text = text, AutoSize = true, Margin = new Padding(3, 5, 6, 5) };
    }

    private static Button ButtonWithText(string text)
    {
        return new Button { Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(7, 3, 7, 3) };
    }

    private static FlowLayoutPanel Flow(params Control[] children)
    {
        var flow = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true };
        flow.Controls.AddRange(children);
        return flow;
    }

    private void AddRow(Control c, bool wrap)
    {
        int index = rows.RowCount++;
        rows.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        c.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        rows.Controls.Add(c, 0, index);
        if (wrap) wrapping.Add(c);
    }

    private void Reflow()
    {
        if (!initialized || resizing || viewport.ClientSize.Width < 1) return;
        resizing = true;
        try
        {
            int available = viewport.ClientSize.Width - (viewport.VerticalScroll.Visible ? 0 : SystemInformation.VerticalScrollBarWidth);
            int minimum = Math.Max(save.GetPreferredSize(Size.Empty).Width + 2 * save.Margin.Horizontal, TextRenderer.MeasureText("GPIO8 普通灯 · 低电平亮", mode.Font).Width + 42);
            int width = Math.Max(available, minimum + rows.Padding.Horizontal + mode.Margin.Horizontal);
            foreach (var c in wrapping) c.MaximumSize = new Size(Math.Max(1, width - rows.Padding.Horizontal - c.Margin.Horizontal), 0);
            Size preferred = new Size(width, rows.GetPreferredSize(new Size(width, 0)).Height);
            rows.Size = preferred;
            viewport.AutoScrollMinSize = preferred;
        }
        finally { resizing = false; }
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        Rectangle area = Screen.FromControl(this).WorkingArea;
        Size = new Size(Math.Min(Width, area.Width), Math.Min(Height, area.Height));
        Location = new Point(Math.Max(area.Left, Math.Min(Left, area.Right - Width)), Math.Max(area.Top, Math.Min(Top, area.Bottom - Height)));
        Reflow();
    }

    private void UpdateEnabled()
    {
        bool edit = !busy && loaded != null;
        read.Enabled = !busy;
        save.Enabled = mode.Enabled = idle.Enabled = edit;
        led.Enabled = edit && mode.SelectedIndex > 0;
        if (mode.SelectedIndex == 0) led.Checked = false;
    }

    private void Info(string text, bool error)
    {
        status.Text = text;
        status.ForeColor = error ? Color.Firebrick : Color.DarkSlateGray;
        Reflow();
    }

    private async Task Run(bool writing)
    {
        if (busy || (writing && loaded == null)) return;
        if (writing) ValidateChildren();
        string next = writing ? new BoardPower(mode.SelectedIndex, led.Checked, (int)idle.Value).Encode() : null;
        string before = loaded;
        busy = true;
        if (!writing) loaded = null;
        UpdateEnabled();
        Info(writing ? "正在保存，请松开板子上的按键…" : "正在读取设备设置…", false);
        try
        {
            string reply = await Task.Run(() => Protocol.Exchange(port, next, before, true));
            if (IsDisposed || Disposing) return;
            var options = BoardPower.Parse(reply);
            mode.SelectedIndex = options.LedMode;
            led.Checked = options.LedOn;
            idle.Value = options.IdleMinutes;
            loaded = reply;
            Info(writing ? (before == reply ? "设置没有变化。" : "已保存并回读确认。") : "已读取。设置后点击保存。", false);
        }
        catch (UnauthorizedAccessException) { if (!IsDisposed && !Disposing) Info("串口打不开，请关闭占用它的串口工具。", true); }
        catch (Exception e) { if (!IsDisposed && !Disposing) Info(e.Message, true); }
        finally
        {
            busy = false;
            if (!IsDisposed && !Disposing) UpdateEnabled();
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (busy && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
        base.OnFormClosing(e);
    }

    internal void CheckLayout()
    {
        StartPosition = FormStartPosition.Manual;
        Opacity = 0;
        Show();
        Font = new Font(Font.FontFamily, 17);
        ClientSize = new Size(420, 300);
        Application.DoEvents();
        if (!viewport.VerticalScroll.Visible || save.Width < save.GetPreferredSize(Size.Empty).Width ||
            viewport.AutoScrollMinSize.Height < status.Bottom || status.Height < status.GetPreferredSize(new Size(status.Width, 0)).Height)
            throw new Exception("Power dialog clips controls at large font size.");
        Console.WriteLine("PASS: Power dialog's large-font scroll layout.");
        Close();
    }
}
