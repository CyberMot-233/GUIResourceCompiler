using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace CS2MapCompiler
{
    // The schema comes from the installed Valve FGD, not a second set of compiler flags.
    internal sealed class SteamAudioField
    {
        public string Key, Kind, Group, Label, Default, Description;
        public readonly Dictionary<string, string> Choices = new Dictionary<string, string>();

        public static List<SteamAudioField> ReadSchema(string fgd)
        {
            string source = File.ReadAllText(fgd);
            const string quoted = "\"((?:\\\\.|[^\"\\\\])*)\"";
            var definition = new Regex(@"(?m)^\s*(steamaudio_(reverb|pathing|customdata)_\w+)\((\w+)\)\s*\[\s*group\s*=\s*" + quoted + @"\s*\]\s*:\s*" + quoted + @"\s*:\s*" + quoted + @"\s*:\s*" + quoted);
            var fields = new List<SteamAudioField>();
            foreach (Match match in definition.Matches(source))
            {
                var field = new SteamAudioField { Key = match.Groups[1].Value, Group = match.Groups[2].Value,
                    Kind = match.Groups[3].Value, Label = Unescape(match.Groups[5].Value), Default = Unescape(match.Groups[6].Value),
                    Description = Regex.Replace(Unescape(match.Groups[7].Value).Replace("<br />", "\r\n").Replace("<br/>", "\r\n"), "<[^>]+>", "") };
                if (field.Kind == "choices")
                {
                    var block = Regex.Match(source.Substring(match.Index + match.Length), @"^\s*=\s*\[([^\]]*)\]");
                    if (!block.Success) throw new InvalidDataException("Unrecognized FGD choices: " + field.Key);
                    foreach (Match choice in Regex.Matches(block.Groups[1].Value, quoted + @"\s*:\s*" + quoted))
                        field.Choices.Add(Unescape(choice.Groups[1].Value), Unescape(choice.Groups[2].Value));
                }
                else if (field.Kind == "boolean") { field.Choices.Add("0", "Off"); field.Choices.Add("1", "On"); }
                else if (field.Kind != "integer" && field.Kind != "float") throw new InvalidDataException("Unrecognized FGD type: " + field.Kind);
                if (fields.Any(x => x.Key == field.Key)) throw new InvalidDataException("Duplicate FGD field: " + field.Key);
                fields.Add(field);
            }
            if (fields.Count == 0) throw new InvalidDataException("No Steam Audio worldspawn settings found in " + fgd);
            return fields;
        }

        private static string Unescape(string value) { return value.Replace("\\\"", "\"").Replace("\\\\", "\\"); }

        public void Validate(string value)
        {
            if (value == null) return; // Missing means inherit, never substitute an FGD default.
            if (Choices.Count != 0 && !Choices.ContainsKey(value)) throw new ArgumentException(Key + ": " + value);
            if (Kind == "integer")
            {
                int number;
                if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out number) || number < 0)
                    throw new ArgumentException(Key + ": " + Localization.T("enter a non-negative integer", "请输入非负整数"));
            }
            if (Kind == "float")
            {
                double number;
                if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out number) || double.IsInfinity(number) || double.IsNaN(number) || number < 0)
                    throw new ArgumentException(Key + ": " + Localization.T("enter a non-negative finite number (decimal point: .)", "请输入非负有限数值（小数点使用 .）"));
                if ((Key.EndsWith("grid_spacing", StringComparison.Ordinal) || Key.EndsWith("ir_duration", StringComparison.Ordinal)) && number <= 0)
                    throw new ArgumentException(Key + ": " + Localization.T("must be greater than zero", "必须大于零"));
                if (Key.EndsWith("visibility_threshold", StringComparison.Ordinal) && number > 1)
                    throw new ArgumentException(Key + ": " + Localization.T("must be between 0 and 1", "必须介于 0 和 1 之间"));
            }
        }

        public string DisplayLabel
        {
            get
            {
                if (!Localization.Chinese) return Label;
                string suffix = Key.Substring(("steamaudio_" + Group + "_").Length);
                string label;
                return ChineseLabels.TryGetValue(suffix, out label) ? label : Label;
            }
        }
        private static readonly Dictionary<string, string> ChineseLabels = new Dictionary<string, string>
        {
            { "rebake_option", "重烘焙模式" }, { "generation_type", "探针生成方式" }, { "filter_volumes", "按排除体积过滤" },
            { "filter_navmesh", "按导航网格过滤" }, { "grid_spacing", "网格间距（米）" }, { "height_above_floor", "离地高度（米）" },
            { "rays", "烘焙射线数" }, { "bounces", "烘焙反弹次数" }, { "ir_duration", "脉冲响应时长（秒）" },
            { "ambisonic_order", "Ambisonic 阶数" }, { "clustering_enable", "启用探针聚类" }, { "clustering_cubemap_resolution", "聚类深度立方图分辨率" },
            { "clustering_depth_threshold", "深度相似阈值（米）" }, { "visibility_samples", "可见性采样数" }, { "visibility_radius", "可见性采样半径（米）" },
            { "visibility_threshold", "可见性比例阈值" }, { "visibility_pathrange", "传播距离（米）" }, { "bake_occlusion", "烘焙遮挡" },
            { "bake_dimensions", "烘焙尺寸" }, { "bake_materials", "烘焙材质" }, { "occlusion_reflection", "遮挡：模拟反射" },
            { "occlusion_reflection_rays", "遮挡：反射射线数" }, { "occlusion_reflection_bounces", "遮挡：反射反弹次数" }
        };
    }

    // A lossless editor: identify one EditGameClassProps/worldspawn object and replace
    // only requested string values. All geometry, comments, IDs and unknown attributes stay intact.
    internal sealed class SteamAudioText
    {
        internal sealed class Token
        {
            public int Start, End;
            public string Value;
            public bool Quoted;
        }
        internal sealed class Lexer
        {
            private readonly string text;
            private int offset;
            public Lexer(string value) { text = value; }
            public Token Next()
            {
                while (offset < text.Length)
                {
                    if (char.IsWhiteSpace(text[offset]) || text[offset] == '\uFEFF') { offset++; continue; }
                    if (Starts("<!--")) { Skip("-->", 4); continue; }
                    if (Starts("/*")) { Skip("*/", 2); continue; }
                    if (Starts("//")) { while (offset < text.Length && text[offset] != '\n') offset++; continue; }
                    int start = offset;
                    char c = text[offset++];
                    if (c == '"')
                    {
                        var value = new StringBuilder();
                        while (offset < text.Length)
                        {
                            c = text[offset++];
                            if (c == '"') return new Token { Start = start, End = offset, Value = value.ToString(), Quoted = true };
                            if (c == '\\')
                            {
                                if (offset >= text.Length) break;
                                char escaped = text[offset++];
                                switch (escaped)
                                {
                                    case 'n': value.Append('\n'); break;
                                    case 'r': value.Append('\r'); break;
                                    case 't': value.Append('\t'); break;
                                    case '\\': case '"': value.Append(escaped); break;
                                    default: value.Append('\\').Append(escaped); break;
                                }
                            }
                            else value.Append(c);
                        }
                        throw new InvalidDataException("Unclosed DMX string.");
                    }
                    if ("{}[],".IndexOf(c) >= 0) return new Token { Start = start, End = offset, Value = c.ToString() };
                    throw new InvalidDataException("Unrecognized DMX token at " + start);
                }
                return null;
            }
            private bool Starts(string value) { return offset + value.Length <= text.Length && string.CompareOrdinal(text, offset, value, 0, value.Length) == 0; }
            private void Skip(string end, int length)
            {
                int found = text.IndexOf(end, offset + length, StringComparison.Ordinal);
                if (found < 0) throw new InvalidDataException("Unclosed DMX comment.");
                offset = found + end.Length;
            }
        }
        private sealed class Property { public Token Key, Type, Value; }
        private readonly string text;
        private readonly Dictionary<string, Property> world;
        private readonly Token closing;
        public IReadOnlyDictionary<string, string> Values { get; private set; }

        public SteamAudioText(string source)
        {
            if (!Regex.IsMatch(source, @"^\uFEFF?<!-- dmx encoding keyvalues2(?:_flat|_noids)? \d+ format vmap \d+ -->"))
                throw new InvalidDataException(Localization.T("This map is not a supported text VMAP.", "地图不是受支持的文本 VMAP。"));
            text = source;
            var lexer = new Lexer(text);
            var delimiters = new Stack<string>();
            Token last = null, token;
            while ((token = lexer.Next()) != null)
            {
                if (!token.Quoted && token.Value == "{" && last != null && last.Quoted && last.Value == "EditGameClassProps")
                {
                    var properties = new Dictionary<string, Property>(StringComparer.Ordinal);
                    Token end;
                    while (true)
                    {
                        var key = lexer.Next();
                        if (key == null) throw new InvalidDataException("Unclosed entity properties.");
                        if (!key.Quoted && key.Value == "}") { end = key; break; }
                        var type = lexer.Next(); var value = lexer.Next();
                        if (!key.Quoted || type == null || value == null || !type.Quoted || !value.Quoted)
                            throw new InvalidDataException("Unrecognized entity property structure.");
                        if (properties.ContainsKey(key.Value)) throw new InvalidDataException("Duplicate entity property: " + key.Value);
                        properties.Add(key.Value, new Property { Key = key, Type = type, Value = value });
                    }
                    Property classname;
                    if (properties.TryGetValue("classname", out classname) && classname.Type.Value == "string" && classname.Value.Value == "worldspawn")
                    {
                        if (world != null) throw new InvalidDataException(Localization.T("More than one worldspawn; the map was not changed.", "找到多个 worldspawn，地图未修改。"));
                        world = properties; closing = end;
                    }
                    last = end; continue;
                }
                if (!token.Quoted)
                {
                    if (token.Value == "{" || token.Value == "[") delimiters.Push(token.Value);
                    else if (token.Value == "}" || token.Value == "]")
                    {
                        string expected = token.Value == "}" ? "{" : "[";
                        if (delimiters.Count == 0 || delimiters.Pop() != expected) throw new InvalidDataException("Unbalanced DMX structure.");
                    }
                }
                last = token;
            }
            if (delimiters.Count != 0 || world == null) throw new InvalidDataException(Localization.T("A unique worldspawn was not found.", "找不到唯一的 worldspawn。"));
            if (world.Values.Any(x => x.Key.Value.StartsWith("steamaudio_", StringComparison.Ordinal) && x.Type.Value != "string"))
                throw new InvalidDataException("Steam Audio entity properties must have DMX string type.");
            Values = world.Values.Where(x => x.Key.Value.StartsWith("steamaudio_", StringComparison.Ordinal)).ToDictionary(x => x.Key.Value, x => x.Value.Value);
        }

        public string WithChanges(IDictionary<string, string> changes)
        {
            var edits = new List<Tuple<int, int, string>>();
            var additions = new StringBuilder();
            string newline = text.Contains("\r\n") ? "\r\n" : "\n";
            int line = text.LastIndexOf('\n', Math.Max(0, closing.Start - 1)) + 1;
            string indent = text.Substring(line, closing.Start - line);
            if (indent.Any(c => c != ' ' && c != '\t')) indent = "";
            foreach (var change in changes)
            {
                if (!Regex.IsMatch(change.Key, @"^steamaudio_(reverb|pathing|customdata)_[a-z0-9_]+$")) throw new ArgumentException("Invalid Steam Audio field: " + change.Key);
                Property property;
                if (world.TryGetValue(change.Key, out property))
                {
                    if (change.Value == null) edits.Add(Tuple.Create(property.Key.Start, property.Value.End - property.Key.Start, ""));
                    else if (change.Value != property.Value.Value) edits.Add(Tuple.Create(property.Value.Start, property.Value.End - property.Value.Start, Quote(change.Value)));
                }
                else if (change.Value != null) additions.Append('\t').Append(Quote(change.Key)).Append(" \"string\" ").Append(Quote(change.Value)).Append(newline).Append(indent);
            }
            if (additions.Length > 0)
            {
                if (closing.Start > 0 && text[closing.Start - 1] != '\n' && indent.Length == 0) additions.Insert(0, newline);
                edits.Add(Tuple.Create(closing.Start, 0, additions.ToString()));
            }
            var result = new StringBuilder(text);
            foreach (var edit in edits.OrderByDescending(x => x.Item1)) result.Remove(edit.Item1, edit.Item2).Insert(edit.Item1, edit.Item3);
            string changed = result.ToString();
            new SteamAudioText(changed); // Fail before touching disk if edits would invalidate the structure.
            return changed;
        }
        private static string Quote(string value) { return "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t") + "\""; }

        // dmxconvert recreates the prefix element's internal ID on each conversion.
        // Every other DMX token must survive a binary round-trip unchanged.
        internal static bool Equivalent(string left, string right)
        {
            const string prefix = "(\"\\$prefix_element\\$\"\\s*\\{\\s*\"id\"\\s*\"elementid\"\\s*)\"[^\"]*\"";
            left = Regex.Replace(left, prefix, "$1\"PREFIX-ID\"", RegexOptions.CultureInvariant);
            right = Regex.Replace(right, prefix, "$1\"PREFIX-ID\"", RegexOptions.CultureInvariant);
            var a = new Lexer(left); var b = new Lexer(right);
            while (true)
            {
                Token x = a.Next(), y = b.Next();
                if (x == null || y == null) return x == null && y == null;
                if (x.Quoted != y.Quoted || x.Value != y.Value) return false;
            }
        }
    }

    // Read and rewrite large VMAPs with bounded memory. Only the small worldspawn
    // property block is retained; geometry is streamed unchanged to the staged file.
    internal sealed class SteamAudioFile
    {
        private const string Prefix = "<!-- dmx encoding keyvalues2 4 format vmap 40 -->\n\"EditGameClassProps\"\n";
        private readonly string file;
        private readonly long blockStart, blockEnd;
        private readonly SteamAudioText properties;
        public string Block { get; private set; }
        public IReadOnlyDictionary<string, string> Values { get { return properties.Values; } }
        private sealed class Token { public long Start, End; public string Value; public bool Quoted; }
        private sealed class Reader : IDisposable
        {
            private readonly StreamReader input;
            private readonly char[] buffer = new char[65536];
            private int position, length;
            private long offset;
            private StringBuilder capture;
            private readonly CancellationToken cancel;
            public Reader(string path, CancellationToken cancel = default(CancellationToken)) { this.cancel = cancel; input = new StreamReader(path, new UTF8Encoding(false, true), true, 65536); }
            public void BeginCapture(string first) { capture = new StringBuilder(first); }
            public string EndCapture() { string value = capture.ToString(); capture = null; return value; }
            private int Peek(int distance = 0)
            {
                if (position + distance >= length)
                {
                    cancel.ThrowIfCancellationRequested();
                    int remaining = length - position;
                    if (remaining > 0) Array.Copy(buffer, position, buffer, 0, remaining);
                    position = 0; length = remaining + input.Read(buffer, remaining, buffer.Length - remaining);
                }
                return position + distance < length ? buffer[position + distance] : -1;
            }
            private int Take()
            {
                int value = Peek();
                if (value >= 0) { position++; offset++; if (capture != null) capture.Append((char)value); }
                return value;
            }
            private bool Starts(string value)
            {
                for (int i = 0; i < value.Length; i++) if (Peek(i) != value[i]) return false;
                return true;
            }
            private void Skip(string end, int opening)
            {
                for (int i = 0; i < opening; i++) Take();
                while (!Starts(end)) if (Take() < 0) throw new InvalidDataException("Unclosed DMX comment.");
                for (int i = 0; i < end.Length; i++) Take();
            }
            public Token Next()
            {
                while (Peek() >= 0)
                {
                    if (char.IsWhiteSpace((char)Peek())) { Take(); continue; }
                    if (Starts("<!--")) { Skip("-->", 4); continue; }
                    if (Starts("/*")) { Skip("*/", 2); continue; }
                    if (Starts("//")) { while (Peek() >= 0 && Take() != '\n') { } continue; }
                    long start = offset; int next = Take();
                    if (next == '"')
                    {
                        var value = new StringBuilder();
                        while ((next = Take()) >= 0)
                        {
                            if (next == '"') return new Token { Start = start, End = offset, Quoted = true, Value = value.ToString() };
                            if (next == '\\')
                            {
                                int escaped = Take();
                                if (escaped < 0) break;
                                switch (escaped)
                                {
                                    case 'n': value.Append('\n'); break;
                                    case 'r': value.Append('\r'); break;
                                    case 't': value.Append('\t'); break;
                                    case '\\': case '"': value.Append((char)escaped); break;
                                    default: value.Append('\\').Append((char)escaped); break;
                                }
                            }
                            else value.Append((char)next);
                        }
                        throw new InvalidDataException("Unclosed DMX string.");
                    }
                    if ("{}[],".IndexOf((char)next) >= 0) return new Token { Start = start, End = offset, Value = ((char)next).ToString() };
                    throw new InvalidDataException("Unrecognized DMX token at " + start);
                }
                return null;
            }
            public void Dispose() { input.Dispose(); }
        }
        public SteamAudioFile(string path, bool previewOnly = false, CancellationToken cancel = default(CancellationToken))
        {
            file = path;
            using (var header = new StreamReader(file, new UTF8Encoding(false, true), true))
            {
                var first = new char[100]; int count = header.ReadBlock(first, 0, first.Length);
                if (!Regex.IsMatch(new string(first, 0, count), @"^<!-- dmx encoding keyvalues2(?:_flat|_noids)? \d+ format vmap \d+ -->"))
                    throw new InvalidDataException("Unsupported text VMAP encoding.");
            }
            using (var reader = new Reader(file, cancel))
            {
                var delimiters = new Stack<string>(); Token previous = null, token;
                while ((token = reader.Next()) != null)
                {
                    if (!token.Quoted && token.Value == "{" && previous != null && previous.Quoted && previous.Value == "EditGameClassProps")
                    {
                        reader.BeginCapture("{"); bool isWorld = false; var names = new HashSet<string>(); Token end;
                        while (true)
                        {
                            Token key = reader.Next();
                            if (key == null) throw new InvalidDataException("Unclosed entity properties.");
                            if (!key.Quoted && key.Value == "}") { end = key; break; }
                            Token type = reader.Next(), value = reader.Next();
                            if (!key.Quoted || type == null || value == null || !type.Quoted || !value.Quoted)
                                throw new InvalidDataException("Unrecognized entity property structure.");
                            if (!names.Add(key.Value)) throw new InvalidDataException("Duplicate entity property: " + key.Value);
                            if (key.Value == "classname" && type.Value == "string" && value.Value == "worldspawn") isWorld = true;
                        }
                        string captured = reader.EndCapture();
                        if (isWorld)
                        {
                            if (Block != null) throw new InvalidDataException(Localization.T("More than one worldspawn; the map was not changed.", "找到多个 worldspawn，地图未修改。"));
                            Block = captured; blockStart = token.Start; blockEnd = end.End;
                            if (previewOnly) break; // Full grammar and uniqueness are checked on the staged source before saving.
                        }
                        previous = end; continue;
                    }
                    if (!token.Quoted)
                    {
                        if (token.Value == "{" || token.Value == "[") delimiters.Push(token.Value);
                        else if (token.Value == "}" || token.Value == "]")
                        {
                            string expected = token.Value == "}" ? "{" : "[";
                            if (delimiters.Count == 0 || delimiters.Pop() != expected) throw new InvalidDataException("Unbalanced DMX structure.");
                        }
                    }
                    previous = token;
                }
                if ((!previewOnly && delimiters.Count != 0) || Block == null) throw new InvalidDataException(Localization.T("A unique worldspawn was not found.", "找不到唯一的 worldspawn。"));
            }
            properties = new SteamAudioText(Prefix + Block);
        }
        public string ChangedBlock(IDictionary<string, string> changes) { return properties.WithChanges(changes).Substring(Prefix.Length); }
        public SteamAudioFile WriteChanged(string output, string changed, bool bom)
        {
            using (var reader = new StreamReader(file, new UTF8Encoding(false, true), true, 65536))
            using (var writer = new StreamWriter(output, false, new UTF8Encoding(bom, true), 65536))
            {
                var buffer = new char[65536]; long remaining = blockStart;
                while (remaining > 0)
                {
                    int count = reader.ReadBlock(buffer, 0, (int)Math.Min(remaining, buffer.Length));
                    if (count == 0) throw new EndOfStreamException(); writer.Write(buffer, 0, count); remaining -= count;
                }
                remaining = blockEnd - blockStart;
                while (remaining > 0)
                {
                    int count = reader.ReadBlock(buffer, 0, (int)Math.Min(remaining, buffer.Length));
                    if (count == 0) throw new EndOfStreamException(); remaining -= count;
                }
                writer.Write(changed);
                int copied; while ((copied = reader.Read(buffer, 0, buffer.Length)) > 0) writer.Write(buffer, 0, copied);
            }
            return new SteamAudioFile(output);
        }
        public static bool Equivalent(string left, string right)
        {
            using (var a = new Reader(left))
            using (var b = new Reader(right))
            {
                int depth = 0, prefixDepth = -1; bool prefixPending = false; string previous = null, older = null;
                while (true)
                {
                    Token x = a.Next(), y = b.Next();
                    if (x == null || y == null) return x == null && y == null;
                    bool prefixId = x.Quoted && y.Quoted && depth == prefixDepth && previous == "elementid" && older == "id";
                    if (x.Quoted != y.Quoted || (x.Value != y.Value && !prefixId)) return false;
                    if (x.Quoted && x.Value == "$prefix_element$" && depth == 0) prefixPending = true;
                    if (!x.Quoted && x.Value == "{") { depth++; if (prefixPending) { prefixDepth = depth; prefixPending = false; } }
                    if (!x.Quoted && x.Value == "}") { if (depth == prefixDepth) prefixDepth = -1; depth--; }
                    older = previous; previous = x.Value;
                }
            }
        }
    }

    internal sealed class SteamAudioMap : IDisposable
    {
        private string path, temp, converter, originalHeader;
        private byte[] hash;
        private bool binary, bom;
        private SteamAudioFile parsed;
        private string textFile;
        private IReadOnlyDictionary<string,string> preview;
        private bool binary9;
        internal string CameraText
        {
            get
            {
                if (textFile == null && binary9)
                {
                    try { using(var input=File.OpenRead(path)) return FastMapMetadata.Read(input,true,CancellationToken.None).CameraText; }
                    catch (Exception ex) when (ex is NotSupportedException || ex is InvalidDataException || ex is EndOfStreamException)
                    { PrepareSnapshot(CancellationToken.None); }
                }
                using (var reader = new StreamReader(textFile ?? path, new UTF8Encoding(false, true), true))
                {
                    var prefix = new char[262144]; int count = reader.ReadBlock(prefix, 0, prefix.Length);
                    return new string(prefix, 0, count);
                }
            }
        }
        public IReadOnlyDictionary<string, string> Values { get { return parsed == null ? preview : parsed.Values; } }
        public string BackupPath { get; private set; }
        public static SteamAudioMap Read(string map, ToolInstall tools, CancellationToken cancel = default(CancellationToken))
        {
            if (!string.Equals(Path.GetExtension(map), ".vmap", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Select one .vmap.");
            var result = new SteamAudioMap { path = Path.GetFullPath(map), temp = Path.Combine(Path.GetTempPath(), "CS2MapCompiler-audio-" + Guid.NewGuid().ToString("N")) };
            try
            {
                cancel.ThrowIfCancellationRequested();
                // Keep a short-lived read lock so the preview and digest describe the
                // same bytes. Do not lock Hammer's file throughout the dialog.
                using (var input = new FileStream(result.path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536))
                {
                    result.originalHeader = ReadHeader(result.path);
                    result.binary = Regex.IsMatch(result.originalHeader, @"^<!-- dmx encoding binary \d+ format vmap \d+ -->$");
                    result.binary9 = result.originalHeader.StartsWith("<!-- dmx encoding binary 9 ",StringComparison.Ordinal);
                    if(result.binary)
                    {
                        result.converter=tools==null ? null : Path.Combine(tools.Bin,"dmxconvert.exe");
                        if(!File.Exists(result.converter)) throw new InvalidOperationException(Localization.T("This binary map needs Valve dmxconvert.exe from Workshop Tools.","二进制地图需要创意工坊工具中的 Valve dmxconvert.exe。"));
                        if(result.binary9)
                        {
                            try { result.preview=FastMapMetadata.Read(input,false,cancel).Values; }
                            catch(Exception ex) when(ex is NotSupportedException || ex is EndOfStreamException || ex is InvalidDataException)
                            { /* Unknown layouts retain Valve's converter fallback. */ }
                        }
                    }
                    else result.preview = new SteamAudioFile(result.path,true,cancel).Values;
                    input.Position=0; result.hash=Hash(input,cancel);
                }
                if(result.preview==null) result.PrepareSnapshot(cancel);
                return result;
            }
            catch { result.Dispose(); throw; }
        }

        private void PrepareSnapshot(CancellationToken cancel)
        {
            if(parsed!=null) return;
            cancel.ThrowIfCancellationRequested();
            Directory.CreateDirectory(temp);
            string snapshot=Path.Combine(temp,"source.vmap");
            using(var source=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,65536))
            {
                if(!hash.SequenceEqual(Hash(source,cancel))) throw Conflict();
                source.Position=0;
                using(var dest=File.Create(snapshot))
                {
                    var buf=new byte[262144]; int n;
                    while((n=source.Read(buf,0,buf.Length))>0) { cancel.ThrowIfCancellationRequested(); dest.Write(buf,0,n); }
                }
            }
            string text=snapshot;
            if(binary) { text=Path.Combine(temp,"source-text.vmap"); Convert(snapshot,text,"keyvalues2",cancel); }
            using(var input=File.OpenRead(text)) bom=input.ReadByte()==239 && input.ReadByte()==187 && input.ReadByte()==191;
            var verified = new SteamAudioFile(text,false,cancel);
            if(preview!=null && (preview.Count!=verified.Values.Count || preview.Any(p=>!verified.Values.ContainsKey(p.Key) || verified.Values[p.Key]!=p.Value)))
                throw new InvalidDataException(Localization.T("Map settings differ from Valve's full parse; the original file was not replaced.","预览设置与完整解析不一致，未替换原图。"));
            textFile=text; parsed=verified;
        }
        private static IOException Conflict() { return new IOException(Localization.T("The map changed after opening these settings. Reopen the settings to reload it.", "打开设置后地图已被其他程序修改。请重新打开设置载入最新文件。")); }

        public bool Save(IDictionary<string, string> changes, IEnumerable<SteamAudioField> schema)
        {
            var definitions = schema.ToDictionary(x => x.Key);
            foreach (var change in changes)
            {
                SteamAudioField field;
                if (!definitions.TryGetValue(change.Key, out field)) throw new ArgumentException("Unknown Steam Audio setting: " + change.Key);
                field.Validate(change.Value);
            }
            if (!changes.Any(p => { string old; Values.TryGetValue(p.Key,out old); return old!=p.Value; })) return false;
            PrepareSnapshot(CancellationToken.None);
            string edited = parsed.ChangedBlock(changes);
            if (edited == parsed.Block) return false;
            string editedFile = Path.Combine(temp, "edited-text-" + Guid.NewGuid().ToString("N") + ".vmap");
            SteamAudioFile nextParsed = parsed.WriteChanged(editedFile, edited, bom);
            string ready = editedFile;
            if (binary)
            {
                ready = Path.Combine(temp, "edited.vmap"); Convert(editedFile, ready, "binary");
                if (ReadHeader(ready) != originalHeader) throw new InvalidDataException(Localization.T("dmxconvert changed the VMAP version; the original map was not replaced.", "dmxconvert 改变了 VMAP 版本，原地图未替换。"));
                string verified = Path.Combine(temp, "verify.vmap"); Convert(ready, verified, "keyvalues2");
                if (!SteamAudioFile.Equivalent(editedFile, verified)) throw new InvalidDataException(Localization.T("The binary round-trip changed other map data; the original map was not replaced.", "二进制往返转换改变了其他地图数据，原地图未替换。"));
            }
            string pending = path + ".audio-" + Guid.NewGuid().ToString("N") + ".tmp";
            string backup = path + ".audio-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".bak";
            try
            {
                File.Copy(ready, pending, false);
                byte[] committedHash;
                // Hash the actual staged bytes, not the published path after replacement:
                // another application may already have edited the map again by then.
                using (var staged = File.OpenRead(pending)) committedHash = Hash(staged);
                using (var original = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
                {
                    if (!hash.SequenceEqual(Hash(original))) throw Conflict();
                    File.Replace(pending, path, backup);
                }
                hash = committedHash;
                BackupPath = backup;
                textFile = editedFile; parsed = nextParsed;
                return true;
            }
            finally { if (File.Exists(pending)) File.Delete(pending); }
        }

        private static byte[] Hash(Stream input, CancellationToken cancel = default(CancellationToken))
        {
            // Native CNG avoids the .NET Framework managed SHA loop on large VMAPs.
            using (var sha = new SHA256Cng())
            {
                var block=new byte[262144]; int n;
                while((n=input.Read(block,0,block.Length))>0) { cancel.ThrowIfCancellationRequested(); sha.TransformBlock(block,0,n,null,0); }
                sha.TransformFinalBlock(block,0,0); return sha.Hash;
            }
        }
        private static string ReadHeader(string file)
        {
            using (var input = File.OpenRead(file))
            {
                var bytes = new byte[160]; int count = input.Read(bytes, 0, bytes.Length);
                string header = Encoding.UTF8.GetString(bytes, 0, count).TrimStart('\uFEFF');
                int end = header.IndexOf("-->", StringComparison.Ordinal);
                return end < 0 ? "" : header.Substring(0, end + 3);
            }
        }
        private void Convert(string input, string output, string encoding, CancellationToken cancel = default(CancellationToken))
        {
            var start = new ProcessStartInfo(converter, "-i " + BuildPlan.Quote(input) + " -o " + BuildPlan.Quote(output) + " -oe " + encoding)
            {
                WorkingDirectory = Path.GetDirectoryName(converter), UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            using (var process = Process.Start(start))
            {
                if (process == null) throw new IOException("Could not start dmxconvert.");
                Task<string> stdout = process.StandardOutput.ReadToEndAsync(), stderr = process.StandardError.ReadToEndAsync();
                var elapsed=Stopwatch.StartNew();
                while (!process.WaitForExit(100))
                {
                    if(!cancel.IsCancellationRequested && elapsed.ElapsedMilliseconds<120000) continue;
                    try { process.Kill(); process.WaitForExit(5000); } catch (InvalidOperationException) { }
                    cancel.ThrowIfCancellationRequested();
                    throw new IOException("dmxconvert timed out.");
                }
                Task.WaitAll(stdout, stderr);
                if (process.ExitCode != 0 || !File.Exists(output) || new FileInfo(output).Length == 0)
                    throw new IOException("dmxconvert failed: " + stderr.Result + "\r\n" + stdout.Result);
            }
        }
        public void Dispose()
        {
            string root = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar);
            if (temp != null && Path.GetDirectoryName(Path.GetFullPath(temp)) == root && Path.GetFileName(temp).StartsWith("CS2MapCompiler-audio-", StringComparison.Ordinal))
            { try { Directory.Delete(temp, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }
    }

}
