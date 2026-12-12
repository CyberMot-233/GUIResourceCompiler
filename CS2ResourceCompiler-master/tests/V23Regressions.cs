using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using CS2MapCompiler;

internal static class V23Regressions
{
    private static void Write(string path, string value = "")
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllText(path, value);
    }

    private static ToolInstall Install(string root, string exe = "cs2.exe", string mod = "csgo")
    {
        Write(Path.Combine(root, "game", "bin", "win64", exe));
        Write(Path.Combine(root, "game", "bin", "win64", "resourcecompiler.exe"));
        Write(Path.Combine(root, "game", mod, "gameinfo.gi"));
        return ToolInstall.FromSelection(root);
    }

    private static bool Switch(string arguments, string flag)
    {
        return Regex.IsMatch(arguments, "(?:^|\\s)" + Regex.Escape(flag) + "(?=\\s|$)");
    }

    private static T Control<T>(Form form, string name) where T : System.Windows.Forms.Control
    {
        return (T)form.Controls.Find(name, true).Single();
    }

    private static void Click(Form form, string name)
    {
        // Exercise the actual button event without showing a native window or touching
        // the desktop. PerformClick intentionally ignores controls in invisible forms.
        typeof(Button).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(Control<Button>(form, name), new object[] { EventArgs.Empty });
    }

    public static void Run(Action<bool, string> check, string temp)
    {
        bool language = Localization.Chinese;
        try
        {
            string folder = Path.Combine(temp, "v23");
            var tools = Install(Path.Combine(folder, "Current CS2"));
            string map = Path.Combine(tools.Content, "csgo_addons", "fixture_addon", "maps", "fixture_map.vmap");
            Write(map, "<!-- dmx encoding keyvalues2 4 format vmap 40 -->\n{}");
            TestPresets(check, tools, map, folder);
            TestPreferences(check, tools, map, folder);
            TestWindow(check, tools, map, folder);
        }
        finally { Localization.Chinese = language; }
    }

    private static void TestPresets(Action<bool, string> check, ToolInstall tools, string map, string folder)
    {
        var options = new BuildOptions();
        options.Apply(Preset.Full, tools);
        string full = BuildPlan.Create(tools, map, tools.Game, options).Arguments;
        check(new[] { "-world", "-phys", "-vis", "-nav", "-bakelighting", "-sareverb", "-sapaths", "-sacustomdata", "-rebake_surfacegraph" }.All(flag => Switch(full, flag)),
            "Full enables all Hammer map stages including the surface-graph rebake");
        check(full.Contains("-lightmapMaxResolution 1024 -lightmapVRadQuality 1") && !Switch(full, "-nosettle") && !Switch(full, "-skipauxfiles") && !Switch(full, "-nolightmaps"),
            "Full uses standard 1024 lighting with settling and auxiliary data enabled");

        options.Apply(Preset.Fast, tools);
        string fast = BuildPlan.Create(tools, map, tools.Game, options).Arguments;
        check(new[] { "-world", "-phys", "-nav", "-skipauxfiles", "-nolightmaps" }.All(flag => Switch(fast, flag)) && !Switch(fast, "-nosettle"),
            "Fast retains Hammer navigation and physics settling while skipping auxiliary data and lightmaps");
        check(new[] { "-vis", "-bakelighting", "-sareverb", "-sapaths", "-sacustomdata", "-rebake_surfacegraph" }.All(flag => !Switch(fast, flag)),
            "Fast does not accidentally enable expensive full-build stages");

        options.Apply(Preset.Final, tools);
        string final = BuildPlan.Create(tools, map, tools.Game, options).Arguments;
        check(final.Contains("-lightmapMaxResolution 2048 -lightmapVRadQuality 2") && Switch(final, "-rebake_surfacegraph") && Switch(final, "-vis"),
            "Final raises lighting quality and retains the complete world pipeline");

        options.Apply(Preset.Entities, tools);
        options.Set("saReverb", true);
        options.Set("strictAudio", true);
        string entities = BuildPlan.Create(tools, map, tools.Game, options).Arguments;
        check(entities.Contains("-entities -skipauxfiles -nolightmaps") && new[] { "-world", "-phys", "-nav", "-bakelighting", "-sareverb", "-sabakestrictmode" }.All(flag => !Switch(entities, flag)),
            "Entities-only matches Hammer and suppresses stale stage and strict-audio selections");

        foreach (string audio in new[] { "saReverb", "baPaths", "bakeCustom" })
        {
            options.Apply(Preset.World, tools);
            options.Set(audio, true); options.Set("strictAudio", true);
            string command = BuildPlan.Create(tools, map, tools.Game, options).Arguments;
            check(Switch(command, "-sabakestrictmode"), "Strict mode reaches the compiler with only " + audio + " selected");
            options.Set("strictAudio", false);
            check(!Switch(BuildPlan.Create(tools, map, tools.Game, options).Arguments, "-sabakestrictmode"), "Strict mode can be disabled independently of " + audio);
        }
        options.Apply(Preset.World, tools); options.Set("strictAudio", true);
        check(!Switch(BuildPlan.Create(tools, map, tools.Game, options).Arguments, "-sabakestrictmode"), "An unchecked audio pipeline never emits strict bake mode");
        var legacy = Install(Path.Combine(folder, "Legacy HLVR"), "hlvr.exe", "hlvr");
        options.Set("saReverb", true);
        check(!Switch(BuildPlan.Create(legacy, map, legacy.Game, options).Arguments, "-sabakestrictmode"), "Legacy Source 2 installations do not receive the current CS2 strict flag");
        string custom = BuildPlan.Create(tools, map, tools.Game, options).Arguments;
        options.Apply(Preset.Custom, tools);
        check(BuildPlan.Create(tools, map, tools.Game, options).Arguments == custom, "Choosing Custom preserves the current command instead of resetting stages");
    }

    private static void TestPreferences(Action<bool, string> check, ToolInstall tools, string map, string folder)
    {
        string file = Path.Combine(folder, "new-settings.xml");
        var p = Preferences.Load(file);
        p.HasBuildSettings = true; p.SelectedPreset = Preset.Custom; p.CheckBeforeBuild = false;
        p.Install = tools.Root; p.Map = map;
        p.Build.Apply(Preset.Final, tools); p.Build.Set("strictAudio", true);
        p.Build.Threads = 1; p.Build.AudioThreads = 1; p.Build.Resolution = 3072;
        p.Engine.LoadAfterBuild = true; p.Engine.BuildCubemaps = false; p.Engine.CreateMinimap = true;
        p.Engine.MatchCamera = true; p.Engine.BringToFront = false;
        p.Engine.CameraPosition = "1.25 -2 3"; p.Engine.CameraAngles = "10 20 0";
        p.Engine.ExtraCommands = "echo \"test <value> & text\"\nsv_gravity 800";
        p.Save();
        var loaded = Preferences.Load(file);
        check(loaded.HasBuildSettings && loaded.SelectedPreset == Preset.Custom && !loaded.CheckBeforeBuild && loaded.Build.Flags.SetEquals(p.Build.Flags),
            "New build preferences preserve the custom preset, preflight choice and complete stage set");
        check(loaded.Build.Threads == 1 && loaded.Build.AudioThreads == 1 && loaded.Build.Resolution == 3072 && loaded.Build.Quality == 2,
            "Thread counts and a non-menu saved lightmap resolution survive restart");
        check(loaded.Engine.LoadAfterBuild && !loaded.Engine.BuildCubemaps && loaded.Engine.CreateMinimap && loaded.Engine.MatchCamera && !loaded.Engine.BringToFront,
            "All engine action choices survive restart independently");
        check(loaded.Engine.CameraPosition == p.Engine.CameraPosition && loaded.Engine.CameraAngles == p.Engine.CameraAngles && loaded.Engine.ExtraCommands == p.Engine.ExtraCommands,
            "Camera text and multiline console commands survive XML escaping without alteration");

        Write(file, "<settings><build preset=\"999\"><threads>0</threads><audioThreads>2147483647</audioThreads><resolution>0</resolution><quality>99</quality><checkBeforeBuild>invalid</checkBeforeBuild><flag>buildworld</flag></build>" +
            "<engine><load>invalid</load><cubemaps>invalid</cubemaps><minimap>invalid</minimap><camera>invalid</camera><foreground>invalid</foreground></engine></settings>");
        loaded = Preferences.Load(file);
        int defaultThreads = Math.Max(1, Math.Min(4, Environment.ProcessorCount));
        check(loaded.SelectedPreset == Preset.World && loaded.Build.Threads == defaultThreads && loaded.Build.AudioThreads == defaultThreads && loaded.Build.Resolution == 1024 && loaded.Build.Quality == 0,
            "Invalid enum and out-of-range numeric settings recover to usable defaults");
        check(loaded.CheckBeforeBuild && !loaded.Engine.LoadAfterBuild && loaded.Engine.BuildCubemaps && !loaded.Engine.CreateMinimap && !loaded.Engine.MatchCamera && loaded.Engine.BringToFront,
            "Invalid serialized booleans recover per-option defaults");
        check(loaded.Build.Has("buildworld") && loaded.Engine.CameraPosition == "" && loaded.Engine.ExtraCommands == "",
            "Valid saved stages remain available while missing new fields use empty values");
        Write(file, "<settings><language>en</language></settings>");
        loaded = Preferences.Load(file);
        check(!loaded.HasBuildSettings && !loaded.Chinese && loaded.SelectedPreset == Preset.World, "A v2.2 preference file migrates without inventing saved build settings");
    }

    private static void TestWindow(Action<bool, string> check, ToolInstall tools, string map, string folder)
    {
        var p = Preferences.Load(Path.Combine(folder, "window-settings.xml"));
        p.Install = tools.Root; p.Map = map; p.Chinese = true;
        p.AutoOutput = false; p.Custom = Path.Combine(folder, "export-only");
        using (var window = new Form1(p))
        {
            check(!window.Visible, "Window regressions keep the form hidden");
            var cubemaps = Control<CheckBox>(window, "buildCubemaps");
            foreach (string preset in new[] { "Full", "Fast", "Final", "Entities", "World" })
            {
                Click(window, "preset" + preset);
                bool expected = preset == "Full" || preset == "Final";
                check(cubemaps.Checked == expected && p.Engine.BuildCubemaps == expected,
                    preset + " updates the visible cubemap action and saved engine option together");
            }
            Click(window, "presetFinal");
            string command = Control<TextBox>(window, "commandLine").Text;
            string engine = Control<TextBox>(window, "engineCommands").Text;
            string chineseIssue = Control<Label>(window, "engineIssue").Text;
            Click(window, "language");
            check(Control<Label>(window, "engineIssue").Text.Contains("output is outside") && chineseIssue.Contains("输出不在游戏目录"),
                "Language switching refreshes an existing dynamic engine-output error");
            var quality = Control<ComboBox>(window, "lightingQuality");
            check(Control<Label>(window, "checkState").Text.StartsWith("Checks paths") && quality.SelectedIndex == 2 && (string)quality.SelectedItem == "Final",
                "Language switching refreshes preflight coverage and selected lighting quality: " + Control<Label>(window, "checkState").Text + "; " + quality.SelectedItem);
            check(Control<TextBox>(window, "commandLine").Text == command && Control<TextBox>(window, "engineCommands").Text == engine && cubemaps.Checked,
                "Language changes preserve compiled commands, console actions and preset-linked choices");
            Click(window, "language");
            check(Control<Label>(window, "engineIssue").Text == chineseIssue && Control<Label>(window, "checkState").Text.Contains("预检路径"),
                "Dynamic Hammer-related status labels switch back to Chinese without a new user edit");
            Control<CheckBox>(window, "strictAudio").Checked = true;
            check(Control<TextBox>(window, "commandLine").Text.Contains("-sabakestrictmode") && p.SelectedPreset == Preset.Custom,
                "Changing strict audio in the form updates the command and persisted preset selection");
            check(!window.Visible, "Control event regressions never show or foreground the form");
        }
    }
}
