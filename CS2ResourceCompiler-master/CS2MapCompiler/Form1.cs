using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace CS2MapCompiler
{
    public partial class Form1 : Form
    {
        private readonly Preferences prefs;
        private readonly BuildOptions options;
        private readonly Stopwatch clock = new Stopwatch();
        private ToolInstall tools;
        private BuildPlan preview;
        private Func<string> previewIssue;
        private bool toolsReady, normalizedOutput;
        private readonly List<Control> layoutParents = new List<Control>();
        private CompileRun active;
        private Preset preset = Preset.World;
        private bool syncing, closeWhenDone, detecting, outputDirty;
        private string logFile, resultZh, resultEn;
        private bool resultError;

        public Form1() : this(Preferences.Load(), true) { }
        internal Form1(Preferences preferences) : this(preferences, false) { }
        internal Form1(Preferences preferences, bool discoverAfterShown)
        {
            prefs = preferences;
            options = prefs.Build;
            preset = prefs.HasBuildSettings ? prefs.SelectedPreset : Preset.World;
            Localization.Chinese = prefs.Chinese;
            syncing = true;
            InitializeComponent();
            CollectLayoutParents(this);
            bool applyDefaults = !prefs.HasBuildSettings;
            string savedInstall = prefs.Install;
            if (discoverAfterShown) detecting = true;
            else tools = ToolInstall.FromSelection(savedInstall) ?? ToolInstall.Detect();
            if (!prefs.HasBuildSettings) options.Apply(preset, tools);
            inputPath.Text = prefs.Map ?? "";
            FillOutput();
            Translate();
            WireInputs();
            syncing = false;
            SyncOptions();
            SyncActions();
            RefreshPreview();
            Shown += (_, __) => { if (Width > Screen.FromControl(this).WorkingArea.Width || Height > Screen.FromControl(this).WorkingArea.Height) WindowState = FormWindowState.Maximized; };
            if (discoverAfterShown) Shown += async (_, __) =>
            {
                // Steam libraries can include slow/removable volumes. Paint first, and
                // never replace restored build flags or the user's saved install choice.
                try
                {
                    var found = await Task.Run(() => ToolInstall.FromSelection(savedInstall) ?? ToolInstall.Detect());
                    if (IsDisposed || Disposing) return;
                    tools = found;
                    if (applyDefaults) options.Apply(preset, found);
                    FillOutput(); SyncOptions();
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.Security.SecurityException)
                {
                    if (!IsDisposed && !Disposing) { resultZh = "无法读取工具目录 · " + ex.Message; resultEn = "Cannot read the tools directory · " + ex.Message; resultError = true; }
                }
                finally { detecting = false; if (!IsDisposed && !Disposing) RefreshPreview(); }
            };
            FormClosing += ClosingWindow;
            DragEnter += (_, e) => { if (active == null && !utilityBusy && !detecting && e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
            DragDrop += (_, e) => {
                var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (active == null && !utilityBusy && !detecting && files != null && files.Length == 1) {
                    if (Directory.Exists(files[0])) SetOutput(files[0]); else if (ValidExtension(files[0])) SetMap(files[0]);
                }
            };
            KeyDown += (_, e) => {
                if (e.Control && e.KeyCode == Keys.O && openMap.Enabled) { e.SuppressKeyPress = true; PickMap(); }
                if (e.KeyCode == Keys.F5 && start.Enabled) { e.SuppressKeyPress = true; start.PerformClick(); }
            };
        }

        private void WireInputs()
        {
            inputPath.TextChanged += (_, __) => { if (!syncing) { prefs.Map = inputPath.Text; ClearResult(); RefreshPreview(); } };
            // TextChanged also covers paste and accessibility input. FillOutput suppresses programmatic changes.
            outputBox.TextChanged += (_, __) => OutputEdited(outputBox.Text);
            outputBox.SelectionChangeCommitted += (_, __) => {
                var chosen = outputBox.SelectedItem as string;
                if (chosen != null) SetOutput(chosen);
            };
            outputBox.Leave += (_, __) => CommitOutput();
            outputBox.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { CommitOutput(); e.SuppressKeyPress = true; } };
            outputBox.DropDown += (_, __) => { outputBox.DropDownWidth = Math.Max(outputBox.Width, Math.Min(800, prefs.Recent.Select(s => TextRenderer.MeasureText(s, Font).Width + 28).DefaultIfEmpty(0).Max())); };
            threads.ValueChanged += (_, __) => { if (!syncing) { options.Threads = (int)threads.Value; ClearResult(); RefreshPreview(); } };
            audioThreads.ValueChanged += (_, __) => { if (!syncing) { options.AudioThreads = (int)audioThreads.Value; ClearResult(); RefreshPreview(); } };
            resolution.SelectedIndexChanged += (_, __) => { if (!syncing && resolution.SelectedItem is int) { options.Resolution = (int)resolution.SelectedItem; SetCustom(); } };
            quality.SelectedIndexChanged += (_, __) => { if (!syncing && quality.SelectedIndex >= 0) { options.Quality = quality.SelectedIndex; SetCustom(); } };
            saveLanguageTimer.Tick += (_, __) => { saveLanguageTimer.Stop(); prefs.Save(); };
            timer.Tick += (_, __) => { if (active != null) { AppendConsole(active.Drain()); elapsed.Text = clock.Elapsed.ToString(@"hh\:mm\:ss"); } };
        }
        private void Translate()
        {
            bool previous = syncing;
            syncing = true;
            Text = L("CS2 地图编译器 2.4", "CS2 Map Compiler 2.4");
            foreach (var action in translations) action();
            quality.BeginUpdate();
            try
            {
                var names = new[] { L("预览", "Preview"), L("标准", "Standard"), L("最终", "Final") };
                if (quality.Items.Count == 0) quality.Items.AddRange(names);
                else for (int i = 0; i < names.Length; i++) quality.Items[i] = names[i];
                quality.SelectedIndex = options.Quality;
            }
            finally { quality.EndUpdate(); }
            hints.SetToolTip(outputBox, L("可粘贴完整路径，或从下拉列表选择最近使用的目录。", "Paste a full path or select a recent folder from the list."));
            hints.SetToolTip(openMap, L("打开 .vmap 或文件清单 (Ctrl+O)", "Open a .vmap or file list (Ctrl+O)"));
            hints.SetToolTip(start, L("开始编译 (F5)", "Start build (F5)"));
            hints.SetToolTip(presetButtons[Preset.World], L("只构建世界几何。用于定位大地图编译时的内存问题。", "Build world geometry only to isolate memory issues on large maps."));
            inputPath.AccessibleName = L("地图文件路径", "Map file path"); outputBox.AccessibleName = L("输出根目录和最近目录", "Output root and recent folders");
            command.AccessibleName = L("完整编译命令", "Full compiler command"); console.AccessibleName = L("实时编译日志", "Live compile log");
            syncing = previous;
        }
        private void CollectLayoutParents(Control parent)
        {
            if (parent is Panel || parent is Form) layoutParents.Add(parent);
            foreach (Control child in parent.Controls) CollectLayoutParents(child);
        }
        private void SwitchLanguage()
        {
            using (new RedrawScope(this))
            {
                foreach (var panel in layoutParents) panel.SuspendLayout();
                try
                {
                    Localization.Chinese = prefs.Chinese = !prefs.Chinese;
                    Translate();
                    RefreshLocalizedPreview();
                    RefreshActions();
                }
                finally
                {
                    for (int i = layoutParents.Count - 1; i >= 0; i--) layoutParents[i].ResumeLayout(true);
                }
            }
            saveLanguageTimer.Stop();
            saveLanguageTimer.Start();
        }
        private void ApplyPreset(Preset choice)
        {
            preset = choice; options.Apply(choice, tools);
            if (choice == Preset.Full || choice == Preset.Final) prefs.Engine.BuildCubemaps = true;
            else if (choice == Preset.Fast || choice == Preset.Entities || choice == Preset.World) prefs.Engine.BuildCubemaps = false;
            ClearResult(); SyncOptions(); SyncActions(); RefreshPreview();
        }
        private void SetCustom()
        {
            preset = Preset.Custom; ClearResult(); RefreshPreview();
        }
        private void SyncOptions()
        {
            syncing = true;
            foreach (var item in checks) item.Value.Checked = options.Has(item.Key);
            if (!resolution.Items.Contains(options.Resolution)) resolution.Items.Add(options.Resolution);
            resolution.SelectedItem = options.Resolution; quality.SelectedIndex = options.Quality;
            threads.Value = options.Threads; audioThreads.Value = options.AudioThreads;
            syncing = false;
        }
        private void RefreshOptions()
        {
            bool entities = options.Has("entsOnly");
            bool world = !entities && options.Has("buildworld");
            bool lighting = !entities && options.Has("genLightmaps");
            foreach (var item in checks) item.Value.Enabled = !entities || item.Key == "entsOnly" || item.Key == "verbose" || item.Key == "consoleLog";
            foreach (string key in new[] { "settlephys", "debugVisGeo", "onlyBaseTileMesh", "builddynamicsurfaceeffects", "buildDeformables" }) checks[key].Enabled = world;
            checks["rebakesurfacegraph"].Enabled = world && options.Has("builddynamicsurfaceeffects");
            checks["navDbg"].Enabled = !entities && options.Has("buildNav");
            bool legacy = tools != null && tools.Legacy;
            foreach (var pair in extraItems) pair.Value.Checked = options.Has(pair.Key);
            extraItems["traceDebug"].Enabled = lighting;
            extraItems["legacyCollision"].Enabled = !entities && !legacy && options.Has("buildPhys");
            checks["gridNav"].Visible = tools != null && tools.Mod == "dota";
            checks["bakeCustom"].Enabled = !entities && !legacy;
            checks["genLightmaps"].Enabled = !entities && (tools == null || tools.Mod != "deskjob");
            checks["cpu"].Enabled = lighting && tools != null && !tools.Cs2 && !legacy;
            foreach (string key in new[] { "compression", "noiseremoval", "noLightCalc", "useDeterCharts" }) checks[key].Enabled = lighting;
            checks["vrad3LargeSize"].Enabled = lighting && !legacy;
            quality.Enabled = resolution.Enabled = lighting;
            audioThreads.Enabled = !legacy && !entities && (options.Has("saReverb") || options.Has("baPaths") || options.Has("bakeCustom"));
            checks["strictAudio"].Enabled = audioThreads.Enabled;
            foreach (var pair in presetButtons)
            {
                bool selected = preset == pair.Key;
                pair.Value.BackColor = selected ? StudioTheme.Active : StudioTheme.Button;
                pair.Value.ForeColor = selected ? StudioTheme.Cyan : StudioTheme.Text;
            }
        }
        private static bool ValidExtension(string path)
        {
            return path != null && (string.Equals(Path.GetExtension(path), ".vmap", StringComparison.OrdinalIgnoreCase) || string.Equals(Path.GetExtension(path), ".txt", StringComparison.OrdinalIgnoreCase));
        }
        private Func<string> Issue(BuildPlan plan)
        {
            if (detecting) return () => L("正在查找 Steam 安装…", "Searching Steam libraries…");
            if (tools == null) return () => L("未找到游戏。可点击「指定」选择安装目录。", "Game not found. Use Locate to select its installation.");
            if (!toolsReady) return () => L("缺少编译器或 gameinfo.gi，请检查创意工坊工具安装。", "Compiler or gameinfo.gi missing. Check the Workshop Tools installation.");
            if (string.IsNullOrWhiteSpace(inputPath.Text)) return () => L("选择地图或拖入 .vmap 开始编译", "Choose a map or drop a .vmap to get started");
            if (!ValidExtension(plan.Input) || !File.Exists(plan.Input)) return () => L("地图路径无效。请选择已有的 .vmap 或 .txt 清单。", "Select an existing .vmap or .txt file list.");
            if (plan.Output == null || File.Exists(plan.Output)) return () => L("请输入有效的输出目录绝对路径。", "Enter a valid absolute output folder.");
            if (!plan.FileList && plan.Target == null) return () => L("请选择当前安装的 content 目录内的游戏或插件地图。", "Select a map in the content tree of this game installation.");
            if (!options.HasStage) return () => L("至少选择一个编译阶段。", "Select at least one build stage.");
            return null;
        }
        private void RefreshPreview()
        {
            if (syncing) return;
            string map = Paths.Absolute(inputPath.Text);
            string output = prefs.AutoOutput ? (tools == null ? null : tools.Game) : Paths.OutputRoot(tools, prefs.Custom);
            preview = BuildPlan.Create(tools, map, output, options);
            string displayCommand = OutputDrive.Needed(output) ? preview.ClipboardCommand() : preview.Command;
            if (active != null && active.LaunchedCommand != null) displayCommand = active.LaunchedCommand;
            if (command.Text != displayCommand) { command.Text = displayCommand; command.Select(0,0); }
            toolsReady = tools != null && tools.Ready;
            previewIssue = Issue(preview);
            bool idle = active == null;
            start.Enabled = idle && !utilityBusy && previewIssue == null;
            openMap.Enabled = pathCard.Enabled = optionArea.Enabled = idle && !detecting && !utilityBusy;
            cancel.Enabled = !idle && !active.Cancelled;
            openLog.Enabled = !string.IsNullOrEmpty(logFile) && File.Exists(logFile);
            toolState.ForeColor = toolsReady ? StudioTheme.Good : StudioTheme.Amber;
            gameLabel.Text = tools == null ? "—" : tools.Bin; hints.SetToolTip(gameLabel, gameLabel.Text);
            normalizedOutput = !prefs.AutoOutput && output != null && !Paths.IgnoreCase.Equals(output, Paths.Absolute(prefs.Custom));
            RefreshLocalizedPreview();
            if (preview.Target != null && !targetLabel.Focused)
            {
                targetLabel.SelectionStart = targetLabel.TextLength;
                targetLabel.ScrollToCaret();
            }
            if (idle) elapsed.Text = clock.Elapsed.TotalSeconds > 0 ? clock.Elapsed.ToString(@"hh\:mm\:ss") : "";
            RefreshOptions(); ShowLogHint();
            RefreshActions();
            prefs.HasBuildSettings = true; prefs.SelectedPreset = preset;
            saveLanguageTimer.Stop(); saveLanguageTimer.Start();
        }
        private void RefreshLocalizedPreview()
        {
            toolState.Text = detecting ? L("正在查找工具…", "Finding tools…") : tools == null ? L("未找到游戏", "Game not found") : toolsReady ? (tools.Cs2 ? "CS2 " : tools.Mod + " ") + tools.Version + L(" · 工具就绪", " · Tools ready") : L("工具不完整", "Tools missing");
            outputMode.Text = prefs.AutoOutput ? L("自动", "Automatic") : normalizedOutput ? L("已换算为游戏根目录", "Using game root") : L("自定义", "Custom");
            presetState.Text = preset == Preset.Custom ? L("自定义", "Custom") : preset == Preset.World ? L("大场景排查", "Geometry check") : "";
            foreach (var pair in presetButtons) pair.Value.AccessibleDescription = preset == pair.Key ? L("当前预设", "Current preset") : "";
            string targetText = preview.Target ?? (preview.FileList ? L("按清单中的各个输入分别输出", "One output per entry in the file list") : L("选择地图后显示生成位置", "Select a map to see its destination"));
            if (targetLabel.Text != targetText) targetLabel.Text = targetText;
            hints.SetToolTip(targetLabel, preview.Target == null ? targetLabel.Text : preview.Target + Environment.NewLine + L("双击复制完整路径", "Double-click to copy the full path"));
            if (active != null) { status.Text = active.Cancelled ? L("正在停止…", "Stopping…") : L("正在编译", "Compiling"); status.ForeColor = StudioTheme.Cyan; }
            else if (utilityBusy) { status.Text = L("正在处理…", "Working…"); status.ForeColor = StudioTheme.Cyan; }
            else if (resultZh != null) { status.Text = L(resultZh, resultEn); status.ForeColor = resultError ? StudioTheme.Amber : StudioTheme.Good; }
            else { status.Text = previewIssue == null ? L("就绪，可以开始编译", "Ready to compile") : previewIssue(); status.ForeColor = previewIssue == null ? StudioTheme.Good : StudioTheme.Muted; }
            hints.SetToolTip(status,status.Text);
        }
        private void ClearResult() { resultZh = resultEn = null; if (active == null) clock.Reset(); }
        private void ShowLogHint() { logHint.Visible = console.TextLength == 0 && active == null; }
        private void FillOutput()
        {
            outputDirty = false;
            bool previous = syncing; syncing = true;
            outputBox.BeginUpdate(); outputBox.Items.Clear(); outputBox.Items.AddRange(prefs.Recent.Cast<object>().ToArray());
            outputBox.Text = prefs.AutoOutput ? (tools == null ? "" : tools.Game) : prefs.Custom ?? "";
            outputBox.SelectionStart = outputBox.Text.Length; outputBox.EndUpdate(); syncing = previous;
        }
        private void OutputEdited(string text)
        {
            if (syncing) return;
            outputDirty = true;
            prefs.AutoOutput = false; prefs.Custom = text; ClearResult(); RefreshPreview();
        }
        private void CommitOutput()
        {
            if (syncing || prefs.AutoOutput || !outputDirty) return;
            string path = Paths.OutputRoot(tools, prefs.Custom);
            if (path == null || File.Exists(path)) return;
            prefs.Remember(path); FillOutput(); prefs.Save(); RefreshPreview();
        }
        private void SetOutput(string path)
        {
            prefs.AutoOutput = false; prefs.Custom = path; prefs.Remember(Paths.OutputRoot(tools, path)); FillOutput(); ClearResult(); RefreshPreview(); prefs.Save();
        }
        private void UseDefault()
        {
            prefs.AutoOutput = true; FillOutput(); ClearResult(); RefreshPreview(); prefs.Save();
        }
        private void SetMap(string path)
        {
            inputPath.Text = path; inputPath.SelectionStart = inputPath.TextLength; inputPath.ScrollToCaret(); prefs.Save();
        }
        private void PickMap()
        {
            using (var file = new OpenFileDialog { CheckFileExists = true, RestoreDirectory = true, Filter = L("Hammer 地图 (*.vmap)|*.vmap|文件清单 (*.txt)|*.txt", "Hammer map (*.vmap)|*.vmap|File list (*.txt)|*.txt") })
            {
                string selected = Paths.Absolute(inputPath.Text);
                string initial = selected == null ? null : Path.GetDirectoryName(selected);
                if (!Directory.Exists(initial) && tools != null) initial = Path.Combine(tools.Content, tools.Mod + "_addons");
                if (Directory.Exists(initial)) file.InitialDirectory = initial;
                if (file.ShowDialog(this) == DialogResult.OK) SetMap(file.FileName);
            }
        }
        private void PickOutput()
        {
            try
            {
                string initial = preview.Output;
                if (!Directory.Exists(initial)) initial = tools == null ? null : tools.Game;
                var picked = FolderPicker.Pick(this, L("选择编译输出根目录", "Select the compiler output root"), initial);
                if (picked != null) SetOutput(picked);
            }
            catch (COMException ex) { Error(L("无法打开目录选择器，可在输出栏粘贴路径。", "Folder picker unavailable. Paste a path in the output field.") + "\n" + ex.Message); }
        }
        private void PickTools()
        {
            using (var pick = new OpenFileDialog { Filter = L("游戏或编译器 (*.exe)|*.exe", "Game or compiler (*.exe)|*.exe"), RestoreDirectory = true, Title = L("选择 cs2.exe 或 resourcecompiler.exe", "Select cs2.exe or resourcecompiler.exe") })
            {
                if (tools != null) pick.InitialDirectory = tools.Bin;
                if (pick.ShowDialog(this) != DialogResult.OK) return;
                var candidate = ToolInstall.FromSelection(pick.FileName);
                if (candidate == null) { Error(L("所选位置没有可识别的 Source 2 安装。", "No recognized Source 2 installation at this location.")); return; }
                ChangeInstall(candidate, true);
            }
        }
        private async void DetectAgain()
        {
            if (detecting || active != null) return;
            detecting = true; ClearResult(); RefreshPreview();
            try { var found = await Task.Run(() => ToolInstall.Detect()); if (!IsDisposed) ChangeInstall(found ?? tools, found == null && tools != null); }
            catch (Exception ex) { if (!IsDisposed) Error(ex.Message); }
            finally { detecting = false; if (!IsDisposed) RefreshPreview(); }
        }
        private void ChangeInstall(ToolInstall install, bool manual)
        {
            if (tools == null || install == null || tools.Mod != install.Mod) { preset = Preset.World; options.Apply(preset,install); }
            tools = install; prefs.Install = manual && tools != null ? tools.Root : null; FillOutput(); SyncOptions(); ClearResult(); RefreshPreview(); prefs.Save();
        }
        private async Task StartBuild()
        {
            if (active != null || utilityBusy) return;
            RefreshPreview();
            var plan = preview;
            if (previewIssue != null) { Error(previewIssue()); return; }
            if (prefs.CheckBeforeBuild && !await CheckMap(false)) { ViewIssues(); return; }
            var afterBuild = prefs.Engine.LoadAfterBuild ? EnginePlan.Create(tools, plan, prefs.Engine.Copy()) : null;
            if (afterBuild != null && afterBuild.Issue != null) { Error(afterBuild.Issue); return; }
            if (plan.FileList && !Ask(L("编译文件清单可能覆盖多个已有输出。继续？", "The file list can overwrite multiple existing outputs. Continue?"))) return;
            if (File.Exists(plan.Target) && !Ask(L("以下 VPK 已存在，覆盖它？", "Overwrite this existing VPK?") + "\n\n" + plan.Target)) return;
            try { Directory.CreateDirectory(plan.Output); }
            catch (Exception ex) { Error(L("无法创建输出目录", "Could not create output folder") + "\n" + ex.Message); return; }
            if (!prefs.AutoOutput) prefs.Remember(plan.Output);
            prefs.Save(); FillOutput();
            resultZh = resultEn = null; console.Clear(); clock.Restart();
            var run = new CompileRun(); active = run; logFile = null; RefreshPreview(); timer.Start();
            try
            {
                Task completion = run.Execute(plan, prefs.LogDirectory);
                logFile = run.LogPath; RefreshPreview(); await completion;
                bool missing = !plan.FileList && !File.Exists(plan.Target);
                resultError = !run.Cancelled && (run.ExitCode != 0 || run.ReportedFailure || missing);
                if (run.Cancelled) { resultZh = "已停止编译"; resultEn = "Build stopped"; }
                else if (resultError)
                {
                    var why = run.Problem;
                    bool missingOnly = missing && !run.ReportedFailure && run.ExitCode == 0;
                    resultZh = "编译失败 · 退出码 " + run.ExitCode; resultEn = "Build failed · exit " + run.ExitCode;
                    if (missingOnly) { resultZh += " · 未生成预计的 VPK"; resultEn += " · Expected VPK missing"; }
                    else if (!string.IsNullOrEmpty(why)) { resultZh += " · " + why; resultEn += " · " + why; }
                }
                else
                {
                    resultZh = "编译完成"; resultEn = "Build complete";
                    if (afterBuild != null && !closeWhenDone) await LaunchEngine(afterBuild, true);
                }
            }
            catch (Exception ex) { resultError = true; resultZh = "编译器错误 · " + ex.Message; resultEn = "Compiler error · " + ex.Message; }
            finally
            {
                logFile = run.LogPath; timer.Stop(); clock.Stop(); run.Dispose(); AppendConsole(run.Drain());
                if (resultError && resultZh != null) AppendConsole(new[] { new LogLine(L(resultZh, resultEn), LogLine.Red) });
                active = null; RefreshPreview();
                if (closeWhenDone) Close();
            }
        }
        private void AppendConsole(LogLine[] lines)
        {
            if (lines.Length == 0) return;
            console.AppendLines(lines);
            logHint.Hide();
        }
        private void StopBuild()
        {
            if (active == null) return;
            try { active.Cancel(); RefreshPreview(); }
            catch (Exception ex) { closeWhenDone = false; Error(ex.Message); }
        }
        private void ClosingWindow(object sender, FormClosingEventArgs e)
        {
            if (utilityBusy) { e.Cancel = true; return; }
            if (active != null) {
                e.Cancel = true;
                if (!closeWhenDone && Ask(L("正在编译。停止编译并关闭窗口？", "Stop the running build and close?"))) { closeWhenDone = true; StopBuild(); }
            } else prefs.Save();
        }
        private void CopyTarget() { if (preview != null && preview.Target != null) Copy(preview.Target); }
        private void Copy(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            try { Clipboard.SetText(text); } catch (ExternalException ex) { Error(ex.Message); }
        }
        private void OpenLog()
        {
            if (!File.Exists(logFile)) return;
            try { Process.Start(new ProcessStartInfo("notepad.exe", BuildPlan.Quote(logFile)) { UseShellExecute = false }); }
            catch (Exception ex) { Error(ex.Message); }
        }
        private bool Ask(string message) { return ApplicationPrompt.Show(this, message, confirmation: true) == DialogResult.Yes; }
        private void Error(string message) { ApplicationPrompt.Show(this, message, confirmation: false); }
    }
}

