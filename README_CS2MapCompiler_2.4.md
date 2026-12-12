# CS2 地图编译器 2.4

双击 `CS2MapCompiler.exe`，选择或拖入一张 `.vmap`，然后点击 **开始编译**。`Ctrl+O` 打开地图，`F5` 开始编译。右上角切换中文和 English。

左侧 **编译设置** 配置资源编译器；**构建动作 / 控制台** 配置编译后的运行、相机和控制台命令。右侧显示地图预检、实际编译命令和日志。顶部 **仅运行** 跳过编译，使用游戏目录中已有的 VPK。

**2.4 界面更新：** 顶栏显示当前地图名。`Ctrl+1` / `Ctrl+2` 切换编译设置和构建动作；世界、光照的少用开关收在 **高级选项** 中。窗口变窄时设置卡片自动排成一列。右侧 **收起** 编译命令可腾出空间看日志，不改变实际命令。Steam 安装检测在主窗口显示后后台执行。

## 编译预设与 Hammer 设置

| 预设 | 当前 CS2 阶段与质量 |
| --- | --- |
| 完整 / Full | 世界、预沉降物理、碰撞、VIS、导航、动态表面与表面图重烘焙、三个 Steam Audio 阶段；1024 标准光照 |
| 快速 / Fast | 世界、碰撞、预沉降物理和导航；不烘焙光照、VIS 或音频 |
| 最终 / Final | 完整编译的各阶段；2048 最终光照 |
| 仅实体 / Entities | 使用 `-entities`，不运行其他构建阶段 |
| 自定义 / Custom | 保留当前选择；逐项修改编译开关也会切换到此状态 |
| 仅世界 / World only | 仅世界几何，用于大场景排查 |
| 标准 / Standard | 保留 2.2 的标准组合；与完整相比不强制重新烘焙表面图 |

首次启动保留 **仅世界** 和最多四个编译线程的排查默认值。程序会保存上次预设、编译开关、线程、光照参数和构建动作；预设名称本身不表示各版本 Hammer 的所有隐藏默认值完全一致。

**导入 Hammer 设置** 读取所选游戏安装的 `game\_toolsettings\hammer\settings.txt` 中已保存的 `BuildMap` 块，将已识别的 15 个编译开关、光照质量和分辨率导入为自定义设置。它不修改 Hammer 配置，不读取尚未保存的界面状态，也不导入预设编号、构建后动作或未识别字段；缺失字段保留工具当前值。

## Steam Audio 详细设置

主界面提供混响、传播路径、自定义数据、音频线程和 **严格烘焙模式**。严格模式使用本机 Hammer 实际生成的 `-sabakestrictmode`，仅在至少一个音频阶段启用时加入命令。

点击 **Steam Audio → 地图音频设置…** 后先显示窗口，再从当前地图和安装的 `game\csgo\csgo.fgd` 读取数据；加载中可取消。常见的 DMX binary 9 VMAP 会直接按引用读取 `worldspawn` 属性，不再为了显示设置而转换整张地图；不识别的布局回退到 Valve 转换器。重新打开时会重读文件。首个标签页立即填充，另外两个切换时再创建。界面显示地图当前值、FGD 参考默认值和字段说明。本机 FGD 共 35 项：混响 13 项、传播路径 10 项、自定义数据 12 项；字段数量随安装版本变化。

- 空值表示未设置／继承，不会自动把 FGD 默认值写入地图。
- 实际烘焙应把对应的 **重烘焙模式** 设为 **自动 / Auto**。当前本机编译器将已弃用的 **手动 / Manual** 按 **清理 / Cleanup** 处理；仅勾选主界面的烘焙阶段并不保证地图配置允许生成数据。
- 点击 **保存地图** 才修改文件，只保存改动的属性。原图在同目录备份为 `地图.vmap.audio-时间-标识.bak`；其他程序已改动原图时会拒绝覆盖，要求重新打开设置。
- 二进制 VMAP 使用安装自带的 `dmxconvert.exe` 转换，在临时副本中编辑，并在回转后核对版本和其他地图数据；校验不通过不会替换原图。
- 编辑前先在 Hammer 保存地图，保存音频设置后在 Hammer 重新载入，避免编辑器中的旧副本覆盖新设置。

## 地图预检与 Hammer 原生检查

**立即检查** 和 **构建前检查输入和输出** 检查工具文件、输入位置、VMAP DMX 文件头、输出目录结构及可识别的清单条目。**查看问题** 展示错误和提示；有错误时构建前预检会阻止启动编译器。输出目录的实际写入权限在开始构建时确认。

