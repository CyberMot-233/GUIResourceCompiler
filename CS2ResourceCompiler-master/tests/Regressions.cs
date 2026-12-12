using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using System.Linq;
using CS2MapCompiler;

internal static class Regressions
{
    private static int passed;

    private static void Check(bool condition, string description)
    {
        if (!condition) throw new Exception(description);
        passed++;
    }

    private static bool EqualPixels(Bitmap left, Bitmap right)
    {
        if (left.Size != right.Size) return false;
        for (int y = 0; y < left.Height; y++)
            for (int x = 0; x < left.Width; x++)
                if (left.GetPixel(x, y) != right.GetPixel(x, y)) return false;
        return true;
    }

    private static void Write(string file, string text = "")
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        File.WriteAllText(file, text);
    }

    private static string MakeInstall(string library, string name, bool hasCompiler)
    {
        string root = Path.Combine(library, "steamapps", "common", name);
        string bin = Path.Combine(root, "game", "bin", "win64");
        Write(Path.Combine(bin, "cs2.exe"));
        Write(Path.Combine(root, "game", "csgo", "gameinfo.gi"));
        if (hasCompiler) Write(Path.Combine(bin, "resourcecompiler.exe"));
        return root;
    }

    private static void Test(string temp)
    {
        string oldLibrary = Path.Combine(temp, "Library 1");
        string library = Path.Combine(temp, "中文 Library");
        string name = "Counter-Strike Global Offensive 730";
        MakeInstall(oldLibrary, "Counter-Strike Global Offensive", false);
        string install = MakeInstall(library, name, true);
        MakeInstall(library, "AAA shadow install", true);
        Write(Path.Combine(library, "steamapps", "appmanifest_730.acf"), "\"installdir\"  \"" + name + "\"");
        Write(Path.Combine(oldLibrary, "steamapps", "libraryfolders.vdf"), "\"libraryfolders\"\n{\n\"1\"\n{\n  \"path\" \"" + library.Replace("\\", "\\\\") + "\"\n}\n}");
        var tools = ToolInstall.Find(ToolInstall.LibraryPaths(oldLibrary));
        Check(tools != null && tools.Ready && tools.Root == install, "Ready app-730 manifest wins over a stale sibling and a client without tools");
        Check(ToolInstall.FromSelection(tools.Compiler).Root == install, "Manual executable resolves to the game installation");
        Check(ToolInstall.FromSelection(Path.Combine(tools.Game, "csgo")).Root == install, "Manual game subfolder resolves to the same installation");
        Check(ToolInstall.Find(new[] { Path.Combine(temp, "absent") }) == null, "Missing Steam does not throw");
        string output = Path.Combine(temp, "中文 输出");
        string relative = Path.Combine("csgo_addons", "test", "maps", "sky", "map one.vmap");
        string map = Path.Combine(tools.Content, relative);
        string target = Path.Combine(output, Path.ChangeExtension(relative, ".vpk"));
        Check(Paths.TargetVpk(tools, map, output) == target, "Output retains addon and nested folders");
        Check(Paths.TargetVpk(tools, map.Replace("\\content\\", "\\content-old\\"), output) == null, "Similar folder names do not cross the content boundary");
        Check(Paths.TargetVpk(tools, Path.Combine(tools.Content,"csgo","maps","templates","sample.vmap"), output) == Path.Combine(output,"csgo","maps","templates","sample.vpk"), "Stock map layout");
        Check(Paths.TargetVpk(tools, Path.Combine(tools.Content,"csgo_addons","test","prefabs","tree.vmap"), output) == Path.Combine(output,"csgo_addons","test","prefabs","tree.vpk"), "Prefab maps can live outside maps");
        Check(Paths.OutputRoot(tools, Path.Combine(tools.Game,"csgo_addons","test","maps")) == tools.Game, "Picking the actual addon folder never duplicates csgo_addons");
        Check(Paths.OutputRoot(tools, install) == tools.Game, "Picking the install root selects game");
        Check(Paths.Absolute("\"" + output + "\\\"") == output, "Pasted quotes and trailing slash");
        Check(Paths.Absolute("D:relative") == null && Paths.Absolute("relative") == null, "Reject drive-relative and working-directory-relative output");
        Check(Paths.Absolute(@"D:\") == @"D:\", "Volume-root trailing slash is preserved");
        var options = new BuildOptions();
        options.Apply(Preset.World, tools);
        var plan = BuildPlan.Create(tools, map, output, options);
        Check(plan.HammerLog && plan.Arguments.StartsWith("-html ") && !plan.ClipboardCommand().Contains("-html"), "GUI requests native colors and the terminal export prints readable text");
        Check(plan.Command.Contains(BuildPlan.Quote(map)) && plan.Command.EndsWith("-outroot " + BuildPlan.Quote(output)), "Preview includes executable and quoted output argument");
        Check(plan.Target == target && plan.Arguments.Contains("-world -nosettle -skipauxfiles -nolightmaps"), "World-only diagnostic preset");
        options.Set("debugVisGeo", true);
        options.Set("onlyBaseTileMesh", true);
        plan = BuildPlan.Create(tools, map, output, options);
        Check(plan.Arguments.Contains("-debugvisgeo") && plan.Arguments.Contains("-tileMeshBaseGeometry"), "Previously inert world options change the command");
        options.Apply(Preset.Standard, tools);
        options.Set("cpu", true);
        plan = BuildPlan.Create(tools, map, output, options);
        Check(plan.Arguments.Contains("-bakelighting") && !plan.Arguments.Contains("-lightmapcpu") && !plan.Arguments.Contains("-dxlevel"), "CS2 lighting without obsolete overrides");
        options.Set("entsOnly", true);
        plan = BuildPlan.Create(tools, map, output, options);
        Check(plan.Arguments.Contains("-entities") && !plan.Arguments.Contains("-world") && !plan.Arguments.Contains("-bakelighting") && !plan.Arguments.Contains("-sareverb"), "Entities-only ignores other selected stages");
        plan = BuildPlan.Create(tools, Path.Combine(temp,"batch.txt"), output, options);
        Check(plan.FileList && plan.Arguments.Contains("-filelist ") && plan.Target == null, "Batch passes a file list and never invents a single target");
        Check(BuildPlan.Quote(@"D:\path with spaces\") == "\"D:\\path with spaces\\\\\"", "Trailing backslashes in a quoted argument survive Windows parsing");
        string settings = Path.Combine(temp, "prefs.xml");
        var preferences = Preferences.Load(settings);
        preferences.Chinese = false;
        preferences.AutoOutput = false;
        preferences.Custom = output;
        for (int i = 0; i < 12; i++) preferences.Remember(Path.Combine(output, i.ToString()));
        preferences.Remember(output);
        preferences.Remember(output.ToUpperInvariant());
        preferences.Save();
        preferences = Preferences.Load(settings);
        Check(!preferences.Chinese && !preferences.AutoOutput && preferences.Custom == output, "Output mode and language survive restart");
        Check(preferences.Recent.Count == 8 && preferences.Recent.Distinct(Paths.IgnoreCase).Count() == 8, "Recent folders are bounded and case-insensitively unique");
        Write(map);
        preferences.Install = install;
        preferences.Map = map;
        preferences.Chinese = true;
        using (var window = new Form1(preferences) { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-6000, -6000) })
        {
            window.Show();
            var logo = (PictureBox)window.Controls.Find("appLogo", true).Single();
            using (var exeIcon = Icon.ExtractAssociatedIcon(typeof(Form1).Assembly.Location))
            using (var windowIcon = new Icon(window.Icon, exeIcon.Size))
            using (var shellImage = exeIcon.ToBitmap())
            using (var titleImage = windowIcon.ToBitmap())
                Check(EqualPixels(shellImage, titleImage), "EXE and title bar use the same embedded icon");
            using (var headerIcon = new Icon(window.Icon, 128, 128))
            using (var headerImage = headerIcon.ToBitmap())
                Check(logo.SizeMode == PictureBoxSizeMode.Zoom && EqualPixels((Bitmap)logo.Image, headerImage), "Header displays the full portrait from the same icon");
            var language = (Button)window.Controls.Find("language", true)[0];
            var quality = (ComboBox)window.Controls.Find("lightingQuality", true)[0];
            var status = window.Controls.Find("buildStatus", true)[0];
            var compile = (Button)window.Controls.Find("compile", true)[0];
            var command = window.Controls.Find("commandLine", true)[0];
            ((Button)window.Controls.Find("presetFinal", true)[0]).PerformClick();
            string before = command.Text;
            var outputField = window.Controls.Find("outputPath", true)[0];
            string beforeOutput = outputField.Text;
            language.PerformClick();
            Check(window.Text.Contains("Map Compiler") && quality.Text == "Final" && quality.SelectedIndex == 2, "English switch retains the final preset and quality");
            Check(compile.Enabled && command.Text == before && outputField.Text == beforeOutput && Paths.IgnoreCase.Equals(beforeOutput, output), "Language switch preserves command and custom output");
            window.Controls.Find("mapPath", true)[0].Text = Path.Combine(temp, "missing.vmap");
            Check(!compile.Enabled && status.Text.Contains("existing .vmap"), "Invalid input explained in English");
            language.PerformClick();
            Check(quality.Text == "最终" && !compile.Enabled && status.Text.Contains("地图路径无效"), "Cached validation and quality switch back to Chinese");
            language.PerformClick(); window.Close();
            Check(!Preferences.Load(settings).Chinese, "Closing after a rapid switch saves the last language");
        }
        // Exercise the public entry point's deferred discovery with isolated preferences.
        var restored = Preferences.Load(settings);
        restored.Install = install; restored.Map = map; restored.Chinese = false;
        restored.SelectedPreset = Preset.Custom; restored.HasBuildSettings = true;
        restored.Build.Flags.Clear(); restored.Build.Flags.Add("entsOnly"); restored.Build.Quality = 1;
        using (var window = new Form1(restored, true) { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-6000, -6000) })
        {
            var compile = (Button)window.Controls.Find("compile", true).Single();
            Check(!compile.Enabled, "Startup cannot compile with a pending tool search");
            window.Show();
            var wait = System.Diagnostics.Stopwatch.StartNew();
            while (!compile.Enabled && wait.ElapsedMilliseconds < 7000) { Application.DoEvents(); System.Threading.Thread.Sleep(5); }
            Check(compile.Enabled && window.Controls.Find("commandLine", true).Single().Text.Contains("-entities"),
                "Async startup enables the saved command once the installation is resolved");
            Check(restored.Build.Flags.SetEquals(new[] { "entsOnly" }) && restored.Build.Quality == 1 && restored.SelectedPreset == Preset.Custom &&
                Paths.IgnoreCase.Equals(window.Controls.Find("outputPath", true).Single().Text, output),
                "Async detection preserves saved custom stages, quality, and output");
            window.Close();
        }
        File.WriteAllText(settings, "<broken");
        Check(Preferences.Load(settings).AutoOutput, "A truncated preferences file does not break startup");
    }

    [STAThread]
    public static int Main()
    {
        string tempBase = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar);
        string leaf = "CS2MapCompiler-regression-" + Guid.NewGuid().ToString("N");
        string temp = Path.GetFullPath(Path.Combine(tempBase, leaf));
        Directory.CreateDirectory(temp);
        try
        {
            Test(temp);
            LogRegressions.Run(Check);
            EngineRunRegressions.Run(Check,temp);
            SteamAudioRegressions.Run(Check,temp);
            AudioDialogRegressions.Run(Check,temp);
            StudioDialogRegressions.Run(Check);
            HammerRegressions.Run(Check,temp);
            V23Regressions.Run(Check,temp);
            Console.WriteLine(passed + " regression checks passed");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        finally
        {
            if (Path.GetDirectoryName(temp) == tempBase && Path.GetFileName(temp) == leaf)
                Directory.Delete(temp, true);
        }
    }
}
