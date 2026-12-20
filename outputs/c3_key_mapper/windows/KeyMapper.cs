using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO.Ports;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            if (args.Length == 2 && args[0] == "--probe")
            {
                Console.WriteLine(Protocol.Exchange(args[1], null, null));
                return 0;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (args.Length == 0)
            {
                using (var window = new MapperForm()) Application.Run(window);
                return 0;
            }
            if (args.Length == 1 && args[0] == "--self-test")
            {
                SelfTest();
                BoardPower.CheckProtocol();
                using (var power = new PowerForm("COM3")) power.CheckLayout();
                Console.WriteLine("PASS: WinForms, shortcut round-trip, and serial protocol checks.");
                return 0;
            }
            return 2;
        }
        catch (Exception e)
        {
            if (args.Length == 0) MessageBox.Show(e.Message, "C3 Six Keys", MessageBoxButtons.OK, MessageBoxIcon.Error);
            else Console.Error.WriteLine(e.Message);
            return 1;
        }
    }

    private static void SelfTest()
    {
        string changed = "0106011903290C52001E004F";
        using (var gui = new MapperForm())
        {
            foreach (var map in new[] { Protocol.DefaultMap, changed, "0F650605024F080400640122" })
            {
                gui.Fill(map);
                if (gui.ReadFields() != map) throw new Exception("Keymap UI round-trip failed.");
            }
            gui.CheckLayout();
        }
        foreach (var map in new[] { "", new string('F', 24), new string('0', 24), "001E001F002000210022002G" })
        {
            bool rejected = false;
            try { Protocol.ParseMap(map); } catch (FormatException) { rejected = true; }
            if (!rejected) throw new Exception("Invalid map accepted.");
        }
        var replies = new Queue<string>(new[] { "BLE connected", "C3K1 MAP " + Protocol.DefaultMap, "C3K1 MAP " + changed.ToLowerInvariant() + "\r" });
        var commands = new List<string>();
        if (Protocol.Transact(commands.Add, replies.Dequeue, changed, Protocol.DefaultMap) != changed ||
            commands.Count != 2 || commands[0] != "C3K1 GET" || commands[1] != "C3K1 SET " + changed)
            throw new Exception("Mock save transaction failed.");
        commands.Clear();
        bool rejectedStale = false;
        try { Protocol.Transact(commands.Add, () => "C3K1 MAP " + changed, Protocol.DefaultMap, Protocol.DefaultMap); }
        catch (InvalidOperationException) { rejectedStale = true; }
        if (!rejectedStale || commands.Count != 1) throw new Exception("Stale-read check failed.");
        commands.Clear();
        if (Protocol.Transact(commands.Add, () => "C3K1 MAP " + changed, changed, changed) != changed || commands.Count != 1)
            throw new Exception("No-op save wrote to storage.");
        foreach (var code in new[] { "HELD", "FORMAT", "STORAGE", "OTHER" })
        {
            bool rejected = false;
            try { Protocol.ReadMap(() => "C3K1 ERR " + code); } catch (InvalidOperationException) { rejected = true; }
            if (!rejected) throw new Exception("Firmware error not handled: " + code);
        }
    }
}

internal static class Protocol
{
    internal const string DefaultMap = "001E001F0020002100220023";
    internal const int Count = 6;

