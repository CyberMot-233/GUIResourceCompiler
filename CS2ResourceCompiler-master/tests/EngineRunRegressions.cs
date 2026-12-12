using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CS2MapCompiler;

internal static class EngineRunRegressions
{
    internal static void Run(Action<bool, string> check, string temp)
    {
        string root = Path.Combine(temp, "Engine test install");
        string bin = Path.Combine(root, "game", "bin", "win64");
        Directory.CreateDirectory(bin);
        File.WriteAllText(Path.Combine(bin, "cs2.exe"), "");
        var tools = ToolInstall.FromSelection(root);
        string map = Path.Combine(tools.Content, "csgo_addons", "demo_addon", "maps", "nested", "different_map.vmap");
        var build = BuildPlan.Create(tools, map, tools.Game, new BuildOptions());
        var options = new EngineOptions();
        var plan = EnginePlan.Create(tools, build, options);
        check(plan.Issue == null && plan.ConsoleCommands.StartsWith("map_workshop demo_addon nested/different_map"), "Engine addon and nested map use distinct arguments in addon/map order");
        check(plan.ConsoleCommands.EndsWith("buildcubemaps") && plan.Arguments.Contains("-tools -console -addon demo_addon"), "Build-cubemap action and Workshop Tools launch are wired");
        check(plan.Target == Path.Combine(tools.Game, "csgo_addons", "demo_addon", "maps", "nested", "different_map.vpk"), "Engine target is exactly the installed map output");
        check(!plan.StartInfo.UseShellExecute && plan.StartInfo.WorkingDirectory == tools.Bin, "Engine launch avoids a shell and uses the installed binary directory");
        options.CreateMinimap = true;
        plan = EnginePlan.Create(tools, build, options);
        check(plan.Issue == null && plan.ConsoleCommands.EndsWith("buildcubemaps" + Environment.NewLine + "minimap_create") && plan.Arguments.Contains("+minimap_create"), "Minimap uses the command captured from the installed Hammer preview");
        check(plan.MapCommand == "map_workshop demo_addon nested/different_map" && plan.AfterLoadCommands == "buildcubemaps" + Environment.NewLine + "minimap_create", "Existing engines receive separate map and after-load command previews");
        options.CreateMinimap = false;
        var custom = BuildPlan.Create(tools, map, Path.Combine(temp, "export"), new BuildOptions());
        check(EnginePlan.Create(tools, custom, options).Issue != null, "Custom output cannot silently launch a stale game-folder VPK");
        var batch = BuildPlan.Create(tools, Path.Combine(temp, "list.txt"), tools.Game, new BuildOptions());
        check(EnginePlan.Create(tools, batch, options).Issue != null, "Engine run rejects a file list");
        var prefab = BuildPlan.Create(tools, map.Replace("\\maps\\", "\\prefabs\\"), tools.Game, new BuildOptions());
        check(EnginePlan.Create(tools, prefab, options).Issue != null, "Engine run does not treat prefabs as playable maps");
        var outside = BuildPlan.Create(tools, map.Replace("\\content\\", "\\content-old\\"), tools.Game, new BuildOptions());
        check(EnginePlan.Create(tools, outside, options).Issue != null, "Engine path mapping enforces the exact content boundary");
        var semicolon = BuildPlan.Create(tools, map.Replace("different_map", "different_map;quit"), tools.Game, new BuildOptions());
        check(EnginePlan.Create(tools, semicolon, options).Issue != null, "Map filenames cannot introduce extra console commands");
        var stock = BuildPlan.Create(tools, Path.Combine(tools.Content, "csgo", "maps", "test.vmap"), tools.Game, new BuildOptions());
        check(EnginePlan.Create(tools, stock, options).ConsoleCommands.StartsWith("map test"), "Stock maps use the map command without an addon");

        options.MatchCamera = true;
        options.CameraPosition = "1.25 -2 3";
        options.CameraAngles = "15 90 0";
        options.ExtraCommands = "echo \"hello world\"; sv_gravity 800\necho \"a;b\"";
        plan = EnginePlan.Create(tools, build, options);
        check(plan.Issue == null && plan.ConsoleCommands.Contains("setpos_exact 1.25 -2 3") && plan.ConsoleCommands.Contains("setang_exact 15 90 0"), "Camera coordinates use invariant, validated console numbers");
        check(plan.Arguments.Contains("+echo \"hello world\" +sv_gravity 800") && plan.Arguments.Contains("+echo \"a;b\"") && plan.ConsoleCommands.EndsWith("echo \"a;b\""), "Additional console commands preserve quoted spaces and semicolons");
        options.CameraAngles = "NaN 90 0";
        check(EnginePlan.Create(tools, build, options).Issue != null, "Non-finite camera input cannot create an invalid run plan");
        options.CameraAngles = "0 0 0;quit";
        check(EnginePlan.Create(tools, build, options).Issue != null, "Camera text cannot add console commands");
        options.MatchCamera = false;
        options.ExtraCommands = "echo \"unfinished";
        check(EnginePlan.Create(tools, build, options).Issue != null, "Unclosed console quotes are rejected before launching");
        options.ExtraCommands = "echo +quit";
        check(EnginePlan.Create(tools, build, options).Issue != null, "Extra command arguments cannot be reinterpreted as startup +commands");
        List<string[]> parsed;
        string parseError;
        check(EnginePlan.TryParseCommands("echo \"a \\\"b\\\" c\"", out parsed, out parseError) && parsed.Single()[1] == "a \"b\" c", "Escaped quotes survive console script parsing");
        options.ExtraCommands = "";
        plan = EnginePlan.Create(tools, build, options);
        bool missingVpk = false;
        try { EngineLauncher.LaunchAsync(plan).GetAwaiter().GetResult(); }
        catch (FileNotFoundException) { missingVpk = true; }
        check(missingVpk, "Run rejects an unbuilt map before looking for or starting an engine process");

        string position, angles;
        string camera = "\"defaultcamera\" \"CStoredCamera\" { \"position\" \"vector3\" \"10 20 30\" \"lookat\" \"vector3\" \"10 21 30\" }";
        check(EngineCamera.TryReadText(camera, out position, out angles) && position == "10 20 30" && angles == "0 90 0", "Saved camera look-at converts to Source pitch/yaw");
        check(!EngineCamera.TryReadText(camera.Replace("10 21 30", "10 20 30"), out position, out angles), "A degenerate saved camera is rejected");
        check(!EngineCamera.TryReadText("binary VMAP data", out position, out angles), "Binary maps require Valve conversion before saved-camera extraction");
        string invalid;
        check(!EngineCamera.TryVector("Infinity 0 0", out invalid) && !EngineCamera.TryVector("1,5 0 0", out invalid), "Camera vectors reject infinity and locale-dependent decimal separators");
        check(EngineLauncher.MatchesExecutable(Path.Combine(bin, "cs2.exe"), Path.Combine(bin, "CS2.EXE").ToUpperInvariant()), "Running-engine path matching follows Windows case-insensitive semantics");
        check(!EngineLauncher.MatchesExecutable(Path.Combine(bin, "cs2.exe"), Path.Combine(temp, "Other install", "game", "bin", "win64", "cs2.exe")), "A same-named engine from another installation cannot be selected for foregrounding");
        check(!EngineLauncher.MatchesExecutable(Path.Combine(bin, "cs2.exe"), null) && !EngineLauncher.MatchesExecutable(null, null), "Unreadable executable paths never count as matching installations");
        check(!EngineLauncher.MatchesExecutable(Path.Combine(bin, "cs2.exe"), "cs2.exe"), "Relative process names cannot identify a running installation");
    }
}