通过时显示简短摘要；有问题时，先看错误，再看提示，点击某一项可查看完整说明和自动换行的路径。**复制报告** 保留完整结果。音频设置、预检、提示与确认窗口沿用工具图标。

清单中的绝对 `.vmap` 路径可逐项检查；相对路径、通配符、非地图资源及其他语法交给 Valve 编译器处理，不会被标成已经验证。单个清单最多预检 10000 行，超过 8 MiB 时跳过逐项预检并给出提示。

**预检通过不等于 Hammer 地图检查通过。** 独立工具没有执行 Hammer 的完整几何、实体关系或未保存内容检查。**Hammer 检查** 尝试前置匹配地图的现有 Hammer 窗口；之后在 Hammer 按 `F9`，使用 **Check Now / View Issues**。原生检查和结果查看在 Hammer 中完成。

## 运行地图与构建后动作

在 **构建动作 / 控制台** 可选择成功编译后加载引擎、构建反射贴图、生成小地图、恢复相机和前置引擎，也可输入每行一条的附加控制台命令。**生成小地图会替换已有的小地图图片**。`buildcubemaps`、`minimap_create` 和相机命令会显示在预览中。

运行支持 `content\csgo\maps` 或 `content\csgo_addons\<插件>\maps` 下的单张地图，包括嵌套子目录。插件地图使用 `map_workshop <插件名> <相对地图名>`，普通地图使用 `map <相对地图名>`。运行前必须已在当前安装的 `game` 输出目录生成对应 VPK。文件清单、prefab 及游戏目录外的自定义输出不可直接运行，防止误载入游戏目录中遗留的旧 VPK；自定义输出编译仍可正常使用，取消自动加载即可。

**读取地图已保存视角** 读取 VMAP 的 `defaultcamera`，从位置和观察点计算角度，然后启用相机恢复。也可手填 `X Y Z` 和 `Pitch Yaw Roll`。这读取的是磁盘上保存的视角，不会同步 Hammer 尚未保存的实时相机；恢复使用 `setpos_exact` 与 `setang_exact`。

当指定安装的 CS2 已运行时，程序不会把第二次启动当作命令执行成功。使用 **复制地图命令** 在该实例的控制台加载地图，待加载完成，再用 **复制加载后命令** 执行烘焙、相机和附加操作。只有可执行文件完整路径匹配所选安装的进程才会被前置；其他安装或路径无法确认的实例会给出明确提示。

没有现有实例时，工具以 `-steam -tools -console` 启动 CS2，并按需传入 `-addon` 和 `+` 控制台命令。**新实例中地图加载与后续命令的实际异步时序尚未经过游戏内验证**；状态只确认启动请求，不确认地图加载、反射贴图或小地图生成完成。请查看引擎控制台，如果后续命令早于加载完成，待地图就绪后执行 **复制加载后命令** 中的内容。完整原生检查、未保存实时视角和引擎内执行结果仍需在 Hammer／CS2 中确认，因此本版本不宣称独立复现了全部 Hammer 编辑器行为。

## 输出目录

- 默认写入当前安装的 `game` 目录。直接粘贴绝对路径、展开下拉列表选最近目录，或点 **选目录** 使用带地址栏的 Windows 文件夹窗口。
- 切换地图保留当前输出选择。**用游戏目录** 恢复自动模式。程序记住输出模式、最近八个目录、上次的地图、手动指定的游戏、界面语言和编译／运行设置。
- **预计 VPK** 提供完整路径，双击复制。`content\csgo_addons\demo\maps\sky\evening.vmap` 会生成 `<输出根目录>\csgo_addons\demo\maps\sky\evening.vpk`。如果选中已安装游戏的 `csgo_addons\…\maps`，界面会提示换算后的根目录。
- 输出根目录包含中文或其他非 ASCII 字符时，程序在编译期间临时映射一个空闲盘符，让 Valve 工具直接写入该目录。结束和取消都会释放盘符。**复制 PowerShell** 包含重现该操作所需的命令。文件清单 `.txt` 使用 `-filelist`，每个条目分别输出。

## 大场景排查

**仅世界** 生成世界几何，关闭光照、物理、可见性、导航和音频。遇到大场景失败时，可从该组合逐项启用阶段，比较日志和资源占用；调整后的界面显示自定义预设。

