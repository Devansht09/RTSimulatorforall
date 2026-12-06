using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Media;
using System.Threading;
using System.Windows.Forms;

namespace Snaptap
{
    internal static class Theme
    {
        public static readonly Color Back = Color.FromArgb(24, 25, 30);
        public static readonly Color Panel = Color.FromArgb(34, 36, 43);
        public static readonly Color Border = Color.FromArgb(60, 63, 74);
        public static readonly Color Text = Color.FromArgb(232, 234, 240);
        public static readonly Color Muted = Color.FromArgb(150, 155, 170);
        public static readonly Color Accent = Color.FromArgb(64, 200, 140);
        public static readonly Color Warn = Color.FromArgb(240, 180, 80);
    }

    internal sealed class MainForm : Form
    {
        private const int HotkeyId = 0x5A1;

        private readonly Config _config;
        private readonly SocdEngine _engine = new SocdEngine();
        private readonly KeyboardHook _hook = new KeyboardHook();
        private bool _enabled;
        private bool _hotkeyRegistered;

        private CheckBox _chkEnabled;
        private Label _lblStatus;
        private RadioButton _rbLast, _rbNeutral, _rbFirst;
        private ListBox _lstPairs;
        private KeyCaptureBox _cap1, _cap2;
        private KeyViz _viz;
        private CheckBox _chkStartMin, _chkTray, _chkBeep;
        private NotifyIcon _tray;
        private ToolStripMenuItem _trayToggle;
        private Icon _iconOn, _iconOff;
        private System.Windows.Forms.Timer _vizTimer;

