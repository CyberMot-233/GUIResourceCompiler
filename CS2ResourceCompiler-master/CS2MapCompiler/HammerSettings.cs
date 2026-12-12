using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace CS2MapCompiler
{
    internal static class HammerSettings
    {
        // These names are taken from Hammer's saved BuildMap block, not command-line guesses.
        private static readonly string[][] Flags = {
            new[] { "BuildMapWorld_2", "buildworld" }, new[] { "BuildMapEntities", "entsOnly" },
            new[] { "BuildOnlyBaseTileGometry", "onlyBaseTileMesh" }, new[] { "DebugVisGeometry", "debugVisGeo" },
            new[] { "BuildBakedLighting", "genLightmaps" }, new[] { "BuildDeformablesGeometry", "buildDeformables" },
            new[] { "BuildMapPhysics", "buildPhys" }, new[] { "BuildMapPreSettlePhysics", "settlephys" },
            new[] { "BuildWorldSurfaceEffects", "builddynamicsurfaceeffects" }, new[] { "RebakeWorldSurfaceEffects", "rebakesurfacegraph" },
            new[] { "BuildMapVis", "buildVis" }, new[] { "BuildMapNav", "buildNav" },
            new[] { "BuildSteamAudioReverb", "saReverb" }, new[] { "BuildSteamAudioPaths", "baPaths" },
            new[] { "BuildSteamAudioCustomData", "bakeCustom" }
        };

        public static string PathFor(ToolInstall tools)
        {
            return tools == null ? null : Path.Combine(tools.Game, "_toolsettings", "hammer", "settings.txt");
        }

        public static int Import(string path, BuildOptions options)
        {
            if (options == null) throw new ArgumentNullException(nameof(options));
            if (new FileInfo(path).Length > 2 * 1024 * 1024) throw new InvalidDataException("Hammer settings file is too large.");
            var values = ReadBuildMap(File.ReadAllText(path));
            int count = 0;
            foreach (string[] pair in Flags)
            {
                string value;
                bool enabled;
                if (!values.TryGetValue(pair[0], out value) || !TryBoolean(value, out enabled)) continue;
                options.Set(pair[1], enabled);
                count++;
            }
            int number;
            string raw;
            if (values.TryGetValue("BakedLightingQuality", out raw) && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out number) && number >= 0 && number <= 2)
            {
                options.Quality = number;
                count++;
            }
            if (values.TryGetValue("LightMapResolution", out raw) && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out number) && new[] { 512, 1024, 2048, 4096, 8192 }.Contains(number))
            {
                options.Resolution = number;
                count++;
            }
            // Missing/unknown fields retain the application's existing values. A saved preset
            // number is not imported: its mapping is an editor detail, and may vary by game.
            return count;
        }

        private static bool TryBoolean(string value, out bool result)
        {
            if (value == "1") { result = true; return true; }
            if (value == "0") { result = false; return true; }
            return bool.TryParse(value, out result);
        }

        private static Dictionary<string, string> ReadBuildMap(string text)
        {
            var tokens = Regex.Matches(text, @"//[^\r\n]*|/\*[\s\S]*?\*/|<!--[\s\S]*?-->|""(?:\\.|[^""\\])*""|[{}=]|[^\s{}=]+")
                .Cast<Match>().Select(m => m.Value).Where(v => !v.StartsWith("//", StringComparison.Ordinal) && !v.StartsWith("/*", StringComparison.Ordinal) && !v.StartsWith("<!--", StringComparison.Ordinal)).ToArray();
            int depth = 0;
            for (int i = 0; i + 2 < tokens.Length; i++)
            {
                if (depth <= 1 && tokens[i].Trim('"') == "BuildMap" && tokens[i + 1] == "=" && tokens[i + 2] == "{")
                {
                    var result = new Dictionary<string, string>(StringComparer.Ordinal);
                    int blockDepth = 1;
                    for (int j = i + 3; j < tokens.Length; j++)
                    {
                        if (tokens[j] == "{") { blockDepth++; continue; }
                        if (tokens[j] == "}") { if (--blockDepth == 0) return result; continue; }
                        if (blockDepth == 1 && j + 2 < tokens.Length && tokens[j + 1] == "=" && tokens[j + 2] != "{")
                        {
                            result[tokens[j].Trim('"')] = tokens[j + 2].Trim('"');
                            j += 2;
                        }
                    }
                    throw new InvalidDataException("Hammer BuildMap settings block is incomplete.");
                }
                if (tokens[i] == "{") depth++;
                else if (tokens[i] == "}") depth--;
            }
            throw new InvalidDataException("Hammer settings do not contain a BuildMap block.");
        }
    }
}