编译日志沿用 CS2 Hammer 的配色。资源加载失败显示为红色，缺失材质纹理显示为黄色，同一行的编译汇总也保留工具指定的颜色。界面通过 `-html` 读取这些颜色。**复制 PowerShell** 导出的命令在终端显示纯文本。

日志区实时显示 stdout 和 stderr。**打开日志** 查看完整记录。失败时状态栏会给出退出码和可定位的日志行，识别到阶段时一并显示。完整日志位于 `%LOCALAPPDATA%\CS2MapCompiler\logs`，清屏只影响窗口。单图编译同时检查预计 VPK 是否存在。写包失败或所有输入都跳过时，即使工具返回 0，也会报告失败。

## 路径与参数

Steam 探测读取 `libraryfolders.vdf` 和 `appmanifest_730.acf` 的 `installdir`，在多个候选中优先选取带 `resourcecompiler.exe` 和 `gameinfo.gi` 的安装。**重检** 重新搜索，**指定** 可选择 `cs2.exe` 或 `resourcecompiler.exe`。

当前 CS2 路径使用 `-game`、`-i` 或 `-filelist`、`-outroot`。世界调试选项分别生成 `-debugvisgeo` 与 `-tileMeshBaseGeometry`。`-entities` 单独构建实体。GPU 烘焙使用 `-bakelighting`、`-lightmapMaxResolution` 和 `-lightmapVRadQuality`。已移除旧界面默认附加的 `-dxlevel 110`、`-lightmapDoWeld` 和 `-lightmapLocalCompile`。**附加参数** 保留按工具版本选用的诊断开关，默认关闭。

## 验证记录

**2.4（2026-12-12）：** x64 Release 通过 211 项回归检查。对同一张 359,171,096 字节 VMAP，在本机分别启动新旧程序，从主窗的音频按钮点击开始计时：

| 版本 / 操作 | 到弹窗可见并绘制 | 到首个设置页可编辑 |
| --- | ---: | ---: |
| 2.3 首次打开 | 34.248 秒 | 34.248 秒 |
| 2.4 首次打开 | 0.047 秒 | 0.555 秒 |
| 2.4 再次打开 | 0.047 秒 | 0.550 秒 |
| 2.4 加载中取消后重开 | 0.033 秒 | 0.546 秒 |

“首次”指本轮测试进程内首次打开，不代表清空系统文件缓存后的冷读。仅打开、关闭或取消，未写入或编译该大地图，前后 SHA-256 相同。官方二进制模板的独立副本通过修改、备份原字节和重新读取验证；测试也覆盖外部修改拒绝覆盖、无修改不写入、换图和中英弹窗。证据：`.build/button-qa/button-2.3.txt`、`.build/button-qa/button-2.4-final.txt`、`.build/verified-2.4/regression-result.txt`、`.build/audio24/result-final.txt`。

2.4 还使用官方 `template_defuse.vmap` 的副本实际运行了 Valve 编译器。关闭光照，启用世界、物理、VIS、导航和音频阶段，17.30 秒结束，汇总 `16 compiled, 0 failed`，生成 72,212 字节 VPK。日志另记录缺少 `detail_prop_types` 和一项天空盒材质。此测试未运行游戏。完整记录见 `.build/smoke-2.4/result.txt`。

2026-12-12 的 2.3 集成验证：x64 Release 构建通过，156 项回归通过；官方模板副本的真实编译返回 0，汇总 `16 compiled, 0 failed`，生成 72,212 字节 VPK（关闭光照，验证世界、物理、VIS、导航与音频阶段调度；模板 Manual 音频模式按 Cleanup 处理，未验证实际声学烘焙）。音频编辑的流式二进制往返、备份原始字节和重新读取通过。359,171,096 字节用户地图的只读测试取得 35 项 worldspawn 属性及保存视角，测试进程峰值工作集约 35 MiB，读取约 71 秒；原图哈希未变。界面已检查编译设置、构建动作和中英文布局。相关证据保存在 `.build/regression-result.txt`、`.build/audio-check/result.txt` 和 `.build/smoke-logs/`。

2.3 的参数依据包含本机 Hammer Build Map 的实际命令预览，以及安装中的 `gameinfo.gi`、`csgo.fgd` 和已保存 `BuildMap` 设置。严格音频模式和小地图命令通过切换原生界面选项核对；该操作未执行地图构建或游戏运行。新增引擎后端的 28 条回归覆盖路径映射、命令引用、相机转换、无效输入和指定安装匹配；它们不代表游戏内执行验证。音频编辑另用 Valve 模板副本验证二进制转换、保存及往返读取。

