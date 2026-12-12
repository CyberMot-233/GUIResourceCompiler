using System;
using System.Drawing;
using System.Windows.Forms;

namespace CS2MapCompiler
{
    internal static class ApplicationPrompt
    {
        internal static void Info(Form owner, string message) { ShowCore(owner, message, false, true); }

        public static DialogResult Show(Form owner, string message, bool confirmation)
        {
            return ShowCore(owner, message, confirmation, false);
        }

        private static DialogResult ShowCore(Form owner, string message, bool confirm, bool info)
        {
            using (var dialog = new Form())
            {
                StudioDialog.Brand(dialog, owner);
                dialog.AutoScaleDimensions = new SizeF(96, 96);
                dialog.AutoScaleMode = AutoScaleMode.Dpi;
                dialog.Font = owner.Font;
                dialog.Text = confirm ? Localization.T("Confirm", "确认操作") : info ? Localization.T("Information", "提示") : Localization.T("Error", "错误");
                dialog.MinimizeBox = false; dialog.MaximizeBox = false;
                dialog.FormBorderStyle = FormBorderStyle.FixedDialog;
                dialog.BackColor = StudioTheme.Panel;
                int measured = TextRenderer.MeasureText(message, dialog.Font, new Size(444, int.MaxValue),
                    TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix).Height;
                dialog.ClientSize = new Size(500, Math.Max(150, Math.Min(360, measured + 100)));
                var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new Padding(20, 18, 20, 14) };
                layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                dialog.Controls.Add(layout);
                var body = new RichTextBox { Text = message, Dock = DockStyle.Fill, ReadOnly = true, DetectUrls = false, WordWrap = true,
                    ScrollBars = RichTextBoxScrollBars.Vertical, BorderStyle = BorderStyle.None, Margin = Padding.Empty, Font = dialog.Font,
                    BackColor = StudioTheme.Panel, ForeColor = StudioTheme.Text };
                layout.Controls.Add(body, 0, 0);
                var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft,
                    WrapContents = false, Padding = new Padding(0, 10, 0, 0) };
                layout.Controls.Add(buttons, 0, 1);
                var accept = StudioDialog.Button(confirm ? Localization.T("Continue", "继续") : Localization.T("OK", "确定"),
                    confirm ? DialogResult.Yes : DialogResult.OK, !confirm);
                if (confirm)
                {
                    var no = StudioDialog.Button(Localization.T("Cancel", "取消"), DialogResult.No, true);
                    buttons.Controls.Add(no); buttons.Controls.Add(accept);
                    dialog.AcceptButton = dialog.CancelButton = no;
                    dialog.ActiveControl = no;
                }
                else
                {
                    buttons.Controls.Add(accept); dialog.AcceptButton = dialog.CancelButton = accept; dialog.ActiveControl = accept;
                }
                return dialog.ShowDialog(owner);
            }
        }
    }
}
