using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace CS2MapCompiler
{
    internal static class Paths
    {
        public static readonly StringComparer IgnoreCase = StringComparer.OrdinalIgnoreCase;

        public static string Absolute(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            try
            {
                string path = Environment.ExpandEnvironmentVariables(value.Trim().Trim('"')).Replace('/', '\\');
                if (!Regex.IsMatch(path, @"^(?:[A-Za-z]:\\|\\\\[^\\]+\\[^\\]+(?:\\|$))") ||
                    path.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || path.IndexOfAny(new[] { '*', '?', '<', '>', '|', '"' }) >= 0 ||
                    path.IndexOf(':', 2) >= 0) return null;
                path = Path.GetFullPath(path);
                return path.Length > Path.GetPathRoot(path).Length ? path.TrimEnd('\\') : path;
            }
            catch (Exception ex) when (ex is ArgumentException || ex is IOException || ex is NotSupportedException || ex is System.Security.SecurityException) { return null; }
        }

        public static string RelativeTo(string root, string path)
        {
            if (root == null || path == null) return null;
            string prefix = root.TrimEnd('\\') + "\\";
            return path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? path.Substring(prefix.Length) : null;
        }

        public static string OutputRoot(ToolInstall tools, string custom)
        {
            string path = Absolute(custom);
            if (tools == null || path == null) return path;
            if (IgnoreCase.Equals(tools.Root, path)) return tools.Game;
            string relative = RelativeTo(tools.Game, path);
            if (relative != null)
            {
                string first = relative.Split('\\')[0];
                if (IgnoreCase.Equals(first, tools.Mod) || IgnoreCase.Equals(first, tools.Mod + "_addons")) return tools.Game;
            }
            return path;
        }

        public static string TargetVpk(ToolInstall tools, string input, string output)
        {
            if (tools == null || input == null || output == null || !IgnoreCase.Equals(Path.GetExtension(input), ".vmap")) return null;
            string relative = RelativeTo(tools.Content, input);
            if (string.IsNullOrEmpty(relative)) return null;
            string[] parts = relative.Split('\\');
            // Hammer also compiles VMAPs in prefab and other content subfolders.
            // The packer mirrors the entire content-relative path below -outroot.
            if (parts.Length < 2 || (parts[0].EndsWith("_addons", StringComparison.OrdinalIgnoreCase) && parts.Length < 3)) return null;
            return Path.Combine(output, Path.ChangeExtension(relative, ".vpk"));
        }
    }

    internal sealed class ToolInstall
    {
        public readonly string Root, Mod;
        public string Game { get { return Path.Combine(Root, "game"); } }
        public string Content { get { return Path.Combine(Root, "content"); } }
        public string Bin { get { return Path.Combine(Game, "bin", "win64"); } }
        public string Compiler { get { return Path.Combine(Bin, "resourcecompiler.exe"); } }
        public string ModPath { get { return Path.Combine(Game, Mod); } }
        public bool Ready { get { return File.Exists(Compiler) && File.Exists(Path.Combine(ModPath, "gameinfo.gi")); } }
        public bool Cs2 { get { return Mod == "csgo"; } }
        public bool Legacy { get { return Mod == "hlvr" || Mod == "steamtours" || Mod == "deskjob" || Mod == "core"; } }
        public string Version { get; private set; }

        private ToolInstall(string root, string mod)
        {
            Root = root; Mod = mod;
            var match = Regex.Match(ReadConfig(Path.Combine(ModPath, "steam.inf")), @"(?im)^PatchVersion=([^\r\n]+)");
            Version = match.Success ? match.Groups[1].Value.Trim() : "";
        }

        private static string ReadConfig(string file)
        {
            try { return File.Exists(file) ? File.ReadAllText(file) : ""; }
            catch (UnauthorizedAccessException) { return ""; }
            catch (IOException) { return ""; }
        }

        private static readonly string[][] Games = {
            new[] { "cs2.exe", "csgo" }, new[] { "dota2.exe", "dota" }, new[] { "hlvr.exe", "hlvr" },
            new[] { "project8.exe", "citadel" }, new[] { "deadlock.exe", "citadel" }, new[] { "primelock.exe", "citadel" },
            new[] { "hlx.exe", "hlx" }, new[] { "hl3.exe", "hl3" }, new[] { "steamtours.exe", "steamtours" },
            new[] { "deskjob.exe", "deskjob" }, new[] { "vr.exe", "core" }
        };

        private static ToolInstall AtRoot(string root, bool cs2Only)
        {
            var bin = Path.Combine(root, "game", "bin", "win64");
            if (!Directory.Exists(bin)) return null;
            foreach (var item in Games)
                if ((!cs2Only || item[1] == "csgo") && File.Exists(Path.Combine(bin, item[0]))) return new ToolInstall(root, item[1]);
            return null;
        }

        public static ToolInstall FromSelection(string selection)
        {
            string path = Paths.Absolute(selection);
            if (path == null) return null;
            if (File.Exists(path)) path = Path.GetDirectoryName(path);
            if (!Directory.Exists(path)) return null;
            for (var folder = new DirectoryInfo(path); folder != null; folder = folder.Parent)
            {
                var install = AtRoot(folder.FullName, false);
                if (install != null) return install;
            }
            return null;
        }

        internal static ToolInstall Find(IEnumerable<string> libraries)
        {
            var roots = libraries.Select(Paths.Absolute).Where(p => p != null).Distinct(Paths.IgnoreCase).ToList();
            var candidates = new List<string>();
            foreach (string library in roots)
            {
                string apps = Path.Combine(library, "steamapps");
                var match = Regex.Match(ReadConfig(Path.Combine(apps, "appmanifest_730.acf")), "\"installdir\"\\s*\"([^\"]+)\"", RegexOptions.IgnoreCase);
                if (match.Success)
                {
                    string name = match.Groups[1].Value;
                    if (name != "." && name != ".." && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0) candidates.Add(Path.Combine(apps, "common", name));
                }
            }
            ToolInstall fallback = null;
            var seen = new HashSet<string>(Paths.IgnoreCase);
            foreach (var path in candidates.Concat(CommonFolders(roots)))
            {
                if (!seen.Add(path)) continue;
                var install = AtRoot(path, true);
                if (install == null) continue;
                if (install.Ready) return install;
                if (fallback == null) fallback = install;
            }
            return fallback;
        }

        private static IEnumerable<string> CommonFolders(IEnumerable<string> roots)
        {
            foreach (var root in roots)
            {
                string common = Path.Combine(root, "steamapps", "common");
                string[] dirs;
                try { dirs = Directory.Exists(common) ? Directory.GetDirectories(common) : new string[0]; }
                catch (IOException) { continue; }
                catch (UnauthorizedAccessException) { continue; }
                foreach (var dir in dirs) yield return dir;
            }
        }

        internal static IEnumerable<string> LibraryPaths(string steam)
        {
            yield return steam;
            foreach (string sub in new[] { "steamapps", "config" })
            {
                var vdf = ReadConfig(Path.Combine(steam, sub, "libraryfolders.vdf"));
                foreach (Match m in Regex.Matches(vdf, @"(?im)^\s*""(?:path|\d+)""\s+""([^""\r\n]+)"""))
                {
                    var library = Paths.Absolute(m.Groups[1].Value.Replace(@"\\", @"\"));
                    if (library != null) yield return library;
                }
            }
        }

        public static ToolInstall Detect()
        {
            var steamRoots = new List<string>();
            foreach (string hive in new[] { @"HKEY_CURRENT_USER\Software\Valve\Steam", @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", @"HKEY_LOCAL_MACHINE\SOFTWARE\Valve\Steam" })
            {
                try { steamRoots.Add(Registry.GetValue(hive, hive.Contains("CURRENT_USER") ? "SteamPath" : "InstallPath", null) as string); }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.Security.SecurityException) { }
            }
            steamRoots.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam"));
            var libs = steamRoots.Select(Paths.Absolute).Where(Directory.Exists).Distinct(Paths.IgnoreCase).SelectMany(LibraryPaths).ToList();
            foreach (DriveInfo d in DriveInfo.GetDrives())
                if (d.DriveType == DriveType.Fixed) libs.Add(Path.Combine(d.Name, "SteamLibrary"));
            return Find(libs);
        }
    }
}
