using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace CS2MapCompiler
{
    internal struct LogSpan
    {
        public readonly string Text;
        public readonly int Rgb;
        public LogSpan(string text, int rgb) { Text = text; Rgb = rgb; }
    }

    internal sealed class LogLine
    {
        public const int White = 0xFFFFFF, Red = 0xFF0000, Yellow = 0xFFFF00;
        public readonly LogSpan[] Spans;
        public readonly string Text;
        internal LogLine(LogSpan[] spans)
        {
            Spans = spans;
            Text = spans.Length == 1 ? spans[0].Text : string.Concat(spans.Select(s => s.Text));
        }
        internal LogLine(string text, int rgb) { Text = text; Spans = new[] { new LogSpan(text, rgb) }; }

        // Used for plain-text tool/child output. An HTML line already has the compiler's colors.
        private const RegexOptions MatchOptions = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        private static readonly Regex PlainError = new Regex(@"^\s*(?:failed loading resource\b|failed:|(?:fatal error|error)\b[ :]|\[resourcecompiler\] Exit -?[1-9]\d*\b)|\b[1-9]\d* failed\b", MatchOptions);
        private static readonly Regex PlainWarning = new Regex(@"^\s*(?:warn(?:ing)?\b[ :]|texture\s+.+?\s+doesn't exist\b)", MatchOptions);
        public static LogLine Plain(string text)
        {
            int rgb = PlainError.IsMatch(text) ? Red : PlainWarning.IsMatch(text) ? Yellow : White;
            return new LogLine(text, rgb);
        }
    }

    // CS2 -html emits a fragment with <br/> and frequently no physical newlines at all.
    // Keep one logical line and the active font stack per pipe. No HTML is ever rendered.
    internal sealed class CompilerLogReader
    {
        private static readonly Regex FontTag = new Regex(@"<font\s+color=[""']#([0-9a-f]{6})[""']\s*>|</font\s*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private readonly StringBuilder line = new StringBuilder();
        private readonly Stack<int> colors = new Stack<int>();
        private readonly Action<LogLine> emit;
        private readonly bool allowHtml;
        private bool afterCr, afterHtmlBreak, seenMarkup;

        public CompilerLogReader(bool allowHtml, Action<LogLine> emit) { this.allowHtml = allowHtml; this.emit = emit; }

        public async Task ReadAsync(TextReader source)
        {
            var buffer = new char[4096];
            int count;
            while ((count = await source.ReadAsync(buffer, 0, buffer.Length).ConfigureAwait(false)) != 0) Feed(buffer, count);
            if (line.Length != 0) EmitLine(false, true);
        }

        private void Feed(char[] buffer, int count)
        {
            for (int i = 0; i < count; i++)
            {
                char c = buffer[i];
                if (c == '\r' || c == '\n')
                {
                    if (!(c == '\n' && afterCr) && !afterHtmlBreak) EmitLine(false, false);
                    afterCr = c == '\r'; afterHtmlBreak = false;
                    continue;
                }
                afterCr = afterHtmlBreak = false;
                line.Append(c);
                if (!allowHtml || c != '>') continue;
                int tagLength = EndsWith("<br/>") ? 5 : EndsWith("<br>") ? 4 : EndsWith("<br />") ? 6 : 0;
                if (tagLength == 0) continue;
                line.Length -= tagLength;
                EmitLine(true, false);
                afterHtmlBreak = true;
            }
        }

        private bool EndsWith(string tag)
        {
            int start = line.Length - tag.Length;
            if (start < 0) return false;
            for (int i = 0; i < tag.Length; i++)
                if (char.ToLowerInvariant(line[start + i]) != tag[i]) return false;
            return true;
        }

        private void EmitLine(bool htmlBreak, bool endOfStream)
        {
            string raw = line.ToString();
            line.Clear();
            Match tag = allowHtml ? FontTag.Match(raw) : Match.Empty;
            if (!htmlBreak && !tag.Success && colors.Count == 0)
            {
                emit(LogLine.Plain(seenMarkup ? WebUtility.HtmlDecode(raw) : raw));
                return;
            }
            seenMarkup = true;
            var spans = new List<LogSpan>();
            int offset = 0;
            for (; tag.Success; tag = tag.NextMatch())
            {
                AddSpan(spans, raw, offset, tag.Index);
                if (tag.Groups[1].Success) colors.Push(int.Parse(tag.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                else if (colors.Count > 0) colors.Pop();
                offset = tag.Index + tag.Length;
            }
            AddSpan(spans, raw, offset, raw.Length);
            if (!endOfStream || spans.Count != 0) emit(new LogLine(spans.ToArray()));
        }

        private void AddSpan(List<LogSpan> spans, string raw, int start, int end)
        {
            if (end > start) spans.Add(new LogSpan(WebUtility.HtmlDecode(raw.Substring(start, end - start)), colors.Count == 0 ? LogLine.White : colors.Peek()));
        }
    }
}
