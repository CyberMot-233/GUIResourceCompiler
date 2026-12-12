using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using CS2MapCompiler;

internal static class StudioDialogRegressions
{
    internal static void Run(Action<bool, string> check)
    {
        bool originalLanguage = Localization.Chinese;
        try
        {
            using (var owner = new Form { StartPosition = FormStartPosition.Manual, Location = new Point(-10000, -10000) })
            {
                StudioDialog.Brand(owner, null);
                owner.StartPosition = FormStartPosition.Manual;
                owner.Show();
                using (Icon product = Icon.ExtractAssociatedIcon(typeof(Form1).Assembly.Location))
                using (var expected = product.ToBitmap())
                using (var actual = owner.Icon.ToBitmap())
                {
                    check(actual.Size == expected.Size && Enumerable.Range(0, actual.Height).All(y =>
                        Enumerable.Range(0, actual.Width).All(x => actual.GetPixel(x,y).ToArgb() == expected.GetPixel(x,y).ToArgb())),
                        "Unowned dialog uses the product executable's icon, not the WinForms default");
                }
                foreach (bool chinese in new[] { false, true })
                {
                    Localization.Chinese = chinese;
                    CheckPreflight(owner, check, chinese);
                    CheckPrompt(owner, check, chinese, true);
                    CheckPrompt(owner, check, chinese, false);
                }
            }
        }
        finally { Localization.Chinese = originalLanguage; }
    }

    private static void CheckPreflight(Form owner, Action<bool,string> check, bool zh)
    {
        string map = @"D:\test\maps\preview.vmap";
        var result = new PreflightResult { MapCount = 1 };
        result.Issues.Add(new PreflightIssue(PreflightSeverity.Information, "coverage", null, "范围说明", "Coverage"));
        int successHeight;
        using (var dialog = new PreflightDialog(owner, result, map))
        {
            dialog.Show(owner); Application.DoEvents();
            var detail = (RichTextBox)dialog.Controls.Find("preflightDetails", true).Single();
            check(dialog.ShowIcon && !dialog.ShowInTaskbar && dialog.Icon.Handle == owner.Icon.Handle, "Preflight window shares the application icon");
            check(dialog.Text == (zh ? "地图预检结果" : "Map preflight results") && detail.Text.Contains("Hammer"), "Localized result identifies scope of preflight");
            check(dialog.Controls.Find("preflightIssues", true).Length == 0, "Passing preflight shows a summary, not an empty issue table");
            var close = (Button)dialog.AcceptButton;
            check(close == dialog.ActiveControl && dialog.CancelButton == close && close.DialogResult == DialogResult.OK &&
                detail.SelectionLength == 0, "Result focuses Close instead of selecting the whole report");
            successHeight = dialog.ClientSize.Height;
        }
        string longPath = @"D:\maps\" + new string('a', 220) + @"\other files\fixture.vmap";
        result.Issues.Add(new PreflightIssue(PreflightSeverity.Information, "output.create", null, "将创建目录", "Directory will be created"));
        result.Issues.Add(new PreflightIssue(PreflightSeverity.Warning, "list.duplicate", map, "重复地图", "Duplicate map"));
        result.Issues.Add(new PreflightIssue(PreflightSeverity.Error, "map.header", longPath, "文件头错误", "Bad header"));
        using (var dialog = new PreflightDialog(owner, result, map))
        {
            dialog.Show(owner); Application.DoEvents();
            check(successHeight < dialog.ClientSize.Height, "Success dialog is smaller than the detailed issue dialog");
            dialog.Width = dialog.MinimumSize.Width;
            Application.DoEvents();
            var list = (ListView)dialog.Controls.Find("preflightIssues", true).Single();
            var detail = (RichTextBox)dialog.Controls.Find("preflightDetails", true).Single();
            check(list.VirtualMode && list.VirtualListSize == 3 && list.Items[0].Text == (zh ? "错误" : "Error") &&
                list.Items[1].Text == (zh ? "提示" : "Warning") && list.Items[2].Text == (zh ? "信息" : "Info"),
                "Issues omit coverage, use virtual rows, and sort by severity");
            check(detail.WordWrap && detail.Text.EndsWith(longPath) && detail.SelectionLength == 0 &&
                detail.GetLineFromCharIndex(detail.TextLength - 1) > detail.GetLineFromCharIndex(detail.Text.IndexOf(longPath, StringComparison.Ordinal)),
                "Long path actually wraps in the narrow window and remains complete without selecting text");
            list.SelectedIndices.Clear(); list.SelectedIndices.Add(1); Application.DoEvents();
            check(detail.Text.StartsWith(zh ? "重复地图" : "Duplicate map") && detail.Text.EndsWith(map) && detail.SelectionLength == 0,
                "Selecting an issue updates its full localized description and source path");
        }
    }

    private static void CheckPrompt(Form owner, Action<bool,string> check, bool zh, bool confirmation)
    {
        Exception inspectionError = null;
        // ShowCore enters its modal message loop before this queued callback executes.
        // Always dismiss the form, even if an assertion fails inside that loop.
        owner.BeginInvoke(new Action(() => {
            var dialog = Application.OpenForms.Cast<Form>().Last(f => f.Modal);
            try
            {
                check(dialog.Icon.Handle == owner.Icon.Handle && dialog.ShowIcon && !dialog.ShowInTaskbar, "Prompt title bar uses product icon");
                check(dialog.Text == (confirmation ? (zh ? "确认操作" : "Confirm") : (zh ? "错误" : "Error")), "Prompt title follows selected language");
                var button = (Button)dialog.AcceptButton;
                check(button == dialog.ActiveControl && button == dialog.CancelButton &&
                    button.DialogResult == (confirmation ? DialogResult.No : DialogResult.OK),
                    confirmation ? "Confirmation defaults to Cancel" : "Error prompt defaults to OK");
                button.PerformClick();
            }
            catch (Exception ex) { inspectionError = ex; }
            finally { if (dialog.DialogResult == DialogResult.None) dialog.DialogResult = DialogResult.Cancel; }
        }));
        var result = ApplicationPrompt.Show(owner, "Map settings", confirmation);
        if (inspectionError != null) throw inspectionError;
        check(result == (confirmation ? DialogResult.No : DialogResult.OK), "Default prompt action returns the correct result");
    }
}