        public MainForm(Config config)
        {
            _config = config;
            _engine.Mode = config.Mode;
            foreach (var p in config.Pairs) _engine.AddPair(p.Key, p.Value);

            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            BuildUi();

            _hook.OnKey = OnKey;
            if (!_hook.Install())
            {
                MessageBox.Show("Could not install the keyboard hook.", "Snaptap",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            SetEnabled(config.Enabled, false);
        }

        // ---------------------------------------------------------------- hook

        private bool OnKey(int vk, bool down)
        {
            if (!_enabled) return false;
            Decision d = _engine.Process(vk, down);
            if (d.Inject.Length > 0) Native.Send(d.Inject);
            return d.Block;
        }

        // ---------------------------------------------------------------- state

        private void SetEnabled(bool on, bool feedback)
        {
            if (on == _enabled && _chkEnabled.Checked == on) { UpdateStatus(); return; }

            if (on) _engine.Sync(Native.IsKeyDown);
            else Native.Send(_engine.Release());
            _enabled = on;

            _chkEnabled.Checked = on;
            _trayToggle.Checked = on;
            _tray.Icon = on ? _iconOn : _iconOff;
            Icon = _tray.Icon;
            _config.Enabled = on;
            UpdateStatus();

            if (feedback && _config.Beep)
            {
                int freq = on ? 1100 : 600;
                ThreadPool.QueueUserWorkItem(delegate { try { Console.Beep(freq, 70); } catch (Exception) { } });
            }
        }

        private void UpdateStatus()
        {
            string hk = _hotkeyRegistered ? _config.Hotkey : _config.Hotkey + " (unavailable)";
            _lblStatus.Text = (_enabled ? "ACTIVE" : "OFF") + "   •   toggle: " + hk;
            _lblStatus.ForeColor = _enabled ? Theme.Accent : Theme.Muted;
            _tray.Text = "Snaptap — " + (_enabled ? "active" : "off");
        }

        private void ApplyPairs(List<KeyValuePair<int, int>> pairs)
        {
            Native.Send(_engine.Release());
            _engine.ClearPairs();
            var accepted = new List<KeyValuePair<int, int>>();
            foreach (var p in pairs)
                if (_engine.AddPair(p.Key, p.Value)) accepted.Add(p);
            if (_enabled) _engine.Sync(Native.IsKeyDown);
            _config.Pairs = accepted;
            _config.Save();
            RefreshPairList();
            _viz.Invalidate();
        }

        private void SetMode(SocdMode mode)
        {
            if (_engine.Mode == mode) return;
            Native.Send(_engine.Release());
            _engine.Mode = mode;
            _config.Mode = mode;
            _config.Save();
        }

        // ---------------------------------------------------------------- UI

        private void BuildUi()
        {
            Text = "Snaptap";
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(480, 690);
            BackColor = Theme.Back;
            ForeColor = Theme.Text;
            Font = new Font("Segoe UI", 9.5F);

            var title = new Label
            {
                Text = "Snaptap",
                Font = new Font("Segoe UI Semibold", 18F),
                Location = new Point(16, 10),
                AutoSize = true
            };
            var subtitle = new Label
            {
                Text = "Rapid-trigger style SOCD for any keyboard",
                ForeColor = Theme.Muted,
                Location = new Point(19, 48),
                AutoSize = true
            };

            _chkEnabled = new CheckBox
            {
                Text = "Enabled",
                Font = new Font("Segoe UI Semibold", 11F),
                Location = new Point(18, 78),
                AutoSize = true
            };
            _chkEnabled.CheckedChanged += delegate
            {
                if (_chkEnabled.Checked != _enabled) { SetEnabled(_chkEnabled.Checked, false); _config.Save(); }
            };

            _lblStatus = new Label { Location = new Point(130, 82), AutoSize = true };

            // Mode
            var grpMode = MakeGroup("When both keys of a pair are held", 16, 116, 448, 112);
            _rbLast = MakeRadio("Last input wins  (Snap Tap — recommended)", 14, 24);
            _rbNeutral = MakeRadio("Neutral  (both cancel, you stop)", 14, 52);
            _rbFirst = MakeRadio("First input wins  (newer key ignored)", 14, 80);
            grpMode.Controls.AddRange(new Control[] { _rbLast, _rbNeutral, _rbFirst });
            _rbLast.Checked = _engine.Mode == SocdMode.LastInput;
            _rbNeutral.Checked = _engine.Mode == SocdMode.Neutral;
            _rbFirst.Checked = _engine.Mode == SocdMode.FirstInput;
            _rbLast.CheckedChanged += delegate { if (_rbLast.Checked) SetMode(SocdMode.LastInput); };
            _rbNeutral.CheckedChanged += delegate { if (_rbNeutral.Checked) SetMode(SocdMode.Neutral); };
            _rbFirst.CheckedChanged += delegate { if (_rbFirst.Checked) SetMode(SocdMode.FirstInput); };

            // Pairs
            var grpPairs = MakeGroup("Opposing key pairs", 16, 240, 448, 176);
            _lstPairs = new ListBox
            {
                Location = new Point(14, 26),
                Size = new Size(190, 136),
                BackColor = Theme.Panel,
                ForeColor = Theme.Text,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Segoe UI", 10.5F)
            };
            var lblCap = new Label
            {
                Text = "Click a box, then press a key:",
                ForeColor = Theme.Muted,
                Location = new Point(218, 24),
                AutoSize = true
            };
            _cap1 = new KeyCaptureBox { Location = new Point(220, 48), Size = new Size(80, 28) };
            var lblVs = new Label { Text = "↔", Location = new Point(308, 52), AutoSize = true };
            _cap2 = new KeyCaptureBox { Location = new Point(334, 48), Size = new Size(80, 28) };
            var btnAdd = MakeButton("Add pair", 220, 86, 194);
            var btnRemove = MakeButton("Remove selected", 220, 120, 95);
            var btnDefaults = MakeButton("Reset WASD", 319, 120, 95);
            btnAdd.Click += delegate { AddPairFromCapture(); };
            btnRemove.Click += delegate { RemoveSelectedPair(); };
            btnDefaults.Click += delegate { ApplyPairs(Config.DefaultPairs()); };
            grpPairs.Controls.AddRange(new Control[] { _lstPairs, lblCap, _cap1, lblVs, _cap2, btnAdd, btnRemove, btnDefaults });

            // Live view
            var grpViz = MakeGroup("Live view   (outline = you hold it  •  filled = game sees it)", 16, 428, 448, 150);
            _viz = new KeyViz(_engine) { Location = new Point(10, 24), Size = new Size(428, 116) };
            grpViz.Controls.Add(_viz);

            // Options
            _chkStartMin = MakeCheck("Start minimized to tray", 18, 588, _config.StartMinimized);
            _chkTray = MakeCheck("Minimize to tray", 210, 588, _config.MinimizeToTray);
            _chkBeep = MakeCheck("Beep on toggle", 352, 588, _config.Beep);
            _chkStartMin.CheckedChanged += delegate { _config.StartMinimized = _chkStartMin.Checked; _config.Save(); };
            _chkTray.CheckedChanged += delegate { _config.MinimizeToTray = _chkTray.Checked; _config.Save(); };
            _chkBeep.CheckedChanged += delegate { _config.Beep = _chkBeep.Checked; _config.Save(); };

            var warn = new Label
            {
                Text = "Heads-up: some games and anti-cheats ban SOCD / Snap Tap tools " +
                       "(e.g. CS2 on Valve servers). Check the rules of what you play. " +
                       "Run as admin if a game runs as admin.",
                ForeColor = Theme.Warn,
                Location = new Point(18, 620),
                Size = new Size(446, 60)
            };

            Controls.AddRange(new Control[]
            {
                title, subtitle, _chkEnabled, _lblStatus, grpMode, grpPairs, grpViz,
                _chkStartMin, _chkTray, _chkBeep, warn
            });

            // Tray
            _iconOn = MakeIcon(Theme.Accent);
            _iconOff = MakeIcon(Color.FromArgb(110, 115, 128));
            _trayToggle = new ToolStripMenuItem("Enabled");
            _trayToggle.Click += delegate { SetEnabled(!_enabled, true); _config.Save(); };
            var menu = new ContextMenuStrip();
            menu.Items.Add(_trayToggle);
            menu.Items.Add("Show window", null, delegate { ShowFromTray(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Exit", null, delegate { Close(); });
            _tray = new NotifyIcon { Icon = _iconOff, Visible = true, ContextMenuStrip = menu, Text = "Snaptap" };
            Icon = _iconOff;
            _tray.MouseClick += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) ShowFromTray();
            };

            _vizTimer = new System.Windows.Forms.Timer { Interval = 16 };
            _vizTimer.Tick += delegate { if (Visible && WindowState != FormWindowState.Minimized) _viz.Invalidate(); };
            _vizTimer.Start();

            RefreshPairList();
        }

        private GroupBox MakeGroup(string text, int x, int y, int w, int h)
        {
            return new GroupBox
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(w, h),
                ForeColor = Theme.Muted
            };
        }

        private RadioButton MakeRadio(string text, int x, int y)
        {
            return new RadioButton { Text = text, Location = new Point(x, y), AutoSize = true, ForeColor = Theme.Text };
        }

        private CheckBox MakeCheck(string text, int x, int y, bool value)
        {
            return new CheckBox { Text = text, Location = new Point(x, y), AutoSize = true, Checked = value, ForeColor = Theme.Text };
        }

        private Button MakeButton(string text, int x, int y, int w)
        {
            var b = new Button
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(w, 28),
                FlatStyle = FlatStyle.Flat,
                BackColor = Theme.Panel,
                ForeColor = Theme.Text
            };
            b.FlatAppearance.BorderColor = Theme.Border;
            return b;
        }

        private static Icon MakeIcon(Color color)
        {
            using (var bmp = new Bitmap(32, 32))
            {
                using (var g = Graphics.FromImage(bmp))
                using (var brush = new SolidBrush(color))
                using (var font = new Font("Segoe UI", 17F, FontStyle.Bold, GraphicsUnit.Pixel))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                    using (var path = KeyViz.RoundRect(new RectangleF(1, 1, 30, 30), 7))
                        g.FillPath(brush, path);
                    var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    g.DrawString("S", font, Brushes.Black, new RectangleF(0, 1, 32, 32), sf);
                }
                IntPtr h = bmp.GetHicon();
                Icon tmp = Icon.FromHandle(h);
                Icon owned = (Icon)tmp.Clone();
                tmp.Dispose();
                Native.DestroyIcon(h);
                return owned;
            }
        }

