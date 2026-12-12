using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace CS2MapCompiler
{
    internal sealed class SteamAudioDialog : Form
    {
        private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        private readonly string mapPath;
        private readonly ToolInstall install;
        private readonly StudioTabs tabs;
        private readonly Label status, fieldName;
        private readonly TextBox description;
        private readonly Panel loading;
        private readonly Label loadingText;
        private readonly ProgressBar progress;
        private readonly Button save, cancel;
        private readonly ToolTip tips = new ToolTip();
        private readonly Font titleFont, bold;
        private readonly Dictionary<string, string> changes = new Dictionary<string, string>();
        private List<SteamAudioField> fields;
        private SteamAudioMap map;
        private bool saving, closing, saved;

        private static string L(string en, string zh) { return Localization.T(en, zh); }
        private sealed class Choice { public string Value, Label; public override string ToString() { return Label; } }
        private sealed class Data { public List<SteamAudioField> Fields; public SteamAudioMap Document; }

        // Show the shell before doing ANY map/schema I/O. ShowDialog provides a normal
        // WinForms message loop while OnShown's background work is pending.
        public static Task<bool> ShowAsync(Form owner, string path, ToolInstall tools)
        {
            using (var dialog = new SteamAudioDialog(owner, path, tools))
                return Task.FromResult(dialog.ShowDialog(owner) == DialogResult.OK);
        }

        internal SteamAudioDialog(Form owner, string path, ToolInstall tools)
        {
            mapPath = path; install = tools;
            StudioDialog.Brand(this, owner);
            Font = owner.Font; titleFont = new Font(Font.FontFamily, Font.Size + 5, FontStyle.Bold); bold = new Font(Font, FontStyle.Bold);
            Text = L("Steam Audio · Map settings", "Steam Audio · 地图设置");
            AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
            MinimumSize = new Size(580, 450); ClientSize = new Size(800, 636);
            MinimizeBox = false;
            BackColor = StudioTheme.Back; ForeColor = StudioTheme.Text;

            var shell = new StudioGrid { Dock = DockStyle.Fill, Padding = new Padding(16, 12, 16, 12), ColumnCount = 1, RowCount = 4 };
            shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            shell.RowStyles.Add(new RowStyle(SizeType.AutoSize)); shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 102)); shell.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(shell);
            var header = new StudioGrid { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 1, Margin = new Padding(0, 0, 0, 8) };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.Controls.Add(LabelFor(L("Steam Audio settings", "Steam Audio 设置"), titleFont, StudioTheme.Text), 0, 0);
            var file = LabelFor(Path.GetFileName(path), Font, StudioTheme.Cyan);
            file.AutoSize = false; file.AutoEllipsis = true; file.Height = Font.Height + 8; file.Dock = DockStyle.Top;
            tips.SetToolTip(file, path); header.Controls.Add(file, 0, 1); shell.Controls.Add(header, 0, 0);

            var body = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = StudioTheme.Panel };
            shell.Controls.Add(body, 0, 1);
            tabs = new StudioTabs { Name = "audioTabs", Dock = DockStyle.Fill, Visible = false, TabIndex = 0 };
            tabs.SelectedIndexChanged += (_, __) => PopulateSelectedPage();
            body.Controls.Add(tabs);
            loading = new Panel { Dock = DockStyle.Fill, BackColor = StudioTheme.Panel, Padding = new Padding(18) };
            progress = new ProgressBar { Name = "audioProgress", Style = ProgressBarStyle.Marquee, MarqueeAnimationSpeed = 30, Dock = DockStyle.Top, Height = 5 };
            loadingText = LabelFor(L("Reading the map's saved audio settings…\r\nYou can close this window at any time.", "正在读取地图的音频设置…\r\n可随时关闭此窗口。"), Font, StudioTheme.Muted);
            loadingText.Name = "audioLoadingText"; loadingText.Dock = DockStyle.Fill; loadingText.AutoSize = false;
            loadingText.TextAlign = ContentAlignment.MiddleCenter;
            loading.Controls.Add(loadingText); loading.Controls.Add(progress); body.Controls.Add(loading);

            var help = new StudioGrid { Dock = DockStyle.Fill, BackColor = StudioTheme.Header, Margin = new Padding(0, 8, 0, 0), Padding = new Padding(10, 5, 10, 5), RowCount = 2, ColumnCount = 1 };
            help.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); help.RowStyles.Add(new RowStyle(SizeType.AutoSize)); help.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            fieldName = LabelFor(L("Field guide", "字段说明"), bold, StudioTheme.Cyan);
            description = new TextBox { Dock = DockStyle.Fill, ReadOnly = true, Multiline = true, WordWrap = true,
                ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None, BackColor = StudioTheme.Header, ForeColor = StudioTheme.Text,
                AccessibleName = L("Field description", "字段说明"), Text = L("Blank values inherit game settings. Choose Auto to bake; this compiler treats the old Manual mode as Cleanup.", "留空表示继承游戏设置。实际烘焙请选择「自动」；当前编译器将旧的「手动」按「清理」处理。") };
            help.Controls.Add(fieldName, 0, 0); help.Controls.Add(description, 0, 1); shell.Controls.Add(help, 0, 2);
            var footer = new StudioGrid { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 3, Margin = new Padding(0, 9, 0, 0) };
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            status = LabelFor(L("Opening…", "打开中…"), Font, StudioTheme.Muted); status.Name = "audioStatus"; status.AutoSize = false; status.AutoEllipsis = true;
            save = MakeButton("saveAudio", L("Save map", "保存地图"), true); save.Enabled = false;
            cancel = MakeButton("closeAudio", L("Cancel", "取消"), false); cancel.DialogResult = DialogResult.Cancel;
            save.Click += async (_, __) => await SaveChanges(); AcceptButton = save; CancelButton = cancel;
            footer.Controls.Add(status, 0, 0); footer.Controls.Add(save, 1, 0); footer.Controls.Add(cancel, 2, 0); shell.Controls.Add(footer, 0, 3);
        }

        protected override async void OnShown(EventArgs e)
        {
            base.OnShown(e);
            var token = lifetime.Token; Data data = null;
            try
            {
                data = await Task.Run(() => {
                    token.ThrowIfCancellationRequested();
                    if (install == null || !install.Cs2) throw new InvalidOperationException(L("Select the CS2 Workshop Tools installation first.", "请先选择 CS2 创意工坊工具安装。"));
                    var schema = SteamAudioField.ReadSchema(Path.Combine(install.ModPath, "csgo.fgd"));
                    token.ThrowIfCancellationRequested();
                    return new Data { Fields = schema, Document = SteamAudioMap.Read(mapPath, install, token) };
                }, token);
                if (closing || token.IsCancellationRequested || IsDisposed) return;
                map = data.Document; data.Document = null; fields = data.Fields;
                foreach (string group in new[] { "reverb", "pathing", "customdata" })
                {
                    string caption = group == "reverb" ? L("Reverb", "混响") : group == "pathing" ? L("Pathing", "传播路径") : L("Custom data", "自定义数据");
                    tabs.TabPages.Add(new TabPage(caption) { Name = group, BackColor = StudioTheme.Panel, ForeColor = StudioTheme.Text,
                        AutoScroll = true, Padding = new Padding(10, 5, 10, 8) });
                }
                // Hidden WinForms tab controls can report SelectedIndex = -1 until their
                // handle is created. Realize it before filling the first visible group.
                progress.MarqueeAnimationSpeed = 0; loading.Hide(); tabs.Show();
                tabs.SelectedIndex = 0; PopulateSelectedPage();
                UpdateStatus();
            }
            catch (OperationCanceledException) when (closing || token.IsCancellationRequested) { }
            catch (Exception ex)
            {
                if (!closing && !IsDisposed)
                {
                    progress.MarqueeAnimationSpeed = 0; progress.Hide();
                    loadingText.Text = L("Couldn't open audio settings.\r\n\r\n", "无法打开音频设置。\r\n\r\n") + ex.Message;
                    status.Text = L("Map not changed", "地图未修改"); cancel.Text = L("Close", "关闭");
                }
            }
            finally { if (data != null && data.Document != null) data.Document.Dispose(); }
        }

        private void PopulateSelectedPage()
        {
            var page = tabs.SelectedTab;
            if (map == null || page == null || page.Controls.Count != 0) return;
            var grid = new StudioGrid { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3, GrowStyle = TableLayoutPanelGrowStyle.AddRows, Margin = Padding.Empty };
            grid.SuspendLayout(); page.SuspendLayout();
            try
            {
                grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 43)); grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 39)); grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 18));
                grid.Controls.Add(LabelFor(L("Setting", "设置"), bold, StudioTheme.Muted), 0, 0);
                grid.Controls.Add(LabelFor(L("Map value", "地图值"), bold, StudioTheme.Muted), 1, 0);
                grid.Controls.Add(LabelFor(L("FGD default", "FGD 默认值"), bold, StudioTheme.Muted), 2, 0);
                int row = 1;
                foreach (var field in fields.Where(x => x.Group == page.Name))
                {
                    string initial; map.Values.TryGetValue(field.Key, out initial);
                    var label = LabelFor(field.DisplayLabel, Font, StudioTheme.Text);
                    label.MouseEnter += (_, __) => Describe(field);
                    Control editor;
                    if (field.Choices.Count > 0)
                    {
                        var combo = new StudioCombo { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat };
                        combo.Items.Add(new Choice { Value = null, Label = L("(inherited)", "（继承）") });
                        foreach (var option in field.Choices) combo.Items.Add(new Choice { Value = option.Key, Label = option.Key + " · " + ChoiceLabel(field, option.Key, option.Value) });
                        int index = combo.Items.Cast<Choice>().ToList().FindIndex(x => x.Value == initial);
                        if (index < 0) index = combo.Items.Add(new Choice { Value = initial, Label = initial });
                        combo.SelectedIndex = index;
                        combo.SelectedIndexChanged += (_, __) => SetValue(field.Key, ((Choice)combo.SelectedItem).Value);
                        editor = combo;
                    }
                    else
                    {
                        var input = new TextBox { Text = initial ?? "", BorderStyle = BorderStyle.FixedSingle };
                        input.TextChanged += (_, __) => SetValue(field.Key, string.IsNullOrWhiteSpace(input.Text) ? null : input.Text.Trim()); editor = input;
                    }
                    editor.Name = field.Key; editor.AccessibleName = field.DisplayLabel; editor.Dock = DockStyle.Fill; editor.BackColor = StudioTheme.Input; editor.ForeColor = StudioTheme.Text;
                    editor.Margin = new Padding(5, 4, 12, 4); editor.TabIndex = row;
                    editor.Enter += (_, __) => Describe(field);
                    grid.Controls.Add(label, 0, row); grid.Controls.Add(editor, 1, row); grid.Controls.Add(LabelFor(field.Default, Font, StudioTheme.Muted), 2, row);
                    row++;
                }
                page.Controls.Add(grid);
                var first = fields.FirstOrDefault(x => x.Group == page.Name); if (first != null) Describe(first);
            }
            finally { grid.ResumeLayout(true); page.ResumeLayout(true); }
        }

        private void SetValue(string key, string value)
        {
            string before; map.Values.TryGetValue(key, out before);
            if (before == value) changes.Remove(key); else changes[key] = value;
            UpdateStatus();
        }
        private void UpdateStatus()
        {
            if (saving || saved) return;
            status.Text = changes.Count == 0 ? string.Format(L("{0} settings · No changes", "{0} 项设置 · 未修改"), fields.Count)
                : string.Format(L("{0} changed · Saving creates a backup", "已改 {0} 项 · 保存时备份原地图"), changes.Count);
            save.Enabled = changes.Count > 0;
        }
        private void Describe(SteamAudioField field)
        {
            fieldName.Text = field.DisplayLabel;
            tips.SetToolTip(fieldName, field.Key);
            description.Text = field.Description;
            if (field.Key.EndsWith("rebake_option", StringComparison.Ordinal))
                description.Text = L("For a real bake, select Auto. This compiler treats the deprecated Manual option as Cleanup.\r\n",
                    "实际烘焙请选择「自动」。当前编译器将已弃用的「手动」按「清理」处理。\r\n") + description.Text;
        }
        private static string ChoiceLabel(SteamAudioField field, string value, string fallback)
        {
            if (!Localization.Chinese) return fallback;
            if (field.Kind == "boolean") return value == "0" ? "关闭" : "开启";
            if (field.Key.EndsWith("rebake_option", StringComparison.Ordinal)) return value == "0" ? "清理（禁用烘焙）" : value == "1" ? "手动" : value == "2" ? "自动" : fallback;
            if (field.Key.EndsWith("generation_type", StringComparison.Ordinal)) return value == "0" ? "自动：全图" : value == "1" ? "自动：探针生成体积" : value == "2" ? "手动" : fallback;
            return fallback;
        }
        private static Label LabelFor(string text, Font font, Color color)
        {
            return new Label { Text = text, Font = font, AutoSize = true, Dock = DockStyle.Fill, ForeColor = color,
                TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(3, 4, 3, 4), UseMnemonic = false };
        }
        private static Button MakeButton(string name, string text, bool primary)
        {
            return new StudioButton { Name = name, Text = text, BackColor = primary ? StudioTheme.Cyan : StudioTheme.Button, ForeColor = primary ? StudioTheme.Back : StudioTheme.Text,
                Size = new Size(100, 32), FlatStyle = FlatStyle.Flat, Margin = new Padding(6, 0, 0, 0) };
        }

        private async Task SaveChanges()
        {
            if (saving || saved || map == null || changes.Count == 0) return;
            saving = true; save.Enabled = false; cancel.Enabled = false; tabs.Enabled = false;
            status.Text = L("Validating and saving a backup…", "正在校验并备份原地图…");
            var pending = new Dictionary<string, string>(changes);
            try
            {
                bool changed = await Task.Run(() => map.Save(pending, fields));
                if (changed)
                {
                    saved = true;
                    fieldName.Text = L("Saved · Original map backup", "已保存 · 原地图备份");
                    description.Text = map.BackupPath + Environment.NewLine + L("Reload the map in Hammer to see your changes.", "请在 Hammer 中重新载入地图。");
                    status.Text = L("Settings saved", "设置已保存"); cancel.Text = L("Done", "完成"); cancel.DialogResult = DialogResult.OK; AcceptButton = cancel;
                }
                else { changes.Clear(); }
            }
            catch (Exception ex) { ApplicationPrompt.Show(this, ex.Message, false); }
            finally
            {
                saving = false; cancel.Enabled = true; tabs.Enabled = !saved; UpdateStatus();
                if (saved) cancel.Focus();
            }
        }
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (saving) { e.Cancel = true; return; }
            if (saved) DialogResult = DialogResult.OK;
            base.OnFormClosing(e);
            if (!e.Cancel) { closing = true; lifetime.Cancel(); }
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing && !IsDisposed)
            {
                closing = true; lifetime.Cancel(); lifetime.Dispose();
                if (map != null) { map.Dispose(); map = null; }
                tips.Dispose(); titleFont.Dispose(); bold.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
