using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace CS2MapCompiler
{
    internal enum PreflightSeverity { Information, Warning, Error }

    internal sealed class PreflightIssue
    {
        public readonly PreflightSeverity Severity;
        public readonly string Code, FilePath;
        private readonly string chinese, english;
        public PreflightIssue(PreflightSeverity severity, string code, string path, string zh, string en)
        {
            Severity = severity; Code = code; FilePath = path; chinese = zh; english = en;
        }
        public string Message(bool useChinese) { return useChinese ? chinese : english; }
    }

    internal sealed class PreflightResult
    {
        public readonly List<PreflightIssue> Issues = new List<PreflightIssue>();
        public int MapCount { get; internal set; }
        public bool HasErrors { get { return Issues.Any(i => i.Severity == PreflightSeverity.Error); } }
        public string Text(bool chinese)
        {
            return string.Join(Environment.NewLine + Environment.NewLine, Issues.Select(i =>
                "[" + (chinese ? i.Severity == PreflightSeverity.Error ? "错误" : i.Severity == PreflightSeverity.Warning ? "提示" : "信息" : i.Severity.ToString()) + "] " +
                i.Message(chinese) + (string.IsNullOrEmpty(i.FilePath) ? "" : Environment.NewLine + i.FilePath)));
        }
    }

    internal static class MapPreflight
    {
        private const int HeaderBytes = 512;
        private const int MaxListLines = 10000;
        private const long MaxListBytes = 8 * 1024 * 1024;

        public static PreflightResult Check(ToolInstall tools, string input, string output)
        {
            var result = new PreflightResult();
            if (tools == null)
                Add(result, PreflightSeverity.Error, "tools.missing", null, "尚未选择游戏工具安装。", "No game tools installation is selected.");
            else
            {
                CheckRequiredFile(result, tools.Compiler, "tools.compiler", "缺少 resourcecompiler.exe。", "resourcecompiler.exe is missing.");
                CheckRequiredFile(result, Path.Combine(tools.ModPath, "gameinfo.gi"), "tools.gameinfo", "缺少 gameinfo.gi。", "gameinfo.gi is missing.");
            }
            CheckOutput(result, output);
            string path = Paths.Absolute(input);
            if (path == null)
                Add(result, PreflightSeverity.Error, "input.path", input, "输入必须是有效的绝对文件路径。", "Input must be a valid absolute file path.");
            else if (!File.Exists(path))
                Add(result, PreflightSeverity.Error, "input.missing", path, "找不到输入文件，或无权访问。", "The input file is missing or inaccessible.");
            else if (Paths.IgnoreCase.Equals(Path.GetExtension(path), ".vmap")) CheckMap(result, tools, path, output);
            else if (Paths.IgnoreCase.Equals(Path.GetExtension(path), ".txt")) CheckList(result, tools, path, output);
            else Add(result, PreflightSeverity.Error, "input.extension", path, "请选择 .vmap 地图或 .txt 文件清单。", "Select a .vmap map or .txt file list.");
            Add(result, PreflightSeverity.Information, "coverage", null,
                "预检只检查工具、输入路径、VMAP 文件头和输出目录；不检查地图几何、实体关系或未保存的编辑器内容。完整地图问题检查请使用 Hammer 的 Check Now / View Issues。目录写入权限由实际构建时确认。",
                "Preflight checks tools, input paths, VMAP headers and output directories. It does not inspect geometry, entity relationships or unsaved editor changes. Use Hammer's Check Now / View Issues for the full map check. Write access is confirmed when the build starts.");
            return result;
        }

        private static void CheckRequiredFile(PreflightResult result, string path, string code, string zh, string en)
        {
            if (!File.Exists(path)) Add(result, PreflightSeverity.Error, code, path, zh, en);
        }

        private static void CheckMap(PreflightResult result, ToolInstall tools, string path, string output)
        {
            if (!File.Exists(path))
            {
                Add(result, PreflightSeverity.Error, "map.missing", path, "找不到清单中的地图，或无权访问。", "A listed map is missing or inaccessible.");
                return;
            }
            if (tools != null && Paths.TargetVpk(tools, path, tools.Game) == null)
                Add(result, PreflightSeverity.Error, "map.content", path, "地图不在当前安装的 content 游戏或插件目录中。", "The map is not in this installation's content game/addon tree.");
            try
            {
                byte[] bytes = new byte[HeaderBytes];
                int length;
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    length = stream.Read(bytes, 0, bytes.Length);
                string header = Encoding.UTF8.GetString(bytes, 0, length).TrimStart('\uFEFF');
                if (!Regex.IsMatch(header, @"\A\s*<!--\s*dmx\s+encoding\s+\w+\s+\d+\s+format\s+vmap\s+\d+\s*-->", RegexOptions.CultureInvariant))
                    Add(result, PreflightSeverity.Error, "map.header", path, "文件为空，或没有有效的 VMAP DMX 文件头。", "The file is empty or does not have a valid VMAP DMX header.");
                else result.MapCount++;
            }
            catch (Exception ex) when (IsFileException(ex))
            {
                Add(result, PreflightSeverity.Error, "map.read", path, "无法读取地图文件头：" + ex.Message, "Cannot read the map header: " + ex.Message);
            }
        }

        private static void CheckList(PreflightResult result, ToolInstall tools, string path, string output)
        {
            try
            {
                if (new FileInfo(path).Length > MaxListBytes)
                {
                    Add(result, PreflightSeverity.Warning, "list.size", path, "清单超过 8 MiB，未逐项检查；编译器将解析该清单。", "The list exceeds 8 MiB and was not inspected entry by entry; the compiler will parse it.");
                    return;
                }
                int entries = 0, lineNumber = 0, uninspected = 0;
                var seen = new HashSet<string>(Paths.IgnoreCase);
                using (var reader = new StreamReader(path, Encoding.UTF8, true))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        if (++lineNumber > MaxListLines)
                        {
                            Add(result, PreflightSeverity.Warning, "list.limit", path, "仅预检前 10000 行；其余条目交给编译器解析。", "Only the first 10,000 lines were inspected; remaining entries are left to the compiler.");
                            break;
                        }
                        line = line.Trim();
                        if (line.Length == 0 || line.StartsWith("//", StringComparison.Ordinal) || line.StartsWith("#", StringComparison.Ordinal)) continue;
                        entries++;
                        string entry = Paths.Absolute(line);
                        // Relative paths, wildcards and non-map resources are accepted by the
                        // compiler. Do not invent their resolution rules or reject a valid batch.
                        if (entry == null || !Paths.IgnoreCase.Equals(Path.GetExtension(entry), ".vmap")) { uninspected++; continue; }
                        if (!seen.Add(entry))
                        {
                            Add(result, PreflightSeverity.Warning, "list.duplicate", entry, "清单有重复地图条目（第 " + lineNumber + " 行）。", "Duplicate map entry in the file list (line " + lineNumber + ").");
                            continue;
                        }
                        CheckMap(result, tools, entry, output);
                    }
                }
                if (entries == 0) Add(result, PreflightSeverity.Error, "list.empty", path, "清单没有输入条目。", "The file list contains no input entries.");
                if (uninspected > 0) Add(result, PreflightSeverity.Warning, "list.uninspected", path,
                    uninspected + " 个条目包含相对路径、通配符、非地图资源或其他清单语法，交给编译器解析，未宣称预检通过。",
                    uninspected + " entries use relative paths, wildcards, non-map resources or other list syntax. They are left to the compiler and are not reported as checked.");
            }
            catch (Exception ex) when (IsFileException(ex))
            {
                Add(result, PreflightSeverity.Error, "list.read", path, "无法读取文件清单：" + ex.Message, "Cannot read the file list: " + ex.Message);
            }
        }

        private static void CheckOutput(PreflightResult result, string output)
        {
            string path = Paths.Absolute(output);
            if (path == null)
            {
                Add(result, PreflightSeverity.Error, "output.path", output, "输出目录必须是有效的绝对路径。", "Output must be a valid absolute directory path.");
                return;
            }
            try
            {
                string ancestor = path;
                while (!string.IsNullOrEmpty(ancestor) && !Directory.Exists(ancestor))
                {
                    if (File.Exists(ancestor))
                    {
                        Add(result, PreflightSeverity.Error, "output.file", ancestor, "输出目录或上级路径被同名文件占用。", "The output directory or an ancestor is occupied by a file.");
                        return;
                    }
                    string parent = Path.GetDirectoryName(ancestor);
                    if (parent == ancestor) break;
                    ancestor = parent;
                }
                if (string.IsNullOrEmpty(ancestor))
                    Add(result, PreflightSeverity.Error, "output.unavailable", path, "找不到可访问的输出磁盘或共享目录。", "The output drive or network share is unavailable.");
                else if (!Directory.Exists(path))
                    Add(result, PreflightSeverity.Information, "output.create", path, "输出目录将在构建时创建。", "The output directory will be created when the build starts.");
            }
            catch (Exception ex) when (IsFileException(ex))
            {
                Add(result, PreflightSeverity.Error, "output.inspect", path, "无法检查输出目录：" + ex.Message, "Cannot inspect the output directory: " + ex.Message);
            }
        }

        private static bool IsFileException(Exception ex)
        {
            return ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException || ex is System.Security.SecurityException;
        }

        private static void Add(PreflightResult result, PreflightSeverity severity, string code, string path, string zh, string en)
        {
            result.Issues.Add(new PreflightIssue(severity, code, path, zh, en));
        }
    }
}
