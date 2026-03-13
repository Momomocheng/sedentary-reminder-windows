using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SedentaryReminder
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            bool minimized = HasArgument(args, "--minimized");
            bool smokeTest = HasArgument(args, "--smoke-test");

            if (smokeTest)
            {
                ReminderSettings settings = SettingsStore.Load();
                return settings.WorkMinutes > 0 ? 0 : 1;
            }

            bool createdNew;
            using (Mutex mutex = new Mutex(true, "SedentaryReminderSingleInstance", out createdNew))
            {
                if (!createdNew)
                {
                    MessageBox.Show(
                        "久坐提醒已经在运行了。",
                        "久坐提醒",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                    return 0;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm(minimized));
            }

            return 0;
        }

        private static bool HasArgument(string[] args, string expected)
        {
            if (args == null)
            {
                return false;
            }

            for (int index = 0; index < args.Length; index++)
            {
                if (string.Equals(args[index], expected, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }
    }

    internal sealed class MainForm : Form
    {
        private readonly NumericUpDown _workMinutesInput;
        private readonly NumericUpDown _breakMinutesInput;
        private readonly NumericUpDown _repeatMinutesInput;
        private readonly NumericUpDown _checkIntervalInput;
        private readonly CheckBox _autoStartMonitoringCheckBox;
        private readonly CheckBox _startWithWindowsCheckBox;
        private readonly Label _statusLabel;
        private readonly Label _detailLabel;
        private readonly Label _nextReminderLabel;
        private readonly Button _startButton;
        private readonly Button _stopButton;
        private readonly NotifyIcon _notifyIcon;
        private readonly ToolStripMenuItem _toggleMenuItem;
        private readonly System.Windows.Forms.Timer _timer;
        private readonly bool _launchMinimized;

        private ReminderSettings _settings;
        private bool _monitoringEnabled;
        private bool _onBreak;
        private bool _popupOpen;
        private bool _exiting;
        private DateTime _sessionStartedAt;
        private DateTime? _breakStartedAt;
        private DateTime? _lastReminderAt;
        private DateTime? _lastCheckAt;

        public MainForm(bool launchMinimized)
        {
            _launchMinimized = launchMinimized;
            _settings = SettingsStore.Load();
            _sessionStartedAt = DateTime.Now;

            Text = "久坐提醒";
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(470, 360);
            MinimumSize = new Size(486, 399);
            MaximumSize = new Size(486, 399);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;

            Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular, GraphicsUnit.Point);

            Label titleLabel = new Label();
            titleLabel.Location = new Point(20, 15);
            titleLabel.Size = new Size(320, 28);
            titleLabel.Font = new Font("Microsoft YaHei UI", 14F, FontStyle.Bold, GraphicsUnit.Point);
            titleLabel.Text = "久坐提醒设置";
            Controls.Add(titleLabel);

            Label hintLabel = new Label();
            hintLabel.Location = new Point(20, 45);
            hintLabel.Size = new Size(420, 34);
            hintLabel.Text = "连续工作达到设定时长后会弹窗提醒；空闲达到休息阈值后自动重置连续工作时间。";
            Controls.Add(hintLabel);

            _workMinutesInput = CreateNumericRow("连续工作多久后提醒", 95, _settings.WorkMinutes, 1, 300, "分钟");
            _breakMinutesInput = CreateNumericRow("空闲多久算作已经休息", 130, _settings.BreakMinutes, 1, 180, "分钟");
            _repeatMinutesInput = CreateNumericRow("未休息时重复提醒间隔", 165, _settings.RepeatMinutes, 1, 180, "分钟");
            _checkIntervalInput = CreateNumericRow("检测频率", 200, _settings.CheckIntervalSeconds, 1, 60, "秒");

            _autoStartMonitoringCheckBox = new CheckBox();
            _autoStartMonitoringCheckBox.Location = new Point(20, 235);
            _autoStartMonitoringCheckBox.Size = new Size(180, 24);
            _autoStartMonitoringCheckBox.Text = "打开程序后自动开始提醒";
            _autoStartMonitoringCheckBox.Checked = _settings.AutoStartMonitoring;
            Controls.Add(_autoStartMonitoringCheckBox);

            _startWithWindowsCheckBox = new CheckBox();
            _startWithWindowsCheckBox.Location = new Point(220, 235);
            _startWithWindowsCheckBox.Size = new Size(140, 24);
            _startWithWindowsCheckBox.Text = "开机自动启动";
            _startWithWindowsCheckBox.Checked = _settings.StartWithWindows;
            Controls.Add(_startWithWindowsCheckBox);

            _statusLabel = new Label();
            _statusLabel.Location = new Point(20, 265);
            _statusLabel.Size = new Size(420, 20);
            Controls.Add(_statusLabel);

            _detailLabel = new Label();
            _detailLabel.Location = new Point(20, 288);
            _detailLabel.Size = new Size(420, 20);
            Controls.Add(_detailLabel);

            _nextReminderLabel = new Label();
            _nextReminderLabel.Location = new Point(20, 311);
            _nextReminderLabel.Size = new Size(420, 20);
            Controls.Add(_nextReminderLabel);

            _startButton = new Button();
            _startButton.Location = new Point(20, 330);
            _startButton.Size = new Size(90, 28);
            _startButton.Text = "开始提醒";
            _startButton.Click += StartButton_Click;
            Controls.Add(_startButton);

            _stopButton = new Button();
            _stopButton.Location = new Point(120, 330);
            _stopButton.Size = new Size(90, 28);
            _stopButton.Text = "停止提醒";
            _stopButton.Click += StopButton_Click;
            Controls.Add(_stopButton);

            Button saveButton = new Button();
            saveButton.Location = new Point(220, 330);
            saveButton.Size = new Size(90, 28);
            saveButton.Text = "保存设置";
            saveButton.Click += SaveButton_Click;
            Controls.Add(saveButton);

            Button testButton = new Button();
            testButton.Location = new Point(320, 330);
            testButton.Size = new Size(90, 28);
            testButton.Text = "测试弹窗";
            testButton.Click += TestButton_Click;
            Controls.Add(testButton);

            ContextMenuStrip trayMenu = new ContextMenuStrip();
            ToolStripMenuItem showMenuItem = new ToolStripMenuItem("显示窗口");
            showMenuItem.Click += delegate { RestoreFromTray(); };
            trayMenu.Items.Add(showMenuItem);

            _toggleMenuItem = new ToolStripMenuItem("开始提醒");
            _toggleMenuItem.Click += ToggleMenuItem_Click;
            trayMenu.Items.Add(_toggleMenuItem);

            ToolStripMenuItem exitMenuItem = new ToolStripMenuItem("退出程序");
            exitMenuItem.Click += ExitMenuItem_Click;
            trayMenu.Items.Add(exitMenuItem);

            _notifyIcon = new NotifyIcon();
            _notifyIcon.Text = "久坐提醒";
            _notifyIcon.Icon = SystemIcons.Information;
            _notifyIcon.ContextMenuStrip = trayMenu;
            _notifyIcon.Visible = true;
            _notifyIcon.DoubleClick += delegate { RestoreFromTray(); };

            _timer = new System.Windows.Forms.Timer();
            _timer.Interval = 1000;
            _timer.Tick += Timer_Tick;

            Resize += MainForm_Resize;
            FormClosing += MainForm_FormClosing;
            Shown += MainForm_Shown;

            ApplySettingsToControls();
            UpdateButtons();
            UpdateStatusText();
        }

        private NumericUpDown CreateNumericRow(string labelText, int top, int value, int minimum, int maximum, string suffixText)
        {
            Label label = new Label();
            label.Location = new Point(20, top + 3);
            label.Size = new Size(210, 24);
            label.Text = labelText;
            Controls.Add(label);

            NumericUpDown input = new NumericUpDown();
            input.Location = new Point(240, top);
            input.Size = new Size(90, 24);
            input.Minimum = minimum;
            input.Maximum = maximum;
            input.Value = value;
            Controls.Add(input);

            Label suffix = new Label();
            suffix.Location = new Point(340, top + 3);
            suffix.Size = new Size(60, 24);
            suffix.Text = suffixText;
            Controls.Add(suffix);

            return input;
        }

        private void MainForm_Shown(object sender, EventArgs e)
        {
            _timer.Start();

            if (_settings.AutoStartMonitoring)
            {
                StartMonitoring();
            }

            if (_launchMinimized)
            {
                HideToTray(false);
            }
        }

        private void StartButton_Click(object sender, EventArgs e)
        {
            try
            {
                StartMonitoring();
            }
            catch (Exception exception)
            {
                ShowWarning(exception.Message);
            }
        }

        private void StopButton_Click(object sender, EventArgs e)
        {
            StopMonitoring();
        }

        private void SaveButton_Click(object sender, EventArgs e)
        {
            try
            {
                _settings = ReadSettingsFromControls();
                SettingsStore.Save(_settings);
                UpdateStatusText();
                MessageBox.Show(this, "设置已保存。", "久坐提醒", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception exception)
            {
                ShowWarning(exception.Message);
            }
        }

        private void TestButton_Click(object sender, EventArgs e)
        {
            ShowReminderPopup((int)_workMinutesInput.Value);
        }

        private void ToggleMenuItem_Click(object sender, EventArgs e)
        {
            if (_monitoringEnabled)
            {
                StopMonitoring();
            }
            else
            {
                try
                {
                    StartMonitoring();
                }
                catch (Exception exception)
                {
                    ShowWarning(exception.Message);
                }
            }
        }

        private void ExitMenuItem_Click(object sender, EventArgs e)
        {
            _exiting = true;
            Close();
        }

        private void MainForm_Resize(object sender, EventArgs e)
        {
            if (WindowState == FormWindowState.Minimized)
            {
                HideToTray(true);
            }
        }

        private void MainForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (!_exiting)
            {
                e.Cancel = true;
                HideToTray(true);
                return;
            }

            _timer.Stop();
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
        }

        private void Timer_Tick(object sender, EventArgs e)
        {
            try
            {
                UpdateStatusText();

                if (!_monitoringEnabled)
                {
                    return;
                }

                DateTime now = DateTime.Now;
                if (!_lastCheckAt.HasValue || (now - _lastCheckAt.Value).TotalSeconds >= _settings.CheckIntervalSeconds)
                {
                    _lastCheckAt = now;
                    MonitorTick(now);
                }
            }
            catch (Exception exception)
            {
                _timer.Stop();
                MessageBox.Show(
                    this,
                    "程序发生异常：" + exception.Message,
                    "久坐提醒",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private void StartMonitoring()
        {
            _settings = ReadSettingsFromControls();
            SettingsStore.Save(_settings);

            _monitoringEnabled = true;
            _onBreak = false;
            _popupOpen = false;
            _sessionStartedAt = DateTime.Now;
            _breakStartedAt = null;
            _lastReminderAt = null;
            _lastCheckAt = null;

            UpdateButtons();
            UpdateStatusText();
        }

        private void StopMonitoring()
        {
            _monitoringEnabled = false;
            _onBreak = false;
            _breakStartedAt = null;
            _lastReminderAt = null;
            _lastCheckAt = null;

            UpdateButtons();
            UpdateStatusText();
        }

        private void MonitorTick(DateTime now)
        {
            if (_popupOpen)
            {
                return;
            }

            double idleSeconds = NativeMethods.GetIdleSeconds();

            if (idleSeconds >= _settings.BreakMinutes * 60)
            {
                if (!_onBreak)
                {
                    _onBreak = true;
                    _breakStartedAt = now;
                    _lastReminderAt = null;
                }
                return;
            }

            if (_onBreak)
            {
                _onBreak = false;
                _breakStartedAt = null;
                _sessionStartedAt = now;
                _lastReminderAt = null;
                return;
            }

            double workedSeconds = (now - _sessionStartedAt).TotalSeconds;
            if (workedSeconds < _settings.WorkMinutes * 60)
            {
                return;
            }

            bool shouldRemind = !_lastReminderAt.HasValue ||
                                (now - _lastReminderAt.Value).TotalSeconds >= _settings.RepeatMinutes * 60;
            if (shouldRemind)
            {
                _lastReminderAt = now;
                ShowReminderPopup((int)Math.Max(1, Math.Floor(workedSeconds / 60)));
            }
        }

        private void ShowReminderPopup(int workedMinutes)
        {
            _popupOpen = true;
            try
            {
                NativeMethods.ShowTopMostMessageBox(
                    "你已经连续工作 " + workedMinutes + " 分钟了。\r\n\r\n请起身活动 3-5 分钟，看看远处、伸展一下、喝点水。",
                    "久坐提醒");
            }
            finally
            {
                _popupOpen = false;
            }
        }

        private void UpdateButtons()
        {
            _startButton.Enabled = !_monitoringEnabled;
            _stopButton.Enabled = _monitoringEnabled;
            _toggleMenuItem.Text = _monitoringEnabled ? "停止提醒" : "开始提醒";
        }

        private void UpdateStatusText()
        {
            int idleSeconds = (int)Math.Round(NativeMethods.GetIdleSeconds(), 0);

            if (!_monitoringEnabled)
            {
                _statusLabel.Text = "状态：未启动";
                _detailLabel.Text = "连续工作：0 分钟；空闲：" + idleSeconds + " 秒";
                _nextReminderLabel.Text = "下次提醒：开始提醒后显示";
                return;
            }

            DateTime referenceTime = _onBreak && _breakStartedAt.HasValue ? _breakStartedAt.Value : DateTime.Now;
            int workedMinutes = (int)Math.Max(0, Math.Floor((referenceTime - _sessionStartedAt).TotalMinutes));

            _statusLabel.Text = _onBreak ? "状态：正在休息" : "状态：正在监控";
            _detailLabel.Text = "连续工作：" + workedMinutes + " 分钟；空闲：" + idleSeconds + " 秒";

            if (_onBreak)
            {
                _nextReminderLabel.Text = "下次提醒：休息结束后重新计时";
                return;
            }

            double thresholdSeconds = _settings.WorkMinutes * 60;
            double workedSeconds = Math.Max(0, (DateTime.Now - _sessionStartedAt).TotalSeconds);

            if (workedSeconds < thresholdSeconds)
            {
                int remainSeconds = (int)Math.Ceiling(thresholdSeconds - workedSeconds);
                int remainMinutes = remainSeconds / 60;
                int remainSecondsPart = remainSeconds % 60;
                _nextReminderLabel.Text = "首次提醒倒计时：" + remainMinutes + " 分 " + remainSecondsPart + " 秒";
                return;
            }

            if (_lastReminderAt.HasValue)
            {
                int remainSeconds = (int)Math.Ceiling(_settings.RepeatMinutes * 60 - (DateTime.Now - _lastReminderAt.Value).TotalSeconds);
                if (remainSeconds < 0)
                {
                    remainSeconds = 0;
                }
                int remainMinutes = remainSeconds / 60;
                int remainSecondsPart = remainSeconds % 60;
                _nextReminderLabel.Text = "再次提醒倒计时：" + remainMinutes + " 分 " + remainSecondsPart + " 秒";
            }
            else
            {
                _nextReminderLabel.Text = "下次提醒：即将弹出";
            }
        }

        private ReminderSettings ReadSettingsFromControls()
        {
            ReminderSettings settings = new ReminderSettings();
            settings.WorkMinutes = (int)_workMinutesInput.Value;
            settings.BreakMinutes = (int)_breakMinutesInput.Value;
            settings.RepeatMinutes = (int)_repeatMinutesInput.Value;
            settings.CheckIntervalSeconds = (int)_checkIntervalInput.Value;
            settings.AutoStartMonitoring = _autoStartMonitoringCheckBox.Checked;
            settings.StartWithWindows = _startWithWindowsCheckBox.Checked;
            settings.Validate();
            return settings;
        }

        private void ApplySettingsToControls()
        {
            _workMinutesInput.Value = _settings.WorkMinutes;
            _breakMinutesInput.Value = _settings.BreakMinutes;
            _repeatMinutesInput.Value = _settings.RepeatMinutes;
            _checkIntervalInput.Value = _settings.CheckIntervalSeconds;
            _autoStartMonitoringCheckBox.Checked = _settings.AutoStartMonitoring;
            _startWithWindowsCheckBox.Checked = _settings.StartWithWindows;
        }

        private void HideToTray(bool showBalloon)
        {
            Hide();
            ShowInTaskbar = false;

            if (showBalloon)
            {
                _notifyIcon.ShowBalloonTip(2000, "久坐提醒", "程序已最小化到托盘，仍会继续提醒。", ToolTipIcon.Info);
            }
        }

        private void RestoreFromTray()
        {
            ShowInTaskbar = true;
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
        }

        private void ShowWarning(string message)
        {
            MessageBox.Show(this, message, "久坐提醒", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    internal sealed class ReminderSettings
    {
        public int WorkMinutes { get; set; }
        public int BreakMinutes { get; set; }
        public int RepeatMinutes { get; set; }
        public int CheckIntervalSeconds { get; set; }
        public bool AutoStartMonitoring { get; set; }
        public bool StartWithWindows { get; set; }

        public static ReminderSettings CreateDefault()
        {
            ReminderSettings settings = new ReminderSettings();
            settings.WorkMinutes = 45;
            settings.BreakMinutes = 5;
            settings.RepeatMinutes = 5;
            settings.CheckIntervalSeconds = 5;
            settings.AutoStartMonitoring = true;
            settings.StartWithWindows = false;
            return settings;
        }

        public void Validate()
        {
            if (WorkMinutes <= 0)
            {
                throw new InvalidOperationException("连续工作提醒时长必须大于 0。");
            }

            if (BreakMinutes <= 0)
            {
                throw new InvalidOperationException("休息判定时长必须大于 0。");
            }

            if (RepeatMinutes <= 0)
            {
                throw new InvalidOperationException("重复提醒间隔必须大于 0。");
            }

            if (CheckIntervalSeconds <= 0)
            {
                throw new InvalidOperationException("检测频率必须大于 0。");
            }
        }
    }

    internal static class SettingsStore
    {
        private const string AppRegistryPath = @"Software\SedentaryReminder";
        private const string RunRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "SedentaryReminder";

        public static ReminderSettings Load()
        {
            ReminderSettings settings = ReminderSettings.CreateDefault();

            RegistryKey key = Registry.CurrentUser.OpenSubKey(AppRegistryPath);
            if (key != null)
            {
                using (key)
                {
                    settings.WorkMinutes = ReadInt(key, "WorkMinutes", settings.WorkMinutes);
                    settings.BreakMinutes = ReadInt(key, "BreakMinutes", settings.BreakMinutes);
                    settings.RepeatMinutes = ReadInt(key, "RepeatMinutes", settings.RepeatMinutes);
                    settings.CheckIntervalSeconds = ReadInt(key, "CheckIntervalSeconds", settings.CheckIntervalSeconds);
                    settings.AutoStartMonitoring = ReadBool(key, "AutoStartMonitoring", settings.AutoStartMonitoring);
                }
            }

            settings.StartWithWindows = IsStartWithWindowsEnabled();
            settings.Validate();
            return settings;
        }

        public static void Save(ReminderSettings settings)
        {
            settings.Validate();

            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(AppRegistryPath))
            {
                if (key == null)
                {
                    throw new InvalidOperationException("无法保存设置。");
                }

                key.SetValue("WorkMinutes", settings.WorkMinutes, RegistryValueKind.DWord);
                key.SetValue("BreakMinutes", settings.BreakMinutes, RegistryValueKind.DWord);
                key.SetValue("RepeatMinutes", settings.RepeatMinutes, RegistryValueKind.DWord);
                key.SetValue("CheckIntervalSeconds", settings.CheckIntervalSeconds, RegistryValueKind.DWord);
                key.SetValue("AutoStartMonitoring", settings.AutoStartMonitoring ? 1 : 0, RegistryValueKind.DWord);
            }

            SetStartWithWindows(settings.StartWithWindows);
        }

        private static int ReadInt(RegistryKey key, string name, int defaultValue)
        {
            object value = key.GetValue(name, defaultValue);
            int parsed;
            if (value != null && int.TryParse(value.ToString(), out parsed) && parsed > 0)
            {
                return parsed;
            }

            return defaultValue;
        }

        private static bool ReadBool(RegistryKey key, string name, bool defaultValue)
        {
            object value = key.GetValue(name, defaultValue ? 1 : 0);
            int parsed;
            if (value != null && int.TryParse(value.ToString(), out parsed))
            {
                return parsed != 0;
            }

            return defaultValue;
        }

        private static bool IsStartWithWindowsEnabled()
        {
            using (RegistryKey runKey = Registry.CurrentUser.OpenSubKey(RunRegistryPath))
            {
                if (runKey == null)
                {
                    return false;
                }

                object value = runKey.GetValue(RunValueName);
                return value != null && value.ToString().Length > 0;
            }
        }

        private static void SetStartWithWindows(bool enabled)
        {
            using (RegistryKey runKey = Registry.CurrentUser.CreateSubKey(RunRegistryPath))
            {
                if (runKey == null)
                {
                    throw new InvalidOperationException("无法设置开机自启。");
                }

                if (!enabled)
                {
                    runKey.DeleteValue(RunValueName, false);
                    return;
                }

                string exePath = Application.ExecutablePath;
                string command = "\"" + exePath + "\" --minimized";
                runKey.SetValue(RunValueName, command, RegistryValueKind.String);
            }
        }
    }

    internal static class NativeMethods
    {
        private const uint MessageBoxOk = 0x00000000;
        private const uint MessageBoxIconInformation = 0x00000040;
        private const uint MessageBoxSetForeground = 0x00010000;
        private const uint MessageBoxTopMost = 0x00040000;

        [StructLayout(LayoutKind.Sequential)]
        private struct LastInputInfo
        {
            public uint cbSize;
            public uint dwTime;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool GetLastInputInfo(ref LastInputInfo plii);

        [DllImport("kernel32.dll")]
        private static extern uint GetTickCount();

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int MessageBox(IntPtr hWnd, string text, string caption, uint type);

        public static double GetIdleSeconds()
        {
            LastInputInfo info = new LastInputInfo();
            info.cbSize = (uint)Marshal.SizeOf(info);

            if (!GetLastInputInfo(ref info))
            {
                return 0;
            }

            uint tickCount = GetTickCount();
            uint elapsed = unchecked(tickCount - info.dwTime);
            return elapsed / 1000.0;
        }

        public static void ShowTopMostMessageBox(string message, string title)
        {
            MessageBox(IntPtr.Zero, message, title, MessageBoxOk | MessageBoxIconInformation | MessageBoxSetForeground | MessageBoxTopMost);
        }
    }
}