        private void RefreshPairList()
        {
            _lstPairs.Items.Clear();
            foreach (var p in _engine.Pairs)
                _lstPairs.Items.Add(Config.KeyName(p.Key) + "   ↔   " + Config.KeyName(p.Value));
        }

        private void AddPairFromCapture()
        {
            int a = _cap1.Vk, b = _cap2.Vk;
            if (a == 0 || b == 0)
            {
                MessageBox.Show(this, "Pick both keys first.", "Snaptap");
                return;
            }
            if (a == b || _engine.IsMapped(a) || _engine.IsMapped(b))
            {
                MessageBox.Show(this, "Keys must be different and not already used in another pair.", "Snaptap");
                return;
            }
            var pairs = new List<KeyValuePair<int, int>>(_engine.Pairs);
            pairs.Add(new KeyValuePair<int, int>(a, b));
            ApplyPairs(pairs);
            _cap1.Reset();
            _cap2.Reset();
        }

        private void RemoveSelectedPair()
        {
            int i = _lstPairs.SelectedIndex;
            if (i < 0) return;
            var pairs = new List<KeyValuePair<int, int>>(_engine.Pairs);
            pairs.RemoveAt(i);
            ApplyPairs(pairs);
        }

        private void ShowFromTray()
        {
            Show();
            ShowInTaskbar = true;
            WindowState = FormWindowState.Normal;
            Activate();
        }

        // ---------------------------------------------------------------- lifecycle

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            uint mods;
            int vk;
            if (Config.TryParseHotkey(_config.Hotkey, out mods, out vk))
                _hotkeyRegistered = Native.RegisterHotKey(Handle, HotkeyId, mods | Native.MOD_NOREPEAT, (uint)vk);
            UpdateStatus();
        }

