using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace CS2MapCompiler
{
    internal enum Preset { World, Fast, Standard, Final, Entities, Custom, Full }

    internal sealed class BuildOptions
    {
        public HashSet<string> Flags = new HashSet<string>(StringComparer.Ordinal);
        public int Threads = Math.Max(1, Math.Min(4, Environment.ProcessorCount));
        public int AudioThreads = Math.Max(1, Math.Min(4, Environment.ProcessorCount));
        public int Resolution = 1024, Quality;
        public bool Has(string key) { return Flags.Contains(key); }
        public void Set(string key, bool enabled) { if (enabled) Flags.Add(key); else Flags.Remove(key); }

        public void Apply(Preset preset, ToolInstall tools)
        {
            if (preset == Preset.Custom) return;
            Flags.Clear();
            Flags.UnionWith(new[] { "compression", "noiseremoval" });
            Resolution = preset == Preset.Final ? 2048 : 1024;
            Quality = preset == Preset.Final ? 2 : preset == Preset.Standard || preset == Preset.Full ? 1 : 0;
            if (preset == Preset.Entities) { Flags.Add("entsOnly"); return; }
            Flags.Add("buildworld");
            if (preset == Preset.World) return;
            Flags.UnionWith(new[] { "buildPhys", "settlephys" });
            if (preset == Preset.Fast)
            {
                Flags.Add(tools != null && tools.Mod == "dota" ? "gridNav" : "buildNav");
                return;
            }
            Flags.UnionWith(new[] { "buildVis", "buildNav", "genLightmaps", "builddynamicsurfaceeffects", "saReverb", "baPaths" });
            if (preset == Preset.Full || preset == Preset.Final) Flags.Add("rebakesurfacegraph");
            if (tools == null || !tools.Legacy) Flags.Add("bakeCustom");
            if (tools != null && tools.Mod == "deskjob") Flags.Remove("genLightmaps");
            if (tools != null && tools.Mod == "dota")
            {
                Flags.ExceptWith(new[] { "genLightmaps", "buildNav", "saReverb", "baPaths", "bakeCustom" });
                Flags.Add("gridNav");
            }
        }

        public bool HasStage { get { return Flags.Overlaps(new[] { "buildworld", "entsOnly", "genLightmaps", "buildPhys", "buildVis", "buildNav", "gridNav", "saReverb", "baPaths", "bakeCustom" }); } }
    }

    internal sealed class BuildPlan
    {
        public string Exe, WorkingDirectory, Target, Input, Output;
        private string[] tokens;
        public bool HammerLog { get; private set; }
        public string Arguments { get { return ArgumentsFor(Output ?? "<output>"); } }

        internal string ArgumentsFor(string actualOutput)
        {
            return (HammerLog ? "-html " : "") + string.Join(" ", tokens.Concat(new[] { actualOutput }).Select(Quote));
        }

        private static string PowerShellLiteral(string value)
        {
            return "'" + value.Replace("'", "''") + "'";
        }

        // The GUI requests Hammer colors. An exported PowerShell build uses readable terminal output.
        public string ClipboardCommand()
        {
            string call = "& " + PowerShellLiteral(Exe) + " " + string.Join(" ", tokens.Select(token =>
                Regex.IsMatch(token, @"^[a-zA-Z0-9_.-]+$") ? token : PowerShellLiteral(token)));
            if (!OutputDrive.Needed(Output)) return call + " " + PowerShellLiteral(Output ?? "<output>");
            return "$out = " + PowerShellLiteral(Output) + "\r\n" +
                "[void][IO.Directory]::CreateDirectory($out)\r\n" +
                "$drive = 90..68 | ForEach-Object { ([char]$_).ToString() + ':' } | Where-Object { $_ -notin ([IO.Directory]::GetLogicalDrives().TrimEnd('\\')) } | Select-Object -First 1\r\n" +
                "if (!$drive) { throw 'No free drive letter' }\r\n" +
                "$subst = Join-Path ([Environment]::SystemDirectory) 'subst.exe'\r\n" +
                "& $subst $drive $out\r\nif ($LASTEXITCODE -ne 0) { throw 'Could not map the output folder' }\r\n" +
                "try { " + call + " ($drive + '\\'); $rc = $LASTEXITCODE } finally { & $subst $drive /D }\r\n$global:LASTEXITCODE = $rc";
        }
        public bool FileList;
        public string Command { get { return Quote(Exe) + " " + Arguments; } }

        // The framework ProcessStartInfo accepts one Windows argument string. Double trailing
        // backslashes before a closing quote, including for a volume root containing spaces.
        internal static string Quote(string value)
        {
            if (!string.IsNullOrEmpty(value) && !value.Any(c => char.IsWhiteSpace(c) || c == '"')) return value;
            string escaped = Regex.Replace(value ?? "", "(\\\\*)\"", m => new string('\\', 2 * m.Groups[1].Length + 1) + "\"");
            return "\"" + Regex.Replace(escaped, @"\\+\z", m => m.Value + m.Value) + "\"";
        }

        public static BuildPlan Create(ToolInstall tools, string map, string output, BuildOptions o)
        {
            bool legacy = tools != null && tools.Legacy;
            bool cs2 = tools == null || tools.Cs2;
            bool list = Paths.IgnoreCase.Equals(Path.GetExtension(map ?? ""), ".txt");
            var a = new List<string> { "-threads", o.Threads.ToString(CultureInfo.InvariantCulture), "-fshallow", "-maxtextureres", "256", "-unbufferedio", "-noassert", "-retail", "-nop4" };
            if (tools != null) a.AddRange(new[] { "-game", tools.ModPath });
            a.Add(list ? "-filelist" : "-i");
            a.Add(map ?? "<map.vmap>");
            if (o.Has("entsOnly")) a.AddRange(new[] { "-entities", "-skipauxfiles", "-nolightmaps" });
            else
            {
                if (o.Has("buildworld"))
                {
                    a.Add("-world");
                    if (!o.Has("settlephys")) a.Add("-nosettle");
                    if (!o.Has("builddynamicsurfaceeffects")) a.Add("-skipauxfiles");
                    else if (o.Has("rebakesurfacegraph")) a.Add("-rebake_surfacegraph");
                    if (o.Has("debugVisGeo")) a.Add("-debugvisgeo");
                    if (o.Has("onlyBaseTileMesh")) a.Add("-tileMeshBaseGeometry");
                    if (o.Has("buildDeformables")) a.AddRange(new[] { "-deformables", "forced" });
                }
                if (o.Has("genLightmaps"))
                {
                    a.Add("-bakelighting");
                    if (legacy) a.Add("-vrad3");
                    else if (!cs2 && o.Has("cpu")) a.Add("-lightmapcpu");
                    a.AddRange(new[] { "-lightmapMaxResolution", o.Resolution.ToString(CultureInfo.InvariantCulture), "-lightmapVRadQuality", o.Quality.ToString(CultureInfo.InvariantCulture) });
                    if (!cs2) a.AddRange(new[] { "-lightmapDoWeld", "-lightmapLocalCompile" });
                    if (!o.Has("noiseremoval")) a.Add("-lightmapDisableFiltering");
                    if (legacy) a.AddRange(new[] { "-lightmapCompressionDisabled", o.Has("compression") ? "0" : "1" });
                    else if (!o.Has("compression")) a.Add("-lightmapCompressionDisabled");
                    if (o.Has("noLightCalc")) a.Add("-disableLightingCalculations");
                    if (o.Has("useDeterCharts")) a.Add("-lightmapDeterministicCharts");
                    if (!legacy && o.Has("vrad3LargeSize")) a.Add("-vrad3LargeBlockSize");
                    if (o.Has("traceDebug")) a.Add("-write_debug_path_trace_scene_info");
                }
                if (o.Has("buildPhys"))
                {
                    a.Add("-phys");
                    if (!legacy && o.Has("legacyCollision")) a.Add("-legacycompilecollisionmesh");
                }
                if (o.Has("buildVis")) a.Add("-vis");
                if (o.Has("buildNav")) { a.Add("-nav"); if (o.Has("navDbg")) a.Add("-navdbg"); }
                if (tools != null && tools.Mod == "dota" && o.Has("gridNav")) a.Add("-gridnav");
                if (o.Has("saReverb")) a.Add("-sareverb");
                if (o.Has("baPaths")) a.Add("-sapaths");
                string audio = o.AudioThreads.ToString(CultureInfo.InvariantCulture);
                if (!legacy && (o.Has("saReverb") || o.Has("baPaths"))) a.AddRange(new[] { "-sareverb_threads", audio });
                if (!legacy && o.Has("bakeCustom")) a.AddRange(new[] { "-sacustomdata", "-sacustomdata_threads", audio });
                if (!legacy && o.Has("strictAudio") && (o.Has("saReverb") || o.Has("baPaths") || o.Has("bakeCustom"))) a.Add("-sabakestrictmode");
                if (!o.Has("genLightmaps")) a.Add("-nolightmaps");
            }
            if (o.Has("vconsole")) a.AddRange(new[] { "-vconsole", "-vconport", "29000" });
            if (o.Has("stats")) a.AddRange(cs2 ? new[] { "+resourcecompiler_log_compile_stats", "1" } : new[] { "-resourcecompiler_log_compile_stats" });
            if (o.Has("schemaOverride")) a.Add("-danger_mode_ignore_schema_mismatches");
            if (o.Has("verbose")) a.Add("-v");
            if (o.Has("consoleLog")) a.Add("-consolelog");
            a.Add("-outroot");
            return new BuildPlan { Exe = tools == null ? "resourcecompiler.exe" : tools.Compiler, WorkingDirectory = tools == null ? null : tools.Bin,
                HammerLog = tools != null && tools.Cs2, Input = map, Output = output, FileList = list, Target = Paths.TargetVpk(tools, map, output), tokens = a.ToArray() };
        }
    }
}
