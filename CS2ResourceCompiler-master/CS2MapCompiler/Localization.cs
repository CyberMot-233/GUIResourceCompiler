using System;
using System.Collections.Generic;

namespace CS2MapCompiler
{
    /// <summary>
    /// Small, dependency-free localisation layer for the WinForms UI.
    /// Chinese is the default; the button in the top-right switches to English.
    /// </summary>
    internal static class Localization
    {
        public static bool Chinese = true;

        public static string T(string english, string chinese)
        {
            return Chinese ? chinese : english;
        }

        public static string Help(string key)
        {
            if (key == null)
            {
                return null;
            }

            Dictionary<string, string> table = Chinese ? HelpZh : HelpEn;
            string value;
            return table.TryGetValue(key, out value) ? value : null;
        }

        private static readonly Dictionary<string, string> HelpEn = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "labelBuildWorld", "Build world." },
            { "labelEntsOnly", "Compile only entities. Useful for testing small changes." },
            { "labelSettlePhys", "Pre-Settle physics objects." },
            { "labelDebugVisGeo", "Debug VIS Geometry." },
            { "labelOnlyBaseTileMesh", "Only base Tile Mesh geometry." },
            { "labelDynamicSurfaceEffects", "Build world dynamic surface effects." },
            { "labelDeformable", "Build deformable geometry." },
            { "labelgenLightmaps", "Bake lightmaps. GPU with RT support required." },
            { "labelCPUcompile", "CPU lightmap baking is not supported by CS2 since October 2024." },
            { "labelCompression", "Enable/Disable lightmap compression." },
            { "labelnoiseremoval", "Enable/Disable lightmap denoising." },
            { "labelnoLightCalc", "Disable lighting calculations (useful for debugging texel density/chart allocation)." },
            { "labeluseDeterCharts", "Use deterministic lightmap charts during bake." },
            { "labellargesize", "Make larger VRAD3 blocks at the cost of higher VRAM usage." },
            { "labelbuildPhys", "Build collision physics mesh." },
            { "labelbuildVis", "Build visibility for optimization. Must be set to On in shipping maps." },
            { "labelbuildNav", "Build navigation mesh for NPCs / CS Bots." },
            { "labelgridNav", "Build grid navigation mesh for Dota NPCs." },
            { "labelnavDbg", "Save nav debug stages to file." },
            { "labelsaReverb", "Build Steam Audio reverb data." },
            { "labelsaPaths", "Build Steam Audio pathing data." },
            { "labelbakeCustom", "Build Steam Audio custom data (occlusions and materials)." },
            { "labelRebakeSurfaceGraph", "Rebake all surface effects from scratch (recommended)." }
        };

        private static readonly Dictionary<string, string> HelpZh = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "labelBuildWorld", "构建世界几何。" },
            { "labelEntsOnly", "只编译实体，适合快速测试小改动。" },
            { "labelSettlePhys", "预沉降物理对象，避免地图加载时物体移动。" },
            { "labelDebugVisGeo", "输出可见性调试几何。" },
            { "labelOnlyBaseTileMesh", "只构建基础 Tile Mesh 几何。" },
            { "labelDynamicSurfaceEffects", "构建世界动态表面效果。" },
            { "labelDeformable", "构建可变形几何。" },
            { "labelgenLightmaps", "烘焙光照贴图；需要支持光线追踪的 GPU。" },
            { "labelCPUcompile", "CS2 自 2024 年 10 月起已移除 CPU 光照烘焙。" },
            { "labelCompression", "启用或关闭光照贴图压缩。" },
            { "labelnoiseremoval", "启用或关闭光照贴图降噪。" },
            { "labelnoLightCalc", "禁用光照计算，仅用于调试纹素密度或图表分配。" },
            { "labeluseDeterCharts", "烘焙时使用确定性的光照贴图图表。" },
            { "labellargesize", "使用更大的 VRAD3 烘焙块，但会占用更多显存。" },
            { "labelbuildPhys", "构建碰撞物理网格。" },
            { "labelbuildVis", "构建可见性优化；发布地图必须开启。" },
            { "labelbuildNav", "为 NPC / CS Bot 构建导航网格。" },
            { "labelgridNav", "为 Dota NPC 构建网格导航。" },
            { "labelnavDbg", "将导航调试阶段保存到文件。" },
            { "labelsaReverb", "构建 Steam Audio 混响数据。" },
            { "labelsaPaths", "构建 Steam Audio 路径数据。" },
            { "labelbakeCustom", "构建 Steam Audio 自定义数据（遮挡与材质）。" },
            { "labelRebakeSurfaceGraph", "从头重新烘焙所有表面效果（推荐）。" }
        };
    }
}