        protected override void SetVisibleCore(bool value)
        {
            // Honour "start minimized" without flashing the window.
            if (_config.StartMinimized && !IsHandleCreated)
            {
                CreateHandle();
                value = false;
                ShowInTaskbar = false;
            }
            base.SetVisibleCore(value);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_HOTKEY && m.WParam.ToInt32() == HotkeyId)
            {
                SetEnabled(!_enabled, true);
                _config.Save();
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (WindowState == FormWindowState.Minimized && _config.MinimizeToTray)
            {
                Hide();
                ShowInTaskbar = false;
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (_enabled) Native.Send(_engine.Release());
            _hook.Dispose();
            if (_hotkeyRegistered) Native.UnregisterHotKey(Handle, HotkeyId);
            _vizTimer.Stop();
            _tray.Visible = false;
            _tray.Dispose();
            _config.Save();
            base.OnFormClosed(e);
        }
    }

    /// <summary>Read-only box that records the next key pressed while focused.</summary>
    internal sealed class KeyCaptureBox : TextBox
    {
        public int Vk { get; private set; }

        public KeyCaptureBox()
        {
            ReadOnly = true;
            TextAlign = HorizontalAlignment.Center;
            BackColor = Theme.Panel;
            ForeColor = Theme.Text;
            BorderStyle = BorderStyle.FixedSingle;
            Cursor = Cursors.Hand;
            Text = "…";
            ShortcutsEnabled = false;
        }

        public void Reset()
        {
            Vk = 0;
            Text = "…";
        }

        protected override void OnEnter(EventArgs e)
        {
            base.OnEnter(e);
            BackColor = Color.FromArgb(44, 70, 60);
            if (Vk == 0) Text = "press key";
        }

        protected override void OnLeave(EventArgs e)
        {
            base.OnLeave(e);
            BackColor = Theme.Panel;
            if (Vk == 0) Text = "…";
        }

        protected override bool IsInputKey(Keys keyData)
        {
            return true; // capture arrows, Tab, etc. too
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            int vk = (int)e.KeyCode;
            // Prefer left/right specific modifier codes.
            if (e.KeyCode == Keys.ShiftKey) vk = Native.IsKeyDown(0xA1) ? 0xA1 : 0xA0;
            else if (e.KeyCode == Keys.ControlKey) vk = Native.IsKeyDown(0xA3) ? 0xA3 : 0xA2;
            else if (e.KeyCode == Keys.Menu) vk = Native.IsKeyDown(0xA5) ? 0xA5 : 0xA4;
            if (vk > 0 && vk < 256)
            {
                Vk = vk;
                Text = Config.KeyName(vk);
            }
            e.Handled = true;
            e.SuppressKeyPress = true;
        }
    }

    /// <summary>Draws each pair: outline = physically held, fill = what the game is told.</summary>
    internal sealed class KeyViz : Control
    {
        private readonly SocdEngine _engine;

        public KeyViz(SocdEngine engine)
        {
            _engine = engine;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Back;
        }

        public static GraphicsPath RoundRect(RectangleF r, float radius)
        {
            float d = radius * 2;
            var path = new GraphicsPath();
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            float s = g.DpiX / 96f;
            float key = 44 * s, gap = 8 * s, cellW = key * 2 + gap + 22 * s, rowH = key + 12 * s;

            var pairs = _engine.Pairs;
            if (pairs.Count == 0)
            {
                TextRenderer.DrawText(g, "No pairs configured.", Font, new Point(4, 4), Theme.Muted);
                return;
            }

            int perRow = Math.Max(1, (int)((Width + 22 * s) / cellW));
            using (var font = new Font("Segoe UI Semibold", 11F))
            using (var accent = new SolidBrush(Theme.Accent))
            using (var idle = new SolidBrush(Theme.Panel))
            using (var held = new Pen(Theme.Accent, 2 * s))
            using (var rest = new Pen(Theme.Border, 1.5f * s))
            {
                for (int i = 0; i < pairs.Count; i++)
                {
                    float x = (i % perRow) * cellW + 2 * s;
                    float y = (i / perRow) * rowH + 4 * s;
                    DrawKey(g, pairs[i].Key, new RectangleF(x, y, key, key), font, accent, idle, held, rest);
                    DrawKey(g, pairs[i].Value, new RectangleF(x + key + gap, y, key, key), font, accent, idle, held, rest);
                }
            }
        }

        private void DrawKey(Graphics g, int vk, RectangleF r, Font font, Brush accent, Brush idle, Pen held, Pen rest)
        {
            bool phys = _engine.IsPhysicallyDown(vk);
            bool logical = _engine.IsLogicallyDown(vk);
            using (var path = RoundRect(r, 7))
            {
                g.FillPath(logical ? accent : idle, path);
                g.DrawPath(phys ? held : rest, path);
            }
            Color fg = logical ? Color.Black : (phys ? Theme.Accent : Theme.Text);
            TextRenderer.DrawText(g, Config.KeyName(vk), font, Rectangle.Round(r), fg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }
}