    internal static byte[] ParseMap(string hex)
    {
        var values = new byte[Count * 2];
        if (hex.Length != values.Length * 2) throw new FormatException("键位格式无效。");
        for (int i = 0; i < values.Length; i++)
        {
            if (!Byte.TryParse(hex.Substring(i * 2, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out values[i]))
                throw new FormatException("键位格式无效。");
            if ((i % 2 == 0 && values[i] > 0x0F) || (i % 2 == 1 && (values[i] < 4 || values[i] > 0x65)))
                throw new FormatException("键位超出支持范围。");
        }
        return values;
    }

    internal static string ReadMap(Func<string> readLine) { return ReadReply(readLine, false); }

    private static string ReadReply(Func<string> readLine, bool power)
    {
        string prefix = power ? "C3P1 OPT " : "C3K1 MAP ";
        string error = power ? "C3P1 ERR " : "C3K1 ERR ";
        var elapsed = Stopwatch.StartNew();
        while (elapsed.ElapsedMilliseconds < 1800)
        {
            string line;
            try { line = readLine().TrimEnd('\r'); } catch (TimeoutException) { continue; }
            if (line.StartsWith(prefix, StringComparison.Ordinal))
            {
                string hex = line.Substring(9);
                if (power) BoardPower.Parse(hex); else ParseMap(hex);
                return hex.ToUpperInvariant();
            }
            if (line.StartsWith(error, StringComparison.Ordinal))
            {
                switch (line.Substring(9))
                {
                    case "HELD": throw new InvalidOperationException("有按键仍按着，请松开六个实体键后再保存。");
                    case "STORAGE": throw new InvalidOperationException("键盘未能保存到板载存储，当前键位没有更改。");
                    case "FORMAT": throw new InvalidOperationException("键盘不接受这组键位，请检查固件版本。");
                    default: throw new InvalidOperationException("键盘返回未知错误。");
                }
            }
        }
        throw new TimeoutException(power
            ? "没有收到设备设置回复。如果已休眠，按 KEY1–KEY5 唤醒再重试；旧固件需先升级。"
            : "没有收到键盘回复。请检查串口、是否休眠和固件，并关闭其他串口工具。");
    }

    internal static string Transact(Action<string> writeLine, Func<string> readLine, string next, string expected, bool power = false)
    {
        if (next != null) { if (power) BoardPower.Parse(next); else ParseMap(next); }
        string protocol = power ? "C3P1" : "C3K1";
        writeLine(protocol + " GET");
        string current = ReadReply(readLine, power);
        if (next == null) return current;
        if (current != expected) throw new InvalidOperationException("板上的设置和刚读取的不一致。请重新读取后再编辑。");
        if (current == next) return current;
        writeLine(protocol + " SET " + next);
        string confirmed = ReadReply(readLine, power);
        if (confirmed != next) throw new InvalidOperationException("保存回读不一致，请重新读取确认。");
        return confirmed;
    }

    internal static string Exchange(string port, string next, string expected, bool power = false)
    {
        using (var serial = new SerialPort(port, 115200))
        {
            serial.DtrEnable = false;
            serial.RtsEnable = false;
            serial.ReadTimeout = 150;
            serial.WriteTimeout = 500;
            serial.NewLine = "\n";
            serial.Open();
            Thread.Sleep(550);
            serial.DiscardInBuffer();
            return Transact(serial.WriteLine, serial.ReadLine, next, expected, power);
        }
    }
}

internal sealed class MapperForm : Form
{
    private sealed class Choice
    {
        internal readonly int Code;
        private readonly string label;
        internal Choice(int code, string label) { Code = code; this.label = label; }
        public override string ToString() { return label; }
    }

