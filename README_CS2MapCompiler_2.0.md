# CS2 Map Compiler 2.0（中英双语）

基于 [dirtkiller23/CS2ResourceCompiler](https://github.com/dirtkiller23/CS2ResourceCompiler) 的 WinForms 版本修复并更新。

## 直接使用

运行本目录下的：

- `CS2MapCompiler.exe`

默认界面为中文；右上角 **English / 中文** 按钮可随时切换。

如果程序没有自动找到 CS2：

1. 点击 **自定义路径 / Custom Path**；
2. 选择当前 CS2 安装目录里的：
   `...\Counter-Strike Global Offensive\game\bin\win64\cs2.exe`
   或 `resourcecompiler.exe`；
3. 顶部状态显示 **已找到 / Found** 后即可打开 `.vmap` 并编译。

程序支持把游戏装在非标准文件夹名下的情况，例如：
`Counter-Strike Global Offensive 730`。

编译日志会写入程序同目录的：

- `CS2MapCompiler_last.log`

## 2.0 修复与更新

- 修复启动时报错：
  `值不能为 null。参数名: path1`
  原因是没有找到 CS2 时，代码仍对空路径执行 `Path.Combine`。现在所有路径都做了空值保护。
- 重写 Steam 库扫描：
  - 支持 `libraryfolders.vdf` 的当前格式；
  - 支持非标准安装文件夹名（例如 `... 730`）；
  - 支持手动选择 `cs2.exe` / `resourcecompiler.exe`。
- 按当前 CS2 `resourcecompiler` 更新编译参数：
  - 保留 `-world` / `-entities` / `-phys` / `-vis` / `-nav` / `-sareverb` / `-sapaths` 等当前仍有效的参数；
  - 继续使用 `-fshallow` / `-maxtextureres` / `-dxlevel` 等当前版本仍接受的基础参数；
  - `-entities` 现在只构建实体，不再额外附加世界/光照阶段；
  - 不再强制输出 HTML 日志，使用纯文本日志，便于直接阅读。
- CS2 的 CPU 光照烘焙选项已禁用并显示说明：CS2 自 2024 年 10 月后不再支持 `-lightmapcpu`。
- 捕获 `resourcecompiler` 的 stdout 和 stderr，避免日志丢失或管道阻塞；失败时弹窗显示退出码和日志路径。
- 修正已有 vpk 的覆盖检测路径（`game\csgo_addons\<addon>\maps\<map>.vpk`，兼容 `map` 单数目录）。
- UI 中英双语切换，包含界面文字、预设按钮、状态和帮助提示。
- 加宽/重新排布了原版过于拥挤的控件，修复中文/英文标签互相遮挡的问题。

## 兼容性结论

原仓库的核心编译流程仍可用于当前 Hammer / `resourcecompiler`，但不能原样使用：

- 原版的启动崩溃是路径为空导致的，不是 Hammer 编译参数本身；
- 原版对非标准 CS2 安装目录不兼容；
- 原版在 CS2 上仍显示可用的 CPU 烘焙已经过时；
- 原版 UI 的固定坐标在中文标签下会严重重叠。

本版本已按当前 `resourcecompiler` 的核心地图编译参数修正，并用一张小型测试地图实际跑通了：

```text
-world -nosettle -skipauxfiles -nolightmaps
```

即世界几何 + 实体打包流程。完整光照/VRAD3/Steam Audio 仍建议先用地图副本测试，因为不同地图的资产和规模差异很大。

## 源码与构建

源码仍在：

`CS2ResourceCompiler-master\`

构建环境：

- Visual Studio 2022 / MSBuild；
- .NET Framework 4.8。

构建命令：

```powershell
msbuild CS2ResourceCompiler-master\CS2MapCompiler.sln /t:Rebuild /p:Configuration=Release
```

输出：

`CS2ResourceCompiler-master\CS2MapCompiler\bin\Release\CS2MapCompiler.exe`

## 备份

首次修改前的文件已备份为：

- `CS2MapCompiler.exe.bak_20261206_112145`
- `CS2MapCompiler.exe.config.bak_20261206_112145`
- `CS2ResourceCompiler-master_backup_20261206_112145\`

---

# English summary

This is a repaired and updated build of the original WinForms GUI.

- Fixed the startup crash `Value cannot be null. Parameter name: path1`.
- Added safe game detection, including non-standard CS2 folders such as `Counter-Strike Global Offensive 730`.
- Updated the map-compile flags for the current CS2 `resourcecompiler`; CPU lightmap baking is disabled for CS2.
- Added a Chinese/English switch in the top-right corner.
- Added stdout/stderr capture and `CS2MapCompiler_last.log`.
- Improved control spacing so translated labels no longer overlap.

Run `CS2MapCompiler.exe` from this folder. If the game is not found, use **Custom Path** and select `...\game\bin\win64\cs2.exe` (or `resourcecompiler.exe`).

The core flags were validated against the current Workshop Tools with a small test map (`-world -nosettle -skipauxfiles -nolightmaps`). Test full lighting/VRAD3 on a copy of your map first.
