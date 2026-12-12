using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace CS2MapCompiler
{
    internal sealed class CompilerConsole : RichTextBox
    {
        internal const int ViewLimit = 140000;
        public CompilerConsole()
        {
            Dock = DockStyle.Fill;
            BorderStyle = BorderStyle.None;
            BackColor = StudioTheme.Input;
            ForeColor = Color.White;
            DetectUrls = false;
            HideSelection = false;
            ReadOnly = true;
            WordWrap = true;
            MaxLength = int.MaxValue;
            ScrollBars = RichTextBoxScrollBars.Vertical;
        }

        public void AppendLines(LogLine[] lines)
        {
            if (lines.Length == 0) return;
            int first = lines.Length, skip = 0, room = ViewLimit;
            while (first > 0 && room > 0)
            {
                int length = lines[--first].Text.Length;
                skip = Math.Max(0, length - (room - 1));
                room -= length - skip + 1;
            }
            int oldLength = TextLength;
            int selection = SelectionStart, selected = SelectionLength;
            bool followTail = selected == 0 && AtBottom();
            int anchor = followTail ? 0 : GetCharIndexFromPosition(Point.Empty);
            int remove = oldLength > room ? Math.Min(oldLength, oldLength - room + 4000) : 0;
            string rtf = FormatBatch(lines, first, skip);
            using (new RedrawScope(this))
            {
                if (remove > 0)
                {
                    Select(0, remove);
                    // RichEdit ignores a plain SelectedText replacement in read-only mode.
                    SelectedRtf = @"{\rtf1\ansi }";
                }
                Select(TextLength, 0);
                SelectedRtf = rtf;
                ClearUndo();
                if (followTail)
                {
                    Select(TextLength, 0);
                    ScrollToCaret();
                }
                else
                {
                    int start = Math.Max(0, selection - remove);
                    Select(start, Math.Max(0, selection + selected - remove - start));
                    int topLine = GetLineFromCharIndex(Math.Max(0, anchor - remove));
                    int currentTop = (int)SendMessage(Handle, EM_GETFIRSTVISIBLELINE, IntPtr.Zero, IntPtr.Zero);
                    SendMessage(Handle, EM_LINESCROLL, IntPtr.Zero, new IntPtr(topLine - currentTop));
                }
            }
        }

        // One RichEdit insertion per timer tick, independent of the number of color runs.
        private string FormatBatch(LogLine[] lines, int first, int skip)
        {
            var palette = new Dictionary<int, int>();
            var colors = new StringBuilder(@"{\colortbl ;");
            var body = new StringBuilder();
            int previous = -1;
            for (int i = first; i < lines.Length; i++)
            {
                foreach (var span in lines[i].Spans)
                {
                    int offset = Math.Min(skip, span.Text.Length);
                    skip -= offset;
                    if (offset == span.Text.Length) continue;
                    if (span.Rgb != previous)
                    {
                        int index;
                        if (!palette.TryGetValue(span.Rgb, out index))
                        {
                            index = palette.Count + 1;
                            palette.Add(span.Rgb, index);
                            colors.Append(@"\red").Append(span.Rgb >> 16).Append(@"\green").Append((span.Rgb >> 8) & 255).Append(@"\blue").Append(span.Rgb & 255).Append(';');
                        }
                        body.Append(@"\cf").Append(index).Append(' ');
                        previous = span.Rgb;
                    }
                    AppendEscaped(body, span.Text, offset);
                }
                body.Append(@"\par ");
            }
            return @"{\rtf1\ansi\deff0{\fonttbl{\f0\fmodern " + Font.Name + ";}}" + colors.Append('}') +
                @"\uc1\pard\f0\fs" + ((int)Math.Round(Font.SizeInPoints * 2)).ToString(CultureInfo.InvariantCulture) + " " + body + "}";
        }

        private static void AppendEscaped(StringBuilder rtf, string text, int start)
        {
            for (int i = start; i < text.Length; i++)
            {
                char c = text[i];
                switch (c)
                {
                    case '\\': case '{': case '}': rtf.Append('\\').Append(c); break;
                    case '\t': rtf.Append(@"\tab "); break;
                    case '\n': rtf.Append(@"\line "); break;
                    case '\r': break;
                    default:
                        if (c >= ' ' && c <= '~') rtf.Append(c);
                        else rtf.Append(@"\u").Append(unchecked((short)c).ToString(CultureInfo.InvariantCulture)).Append('?');
                        break;
                }
            }
        }

        private const int EM_GETFIRSTVISIBLELINE = 0x00CE, EM_LINESCROLL = 0x00B6;
        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr wparam, IntPtr lparam);
        [StructLayout(LayoutKind.Sequential)]
        private struct ScrollInfo { public uint Size, Mask; public int Min, Max; public uint Page; public int Position, Track; }
        [DllImport("user32.dll")]
        private static extern bool GetScrollInfo(IntPtr hwnd, int bar, ref ScrollInfo info);
        private bool AtBottom()
        {
            var info = new ScrollInfo { Size = (uint)Marshal.SizeOf(typeof(ScrollInfo)), Mask = 7 }; // range, page, position
            return !GetScrollInfo(Handle, 1, ref info) || (long)info.Position + info.Page >= info.Max;
        }
    }
}
