# CS2 地图编译器 2.2

双击 `CS2MapCompiler.exe`，选择或拖入一张 `.vmap`，然后点击 **开始编译**。`Ctrl+O` 打开地图，`F5` 开始编译。右上角切换中文和 English。

## 输出目录

- 默认写入当前安装的 `game` 目录。直接粘贴绝对路径、展开下拉列表选最近目录，或点 **选目录** 使用带地址栏的 Windows 文件夹窗口。
- 切换地图保留当前输出选择。**用游戏目录** 恢复自动模式。程序记住输出模式、最近八个目录、上次的地图、手动指定的游戏和界面语言。
- **预计 VPK** 提供完整路径，双击复制。`content\csgo_addons\demo\maps\sky\evening.vmap` 会生成 `<输出根目录>\csgo_addons\demo\maps\sky\evening.vpk`。如果选中已安装游戏的 `csgo_addons\…\maps`，界面会提示换算后的根目录。
- 输出根目录包含中文或其他非 ASCII 字符时，程序在编译期间临时映射一个空闲盘符，让 Valve 工具直接写入该目录。结束和取消都会释放盘符。**复制 PowerShell** 包含重现该操作所需的命令。文件清单 `.txt` 使用 `-filelist`，每个条目分别输出。

## 大场景排查

默认的 **仅世界** 用四个以内的编译线程，生成世界几何，关闭光照、物理、可见性、导航和音频。**快速** 增加物理。**标准** 和 **最终** 会启用更多阶段。也可以逐项勾选，界面随即显示自定义预设。

编译日志沿用 CS2 Hammer 的配色。资源加载失败显示为红色，缺失材质纹理显示为黄色，同一行的编译汇总也保留工具指定的颜色。界面通过 `-html` 读取这些颜色。**复制 PowerShell** 导出的命令在终端显示纯文本。

日志区实时显示 stdout 和 stderr。**打开日志** 查看完整记录。失败时状态栏会给出退出码和可定位的日志行，识别到阶段时一并显示。完整日志位于 `%LOCALAPPDATA%\CS2MapCompiler\logs`，清屏只影响窗口。单图编译同时检查预计 VPK 是否存在。写包失败或所有输入都跳过时，即使工具返回 0，也会报告失败。

## 路径与参数

Steam 探测读取 `libraryfolders.vdf` 和 `appmanifest_730.acf` 的 `installdir`，在多个候选中优先选取带 `resourcecompiler.exe` 和 `gameinfo.gi` 的安装。**重检** 重新搜索，**指定** 可选择 `cs2.exe` 或 `resourcecompiler.exe`。

当前 CS2 路径使用 `-game`、`-i` 或 `-filelist`、`-outroot`。世界调试选项分别生成 `-debugvisgeo` 与 `-tileMeshBaseGeometry`。`-entities` 单独构建实体。GPU 烘焙使用 `-bakelighting`、`-lightmapMaxResolution` 和 `-lightmapVRadQuality`。已移除旧界面默认附加的 `-dxlevel 110`、`-lightmapDoWeld` 和 `-lightmapLocalCompile`。**附加参数** 保留按工具版本选用的诊断开关，默认关闭。

## 本机验证记录（2026-12-06）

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
| `CS2MapCompiler\CompilerLogReader.cs`、`CompilerConsole.cs` | 解码实时输出，在窗口中按工具指定的颜色分段显示 |
| `CS2MapCompiler\CompileRun.cs` | 启停进程、实时日志、诊断行与异常结束 |
| `CS2MapCompiler\OutputDrive.cs` | 非 ASCII 输出目录的临时映射与释放 |
| `CS2MapCompiler\Form1.cs`、`Form1.Designer.cs` | 双语交互、输出历史与界面布局 |

## English

Open a map, keep the automatic game output or paste a custom folder, then choose **Compile**. The right pane previews the VPK, exports the PowerShell command and streams the compiler log. **World only** isolates world geometry for memory troubleshooting. Build with Visual Studio MSBuild and the .NET Framework 4.8 targeting pack.
