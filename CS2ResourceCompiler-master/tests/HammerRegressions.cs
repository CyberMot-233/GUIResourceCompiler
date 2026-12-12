using System;
using System.IO;
using System.Linq;
using CS2MapCompiler;

internal static class HammerRegressions
{
    public static void Run(Action<bool, string> check, string temp)
    {
        string folder = Path.Combine(temp, "hammer-preflight");
        Directory.CreateDirectory(folder);
        string settings = Path.Combine(folder, "settings.txt");
        File.WriteAllText(settings, "<!-- kv3 encoding:text -->\n{\nOther = { BuildMapWorld_2 = false }\n// BuildMap = { BuildMapEntities = true }\nBuildMap = {\nBuildMapWorld_2 = true\nBuildMapPhysics = false\nBuildMapEntities = false\nBakedLightingQuality = 2\nLightMapResolution = 2048\nBuildMapPresetSetting = 2\nNested = { BuildMapNav = true }\n}\n}");
        var options = new BuildOptions();
        options.Set("buildPhys", true); options.Set("compression", true); options.Set("buildNav", false);
        int imported = HammerSettings.Import(settings, options);
        check(imported == 5 && options.Has("buildworld") && !options.Has("buildPhys") && !options.Has("entsOnly") && options.Quality == 2 && options.Resolution == 2048,
            "Hammer import uses only direct, supported BuildMap properties");
        check(options.Has("compression") && !options.Has("buildNav"), "Absent and nested Hammer properties do not reset existing settings");
        File.WriteAllText(settings, "{ BuildMap = { LightMapResolution = -1 BakedLightingQuality = 99 BuildMapWorld_2 = maybe } }");
        check(HammerSettings.Import(settings, options) == 0 && options.Resolution == 2048 && options.Quality == 2 && options.Has("buildworld"), "Invalid saved Hammer values preserve usable settings");
        File.WriteAllText(settings, "{ BuildMap = { BuildMapWorld_2 = false");
        bool malformed = false;
        try { HammerSettings.Import(settings, options); } catch (InvalidDataException) { malformed = true; }
        check(malformed && options.Has("buildworld"), "Incomplete Hammer blocks do not partially change options");

        string install = Path.Combine(folder, "game-install");
        string bin = Path.Combine(install, "game", "bin", "win64");
        Directory.CreateDirectory(bin);
        File.WriteAllText(Path.Combine(bin, "cs2.exe"), "");
        File.WriteAllText(Path.Combine(bin, "resourcecompiler.exe"), "");
        string mod = Path.Combine(install, "game", "csgo");
        Directory.CreateDirectory(mod);
        File.WriteAllText(Path.Combine(mod, "gameinfo.gi"), "");
        var tools = ToolInstall.FromSelection(bin);
        string map = Path.Combine(install, "content", "csgo_addons", "test", "maps", "map.vmap");
        Directory.CreateDirectory(Path.GetDirectoryName(map));
        File.WriteAllText(map, "<!-- dmx encoding binary 9 format vmap 40 -->\0test fixture");
        string output = Path.Combine(folder, "future", "game");
        var result = MapPreflight.Check(tools, map, output);
        check(!result.HasErrors && result.MapCount == 1 && result.Issues.Any(i => i.Code == "coverage") && result.Issues.Any(i => i.Code == "output.create"), "Valid VMAP preflight reports its limits and a future output folder without failing");
        check(!Directory.Exists(output), "Preflight does not create or modify output directories");
        check(result.Text(true).Contains("预检") && result.Text(false).Contains("Preflight"), "Preflight issues support both interface languages");

        string invalid = Path.Combine(Path.GetDirectoryName(map), "invalid.vmap");
        File.WriteAllText(invalid, "not a map");
        check(MapPreflight.Check(tools, invalid, output).Issues.Any(i => i.Code == "map.header" && i.Severity == PreflightSeverity.Error), "Invalid VMAP headers are blocking input errors");
        string blocker = Path.Combine(folder, "file-output");
        File.WriteAllText(blocker, "preserve me");
        check(MapPreflight.Check(tools, map, Path.Combine(blocker, "child")).Issues.Any(i => i.Code == "output.file"), "A file in an output parent path is detected");
        string list = Path.Combine(folder, "maps.txt");
        File.WriteAllText(list, "\"" + map + "\"\n" + map + "\nrelative.vmap\n");
        result = MapPreflight.Check(tools, list, output);
        check(!result.HasErrors && result.MapCount == 1 && result.Issues.Any(i => i.Code == "list.duplicate") && result.Issues.Any(i => i.Code == "list.uninspected"), "Batch preflight checks absolute maps and distinguishes duplicates and unresolved syntax");
        File.WriteAllText(list, "\n// empty\n");
        check(MapPreflight.Check(tools, list, output).Issues.Any(i => i.Code == "list.empty"), "Empty lists fail before launching the compiler");
        File.WriteAllText(list, map + "\n" + Path.Combine(Path.GetDirectoryName(map), "missing.vmap"));
        check(MapPreflight.Check(tools, list, output).Issues.Any(i => i.Code == "map.missing"), "Missing absolute map entries are reported individually");
        check(MapPreflight.Check(null, map, output).HasErrors, "Missing tools cannot pass preflight");
        check(MapPreflight.Check(tools, map, "bad\0output").Issues.Any(i => i.Code == "output.path"), "Invalid output does not escape preflight as a path exception");
        check(HammerEditor.MatchesMapTitle("Hammer - map.vmap *", map) && HammerEditor.MatchesMapTitle("Hammer - " + map, map), "Hammer title matching handles unsaved markers and complete paths");
        check(!HammerEditor.MatchesMapTitle("Build Map map.vmap", map) && !HammerEditor.MatchesMapTitle("Hammer - map_other.vmap", map), "Hammer focusing excludes build dialogs and similarly named maps");
        check(!HammerEditor.MatchesMapTitle("Hammer - C:\\other\\map.vmap", map), "A different absolute map path never matches by basename");
        check(!HammerEditor.MatchesMapTitle("Hammer - " + map + ".backup", map), "An absolute path prefix does not match a different file extension");
    }
}
