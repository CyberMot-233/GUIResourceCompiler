using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using CS2MapCompiler;

internal static class LogRegressions
{
    private sealed class FragmentedReader : StringReader
    {
        public FragmentedReader(string text) : base(text) { }
        public override Task<int> ReadAsync(char[] buffer, int index, int count)
        {
            // Force each HTML tag, escaped character and CRLF across read boundaries.
            return base.ReadAsync(buffer, index, Math.Min(1, count));
        }
    }

    private static LogLine[] Read(string text, bool html = true)
    {
        var result = new List<LogLine>();
        using (var reader = new FragmentedReader(text))
            new CompilerLogReader(html, result.Add).ReadAsync(reader).GetAwaiter().GetResult();
        return result.ToArray();
    }

    internal static void Run(Action<bool, string> check)
    {
        var lines = Read("Creating render device<br/><font color=\"#FF0000\">Failed loading resource &#34;scripts&#47;detail&#95;prop&#95;types&#46;vdata&#95;c&#34; &#40;ERROR&#95;FILEOPEN&#58; File not found&#41;</font><br/>" +
            "<font color=\"#FFFF00\">Texture g_tColor doesn&#39;t exist in materials/dev/dev_water2.vmat!</font><br/>" +
            "<font color=\"#00FF00\"> OK: 13 compiled, </font>0 failed, 0 skipped<br/>");
        check(lines.Length == 4 && lines[0].Spans[0].Rgb == LogLine.White, "Hammer logical lines arrive without physical newlines");
        check(lines[1].Text == "Failed loading resource \"scripts/detail_prop_types.vdata_c\" (ERROR_FILEOPEN: File not found)" && lines[1].Spans[0].Rgb == LogLine.Red, "Native resource error and HTML entities");
        check(lines[2].Text.Contains("doesn't exist") && lines[2].Spans[0].Rgb == LogLine.Yellow, "Native material warning");
        check(lines[3].Spans.Select(s => s.Rgb).SequenceEqual(new[] { 0x00FF00, LogLine.White }), "Mixed-color compiler summary keeps 0 failed neutral");
        var nested = Read("<font color='#c0c00a'>line 1<br/>\r\nline 2<font color='#D0A349'>x</font>y</font><br/><br/>literal &#60;tag&#62; &amp;amp; 🗺");
        check(nested.Length == 4 && nested[1].Spans.Select(s => s.Rgb).SequenceEqual(new[] { 0xC0C00A, 0xD0A349, 0xC0C00A }) && nested[2].Text == "" && nested[3].Text == "literal <tag> &amp; 🗺", "Cross-line colors, nesting, CRLF and intentional blank line");
        var plain = Read("Warning: late\r\nTexture g_tColor doesn't exist in materials/dev/dev_water2.vmat!\nFailed loading resource x (ERROR_FILEOPEN: File not found)\r OK: 2 compiled, 0 failed\nC:\\error\\warning.vmat\nplain &lt;x&gt; <br/>", false);
        check(plain.Select(l => l.Spans[0].Rgb).SequenceEqual(new[] { LogLine.Yellow, LogLine.Yellow, LogLine.Red, LogLine.White, LogLine.White, LogLine.White }) && plain.Last().Text.Contains("&lt;x&gt; <br/>"), "Plain diagnostics and literal angle brackets on stderr");
        var escapes = Read("中文 &#92;path&#92;{map}\t&lt;font&gt; &amp;amp; 🗺<br/>");
        check(escapes[0].Text == "中文 \\path\\{map}\t<font> &amp; 🗺", "Literal markup is decoded once");

        using (var window = new Form { StartPosition = FormStartPosition.Manual, Location = new Point(-6000, -6000), ShowInTaskbar = false })
        using (var console = new CompilerConsole())
        {
            window.Controls.Add(console); window.Show();
            console.AppendLines(lines);
            console.AppendLines(escapes);
            string expected = string.Join("\n", lines.Concat(escapes).Select(l => l.Text)) + "\n";
            check(console.Text == expected, "Native RichEdit appends multiple RTF batches with clean text, newlines, Unicode and tabs");
            foreach (var item in new[] { Tuple.Create("Creating", LogLine.White), Tuple.Create("ERROR_FILEOPEN", LogLine.Red), Tuple.Create("Texture", LogLine.Yellow), Tuple.Create("13 compiled", 0x00FF00), Tuple.Create("0 failed", LogLine.White) })
            {
                console.Select(console.Text.IndexOf(item.Item1, StringComparison.Ordinal), item.Item1.Length);
                check((console.SelectionColor.ToArgb() & 0xFFFFFF) == item.Item2, "RichEdit displays native color of " + item.Item1);
            }
            console.AppendLines(escapes);
            check(console.SelectedText == "0 failed", "Live append preserves the selected log text");
            console.WordWrap = false;
            console.AppendLines(new[] { new LogLine(new string('x', CompilerConsole.ViewLimit + 5) + "✓", LogLine.White) });
            check(console.TextLength <= CompilerConsole.ViewLimit && console.Text.EndsWith("✓\n"), "Large batch retains the latest text within the view limit");
            console.Clear(); console.AppendLines(new[] { LogLine.Plain("fresh") });
            check(console.Text == "fresh\n", "Clear then append a fresh log");
            window.Close();
        }
    }
}
