using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace CS2MapCompiler
{
    public partial class Form1
    {
        private Button runMap, importHammer, audioSettings, checkNow, viewIssues, editorCheck, readCamera;
        private StageCheck checkBefore, loadEngine, cubemaps, minimap, matchCamera, bringFront;
        private TextBox cameraPosition, cameraAngles, extraCommands, engineCommands;
        private Label checkState, engineIssue;
        private bool utilityBusy;
        private EnginePlan enginePreview;
        private PreflightResult lastCheck;
        private string checkedInput, checkedOutput;

        private StageCheck ActionFlag(TableLayoutPanel parent, string name, string zh, string en, Action<bool> change)
        {
            var check = new StageCheck { Name = name, Dock = DockStyle.Fill, BackColor = StudioTheme.Panel };
            Bind(check, zh, en);
            check.CheckedChanged += (_, __) => { if (!syncing) { change(check.Checked); ClearResult(); RefreshPreview(); } };
            Row(parent, check); return check;
        }

        private TableLayoutPanel BuildActionsPane()
        {
            var stack = Grid(100);
            var actions = CardTitle("构建动作", "Build actions");
            checkBefore = ActionFlag(actions,"checkBeforeBuild","构建前检查输入和输出","Check input and output before build",v => prefs.CheckBeforeBuild = v);
            loadEngine = ActionFlag(actions,"loadAfterBuild","编译成功后加载到引擎","Load in engine after successful build",v => prefs.Engine.LoadAfterBuild = v);
            cubemaps = ActionFlag(actions,"buildCubemaps","加载后构建反射贴图","Build cubemaps on load",v => prefs.Engine.BuildCubemaps = v);
            minimap = ActionFlag(actions,"createMinimap","加载后生成小地图（覆盖已有图片）","Create minimap on load (replaces image)",v => prefs.Engine.CreateMinimap = v);
            matchCamera = ActionFlag(actions,"matchCamera","加载后恢复相机位置和角度","Restore camera position and angles",v => prefs.Engine.MatchCamera = v);
            bringFront = ActionFlag(actions,"bringEngineToFront","将引擎窗口置于前台","Bring engine to front",v => prefs.Engine.BringToFront = v);
            Row(stack,actions);
            var camera = CardTitle("相机", "Camera");
            cameraPosition = Field(false,false); cameraPosition.Name = "cameraPosition";
            cameraAngles = Field(false,false); cameraAngles.Name = "cameraAngles";
            Pair(camera,"位置 X Y Z","Position X Y Z",cameraPosition);
            Pair(camera,"角度 Pitch Yaw Roll","Pitch Yaw Roll",cameraAngles);
            cameraPosition.TextChanged += (_, __) => { if (!syncing) { prefs.Engine.CameraPosition = cameraPosition.Text; RefreshPreview(); } };
            cameraAngles.TextChanged += (_, __) => { if (!syncing) { prefs.Engine.CameraAngles = cameraAngles.Text; RefreshPreview(); } };
            readCamera = ActionButton("读取地图已保存视角", "Read saved map camera", async (_, __) => await ReadCamera()); readCamera.Name = "readMapCamera"; Row(camera,readCamera);
            var cameraNote = Caption("读取前请在 Hammer 保存地图；也可手填坐标。", "Save the map in Hammer first, or enter coordinates.");
            cameraNote.MaximumSize = new Size(440,0); Row(camera,cameraNote); Row(stack,camera);
            var commands = CardTitle("控制台命令", "Console commands");
            Row(commands,Caption("附加命令（每行一条）","Additional commands (one per line)"));
            extraCommands = Field(true,false); extraCommands.Name = "extraConsoleCommands"; extraCommands.Font = monoFont;
            Row(commands,extraCommands,1,SizeType.Absolute,62);
            extraCommands.TextChanged += (_, __) => { if (!syncing) { prefs.Engine.ExtraCommands = extraCommands.Text; RefreshPreview(); } };
            engineCommands = Field(true,true); engineCommands.Name = "engineCommands"; engineCommands.Font = monoFont;
            Row(commands,engineCommands,1,SizeType.Absolute,98);
            var copyButtons = Grid(50,50);
            var copyMap = ActionButton("复制地图命令", "Copy map command", (_, __) => Copy(enginePreview?.MapCommand)); copyMap.Name = "copyMapCommand";
            var copyAfter = ActionButton("复制加载后命令", "Copy after-load commands", (_, __) => Copy(enginePreview?.AfterLoadCommands)); copyAfter.Name = "copyAfterLoadCommands";
            Row(copyButtons,copyMap); copyButtons.Controls.Add(copyAfter,1,0); Row(commands,copyButtons);
            engineIssue = Caption("", ""); engineIssue.Name = "engineIssue"; engineIssue.MaximumSize = new Size(440,0); engineIssue.ForeColor = StudioTheme.Amber; Row(commands,engineIssue);
            var note = Caption("已有游戏实例：先执行地图命令，地图加载完成后再执行后续命令。", "Existing game: run the map command, wait for it to load, then run the remaining commands.");
            note.MaximumSize = new Size(440,0); Row(commands,note); Row(stack,commands);
            return stack;
        }

        private TableLayoutPanel BuildCheckPane()
        {
            var card = Card(); var head = Grid(100,0,0,0);
            Row(head,Caption("地图预检", "Map preflight",true));
            checkNow = ActionButton("立即检查", "Check now", async (_, __) => await CheckMap(true)); checkNow.Name = "checkMap";
            viewIssues = ActionButton("查看问题", "View issues", (_, __) => ViewIssues()); viewIssues.Name = "viewIssues";
            editorCheck = ActionButton("Hammer 检查", "Hammer check", (_, __) => FocusHammer()); editorCheck.Name = "hammerCheck";
            int column = 1; foreach(var b in new[]{checkNow,viewIssues,editorCheck}) { b.Font=smallFont; b.Padding=new Padding(3,0,3,0); b.Margin=new Padding(4,0,0,0); head.Controls.Add(b,column++,0); }
            Row(card,head); checkState=Caption("",""); checkState.Name="checkState"; checkState.MaximumSize=new Size(570,0); Row(card,checkState); return card;
        }

        private void SyncActions()
        {
            bool previous=syncing; syncing=true;
            checkBefore.Checked=prefs.CheckBeforeBuild; loadEngine.Checked=prefs.Engine.LoadAfterBuild;
            cubemaps.Checked=prefs.Engine.BuildCubemaps; minimap.Checked=prefs.Engine.CreateMinimap;
            matchCamera.Checked=prefs.Engine.MatchCamera; bringFront.Checked=prefs.Engine.BringToFront;
            cameraPosition.Text=prefs.Engine.CameraPosition; cameraAngles.Text=prefs.Engine.CameraAngles; extraCommands.Text=prefs.Engine.ExtraCommands;
            syncing=previous;
        }

        private void RefreshActions()
        {
            if (preview==null || runMap==null) return;
            bool idle=active==null && !utilityBusy && !detecting;
            enginePreview=EnginePlan.Create(tools,preview,prefs.Engine);
            string script=enginePreview.ConsoleCommands;
            if (engineCommands.Text!=script) engineCommands.Text=script;
            engineIssue.Text=enginePreview.Issue ?? "";
            runMap.Enabled=idle && enginePreview.Issue==null && File.Exists(enginePreview.Target);
            hints.SetToolTip(runMap, enginePreview.Issue ?? L("跳过编译，运行游戏目录中已有的 VPK。", "Skip build and run the existing VPK in the game folder."));
            bool single=preview.Input!=null && !preview.FileList && File.Exists(preview.Input) && ValidExtension(preview.Input);
            audioSettings.Enabled=idle && single && tools!=null && tools.Cs2;
            readCamera.Enabled=idle && single;
            importHammer.Enabled=idle && tools!=null && File.Exists(HammerSettings.PathFor(tools));
            checkNow.Enabled=idle; editorCheck.Enabled=idle && single;
            if (!Paths.IgnoreCase.Equals(checkedInput,preview.Input) || !Paths.IgnoreCase.Equals(checkedOutput,preview.Output)) lastCheck=null;
            viewIssues.Enabled=idle && lastCheck!=null;
            checkState.Text=lastCheck==null ? L("预检路径、文件头和清单；完整几何检查请使用 Hammer。", "Checks paths, headers and file lists. Use Hammer for full geometry checks.") :
                lastCheck.HasErrors ? L("发现输入问题，点击「查看问题」。", "Input problems found. Choose View issues.") :
                L("输入预检通过；这不代表几何检查已通过。", "Input preflight passed; geometry checks have not been run.");
            checkState.ForeColor=lastCheck!=null && lastCheck.HasErrors ? StudioTheme.Amber : StudioTheme.Muted;
            cameraPosition.Enabled=cameraAngles.Enabled=prefs.Engine.MatchCamera;
        }

        private async Task<bool> CheckMap(bool show)
        {
            if(utilityBusy || active!=null) return false;
            var install=tools; string input=preview.Input, output=preview.Output;
            utilityBusy=true; RefreshPreview();
            try { lastCheck=await Task.Run(()=>MapPreflight.Check(install,input,output)); checkedInput=input; checkedOutput=output; }
            catch(Exception ex) { Error(ex.Message); return false; }
            finally { utilityBusy=false; RefreshPreview(); }
            if(show) ViewIssues();
            return lastCheck!=null && !lastCheck.HasErrors;
        }

        private void ViewIssues()
        {
            if(lastCheck==null) return;
            using(var dialog=new PreflightDialog(this,lastCheck,checkedInput)) dialog.ShowDialog(this);
        }

        private void ImportHammer()
        {
            try { int count=HammerSettings.Import(HammerSettings.PathFor(tools),options); preset=Preset.Custom; SyncOptions(); ClearResult();
                resultZh="已导入 Hammer 的 "+count+" 项设置"; resultEn="Imported "+count+" Hammer settings"; resultError=false; RefreshPreview(); prefs.Save(); }
            catch(Exception ex) { Error(ex.Message); }
        }

        private void FocusHammer()
        {
            var result=HammerEditor.FocusExisting(preview.Input);
            if(!result.Focused) Error(result.Message(Localization.Chinese));
        }

        private async Task EditAudio()
        {
            if(utilityBusy || active!=null) return;
            string map=preview.Input; var install=tools;
            // The settings dialog is modal. Do not disable/repaint the entire form (or run
            // unrelated path probes) immediately before the first frame of the dialog.
            utilityBusy=true;
            try { if(await SteamAudioDialog.ShowAsync(this,map,install)) { lastCheck=null; resultZh="Steam Audio 设置已保存（已备份原地图）"; resultEn="Steam Audio settings saved (map backed up)"; resultError=false; } }
            catch(Exception ex) { Error(ex.Message); }
            finally { utilityBusy=false; RefreshPreview(); }
        }

        private async Task ReadCamera()
        {
            if(utilityBusy || active!=null) return;
            string map=preview.Input; var install=tools;
            utilityBusy=true; RefreshPreview();
            try
            {
                string[] camera=await Task.Run(()=> { using(var document=SteamAudioMap.Read(map,install)) { string p,a;
                    if(!EngineCamera.TryReadText(document.CameraText,out p,out a)) throw new InvalidDataException(L("地图没有可读取的已保存相机；可手填位置和角度。","No saved camera found. Enter position and angles manually."));
                    return new[]{p,a}; } });
                prefs.Engine.CameraPosition=camera[0]; prefs.Engine.CameraAngles=camera[1]; prefs.Engine.MatchCamera=true; SyncActions();
                resultZh="已读取地图保存时的视角"; resultEn="Read the saved map camera"; resultError=false;
            }
            catch(Exception ex) { Error(ex.Message); }
            finally { utilityBusy=false; RefreshPreview(); }
        }

        private async Task RunMap()
        {
            if(utilityBusy || active!=null) return;
            RefreshPreview(); var plan=enginePreview;
            if(plan.Issue!=null) { Error(plan.Issue); return; }
            utilityBusy=true; RefreshPreview();
            try { await LaunchEngine(plan,false); }
            finally { utilityBusy=false; RefreshPreview(); }
        }

        private async Task LaunchEngine(EnginePlan plan,bool afterBuild)
        {
            try
            {
                var launched=await EngineLauncher.LaunchAsync(plan);
                AppendConsole(new[]{new LogLine(launched.Message, launched.Started ? LogLine.White : LogLine.Yellow)});
                string prefix=afterBuild ? L("编译完成 · ","Build complete · ") : "";
                resultZh=resultEn=prefix+launched.Message; resultError=!launched.Started;
                if(launched.ExistingProcess)
                {
                    var tabs=optionArea.Controls["optionTabs"] as TabControl;
                    if(tabs!=null) tabs.SelectedIndex=1;
                }
            }
            catch(Exception ex)
            {
                resultZh=(afterBuild ? "编译完成；引擎操作失败 · " : "引擎操作失败 · ")+ex.Message;
                resultEn=(afterBuild ? "Build complete; engine action failed · " : "Engine action failed · ")+ex.Message;
                resultError=true; AppendConsole(new[]{new LogLine(L(resultZh,resultEn),LogLine.Red)});
            }
        }
    }
}
