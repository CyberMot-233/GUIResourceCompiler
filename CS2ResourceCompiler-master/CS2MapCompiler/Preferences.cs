using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace CS2MapCompiler
{
    internal sealed class Preferences
    {
        internal static readonly string Storage = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CS2MapCompiler");
        private readonly string file;
        public string LogDirectory { get { return Path.Combine(Path.GetDirectoryName(file), "logs"); } }
        public bool Chinese = true, AutoOutput = true;
        public string Install, Map, Custom;
        public bool HasBuildSettings, CheckBeforeBuild = true;
        public Preset SelectedPreset = Preset.World;
        public readonly BuildOptions Build = new BuildOptions();
        public readonly EngineOptions Engine = new EngineOptions();
        public readonly List<string> Recent = new List<string>();
        private Preferences(string path) { file = path; }

        public static Preferences Load(string path = null)
        {
            var prefs = new Preferences(path ?? Path.Combine(Storage, "preferences.xml"));
            try
            {
                if (!File.Exists(prefs.file)) return prefs;
                var root = XDocument.Load(prefs.file).Root;
                if (root == null || root.Name != "settings") return prefs;
                prefs.Chinese = (string)root.Element("language") != "en";
                prefs.AutoOutput = (string)root.Element("mode") != "custom";
                prefs.Install = (string)root.Element("install"); prefs.Map = (string)root.Element("map"); prefs.Custom = (string)root.Element("custom");
                prefs.Recent.AddRange(root.Elements("recent").Select(x => Paths.Absolute(x.Value)).Where(x => x != null).Distinct(Paths.IgnoreCase).Take(8));
                var build = root.Element("build");
                if (build != null)
                {
                    prefs.HasBuildSettings = true;
                    Preset saved;
                    if (Enum.TryParse((string)build.Attribute("preset"), out saved) && Enum.IsDefined(typeof(Preset), saved)) prefs.SelectedPreset = saved;
                    prefs.Build.Flags.UnionWith(build.Elements("flag").Select(x => x.Value));
                    prefs.Build.Threads = ReadInt(build, "threads", prefs.Build.Threads, 1, Environment.ProcessorCount);
                    prefs.Build.AudioThreads = ReadInt(build, "audioThreads", prefs.Build.AudioThreads, 1, Environment.ProcessorCount);
                    prefs.Build.Resolution = ReadInt(build, "resolution", 1024, 64, 32768);
                    prefs.Build.Quality = ReadInt(build, "quality", 0, 0, 2);
                    prefs.CheckBeforeBuild = ReadBool(build, "checkBeforeBuild", true);
                }
                var engine = root.Element("engine");
                if (engine != null)
                {
                    prefs.Engine.LoadAfterBuild = ReadBool(engine, "load", false);
                    prefs.Engine.BuildCubemaps = ReadBool(engine, "cubemaps", true);
                    prefs.Engine.CreateMinimap = ReadBool(engine, "minimap", false);
                    prefs.Engine.MatchCamera = ReadBool(engine, "camera", false);
                    prefs.Engine.BringToFront = ReadBool(engine, "foreground", true);
                    prefs.Engine.CameraPosition = (string)engine.Element("position") ?? "";
                    prefs.Engine.CameraAngles = (string)engine.Element("angles") ?? "";
                    prefs.Engine.ExtraCommands = (string)engine.Element("commands") ?? "";
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.Xml.XmlException) { }
            return prefs;
        }

        private static int ReadInt(XElement root, string key, int fallback, int min, int max)
        {
            int value;
            return int.TryParse((string)root.Element(key), out value) && value >= min && value <= max ? value : fallback;
        }
        private static bool ReadBool(XElement root, string key, bool fallback)
        {
            bool value;
            return bool.TryParse((string)root.Element(key), out value) ? value : fallback;
        }

        public void Remember(string path)
        {
            path = Paths.Absolute(path);
            if (path == null) return;
            Recent.RemoveAll(p => Paths.IgnoreCase.Equals(path, p)); Recent.Insert(0, path);
            if (Recent.Count > 8) Recent.RemoveAt(8);
        }

        public void Save()
        {
            string pending = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                new XDocument(new XElement("settings", new XElement("language", Chinese ? "zh" : "en"),
                    new XElement("mode", AutoOutput ? "auto" : "custom"), new XElement("install", Install), new XElement("map", Map),
                    new XElement("custom", Custom), Recent.Select(p => new XElement("recent", p)),
                    HasBuildSettings ? new XElement("build", new XAttribute("preset", SelectedPreset),
                        new XElement("threads", Build.Threads), new XElement("audioThreads", Build.AudioThreads),
                        new XElement("resolution", Build.Resolution), new XElement("quality", Build.Quality),
                        new XElement("checkBeforeBuild", CheckBeforeBuild), Build.Flags.OrderBy(x => x).Select(x => new XElement("flag", x))) : null,
                    new XElement("engine", new XElement("load", Engine.LoadAfterBuild), new XElement("cubemaps", Engine.BuildCubemaps),
                        new XElement("minimap", Engine.CreateMinimap), new XElement("camera", Engine.MatchCamera),
                        new XElement("foreground", Engine.BringToFront), new XElement("position", Engine.CameraPosition),
                        new XElement("angles", Engine.CameraAngles), new XElement("commands", Engine.ExtraCommands)))).Save(pending);
                if (File.Exists(file)) File.Replace(pending, file, null); else File.Move(pending, file);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException) { }
            finally { try { File.Delete(pending); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }
    }
}