以下为 2.2 留存的本机验证记录（2026-12-06），并非对 2.3 全部新动作重新做过实测：

- CS2 `PatchVersion=1.42.0.1`，Steam App 730 `buildid=27045800`。调用本机 `game\bin\win64\resourcecompiler.exe`，对照其 `-help`、安装中的 Hammer 参数和实际输出。
- 用 Valve `template_defuse.vmap` 的临时副本跑通仅世界、仅实体、文件清单，验证嵌套的 `maps` 和 `prefabs` 路径。512 预览光照实际启动了 VRAD3-GPU，同时启用物理、VIS、导航和三个 Steam Audio 阶段，汇总为 `20 compiled, 0 failed`。音频数据的保留或清理取决于模板的烘焙设置。
- 从界面向带中文和空格的目录编译并核对 VPK。另验证了复制的 PowerShell 命令、取消编译与盘符释放、原生选目录和取消、语言切换、换图保留路径，以及退出码为 0 的无效输入。
- 上述测试使用模板副本。48 万面工程的峰值内存和最终质量光照仍需使用该工程的日志判断。

## 源码与构建

工程为 WinForms / .NET Framework 4.8，基于 `dirtkiller23/CS2ResourceCompiler`。在 Visual Studio 开发者 PowerShell 打开源码根目录后运行以下命令。

```powershell
msbuild CS2MapCompiler.sln /t:Rebuild /p:Configuration=Release
msbuild tests\CS2MapCompiler.Tests.csproj /p:Configuration=Release
.\tests\bin\Release\CS2MapCompiler.Tests.exe
```

| 文件 | 作用 |
| --- | --- |
| `CS2MapCompiler\ToolPaths.cs` | 发现 Steam 安装，从内容相对路径推导实际 VPK |
| `CS2MapCompiler\BuildPlan.cs` | 编译阶段、Windows 参数引用与 PowerShell 导出 |
| `CS2MapCompiler\HammerSettings.cs` | 导入 Hammer 已保存的编译选项 |
| `CS2MapCompiler\MapPreflight.cs`、`HammerEditor.cs` | 独立输入预检与 Hammer 检查入口 |
| `CS2MapCompiler\SteamAudioSettings.cs`、`FastMapMetadata.cs` | FGD 属性、快速读取 VMAP、编辑、备份和转换校验 |
| `CS2MapCompiler\SteamAudioDialog.cs`、`PreflightDialog.cs`、`StudioDialog.cs` | 异步音频编辑界面、预检报告和弹窗样式 |
| `CS2MapCompiler\EngineRun.cs` | 运行计划、控制台命令、保存相机转换和引擎启动 |
| `CS2MapCompiler\CompilerLogReader.cs`、`CompilerConsole.cs` | 解码实时输出，在窗口中按工具指定的颜色分段显示 |
| `CS2MapCompiler\CompileRun.cs` | 启停进程、实时日志、诊断行与异常结束 |
| `CS2MapCompiler\OutputDrive.cs` | 非 ASCII 输出目录的临时映射与释放 |
| `CS2MapCompiler\Form1.cs`、`Form1.Designer.cs`、`Form1.Hammer.cs` | 双语界面、构建设置、构建动作和输出历史 |

## English

**2.4:** The Steam Audio editor opens immediately while the map loads in the background. Loading can be cancelled. Common binary VMAPs no longer need full conversion just to preview settings. Audio, preflight and message dialogs use the application icon. The preflight report wraps long paths and can be copied; advanced settings and the command preview can be collapsed.

Open a map, choose a preset under **Compile settings**, then choose **Compile**. Version 2.3 adds **Full**, saved Hammer settings import, Steam Audio strict mode and an FGD-driven audio settings editor (35 fields in the verified installation), input preflight, and **Build actions / Console**. Audio settings modify the saved map with a backup; reload it in Hammer afterward.

**Run** uses the existing VPK in the installed game's output tree. A running CS2 instance requires two manual steps: **Copy map command**, wait for the map to load, then **Copy after-load commands**. New-process startup requests the selected actions but their ordering around asynchronous map loading has not been verified in-game. The saved camera reader does not track unsaved Hammer views. Preflight checks paths, headers and lists; use Hammer's **Check Now / View Issues** for complete geometry checks.

Build with Visual Studio MSBuild and the .NET Framework 4.8 targeting pack using the commands above.
