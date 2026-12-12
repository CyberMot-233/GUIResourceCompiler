using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace CS2MapCompiler
{
    internal sealed class EngineOptions
    {
        public bool LoadAfterBuild, BuildCubemaps = true, CreateMinimap, MatchCamera, BringToFront = true;
        public string CameraPosition = "", CameraAngles = "", ExtraCommands = "";

        public EngineOptions Copy() { return (EngineOptions)MemberwiseClone(); }
    }

    internal static class EngineCamera
    {
        internal static bool TryVector(string text, out string normalized)
        {
            double[] values;
            bool valid = TryValues(text, out values);
            normalized = valid ? string.Join(" ", values.Select(v => v.ToString("0.######", CultureInfo.InvariantCulture))) : null;
            return valid;
        }

        private static bool TryValues(string text, out double[] values)
        {
            values = new double[3];
            var parts = (text ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 3) return false;
            for (int i = 0; i < 3; i++)
                if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out values[i]) ||
                    double.IsNaN(values[i]) || double.IsInfinity(values[i]) || Math.Abs(values[i]) > 1e9) return false;
            return true;
        }

        // Valve's dmxconvert -oe keyvalues2 output stores the saved view as a position
        // and a look-at point. It does not expose the live, unsaved Hammer camera.
        public static bool TryReadText(string text, out string position, out string angles)
        {
            position = angles = null;
            if (text == null) return false;
            var camera = Regex.Match(text, "\"defaultcamera\"\\s+\"CStoredCamera\"\\s*\\{(?<body>[^{}]*)\\}", RegexOptions.CultureInvariant);
            if (!camera.Success) return false;
            string body = camera.Groups["body"].Value;
            var p = Regex.Match(body, "\"position\"\\s+\"vector3\"\\s+\"([^\"]+)\"");
            var target = Regex.Match(body, "\"lookat\"\\s+\"vector3\"\\s+\"([^\"]+)\"");
            double[] from, to;
            if (!p.Success || !target.Success || !TryValues(p.Groups[1].Value, out from) || !TryValues(target.Groups[1].Value, out to)) return false;
            double x = to[0] - from[0], y = to[1] - from[1], z = to[2] - from[2];
            if (x * x + y * y + z * z < 1e-12) return false;
            double pitch = -Math.Atan2(z, Math.Sqrt(x * x + y * y)) * 180 / Math.PI;
            double yaw = Math.Atan2(y, x) * 180 / Math.PI;
            TryVector(p.Groups[1].Value, out position);
            angles = pitch.ToString("0.######", CultureInfo.InvariantCulture) + " " + yaw.ToString("0.######", CultureInfo.InvariantCulture) + " 0";
            return true;
        }
    }

    internal sealed class EnginePlan
    {
        public string Exe, WorkingDirectory, Addon, MapName, Target;
        public string Issue { get; private set; }
        public bool BringToFront { get; private set; }
        private readonly List<string[]> commands = new List<string[]>();
        private string[] arguments = new string[0];
        public string ConsoleCommands { get { return string.Join(Environment.NewLine, commands.Select(c => string.Join(" ", c.Select(ConsoleQuote)))); } }
        public string MapCommand { get { return commands.Count == 0 ? "" : string.Join(" ", commands[0].Select(ConsoleQuote)); } }
        public string AfterLoadCommands { get { return string.Join(Environment.NewLine, commands.Skip(1).Select(c => string.Join(" ", c.Select(ConsoleQuote)))); } }
        public string Arguments { get { return string.Join(" ", arguments.Select(ArgumentQuote)); } }
        public string Command { get { return BuildPlan.Quote(Exe) + " " + Arguments; } }
        public ProcessStartInfo StartInfo { get { return new ProcessStartInfo(Exe, Arguments) { WorkingDirectory = WorkingDirectory, UseShellExecute = false }; } }

        private static string L(string en, string zh) { return Localization.T(en, zh); }
        private static string ConsoleQuote(string value)
        {
            return value.Length > 0 && !value.Any(c => char.IsWhiteSpace(c) || c == ';' || c == '"') ? value : "\"" + value.Replace("\"", "\\\"") + "\"";
        }
        private static string ArgumentQuote(string value)
        {
            // Semicolons are meaningful to the engine console even without a shell.
            if (value.IndexOf(';') >= 0 && !value.Any(c => char.IsWhiteSpace(c) || c == '"'))
                return "\"" + Regex.Replace(value, @"\\+\z", m => m.Value + m.Value) + "\"";
            return BuildPlan.Quote(value);
        }

        public static EnginePlan Create(ToolInstall tools, BuildPlan build, EngineOptions options)
        {
            var plan = new EnginePlan { BringToFront = options.BringToFront };
            if (tools == null || !tools.Cs2)
                return plan.Fail("Engine actions require a CS2 installation.", "引擎操作需要指定 CS2 安装。");
            plan.Exe = Path.Combine(tools.Bin, "cs2.exe");
            plan.WorkingDirectory = tools.Bin;
            if (build == null || build.FileList || !Paths.IgnoreCase.Equals(Path.GetExtension(build.Input), ".vmap"))
                return plan.Fail("Run supports one .vmap, not a file list.", "运行需要单张 .vmap，不能使用文件清单。");
            string input = Paths.Absolute(build.Input);
            string relative = Paths.RelativeTo(tools.Content, input);
            string[] parts = (relative ?? "").Split('\\');
            int mapStart;
            if (parts.Length >= 4 && Paths.IgnoreCase.Equals(parts[0], "csgo_addons") && Paths.IgnoreCase.Equals(parts[2], "maps"))
            {
                plan.Addon = parts[1]; mapStart = 3;
            }
            else if (parts.Length >= 3 && Paths.IgnoreCase.Equals(parts[0], "csgo") && Paths.IgnoreCase.Equals(parts[1], "maps")) mapStart = 2;
            else return plan.Fail("Select a map below content/csgo/maps or content/csgo_addons/<addon>/maps.", "请选择 content/csgo/maps 或 content/csgo_addons/<插件>/maps 内的地图。");
            plan.MapName = Path.ChangeExtension(string.Join("/", parts.Skip(mapStart)), null);
            if (!AssetName(plan.MapName) || (plan.Addon != null && !AssetName(plan.Addon)))
                return plan.Fail("Map and addon names contain console control characters or invalid path components.", "地图或插件名称包含控制台控制字符或无效路径部分。");
            // map_workshop's arguments are ADDON then MAP, unlike the compiler input path.
            plan.commands.Add(plan.Addon == null ? new[] { "map", plan.MapName } : new[] { "map_workshop", plan.Addon, plan.MapName });
            if (options.BuildCubemaps) plan.commands.Add(new[] { "buildcubemaps" });
            // Captured from the installed Hammer Build Map console preview.
            if (options.CreateMinimap) plan.commands.Add(new[] { "minimap_create" });
            if (options.MatchCamera)
            {
                string position, angles;
                if (!EngineCamera.TryVector(options.CameraPosition, out position) || !EngineCamera.TryVector(options.CameraAngles, out angles))
                    return plan.Fail("Camera position and angles must each contain three finite numbers (X Y Z; pitch yaw roll).", "相机位置和角度均需三个有效数字（X Y Z；pitch yaw roll）。");
                plan.commands.Add(new[] { "sv_cheats", "1" });
                plan.commands.Add(new[] { "setpos_exact" }.Concat(position.Split(' ')).ToArray());
                plan.commands.Add(new[] { "setang_exact" }.Concat(angles.Split(' ')).ToArray());
            }
            string error;
            List<string[]> extras;
            if (!TryParseCommands(options.ExtraCommands, out extras, out error))
                return plan.Fail("Invalid console commands: " + error, "控制台命令无效：" + error);
            plan.commands.AddRange(extras);
            var args = new List<string> { "-steam", "-tools", "-console" };
            if (plan.Addon != null) args.AddRange(new[] { "-addon", plan.Addon });
            foreach (var c in plan.commands) { args.Add("+" + c[0]); args.AddRange(c.Skip(1)); }
            plan.arguments = args.ToArray();
            plan.Target = Paths.TargetVpk(tools, input, tools.Game);
            if (!Paths.IgnoreCase.Equals(Paths.OutputRoot(tools, build.Output), tools.Game))
                return plan.Fail("The output is outside the installed game. Use the game output folder before running; an older installed VPK will not be launched.", "输出不在游戏目录。请先使用游戏输出目录再运行，以免载入旧版 VPK。");
            if (!File.Exists(plan.Exe)) return plan.Fail("cs2.exe is missing.", "找不到 cs2.exe。");
            return plan;
        }

        private EnginePlan Fail(string en, string zh) { Issue = L(en, zh); return this; }
        private static bool AssetName(string name)
        {
            return !string.IsNullOrWhiteSpace(name) && !name.Any(c => char.IsControl(c) || c == ';' || c == '"' || c == '+' || c == '\\') &&
                name.Split('/').All(p => p.Length > 0 && p != "." && p != ".." && !p.StartsWith("-", StringComparison.Ordinal));
        }

        // Parse a console script into +command argv without invoking a shell or writing
        // autoexec.cfg. A quoted semicolon stays an argument, not a command separator.
        internal static bool TryParseCommands(string script, out List<string[]> parsed, out string error)
        {
            parsed = new List<string[]>(); error = null;
            var tokens = new List<string>(); var token = new StringBuilder();
            bool quoted = false, inToken = false;
            Action finishToken = () => { if (inToken) { tokens.Add(token.ToString()); token.Clear(); inToken = false; } };
            string source = (script ?? "") + "\n";
            for (int at = 0; at < source.Length; at++)
            {
                char c = source[at];
                if (c == '\0') { error = "NUL"; return false; }
                if (c == '\\' && at + 1 < source.Length && source[at + 1] == '"')
                { token.Append('"'); inToken = true; at++; continue; }
                if (c == '"') { quoted = !quoted; inToken = true; continue; }
                if (!quoted && (c == ';' || c == '\r' || c == '\n'))
                {
                    finishToken();
                    if (tokens.Count > 0)
                    {
                        if (!Regex.IsMatch(tokens[0], "^[A-Za-z_][A-Za-z0-9_]*$") || tokens.Skip(1).Any(t => t.StartsWith("+", StringComparison.Ordinal)))
                        { error = tokens[0] + " (unexpected +command argument)"; return false; }
                        parsed.Add(tokens.ToArray()); tokens.Clear();
                    }
                }
                else if (!quoted && char.IsWhiteSpace(c)) finishToken();
                else { if (c == '\r' || c == '\n') { error = "Unclosed quote / 引号未闭合"; return false; } token.Append(c); inToken = true; }
            }
            if (quoted) { error = "Unclosed quote / 引号未闭合"; return false; }
            return true;
        }
    }

    internal sealed class EngineLaunchResult
    {
        public bool Started, ExistingProcess, Foreground;
        public int ProcessId;
        public string Message, ConsoleCommands, MapCommand, AfterLoadCommands;
    }

    internal static class EngineLauncher
    {
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr window, int command);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint access, bool inheritHandle, int processId);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder name, ref int size);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);

        internal static bool MatchesExecutable(string expected, string actual)
        {
            string left = Paths.Absolute(expected), right = Paths.Absolute(actual);
            return left != null && right != null && Paths.IgnoreCase.Equals(left, right);
        }

        private static string ExecutablePath(Process process)
        {
            // PROCESS_QUERY_LIMITED_INFORMATION works when a 32-bit GUI examines the
            // 64-bit engine; Process.MainModule does not reliably support that case.
            IntPtr handle = OpenProcess(0x1000, false, process.Id);
            if (handle == IntPtr.Zero) return null;
            try
            {
                var path = new StringBuilder(32768);
                int size = path.Capacity;
                return QueryFullProcessImageName(handle, 0, path, ref size) ? path.ToString() : null;
            }
            finally { CloseHandle(handle); }
        }

        public static async Task<EngineLaunchResult> LaunchAsync(EnginePlan plan)
        {
            if (plan == null || plan.Issue != null) throw new InvalidOperationException(plan == null ? "No engine plan." : plan.Issue);
            if (!File.Exists(plan.Target)) throw new FileNotFoundException(Localization.T("Compile this map into the game folder before running.", "请先将这张地图编译到游戏目录再运行。"), plan.Target);
            // Starting a second cs2.exe does not reliably deliver a map command to a
            // running Workshop Tools instance. Expose this state instead of reporting success.
            var existing = Process.GetProcessesByName("cs2");
            try
            {
                Process matched = null;
                bool foreign = false, unknown = false;
                foreach (var candidate in existing)
                {
                    try
                    {
                        if (candidate.HasExited) continue;
                        string path = ExecutablePath(candidate);
                        if (path == null) { if (!candidate.HasExited) unknown = true; }
                        else if (MatchesExecutable(plan.Exe, path))
                        {
                            if (matched == null || candidate.MainWindowHandle != IntPtr.Zero) matched = candidate;
                        }
                        else foreign = true;
                    }
                    catch (InvalidOperationException) { }
                    catch (System.ComponentModel.Win32Exception) { unknown = true; }
                }
                if (matched != null)
                {
                    return new EngineLaunchResult { ExistingProcess = true, ProcessId = matched.Id,
                        Foreground = plan.BringToFront && BringForward(matched),
                        ConsoleCommands = plan.ConsoleCommands, MapCommand = plan.MapCommand, AfterLoadCommands = plan.AfterLoadCommands,
                        Message = Localization.T("CS2 is already running. Run the map command in that instance, then run the remaining commands after the map loads. No commands were sent.", "CS2 已在运行。请先在现有控制台执行地图命令，待地图加载后再执行后续命令。本次尚未发送命令。") };
                }
                if (foreign || unknown)
                    return new EngineLaunchResult { Message = unknown
                        ? Localization.T("A running CS2 process could not be matched to this installation. Close it before running this map. No window was activated and no commands were sent.", "无法确认正在运行的 CS2 属于此安装。请关闭后再运行地图。本次未前置窗口，也未发送命令。")
                        : Localization.T("CS2 from a different installation is running. Close it before running this installation's map. No window was activated and no commands were sent.", "其他安装目录的 CS2 正在运行。请关闭后再运行此安装的地图。本次未前置窗口，也未发送命令。") };
            }
            finally { foreach (var p in existing) p.Dispose(); }
            using (var game = Process.Start(plan.StartInfo))
            {
                if (game == null) throw new InvalidOperationException("Could not start CS2.");
                int id = game.Id;
                bool foreground = false;
                for (int i = 0; i < 20; i++)
                {
                    await Task.Delay(250);
                    game.Refresh();
                    if (game.HasExited) return new EngineLaunchResult { ProcessId = id, Message = Localization.T("CS2 exited during startup (exit ", "CS2 在启动时退出（退出码 ") + game.ExitCode + ")." };
                    if (game.MainWindowHandle != IntPtr.Zero)
                    {
                        if (plan.BringToFront) foreground = BringForward(game);
                        break;
                    }
                }
                return new EngineLaunchResult { Started = true, ProcessId = id, Foreground = foreground,
                    ConsoleCommands = plan.ConsoleCommands, MapCommand = plan.MapCommand, AfterLoadCommands = plan.AfterLoadCommands,
                    Message = Localization.T("CS2 started and startup commands were requested. Map loading and after-load actions have not been confirmed. If an action runs before loading finishes, run its After load commands again once the map is ready.", "CS2 已启动并请求启动命令，尚未确认地图加载和后续操作完成。如果后续操作早于加载完成，请待地图就绪后再次执行「加载后命令」。") };
            }
        }

        private static bool BringForward(Process game)
        {
            try
            {
                game.Refresh();
                IntPtr window = game.MainWindowHandle;
                if (window == IntPtr.Zero) return false;
                ShowWindowAsync(window, 9);
                return SetForegroundWindow(window);
            }
            catch (InvalidOperationException) { return false; }
            catch (System.ComponentModel.Win32Exception) { return false; }
        }
    }
}
