using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace CS2MapCompiler
{
    internal static class StudioTheme
    {
        internal static readonly Color Back = Color.FromArgb(15, 21, 29), Header = Color.FromArgb(22, 31, 42),
            Panel = Color.FromArgb(29, 40, 52), Input = Color.FromArgb(16, 24, 33), Stroke = Color.FromArgb(49, 64, 79),
            Edge = Color.FromArgb(85, 106, 124), Button = Color.FromArgb(43, 58, 73), Disabled = Color.FromArgb(144, 158, 171),
            Text = Color.FromArgb(237, 243, 247), Muted = Color.FromArgb(177, 193, 205), Cyan = Color.FromArgb(94, 226, 210),
            Active = Color.FromArgb(33, 72, 75), Good = Color.FromArgb(138, 222, 173), Amber = Color.FromArgb(249, 199, 119);
    }

    internal sealed class StudioGrid : TableLayoutPanel
    {
        internal bool Outline { get; set; }
        public StudioGrid() { DoubleBuffered = true; }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (!Outline || Width < 2 || Height < 2) return;
            using (var pen = new Pen(StudioTheme.Stroke))
                e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }
    }

    // Keep the native navigation, selection and accessibility of a tab control;
    // paint its client area so the standard white tab frame never flashes through.
    internal sealed class StudioTabs : TabControl
    {
        public StudioTabs()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw, true);
            Padding = new Point(15, 7);
            HotTrack = false;
        }
        protected override void OnSelectedIndexChanged(EventArgs e) { base.OnSelectedIndexChanged(e); Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(StudioTheme.Back);
            for (int i = 0; i < TabCount; i++)
            {
                Rectangle bounds = GetTabRect(i);
                bool active = i == SelectedIndex;
                bounds.Inflate(-1, -1);
                if (bounds.Width <= 0 || bounds.Height <= 0) continue;
                using (var brush = new SolidBrush(active ? StudioTheme.Active : StudioTheme.Header)) g.FillRectangle(brush, bounds);
                TextRenderer.DrawText(g, TabPages[i].Text, Font, bounds, active ? StudioTheme.Cyan : StudioTheme.Muted,
                    TextFormatFlags.SingleLine | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                if (active)
                {
                    using (var brush = new SolidBrush(StudioTheme.Cyan)) g.FillRectangle(brush, bounds.Left + 1, bounds.Bottom - 2, bounds.Width - 2, 2);
                    if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(bounds, -3, -3));
                }
            }
        }
    }

    internal sealed class StudioButton : Button
    {
        private bool hovered, pressed;
        public StudioButton() { SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hovered = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovered = pressed = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); pressed = e.Button == MouseButtons.Left; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); pressed = false; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width < 5 || Height < 5) return;
            var g = e.Graphics;
            Color background = Enabled ? BackColor : StudioTheme.Header;
            if (Enabled && pressed) background = ControlPaint.Dark(background, .12f);
            else if (Enabled && hovered) background = ControlPaint.Light(background, .14f);
            Color border = Enabled && (BackColor == StudioTheme.Active || Focused && ShowFocusCues) ? StudioTheme.Cyan : StudioTheme.Stroke;
            if (BackColor == StudioTheme.Cyan && Enabled) border = background;
            var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
            int diameter = Math.Min(9, Math.Min(bounds.Width, bounds.Height));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = new GraphicsPath())
            {
                path.AddArc(0, 0, diameter, diameter, 180, 90);
                path.AddArc(bounds.Right - diameter, 0, diameter, diameter, 270, 90);
                path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
                path.AddArc(0, bounds.Bottom - diameter, diameter, diameter, 90, 90);
                path.CloseFigure();
                g.Clear(Parent?.BackColor ?? StudioTheme.Panel);
                using (var brush = new SolidBrush(background)) g.FillPath(brush, path);
                using (var pen = new Pen(border)) g.DrawPath(pen, path);
            }
            TextRenderer.DrawText(g, Text, Font, Rectangle.Inflate(bounds, -2, 0), Enabled ? ForeColor : StudioTheme.Disabled,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(bounds, -3, -3), ForeColor, background);
        }
    }

    internal sealed class StudioCaption : Label
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            if (Enabled) { base.OnPaint(e); return; }
            // The themed Win32 disabled label is black on this surface; keep section
            // names and contextual hints readable during a build or map operation.
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, StudioTheme.Disabled,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak
                | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }
    }

    internal sealed class StudioCombo : ComboBox
    {
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg != 0x000F || Enabled || Width < 2 || Height < 2) return;
            using (var g = CreateGraphics())
            {
                g.Clear(StudioTheme.Input);
                TextRenderer.DrawText(g, Text, Font, new Rectangle(4, 0, Width - 20, Height), StudioTheme.Muted,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                using (var pen = new Pen(StudioTheme.Edge))
                {
                    g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
                    int x = Width - 12, y = Height / 2 - 1;
                    g.DrawLines(pen, new[] { new Point(x - 3, y), new Point(x, y + 3), new Point(x + 3, y) });
                }
            }
        }
    }

    internal sealed class StageCheck : CheckBox
    {
        public StageCheck()
        {
            AutoSize = true; Margin = new Padding(0, 2, 0, 2); Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(BackColor);
            int side = Math.Max(12, Font.Height - 3), y = (Height - side) / 2;
            var box = new Rectangle(1, y, side, side);
            using (var brush = new SolidBrush(Checked && Enabled ? StudioTheme.Cyan : StudioTheme.Input)) g.FillRectangle(brush, box);
            using (var pen = new Pen(Enabled && Checked ? StudioTheme.Cyan : StudioTheme.Edge)) g.DrawRectangle(pen, box);
            if (Checked)
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var pen = new Pen(Enabled ? StudioTheme.Input : StudioTheme.Muted, Math.Max(1.6f, side / 7f)))
                    g.DrawLines(pen, new[] { new PointF(side * .22f, y + side * .53f), new PointF(side * .45f, y + side * .73f), new PointF(side * .84f, y + side * .27f) });
            }
            var bounds = new Rectangle(side + 9, 0, Width - side - 9, Height);
            TextRenderer.DrawText(g, Text, Font, bounds, Enabled ? StudioTheme.Text : Color.FromArgb(127, 143, 160), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, bounds, StudioTheme.Cyan, BackColor);
        }
        private string measuredText;
        private Font measuredFont;
        private int measuredDpi;
        private Size measuredSize;
        public override Size GetPreferredSize(Size proposedSize)
        {
            if (measuredText != Text || measuredFont != Font || measuredDpi != DeviceDpi)
            {
                Size text = TextRenderer.MeasureText(Text, Font);
                measuredText = Text; measuredFont = Font; measuredDpi = DeviceDpi;
                measuredSize = new Size(text.Width + Font.Height + 10, Math.Max(text.Height + 2, Font.Height + 3));
            }
            return measuredSize;
        }
    }

    public partial class Form1
    {
        private readonly List<Action> translations = new List<Action>();
        private readonly Dictionary<string, StageCheck> checks = new Dictionary<string, StageCheck>();
        private readonly Dictionary<Preset, Button> presetButtons = new Dictionary<Preset, Button>();
        private readonly ContextMenuStrip extraMenu = new ContextMenuStrip();
        private readonly Dictionary<string, ToolStripMenuItem> extraItems = new Dictionary<string, ToolStripMenuItem>();
        private readonly ToolTip hints = new ToolTip { AutoPopDelay = 15000 };
        private readonly Timer timer = new Timer { Interval = 180 };
        private readonly Timer saveLanguageTimer = new Timer { Interval = 450 };
        private Panel optionArea;
        private TableLayoutPanel pathCard;
        private Label toolState, presetState, status, elapsed, logHint, gameLabel, outputMode;
        private TextBox targetLabel;
        private Button openMap, start, cancel, language, pickPath, openLog, defaultOutput, browseOutput, copyCmd, refreshTools;
        private TextBox inputPath, command;
        private CompilerConsole console;
        private ComboBox outputBox, resolution, quality;
        private NumericUpDown threads, audioThreads;
        private Icon applicationIcon;
        private Bitmap headerPortrait;
        private Font headingFont, titleFont, latinTitleFont, smallFont, monoFont;

        private static string L(string zh, string en) { return Localization.T(en, zh); }
        private void Bind(Control control, string zh, string en)
        {
            Action translate = () => control.Text = L(zh, en);
            translations.Add(translate); translate();
        }
        private static TableLayoutPanel Grid(params float[] widths)
        {
            var box = new StudioGrid { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = widths.Length,
                Margin = Padding.Empty, Padding = Padding.Empty, Dock = DockStyle.Top, GrowStyle = TableLayoutPanelGrowStyle.AddRows };
            foreach (float width in widths) box.ColumnStyles.Add(width == 0 ? new ColumnStyle(SizeType.AutoSize) : new ColumnStyle(SizeType.Percent, width));
            return box;
        }
        private static int Row(TableLayoutPanel group, Control control, int span = 1, SizeType type = SizeType.AutoSize, float size = 0)
        {
            int index = group.RowCount++;
            group.RowStyles.Add(new RowStyle(type, size)); group.Controls.Add(control, 0, index);
            if (span > 1) group.SetColumnSpan(control, span);
            return index;
        }
        private Label Caption(string zh, string en, bool heading = false)
        {
            var label = new StudioCaption { AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = heading ? StudioTheme.Text : StudioTheme.Muted,
                Font = heading ? headingFont : Font, Margin = new Padding(0, heading ? 0 : 2, 0, heading ? 8 : 2), UseMnemonic = false };
            Bind(label, zh, en); return label;
        }
        private Button ActionButton(string zh, string en, EventHandler click, bool primary = false)
        {
            var button = new StudioButton { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, TextAlign = ContentAlignment.MiddleCenter,
                FlatStyle = FlatStyle.Flat, BackColor = primary ? StudioTheme.Cyan : StudioTheme.Button, ForeColor = primary ? StudioTheme.Input : StudioTheme.Text,
                Anchor = AnchorStyles.Left, Font = Font, Padding = new Padding(8, 2, 8, 2), Margin = new Padding(0, 0, 6, 0), Cursor = Cursors.Hand, UseVisualStyleBackColor = false };
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(128, 233, 234) : Color.FromArgb(58, 75, 90);
            Bind(button, zh, en); button.Click += click; return button;
        }
        private static TextBox Field(bool multi, bool readOnly)
        {
            return new TextBox { Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle, Multiline = multi, ReadOnly = readOnly,
                BackColor = StudioTheme.Input, ForeColor = StudioTheme.Text, Margin = new Padding(0, 2, 0, 2), HideSelection = false,
                WordWrap = multi, ScrollBars = multi ? ScrollBars.Vertical : ScrollBars.None, ShortcutsEnabled = true };
        }
        private static ComboBox Choice(bool edit = false)
        {
            return new StudioCombo { Dock = DockStyle.Fill, FlatStyle = FlatStyle.Flat, DropDownStyle = edit ? ComboBoxStyle.DropDown : ComboBoxStyle.DropDownList,
                BackColor = StudioTheme.Input, ForeColor = StudioTheme.Text, IntegralHeight = true, MaxDropDownItems = 9, Margin = new Padding(0, 2, 0, 2) };
        }
        private NumericUpDown Number()
        {
            return new NumericUpDown { Minimum = 1, Maximum = Math.Max(1, Environment.ProcessorCount), Width = 72, Value = 1,
                Dock = DockStyle.Fill, BackColor = StudioTheme.Input, ForeColor = StudioTheme.Text, BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(0, 2, 0, 2) };
        }
        private static TableLayoutPanel Card()
        {
            var box = (StudioGrid)Grid(100); box.Outline = true; box.BackColor = StudioTheme.Panel; box.Padding = new Padding(12, 10, 12, 10); box.Margin = new Padding(0, 0, 0, 8); return box;
        }
        private TableLayoutPanel CardTitle(string zh, string en)
        {
            var box = Card(); Row(box, Caption(zh, en, true)); return box;
        }
        private TableLayoutPanel AdvancedOptions(TableLayoutPanel card, string id)
        {
            var details = Grid(100);
            details.Padding = new Padding(7, 3, 0, 0);
            details.Visible = false;
            bool expanded = false;
            Button toggle = null;
            Action update = () => {
                int on = 0;
                foreach (Control child in details.Controls) if (child is CheckBox && ((CheckBox)child).Checked) on++;
                toggle.Text = (expanded ? "−  " : "+  ") + L("高级选项", "Advanced options");
                if (on > 0) toggle.Text += "  ·  " + on;
                toggle.AccessibleDescription = expanded ? L("已展开", "Expanded") : L("已折叠", "Collapsed");
            };
            toggle = ActionButton("", "", (_, __) => {
                card.SuspendLayout();
                try { expanded = !expanded; details.Visible = expanded; update(); }
                finally { card.ResumeLayout(true); }
            });
            toggle.Name = id;
            toggle.Font = smallFont; toggle.Padding = new Padding(5, 0, 5, 0); toggle.Margin = new Padding(0, 5, 0, 2);
            toggle.BackColor = StudioTheme.Header; toggle.ForeColor = StudioTheme.Cyan;
            translations.Add(update); update(); Row(card,toggle); Row(card,details);
            details.ControlAdded += (_, e) => {
                var check = e.Control as CheckBox;
                if (check != null) check.CheckedChanged += (sender,args) => update();
            };
            return details;
        }
        private StageCheck Flag(TableLayoutPanel box, string key, string zh, string en, string helpKey = null)
        {
            var check = new StageCheck { Name = key, Dock = DockStyle.Fill, BackColor = StudioTheme.Panel };
            Bind(check, zh, en);
            if (helpKey != null) translations.Add(() => hints.SetToolTip(check, Localization.Help(helpKey)));
            checks.Add(key, check);
            check.CheckedChanged += (_, __) => { if (!syncing) { options.Set(key, check.Checked); SetCustom(); } };
            Row(box, check); return check;
        }
        private void Pair(TableLayoutPanel parent, string zh, string en, Control editor)
        {
            var pair = Grid(52, 48);
            int height = Math.Max(Font.Height + 8, editor.PreferredSize.Height + 4);
            pair.AutoSize = false;
            pair.Dock = DockStyle.Fill;
            Row(pair, Caption(zh, en), 1, SizeType.Absolute, height);
            pair.Controls.Add(editor, 1, 0);
            Row(parent, pair, 1, SizeType.Absolute, height);
        }
        private void InitializeComponent()
        {
            SuspendLayout();
            var resources = new System.ComponentModel.ComponentResourceManager(typeof(Form1));
            applicationIcon = (Icon)resources.GetObject("$this.Icon");
            Icon = applicationIcon;
            using (var largeIcon = new Icon(applicationIcon, 128, 128))
                headerPortrait = largeIcon.ToBitmap();
            AutoScaleDimensions = new SizeF(96,96); AutoScaleMode = AutoScaleMode.Dpi;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            Font = new Font("Microsoft YaHei UI", 9f); headingFont = new Font(Font.FontFamily, 9.5f, FontStyle.Bold);
            titleFont = new Font(Font.FontFamily, 14f, FontStyle.Bold); latinTitleFont = new Font("Segoe UI", 15f, FontStyle.Bold); smallFont = new Font(Font.FontFamily, 8.5f);
            monoFont = new Font("Consolas", 9.25f); BackColor = StudioTheme.Back; ForeColor = StudioTheme.Text;
            StartPosition = FormStartPosition.CenterScreen; MinimumSize = new Size(800, 540); ClientSize = new Size(1170, 748);
            var shell = Grid(100); shell.AutoSize = false; shell.Dock = DockStyle.Fill; Controls.Add(shell);
            var top = Grid(0, 100, 0, 0, 0, 0, 0); top.BackColor = StudioTheme.Header; top.Padding = new Padding(17, 8, 12, 8);
            Row(top, new PictureBox {
                Name = "appLogo", Image = headerPortrait, SizeMode = PictureBoxSizeMode.Zoom, TabStop = false,
                Size = new Size(36, 36), Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 9, 0)
            });
            var brand = Grid(100); brand.Dock = DockStyle.Fill; brand.Margin = new Padding(2,0,4,0);
            var name = Caption("CS2 地图编译器", "CS2 Map Compiler"); translations.Add(() => name.Font = Localization.Chinese ? titleFont : latinTitleFont); name.ForeColor = StudioTheme.Text; name.Margin = Padding.Empty; Row(brand,name);
            var mapName = new Label { Font = smallFont, ForeColor = StudioTheme.Cyan, Dock = DockStyle.Fill, AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false, Margin = Padding.Empty };
            Row(brand,mapName,1,SizeType.Absolute,smallFont.Height + 2); top.Controls.Add(brand, 1, 0);
            openMap = ActionButton("打开地图", "Open map", (_, __) => PickMap()); openMap.Name = "openMap"; top.Controls.Add(openMap, 2, 0);
            start = ActionButton("开始编译   F5", "Compile   F5", async (_, __) => await StartBuild(), true); start.Name = "compile"; start.Font = headingFont; top.Controls.Add(start, 3, 0);
            cancel = ActionButton("停止", "Stop", (_, __) => StopBuild()); cancel.Name = "stop"; top.Controls.Add(cancel, 4, 0);
            runMap = ActionButton("仅运行", "Run", async (_, __) => await RunMap()); runMap.Name = "runMap"; top.Controls.Add(runMap, 5, 0);
            language = ActionButton("English", "中文", (_, __) => SwitchLanguage()); language.Name = "language"; top.Controls.Add(language, 6, 0); Row(shell, top);

            var desk = Grid(45,55); desk.AutoSize = false; desk.Dock = DockStyle.Fill; desk.Padding = new Padding(12, 9, 12, 2);
            Row(shell, desk, 1, SizeType.Percent, 100);
            optionArea = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Margin = new Padding(0, 0, 9, 0) };
            int workRow = Row(desk, optionArea, 1, SizeType.Percent, 100);
            var tabs = new StudioTabs { Dock = DockStyle.Fill, Name = "optionTabs" };
            var buildTab = new TabPage { BackColor = StudioTheme.Back, AutoScroll = true, Padding = new Padding(0, 6, 0, 0) };
            Bind(buildTab, "编译设置", "Compile settings"); buildTab.Controls.Add(BuildOptionsPane()); tabs.TabPages.Add(buildTab);
            var actionsTab = new TabPage { BackColor = StudioTheme.Back, AutoScroll = true, Padding = new Padding(0, 6, 0, 0) };
            Bind(actionsTab, "构建动作 / 控制台", "Build actions / Console"); actionsTab.Controls.Add(BuildActionsPane()); tabs.TabPages.Add(actionsTab);
            optionArea.Controls.Add(tabs);
            var monitorScroll = new Panel { AutoScroll = true, Dock = DockStyle.Fill, Margin = Padding.Empty };
            var monitor = BuildMonitor();
            monitorScroll.AutoScrollMinSize = monitor.MinimumSize;
            monitorScroll.Controls.Add(monitor); desk.Controls.Add(monitorScroll, 1, workRow);
            KeyDown += (_, e) => {
                if (e.Modifiers != Keys.Control || !tabs.Enabled || (e.KeyCode != Keys.D1 && e.KeyCode != Keys.D2)) return;
                tabs.SelectedIndex = e.KeyCode == Keys.D1 ? 0 : 1; tabs.Focus(); e.SuppressKeyPress = true;
            };
            translations.Add(() => hints.SetToolTip(tabs, L("Ctrl+1 编译设置；Ctrl+2 构建动作", "Ctrl+1: compile settings; Ctrl+2: build actions")));
            Action updateMapName = () => {
                string path = inputPath.Text.Trim().Trim('"');
                int slash = Math.Max(path.LastIndexOf('\\'), path.LastIndexOf('/'));
                mapName.Text = path.Length == 0 ? L("未选择地图", "No map selected") : path.Substring(slash + 1);
                hints.SetToolTip(mapName, path);
            };
            inputPath.TextChanged += (_, __) => updateMapName();
            translations.Add(updateMapName);

            var footer = Grid(0, 100, 0); footer.BackColor = StudioTheme.Header; footer.Padding = new Padding(16, 5, 14, 5);
            status = Caption("", ""); status.Name = "buildStatus"; status.AutoSize = false; status.Dock = DockStyle.Fill; status.AutoEllipsis = true; status.TextAlign = ContentAlignment.MiddleLeft;
            elapsed = Caption("", ""); elapsed.Font = monoFont; elapsed.Margin = new Padding(8, 1, 0, 1);
            var badge = Caption("状态", "STATUS"); badge.Font = smallFont; badge.ForeColor = StudioTheme.Muted; badge.Margin = new Padding(0,0,12,0);
            Row(footer, badge, 1, SizeType.Percent, 100); footer.Controls.Add(status, 1, 0); footer.Controls.Add(elapsed, 2, 0); footer.AutoSize = false; footer.Dock = DockStyle.Fill; Row(shell, footer, 1, SizeType.Absolute, 34);
            KeyPreview = true; AllowDrop = true; ResumeLayout(true);
        }

        private TableLayoutPanel BuildOptionsPane()
        {
            var stack = Grid(100);
            var presets = Card(); var title = Grid(100,0); Row(title, Caption("编译预设", "Build presets", true));
            presetState = Caption("", ""); presetState.Font = smallFont; presetState.ForeColor = StudioTheme.Cyan; title.Controls.Add(presetState, 1, 0); Row(presets, title);
            var buttons = Grid(20, 20, 20, 20, 20);
            buttons.AutoSize = false;
            buttons.Dock = DockStyle.Fill;
            buttons.RowCount = 1;
            buttons.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            AddPreset(buttons, Preset.Full, "完整", "Full"); AddPreset(buttons, Preset.Fast, "快速", "Fast");
            AddPreset(buttons, Preset.Final, "最终", "Final"); AddPreset(buttons, Preset.Entities, "仅实体", "Entities"); AddPreset(buttons, Preset.Custom, "自定义", "Custom");
            Row(presets, buttons, 1, SizeType.Absolute, 31); Row(stack, presets);
            var secondary = Grid(25,25,50); secondary.AutoSize = false; secondary.Dock = DockStyle.Fill;
            AddPreset(secondary, Preset.World, "仅世界", "World"); AddPreset(secondary, Preset.Standard, "标准", "Standard");
            importHammer = ActionButton("导入 Hammer 设置", "Import Hammer…", (_, __) => ImportHammer()); importHammer.Name = "importHammer"; importHammer.Dock = DockStyle.Fill;
            translations.Add(() => hints.SetToolTip(importHammer, L("导入 Hammer 已保存的编译设置", "Import the saved Hammer build settings")));
            importHammer.AutoSize = false; importHammer.AutoEllipsis = true; importHammer.Padding = Padding.Empty; secondary.Controls.Add(importHammer,2,0);
            Row(presets, secondary, 1, SizeType.Absolute, 31);
            var columns = Grid(50,50); var left = Grid(100); var right = Grid(100); left.Margin = new Padding(0,0,4,0); right.Margin = new Padding(4,0,0,0);
            Row(columns, left); columns.Controls.Add(right, 1, 0); Row(stack, columns);
            var world = CardTitle("世界几何", "World geometry");
            Flag(world,"buildworld","构建世界","Build world","labelBuildWorld"); Flag(world,"entsOnly","仅更新实体","Update entities only","labelEntsOnly");
            Flag(world,"settlephys","预沉降物理对象","Pre-settle physics","labelSettlePhys");
            Flag(world,"builddynamicsurfaceeffects","构建动态表面效果","Dynamic surface effects","labelDynamicSurfaceEffects");
            var moreWorld = AdvancedOptions(world,"advancedWorld");
            Flag(moreWorld,"debugVisGeo","输出可见性调试几何","Debug VIS geometry","labelDebugVisGeo"); Flag(moreWorld,"onlyBaseTileMesh","仅基础 Tile Mesh","Base tile mesh only","labelOnlyBaseTileMesh");
            Flag(moreWorld,"rebakesurfacegraph","重新烘焙表面图","Rebake surface graph","labelRebakeSurfaceGraph"); Flag(moreWorld,"buildDeformables","构建可变形几何","Build deformables","labelDeformable"); Row(left,world);
            var stages = CardTitle("物理与可见性", "Physics & visibility"); Flag(stages,"buildPhys","构建碰撞","Build physics","labelbuildPhys"); Flag(stages,"buildVis","构建可见性","Build visibility","labelbuildVis"); Row(left, stages);
            var nav = CardTitle("导航网格", "Navigation"); Flag(nav,"buildNav","构建导航","Build navigation","labelbuildNav"); Flag(nav,"navDbg","保存导航调试阶段","Save debug stages","labelnavDbg"); Flag(nav,"gridNav","网格导航","Grid navigation","labelgridNav"); Row(left, nav);
            var light = CardTitle("光照烘焙", "Baked lighting"); Flag(light,"genLightmaps","生成光照贴图","Generate lightmaps","labelgenLightmaps");
            resolution = Choice(); resolution.Items.AddRange(new object[]{512,1024,2048,4096,8192}); Pair(light,"分辨率","Resolution",resolution);
            quality = Choice(); quality.Name = "lightingQuality"; Pair(light,"质量","Quality",quality); Flag(light,"compression","压缩贴图","Compression","labelCompression"); Flag(light,"noiseremoval","降噪","Denoise","labelnoiseremoval");
            var moreLight = AdvancedOptions(light,"advancedLighting");
            Flag(moreLight,"cpu","使用 CPU 烘焙","Bake on CPU","labelCPUcompile");
            Flag(moreLight,"useDeterCharts","确定性图表计算","Deterministic charts","labeluseDeterCharts"); Flag(moreLight,"noLightCalc","禁用光照计算","Disable light calculation","labelnoLightCalc");
            Flag(moreLight,"vrad3LargeSize","VRAD3 大块烘焙","Large VRAD3 blocks","labellargesize"); Row(right, light);
            var audio = CardTitle("Steam Audio", "Steam Audio"); Flag(audio,"saReverb","烘焙混响","Bake reverb","labelsaReverb"); Flag(audio,"baPaths","烘焙传播路径","Bake paths","labelsaPaths");
            Flag(audio,"bakeCustom","烘焙自定义数据","Bake custom data","labelbakeCustom"); Flag(audio,"strictAudio","严格烘焙模式","Strict bake mode");
            audioThreads = Number(); Pair(audio,"音频线程","Audio threads",audioThreads);
            audioSettings = ActionButton("地图音频设置…", "Map audio settings…", async (_, __) => await EditAudio()); audioSettings.Name = "audioSettings"; audioSettings.ForeColor = StudioTheme.Cyan; audioSettings.BackColor = StudioTheme.Active; audioSettings.Margin = new Padding(0,4,0,0); Row(audio,audioSettings); Row(right,audio);
            var extras = Card(); var extraColumns = Grid(50,50); var gc = Grid(100); var ec = Grid(100); Row(extraColumns,gc); extraColumns.Controls.Add(ec,1,0);
            var extraTitle = Grid(100, 0);
            Row(extraTitle, Caption("编译器", "Compiler", true));
            var more = ActionButton("附加参数…", "More switches…", (sender, args) => {
                var button = (Button)sender;
                extraMenu.Show(button, 0, button.Height);
            });
            more.Font = smallFont;
            more.Padding = new Padding(3, 0, 3, 0);
            more.Margin = Padding.Empty;
            extraTitle.Controls.Add(more, 1, 0);
            Row(extras, extraTitle);
            extraMenu.BackColor = StudioTheme.Panel;
            extraMenu.ForeColor = StudioTheme.Text;
            ExtraSwitch("stats", "输出编译统计", "Print compile statistics");
            ExtraSwitch("vconsole", "输出到 VConsole", "Send to VConsole");
            ExtraSwitch("traceDebug", "写入路径追踪调试信息", "Write path trace debug data");
            ExtraSwitch("legacyCollision", "使用旧版碰撞网格", "Legacy collision mesh");
            ExtraSwitch("schemaOverride", "忽略 Schema 不匹配", "Ignore schema mismatches");
            threads = Number(); Pair(gc,"编译线程","Threads",threads);
            Flag(ec,"verbose","详细日志","Verbose log"); Flag(ec,"consoleLog","写入引擎日志","Engine console log"); Row(extras,extraColumns); Row(stack,extras);
            bool singleColumn = false;
            columns.SizeChanged += (_, __) => {
                bool narrow = columns.ClientSize.Width < 427 * columns.DeviceDpi / 96;
                if (narrow == singleColumn || columns.Width < 20) return;
                singleColumn = narrow;
                columns.SuspendLayout();
                try
                {
                    if (narrow) {
                        columns.RowCount = 2;
                        if (columns.RowStyles.Count < 2) columns.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                    }
                    columns.SetCellPosition(right, narrow ? new TableLayoutPanelCellPosition(0,1) : new TableLayoutPanelCellPosition(1,0));
                    columns.ColumnStyles[0].Width = narrow ? 100 : 50; columns.ColumnStyles[1].Width = narrow ? 0 : 50;
                    left.Margin = narrow ? Padding.Empty : new Padding(0,0,4,0); right.Margin = narrow ? Padding.Empty : new Padding(4,0,0,0);
                    if (!narrow) { columns.RowCount = 1; if (columns.RowStyles.Count > 1) columns.RowStyles.RemoveAt(1); }
                }
                finally { columns.ResumeLayout(true); }
            };
            return stack;
        }
        private void ExtraSwitch(string key, string zh, string en)
        {
            var item = new ToolStripMenuItem { CheckOnClick = true };
            extraItems.Add(key, item);
            translations.Add(() => item.Text = L(zh, en));
            item.Click += (_, __) => {
                options.Set(key, item.Checked);
                SetCustom();
            };
            extraMenu.Items.Add(item);
        }
        private void AddPreset(TableLayoutPanel row, Preset value, string zh, string en)
        {
            var button = ActionButton(zh, en, (_, __) => ApplyPreset(value)); button.Name = "preset" + value;
            button.AutoSize = false;
            button.AutoEllipsis = true;
            button.Dock = DockStyle.Fill;
            button.Padding = Padding.Empty;
            button.Margin = new Padding(0, 0, 4, 1);
            presetButtons[value] = button;
            row.Controls.Add(button, row.Controls.Count, 0);
        }

        private TableLayoutPanel BuildMonitor()
        {
            var monitor = Grid(100); monitor.AutoSize = false; monitor.Dock = DockStyle.Fill;
            pathCard = Card(); var head = Grid(100,0); Row(head, Caption("地图与输出", "Map & output", true));
            toolState = Caption("", ""); toolState.Font = smallFont; head.Controls.Add(toolState,1,0); Row(pathCard,head);
            var mapLine = Grid(0,100,0); var mapCaption = Caption("地图文件", "Map file"); mapCaption.Margin = new Padding(0,2,8,2); Row(mapLine,mapCaption);
            inputPath = Field(false,false); inputPath.Name = "mapPath"; mapLine.Controls.Add(inputPath,1,0);
            var mapPick = ActionButton("浏览…", "Browse…", (_, __) => PickMap()); mapPick.Margin = new Padding(6,0,0,0); mapLine.Controls.Add(mapPick,2,0); Row(pathCard,mapLine);
            var modeRow = Grid(100,0,0); var label = Caption("输出根目录", "Output root"); label.Font = headingFont; label.ForeColor = StudioTheme.Text; Row(modeRow,label);
            outputMode = Caption("", ""); outputMode.Font = smallFont; outputMode.Margin = new Padding(4,1,8,1); modeRow.Controls.Add(outputMode,1,0);
            defaultOutput = ActionButton("用游戏目录", "Use game folder", (_, __) => UseDefault()); defaultOutput.Name = "defaultOutput"; defaultOutput.Font = smallFont; defaultOutput.Padding = new Padding(3,0,3,0); defaultOutput.Margin = new Padding(0,1,0,1); modeRow.Controls.Add(defaultOutput,2,0); Row(pathCard,modeRow);
            var outLine = Grid(100,0); outputBox = Choice(true); outputBox.Name = "outputPath"; Row(outLine,outputBox);
            browseOutput = ActionButton("选目录…", "Folder…", (_, __) => PickOutput()); browseOutput.Name = "browseOutput"; browseOutput.Margin = new Padding(6,0,0,0); outLine.Controls.Add(browseOutput,1,0); Row(pathCard,outLine);
            var destination = Grid(0,100); destination.Padding = new Padding(0,3,0,0); destination.AutoSize = false; destination.Dock = DockStyle.Fill; var vpk = Caption("预计 VPK", "Target VPK"); vpk.Margin = new Padding(0,2,8,2); Row(destination,vpk, 1, SizeType.Percent, 100);
            targetLabel = Field(true, true);
            targetLabel.Name = "targetVpk";
            targetLabel.BackColor = StudioTheme.Panel;
            targetLabel.BorderStyle = BorderStyle.None;
            targetLabel.ForeColor = StudioTheme.Cyan;
            targetLabel.ScrollBars = ScrollBars.Vertical;
            targetLabel.DoubleClick += (_, __) => CopyTarget();
            destination.Controls.Add(targetLabel, 1, 0);
            Row(pathCard, destination, 1, SizeType.Absolute, Font.Height * 2 + 10);
            var setup = Grid(0,100,0,0); setup.Padding = new Padding(0,5,0,0); var game = Caption("工具目录", "Tools"); game.Margin = new Padding(0,2,8,2); Row(setup,game);
            gameLabel = new Label { Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, ForeColor = StudioTheme.Muted, Margin = Padding.Empty, UseMnemonic = false };
            setup.Controls.Add(gameLabel,1,0); refreshTools = ActionButton("重检", "Detect", (_, __) => DetectAgain()); pickPath = ActionButton("指定…", "Locate…", (_, __) => PickTools());
            foreach(var b in new[]{refreshTools,pickPath}) { b.Font = smallFont; b.Padding = new Padding(3,0,3,0); b.Margin = new Padding(4,0,0,0); }
            setup.Controls.Add(refreshTools,2,0); setup.Controls.Add(pickPath,3,0); Row(pathCard,setup); Row(monitor,pathCard);
            Row(monitor, BuildCheckPane());
            var cmd = Card(); var cmdhead = Grid(100,0,0); Row(cmdhead,Caption("编译命令", "Command line",true));
            bool showCommand = true;
            Button fold = null;
            Action updateFold = () => {
                fold.Text = showCommand ? L("收起", "Hide") : L("展开", "Show");
                fold.AccessibleDescription = showCommand ? L("收起命令预览", "Hide command preview") : L("展开命令预览", "Show command preview");
            };
            fold = ActionButton("", "", (_, __) => {
                showCommand = !showCommand; cmd.SuspendLayout();
                try {
                    command.Visible = showCommand; cmd.RowStyles[1].Height = showCommand ? 74 * cmd.DeviceDpi / 96 : 0;
                    monitor.MinimumSize = new Size(0, (showCommand ? 490 : 416) * cmd.DeviceDpi / 96);
                    var scroll = monitor.Parent as Panel;
                    if (scroll != null) scroll.AutoScrollMinSize = monitor.MinimumSize;
                    updateFold();
                } finally { cmd.ResumeLayout(true); }
            });
            fold.Name = "toggleCommand"; fold.Padding = new Padding(4,0,4,0); fold.Font = smallFont; cmdhead.Controls.Add(fold,1,0);
            translations.Add(updateFold); updateFold();
            copyCmd = ActionButton("复制 PowerShell", "Copy PowerShell", (_, __) => { if (preview != null) Copy(preview.ClipboardCommand()); }); copyCmd.Padding = new Padding(4,0,4,0); copyCmd.Font = smallFont; copyCmd.Margin = Padding.Empty; cmdhead.Controls.Add(copyCmd,2,0); Row(cmd,cmdhead);
            command = Field(true,true); command.Name = "commandLine"; command.Font = monoFont; command.BorderStyle = BorderStyle.None; command.Margin = new Padding(0,5,0,0); Row(cmd,command,1,SizeType.Absolute,74); Row(monitor,cmd);
            monitor.MinimumSize = new Size(0,490);
            var logs = Card(); logs.AutoSize = false; logs.Dock = DockStyle.Fill;
            var loghead = Grid(100,0,0,0); Row(loghead,Caption("编译日志", "Compile log",true));
            var copyLog = ActionButton("复制", "Copy", (_, __) => Copy(console.SelectionLength > 0 ? console.SelectedText : console.Text));
            var clear = ActionButton("清屏", "Clear view", (_, __) => { console.Clear(); ShowLogHint(); });
            openLog = ActionButton("打开日志", "Open log", (_, __) => OpenLog());
            int column = 1; foreach(var b in new[]{copyLog,clear,openLog}) { b.Padding = new Padding(4,0,4,0); b.Font = smallFont; b.Margin = new Padding(4,0,0,0); loghead.Controls.Add(b,column++,0); }
            Row(logs,loghead); var canvas = new Panel { Dock = DockStyle.Fill, BackColor = StudioTheme.Input, Margin = new Padding(0,6,0,0), Padding = new Padding(6,5,6,5) };
            console = new CompilerConsole { Name = "compileLog", Font = monoFont }; canvas.Controls.Add(console);
            logHint = Caption("编译开始后，这里会显示工具输出。", "Compiler output will appear here when a build starts."); logHint.BackColor = StudioTheme.Input; logHint.Anchor = AnchorStyles.Top | AnchorStyles.Left; logHint.Location = new Point(9,8); canvas.Controls.Add(logHint); logHint.BringToFront();
            Row(logs,canvas,1,SizeType.Percent,100); Row(monitor,logs,1,SizeType.Percent,100); return monitor;
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) { timer.Dispose(); saveLanguageTimer.Dispose(); hints.Dispose(); extraMenu.Dispose(); }
            base.Dispose(disposing);
            if (disposing) { headerPortrait?.Dispose(); applicationIcon?.Dispose(); }
            if (disposing) { if (headingFont != null) headingFont.Dispose(); if (titleFont != null) titleFont.Dispose(); if (latinTitleFont != null) latinTitleFont.Dispose(); if (smallFont != null) smallFont.Dispose(); if (monoFont != null) monoFont.Dispose(); }
        }
    }
}
