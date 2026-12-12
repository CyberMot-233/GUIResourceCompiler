using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace CS2MapCompiler
{
    internal sealed class PreflightDialog : Form
    {
        private readonly Font titleFont;
        private static string T(string en, string zh) { return Localization.T(en, zh); }

        internal PreflightDialog(Form owner, PreflightResult result, string map)
        {
            StudioDialog.Brand(this, owner);
            Text = T("Map preflight results", "地图预检结果");
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = owner.Font;
            titleFont = new Font(Font.FontFamily, 15, FontStyle.Bold);
            BackColor = StudioTheme.Back;
            ForeColor = StudioTheme.Text;
            MinimizeBox = false;
            bool zh = Localization.Chinese;
            var items = result.Issues.Where(i => i.Code != "coverage").OrderByDescending(i => i.Severity).ToArray();
            int errors = items.Count(i => i.Severity == PreflightSeverity.Error);
            int warnings = items.Count(i => i.Severity == PreflightSeverity.Warning);
            string file = string.IsNullOrEmpty(map) ? "" : Path.GetFileName(map);
            MinimumSize = new Size(480, items.Length == 0 ? 290 : 400);
            ClientSize = new Size(660, items.Length == 0 ? 280 : 458);

            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(20, 16, 20, 16) };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Controls.Add(grid);
            string caption = errors > 0 ? T("Input needs attention", "输入预检发现错误") :
                warnings > 0 || result.MapCount == 0 ? T("Preflight completed", "输入预检已完成") : T("Input preflight passed", "输入预检通过");
            var heading = new Label { Text = caption, Font = titleFont, AutoSize = true,
                ForeColor = errors + warnings > 0 ? StudioTheme.Amber : StudioTheme.Good, Margin = Padding.Empty };
            Add(grid, heading);
            string separator = "   ·   ";
            string counts = zh ? result.MapCount + " 张地图" + separator + errors + " 个错误" + separator + warnings + " 条提示" :
                "Maps checked  " + result.MapCount + separator + "Errors  " + errors + separator + "Warnings  " + warnings;
            Add(grid, new Label { Text = (file.Length == 0 ? "" : file + separator) + counts,
                AutoEllipsis = true, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = StudioTheme.Muted,
                Margin = new Padding(0, 3, 0, 8) }, SizeType.Absolute, 38);

            var details = new RichTextBox { Name = "preflightDetails", BorderStyle = BorderStyle.None, Dock = DockStyle.Fill,
                ReadOnly = true, DetectUrls = false, WordWrap = true, ScrollBars = RichTextBoxScrollBars.Vertical,
                BackColor = StudioTheme.Panel, ForeColor = StudioTheme.Text, Font = Font, Margin = Padding.Empty };
            var detailCard = new Panel { Dock = DockStyle.Fill, BackColor = StudioTheme.Panel, Padding = new Padding(12) };
            detailCard.Controls.Add(details);
            if (items.Length > 0)
            {
                var list = new ListView { Name = "preflightIssues", Dock = DockStyle.Fill, View = View.Details, HeaderStyle = ColumnHeaderStyle.None,
                    VirtualMode = true, FullRowSelect = true, HideSelection = false, MultiSelect = false, BorderStyle = BorderStyle.None,
                    ForeColor = StudioTheme.Text, BackColor = StudioTheme.Input, Margin = new Padding(0, 0, 0, 8) };
                list.Columns.Add(T("Level", "级别"), 72);
                list.Columns.Add(T("Issue", "问题"));
                list.RetrieveVirtualItem += (_, e) => {
                    var issue = items[e.ItemIndex];
                    string level = issue.Severity == PreflightSeverity.Error ? T("Error", "错误") :
                        issue.Severity == PreflightSeverity.Warning ? T("Warning", "提示") : T("Info", "信息");
                    e.Item = new ListViewItem(new[] { level, issue.Message(zh) });
                };
                list.VirtualListSize = items.Length;
                list.Resize += (_, __) => list.Columns[1].Width = Math.Max(32, list.ClientSize.Width - list.Columns[0].Width - SystemInformation.VerticalScrollBarWidth - 4);
                Action<int> select = index => {
                    var issue = items[index];
                    details.Text = issue.Message(zh) + (string.IsNullOrEmpty(issue.FilePath) ? "" : "\n\n" + issue.FilePath);
                    details.Select(0, 0);
                };
                list.SelectedIndexChanged += (_, __) => { if (list.SelectedIndices.Count > 0) select(list.SelectedIndices[0]); };
                Add(grid, list, SizeType.Percent, 52);
                select(0);
                Shown += (_, __) => list.SelectedIndices.Add(0);
            }
            else
            {
                details.Text = T("Checked the compiler installation, input path, VMAP header and output location.\n\nFor geometry and entity checks, use Check Now in Hammer. Output write access is verified when the build starts.",
                    "已检查工具安装、地图路径、VMAP 文件头和输出位置。\n\n几何和实体检查可在 Hammer 中点击 Check Now。编译开始时会确认输出目录可写。");
            }
            Add(grid, detailCard, SizeType.Percent, items.Length == 0 ? 100 : 48);
            var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false, Padding = new Padding(0, 12, 0, 0), Margin = Padding.Empty };
            var close = StudioDialog.Button(T("Close", "关闭"), DialogResult.OK, true);
            var copy = StudioDialog.Button(T("Copy report", "复制报告"), DialogResult.None);
            copy.Click += (_, __) => {
                try { Clipboard.SetText(caption + Environment.NewLine + file + Environment.NewLine + counts + Environment.NewLine + Environment.NewLine + result.Text(zh)); }
                catch (ExternalException ex) { ApplicationPrompt.Show(this, ex.Message, false); }
            };
            actions.Controls.Add(close);
            actions.Controls.Add(copy);
            Add(grid, actions);
            AcceptButton = CancelButton = close;
            ActiveControl = close;
        }

        private static void Add(TableLayoutPanel grid, Control control, SizeType type = SizeType.AutoSize, float height = 0)
        {
            int row = grid.RowCount++;
            grid.RowStyles.Add(new RowStyle(type, height));
            grid.Controls.Add(control, 0, row);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing) titleFont.Dispose();
        }
    }
}
