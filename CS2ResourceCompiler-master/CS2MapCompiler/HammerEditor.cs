using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace CS2MapCompiler
{
    internal sealed class HammerFocusResult
    {
        public bool Found { get; internal set; }
        public bool Focused { get; internal set; }
        public bool ExactPath { get; internal set; }
        internal string Chinese, English;
        public string Message(bool chinese) { return chinese ? Chinese : English; }
    }

    internal static class HammerEditor
    {
        private delegate bool WindowCallback(IntPtr window, IntPtr data);
        [DllImport("user32.dll")] private static extern bool EnumWindows(WindowCallback callback, IntPtr data);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr window, int command);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextLength(IntPtr window);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, StringBuilder text, int max);

        internal static bool MatchesMapTitle(string title, string map)
        {
            string absolute = Paths.Absolute(map);
            if (string.IsNullOrEmpty(title) || absolute == null || !Regex.IsMatch(title, @"\bHammer\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) return false;
            string normalized = title.Replace('/', '\\');
            if (ContainsMapPath(normalized, absolute)) return true;
            // A title exposing a different absolute path must not match merely because the
            // basename happens to be the same in another addon.
            if (Regex.IsMatch(normalized, @"[A-Za-z]:\\|\\\\[^\\\s]+\\")) return false;
            string name = Path.GetFileNameWithoutExtension(absolute);
            return Regex.IsMatch(title, @"(?<![\p{L}\p{N}_.])" + Regex.Escape(name) + @"(?:\.vmap)?(?=$|[\s*()\[\]—-])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        private static bool ContainsMapPath(string title, string map)
        {
            return Regex.IsMatch(title, @"(?<![\p{L}\p{N}_])" + Regex.Escape(map) + @"(?=$|[\s*()\[\]""—-])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        public static HammerFocusResult FocusExisting(string map)
        {
            string absolute = Paths.Absolute(map);
            var install = absolute == null ? null : ToolInstall.FromSelection(absolute);
            if (install == null || !install.Cs2) return Missing();
            string executable = Path.Combine(install.Bin, "cs2.exe");
            var matches = new List<Tuple<IntPtr, string>>();
            EnumWindows((window, _) =>
            {
                if (!IsWindowVisible(window)) return true;
                int length = GetWindowTextLength(window);
                if (length == 0) return true;
                var title = new StringBuilder(length + 1);
                GetWindowText(window, title, title.Capacity);
                if (!MatchesMapTitle(title.ToString(), absolute)) return true;
                uint id;
                GetWindowThreadProcessId(window, out id);
                try
                {
                    using (var process = Process.GetProcessById((int)id))
                    {
                        if (Paths.IgnoreCase.Equals(process.MainModule.FileName, executable)) matches.Add(Tuple.Create(window, title.ToString()));
                    }
                }
                catch (Exception ex) when (ex is Win32Exception || ex is InvalidOperationException || ex is ArgumentException || ex is System.Security.SecurityException) { }
                return true;
            }, IntPtr.Zero);
            if (matches.Count == 0) return Missing();
            if (matches.Count > 1) return new HammerFocusResult {
                Found = true,
                Chinese = "找到多个与地图同名的 Hammer 窗口。请手动切换到正确地图，再打开 Build Map → Check Now / View Issues。",
                English = "Multiple Hammer windows match this map name. Switch to the correct map and open Build Map → Check Now / View Issues."
            };
            IntPtr target = matches[0].Item1;
            bool exact = ContainsMapPath(matches[0].Item2.Replace('/', '\\'), absolute);
            if (IsIconic(target)) ShowWindowAsync(target, 9);
            SetForegroundWindow(target);
            bool focused = GetForegroundWindow() == target;
            return new HammerFocusResult {
                Found = true, Focused = focused, ExactPath = exact,
                Chinese = focused
                    ? (exact ? "已切换到该地图的 Hammer 窗口。" : "已切换到与所选地图同名的 Hammer 窗口；窗口标题未显示完整路径，请核对当前地图。") + " 使用 F9 打开 Build Map，再点击 Check Now / View Issues。"
                    : "找到了匹配的 Hammer 窗口，但 Windows 未允许前置。请手动切换，使用 F9 → Check Now / View Issues。",
                English = focused
                    ? (exact ? "Focused the Hammer window for this map. " : "Focused a Hammer window with the same map name; its title does not expose the full path, so verify the active map. ") + "Press F9 for Build Map, then use Check Now / View Issues."
                    : "A matching Hammer window was found, but Windows did not bring it to the foreground. Switch manually and use F9 → Check Now / View Issues."
            };
        }

        private static HammerFocusResult Missing()
        {
            return new HammerFocusResult {
                Chinese = "未找到该安装中匹配的 Hammer 地图窗口。请从 CS2 Workshop Tools 打开所选地图，按 F9，然后使用 Check Now / View Issues 完成原生检查。",
                English = "No matching Hammer map window was found in this installation. Open the selected map in CS2 Workshop Tools, press F9, then use Check Now / View Issues for the native check."
            };
        }
    }
}