    private readonly Panel viewport = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
    private readonly TableLayoutPanel layout = new TableLayoutPanel { ColumnCount = 1, Padding = new Padding(14, 12, 14, 10) };
    private readonly TableLayoutPanel keysGrid = new TableLayoutPanel { ColumnCount = 6, RowCount = Protocol.Count + 1 };
    private readonly FlowLayoutPanel toolbar = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true };
    private readonly FlowLayoutPanel actions = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true };
    private readonly ComboBox ports = new ComboBox();
    private readonly Button refresh = new Button(), read = new Button(), defaults = new Button(), save = new Button();
    private readonly Button device = new Button();
    private readonly Label hint = Caption("按住实体键会保持组合；松开后解除。先读取，再修改并保存。");
    private readonly Label status = Caption("");
    private readonly ComboBox[] main = new ComboBox[Protocol.Count];
    private readonly CheckBox[,] mods = new CheckBox[Protocol.Count, 4];
    private string loaded;
    private bool busy, reflowing, built;

    internal MapperForm()
    {
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "C3 Six Keys · 键位设置";
        ClientSize = new Size(625, 440);
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimumSize = new Size(340, 245);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Microsoft YaHei UI", 10);
        Controls.Add(viewport);
        viewport.Controls.Add(layout);
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        ports.DropDownStyle = ComboBoxStyle.DropDownList;
        ports.Width = 105;
        ports.AccessibleName = "USB 串口";
        toolbar.Controls.AddRange(new Control[] { Caption("USB 串口"), ports, ButtonText(refresh, "刷新串口"), ButtonText(read, "读取当前键位") });
        StretchRow(toolbar, 0);
        StretchRow(hint, 1);

        keysGrid.AutoSize = true;
        keysGrid.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        keysGrid.GrowStyle = TableLayoutPanelGrowStyle.FixedSize;
        for (int j = 0; j < 5; j++) keysGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        keysGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i <= Protocol.Count; i++) keysGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        keysGrid.Controls.Add(Caption("按键"), 0, 0);
        keysGrid.Controls.Add(Caption("主键"), 5, 0);
        Choice[] catalog = Catalog();
        string[] modifiers = { "Ctrl", "Shift", "Alt", "Win" };
        for (int i = 0; i < Protocol.Count; i++)
        {
            string name = "KEY" + (i + 1);
            keysGrid.Controls.Add(Caption(name), 0, i + 1);
            for (int j = 0; j < modifiers.Length; j++)
            {
                var check = new CheckBox { Text = modifiers[j], AutoSize = true, AccessibleName = name + " " + modifiers[j], Anchor = AnchorStyles.Left, Margin = new Padding(5, 4, 5, 4) };
                keysGrid.Controls.Add(check, j + 1, i + 1);
                mods[i, j] = check;
            }
            var combo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, MaxDropDownItems = 16, AccessibleName = name + " 主键",
                Anchor = AnchorStyles.Left | AnchorStyles.Right, MinimumSize = new Size(148, 0), Margin = new Padding(7, 4, 3, 4) };
            combo.Items.AddRange(catalog);
            keysGrid.Controls.Add(combo, 5, i + 1);
            main[i] = combo;
        }
        StretchRow(keysGrid, 2);
        actions.Controls.AddRange(new Control[] { ButtonText(defaults, "填入默认 1–6"), ButtonText(save, "保存到键盘"), ButtonText(device, "灯光与休眠…") });
        StretchRow(actions, 3);
        StretchRow(status, 4);
        ports.SelectedIndexChanged += delegate { loaded = null; ApplyEnabled(); Info("串口已更换，请重新读取键位。", false); };
        refresh.Click += delegate { LoadPorts(); };
        read.Click += async delegate { await Run(false); };
        save.Click += async delegate { await Run(true); };
        device.Click += delegate {
            var port = ports.SelectedItem as string;
            if (!busy && port != null) using (var dialog = new PowerForm(port)) dialog.ShowDialog(this);
        };
        defaults.Click += delegate { Fill(Protocol.DefaultMap); Info("已填入默认键位，点「保存到键盘」才会写入。", false); };
        viewport.SizeChanged += delegate { Reflow(); };
        FontChanged += delegate { Reflow(); };
        Fill(Protocol.DefaultMap);
        LoadPorts();
        ResumeLayout(true);
        built = true;
        Reflow();
    }

    private static Label Caption(string text)
    {
        return new Label { Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 6, 8, 6) };
    }

    private static Button ButtonText(Button button, string text)
    {
        button.Text = text;
        button.AutoSize = true;
        button.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        button.Padding = new Padding(9, 3, 9, 3);
        return button;
    }

    private void StretchRow(Control control, int row)
    {
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        control.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        layout.Controls.Add(control, 0, row);
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        Rectangle area = Screen.FromControl(this).WorkingArea;
        Size fitted = new Size(Math.Min(Width, area.Width), Math.Min(Height, area.Height));
        if (Size != fitted)
        {
            Size = fitted;
            Location = new Point(Math.Max(area.Left, Math.Min(Left, area.Right - Width)), Math.Max(area.Top, Math.Min(Top, area.Bottom - Height)));
        }
        Reflow();
    }

    private void Reflow()
    {
        if (!built || reflowing || viewport.ClientSize.Width < 1) return;
        reflowing = true;
        try
        {
            int available = viewport.ClientSize.Width - (viewport.VerticalScroll.Visible ? 0 : SystemInformation.VerticalScrollBarWidth);
            int required = keysGrid.GetPreferredSize(Size.Empty).Width + keysGrid.Margin.Horizontal + layout.Padding.Horizontal;
            int width = Math.Max(available, required);
            hint.MaximumSize = new Size(Math.Max(1, width - layout.Padding.Horizontal - hint.Margin.Horizontal), 0);
            status.MaximumSize = new Size(Math.Max(1, width - layout.Padding.Horizontal - status.Margin.Horizontal), 0);
            toolbar.MaximumSize = new Size(Math.Max(1, width - layout.Padding.Horizontal - toolbar.Margin.Horizontal), 0);
            actions.MaximumSize = new Size(Math.Max(1, width - layout.Padding.Horizontal - actions.Margin.Horizontal), 0);
            int height = layout.GetPreferredSize(new Size(width, 0)).Height;
            var size = new Size(width, height);
            if (layout.Size != size) layout.Size = size;
            if (viewport.AutoScrollMinSize != size) viewport.AutoScrollMinSize = size;
        }
        finally { reflowing = false; }
    }

    internal void CheckLayout()
    {
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Location = new Point(-10000, -10000);
        Opacity = 0;
        Show();
        Application.DoEvents();
        using (var graphics = CreateGraphics()) Console.WriteLine("Live WinForms DPI: " + graphics.DpiX);
        CheckControlSizes();
        Font = new Font(Font.FontFamily, 17);
        ClientSize = new Size(445, 310);
        Info("无法打开串口。请先关闭占用该串口的调试工具，再重试。也可以刷新串口，然后重新读取当前键位。", true);
        Application.DoEvents();
        CheckControlSizes();
        if (!(viewport.VerticalScroll.Visible && viewport.AutoScrollMinSize.Height >= save.Bottom + actions.Top))
            throw new Exception("The bottom actions are not scrollable in the narrow-window test.");
        Console.WriteLine("PASS: responsive layout at current DPI and in a narrow window with 17 pt text.");
        Close();
    }

    private void CheckControlSizes()
    {
        foreach (var c in mods)
        {
            Size preferred = c.GetPreferredSize(Size.Empty);
            if (c.Width < preferred.Width || c.Height < preferred.Height) throw new Exception("Clipped modifier: " + c.Text);
        }
        foreach (Button c in new[] { refresh, read, defaults, save, device })
        {
            Size preferred = c.GetPreferredSize(Size.Empty);
            if (c.Width < preferred.Width || c.Height < preferred.Height || c.Right + c.Parent.Left > layout.Width)
                throw new Exception("Clipped button: " + c.Text);
        }
        foreach (Label c in new[] { hint, status })
        {
            Size preferred = c.GetPreferredSize(new Size(c.Width, 0));
            if (c.Height < preferred.Height || c.Bottom > layout.Height) throw new Exception("Clipped help/status text.");
        }
        foreach (var c in main)
        {
            if (c.Width < c.MinimumSize.Width || c.Right + keysGrid.Left > layout.Width)
                throw new Exception("Clipped main-key picker.");
        }
    }

    private static Choice[] Catalog()
    {
        var keys = new List<Choice>();
        for (int i = 0; i < 26; i++) keys.Add(new Choice(4 + i, ((char)('A' + i)).ToString()));
        for (int i = 0; i < 10; i++) keys.Add(new Choice(0x1E + i, ((i + 1) % 10).ToString(CultureInfo.InvariantCulture)));
        for (int i = 0; i < 12; i++) keys.Add(new Choice(0x3A + i, "F" + (i + 1)));
        keys.AddRange(new[] {
            new Choice(0x28, "Enter（回车）"), new Choice(0x29, "Esc"), new Choice(0x2A, "Backspace（退格）"),
            new Choice(0x2B, "Tab"), new Choice(0x2C, "Space（空格）"), new Choice(0x4F, "右方向键"),
            new Choice(0x50, "左方向键"), new Choice(0x51, "下方向键"), new Choice(0x52, "上方向键"),
            new Choice(0x49, "Insert"), new Choice(0x4A, "Home"), new Choice(0x4B, "Page Up"),
            new Choice(0x4C, "Delete"), new Choice(0x4D, "End"), new Choice(0x4E, "Page Down"),
            new Choice(0x2D, "-"), new Choice(0x2E, "="), new Choice(0x2F, "["), new Choice(0x30, "]"), new Choice(0x31, "\\"),
            new Choice(0x33, ";"), new Choice(0x34, "'"), new Choice(0x35, "反引号"), new Choice(0x36, ","),
            new Choice(0x37, "."), new Choice(0x38, "/")
        });
        return keys.ToArray();
    }

    internal void Fill(string hex)
    {
        var map = Protocol.ParseMap(hex);
        for (int i = 0; i < Protocol.Count; i++)
        {
            int code = map[i * 2 + 1];
            for (int j = 0; j < 4; j++) mods[i, j].Checked = (map[i * 2] & (1 << j)) != 0;
            var choice = main[i].Items.Cast<Choice>().FirstOrDefault(c => c.Code == code);
            if (choice == null)
            {
                choice = new Choice(code, "其他按键 (HID 0x" + code.ToString("X2") + ")");
                main[i].Items.Add(choice);
            }
            main[i].SelectedItem = choice;
        }
    }

    internal string ReadFields()
    {
        var result = new StringBuilder(Protocol.Count * 4);
        for (int i = 0; i < Protocol.Count; i++)
        {
            int mask = 0;
            for (int j = 0; j < 4; j++) if (mods[i, j].Checked) mask |= 1 << j;
            var choice = main[i].SelectedItem as Choice;
            if (choice == null) throw new InvalidOperationException("每个按键都要选一个主键。");
            result.Append(mask.ToString("X2")).Append(choice.Code.ToString("X2"));
        }
        return result.ToString();
    }

    private void LoadPorts()
    {
        var previous = ports.SelectedItem as string;
        try
        {
            string[] available = SerialPort.GetPortNames().Distinct().OrderBy(p => p.Length).ThenBy(p => p).ToArray();
            ports.Items.Clear();
            ports.Items.AddRange(available);
            if (available.Contains(previous)) ports.SelectedItem = previous;
            else if (available.Contains("COM3")) ports.SelectedItem = "COM3";
            else if (available.Length == 1) ports.SelectedIndex = 0;
            Info(available.Length == 0 ? "没有发现串口。请用 USB 数据线连接板子，再刷新。" : "选择 ESP32-C3 的串口后，点「读取当前键位」。", false);
        }
        catch (Exception e) { Info("无法列出串口：" + e.Message, true); }
        loaded = null;
        ApplyEnabled();
    }

    private void ApplyEnabled()
    {
        bool editable = !busy && loaded != null;
        ports.Enabled = !busy;
        refresh.Enabled = !busy;
        read.Enabled = !busy && ports.SelectedItem != null;
        defaults.Enabled = editable;
        save.Enabled = editable;
        device.Enabled = !busy && ports.SelectedItem != null;
        foreach (var c in main) c.Enabled = editable;
        foreach (var c in mods) c.Enabled = editable;
        UseWaitCursor = busy;
    }

    private void Info(string message, bool failure)
    {
        status.ForeColor = failure ? Color.Firebrick : Color.DarkSlateGray;
        status.Text = message;
        Reflow();
    }

    private async Task Run(bool writing)
    {
        string port = ports.SelectedItem as string;
        if (busy || port == null || (writing && loaded == null)) return;
        busy = true;
        if (!writing) loaded = null;
        ApplyEnabled();
        Info(writing ? "正在保存，请松开六个实体键…" : "正在读取键盘…", false);
        try
        {
            string next = writing ? ReadFields() : null;
            string before = loaded;
            string confirmed = await Task.Run(() => Protocol.Exchange(port, next, before));
            if (IsDisposed || Disposing) return;
            loaded = confirmed;
            Fill(confirmed);
            Info(!writing ? "已读取。修改后点「保存到键盘」。" :
                (before == confirmed ? "键位没有变化，无需重写。" : "已保存并收到键盘确认。现在可以测试。"), false);
        }
        catch (UnauthorizedAccessException)
        {
            if (!IsDisposed && !Disposing) Info("无法打开串口。请先关闭占用该串口的调试工具，再重试。", true);
        }
        catch (Exception e)
        {
            if (!IsDisposed && !Disposing) Info(e.Message + (writing && e is TimeoutException ? " 可重新读取确认保存结果。" : ""), true);
        }
        finally
        {
            busy = false;
            if (!IsDisposed && !Disposing) ApplyEnabled();
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (busy && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Info("请等待串口操作完成后再关闭。", false);
        }
        base.OnFormClosing(e);
    }
}
