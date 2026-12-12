using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using CS2MapCompiler;

internal static class SteamAudioRegressions
{
    private const string Fixture = "<!-- dmx encoding keyvalues2 4 format vmap 40 -->\r\n" +
        "\"$prefix_element$\" { \"id\" \"elementid\" \"prefix-one\" }\r\n" +
        "\"CMapRootElement\"\r\n{\r\n" +
        "  \"description\" \"string\" \"escaped \\\" } [ // not structure\"\r\n" +
        "  // \"EditGameClassProps\" { \"classname\" \"string\" \"worldspawn\" }\r\n" +
        "  \"children\" \"element_array\" [\r\n" +
        "    \"CMapEntity\" { \"entity_properties\" \"EditGameClassProps\" { \"classname\" \"string\" \"prop_static\" \"steamaudio_reverb_rays\" \"string\" \"333\" } }\r\n" +
        "  ]\r\n" +
        "  \"world\" \"CMapWorld\" {\r\n" +
        "    \"entity_properties\" \"EditGameClassProps\"\r\n    {\r\n" +
        "      \"classname\" \"string\" \"worldspawn\"\r\n" +
        "      \"steamaudio_reverb_rays\" \"string\" \"32768\"\r\n" +
        "      \"unrelated\" \"string\" \"素材\\\\path\"\r\n" +
        "    }\r\n  }\r\n}\r\n";

    private static bool Fails(Action action)
    {
        try { action(); return false; } catch (Exception ex) when (ex is InvalidDataException || ex is ArgumentException || ex is IOException) { return true; }
    }

    // Minimal binary-9 graph where an unrelated entity deliberately claims
    // worldspawn. The read-only cursor must follow root.world.entity_properties.
    private static MemoryStream BinaryPreview()
    {
        var stream = new MemoryStream();
        string[] strings = {"CMapRootElement","EditGameClassProps","CMapWorld","CStoredCamera","world","entity_properties","defaultcamera",
            "classname","worldspawn","steamaudio_reverb_rays","333","32768","position","lookat"};
        using (var w = new BinaryWriter(stream,new UTF8Encoding(false),true))
        {
            Action<string> z = value => { w.Write(Encoding.UTF8.GetBytes(value)); w.Write((byte)0); };
            Action<int,byte,int> prop = (key,type,val) => { w.Write(key); w.Write(type); w.Write(val); };
            z("<!-- dmx encoding binary 9 format vmap 40 -->\n");
            w.Write(1); w.Write(2);
            z("thumbnail"); w.Write((byte)6); w.Write(100); w.Write(new byte[100]);
            z("refs"); w.Write((byte)37); w.Write(2); z("a"); z("b");
            w.Write(strings.Length); foreach (var s in strings) z(s);
            w.Write(5); foreach(int type in new[]{0,1,2,1,3}) { w.Write(type); w.Write(0); w.Write(new byte[16]); }
            w.Write(2); prop(4,1,2); prop(6,1,4);
            w.Write(2); prop(7,5,8); prop(9,5,10);
            w.Write(1); prop(5,1,3);
            w.Write(2); prop(7,5,8); prop(9,5,11);
            w.Write(2); w.Write(12); w.Write((byte)10); w.Write(0f); w.Write(0f); w.Write(0f);
            w.Write(13); w.Write((byte)10); w.Write(1f); w.Write(0f); w.Write(0f);
        }
        stream.Position=0; return stream;
    }

    public static void Run(Action<bool, string> check, string temp)
    {
        using(var bin=BinaryPreview())
        {
            var fast = FastMapMetadata.Read(bin,false,CancellationToken.None);
            check(fast.Values.Count==1 && fast.Values["steamaudio_reverb_rays"]=="32768", "Binary fast-open skips thumbnails/references and follows the world reference, not decoy entity properties");
            string p,a;
            check(EngineCamera.TryReadText(FastMapMetadata.Read(bin,true,CancellationToken.None).CameraText,out p,out a) && p=="0 0 0", "Binary fast-open follows the saved camera without Valve conversion");
            bool cancelled=false;
            try { FastMapMetadata.Read(bin,false,new CancellationToken(true)); } catch(OperationCanceledException) { cancelled=true; }
            check(cancelled, "A cancelled metadata preview never starts scanning binary DMX");
        }
        var parsed = new SteamAudioText(Fixture);
        check(parsed.Values.Count == 1 && parsed.Values["steamaudio_reverb_rays"] == "32768", "Steam Audio reads only the worldspawn, ignoring other entities and commented structure");
        check(parsed.WithChanges(new Dictionary<string, string>()) == Fixture, "Opening and saving Steam Audio without changes preserves every character");
        var changes = new Dictionary<string, string> { { "steamaudio_reverb_rays", "65536" }, { "steamaudio_customdata_bake_materials", "1" } };
        string modified = parsed.WithChanges(changes);
        var reread = new SteamAudioText(modified);
        check(reread.Values["steamaudio_reverb_rays"] == "65536" && reread.Values["steamaudio_customdata_bake_materials"] == "1", "Steam Audio updates existing properties and adds missing properties");
        check(modified.Contains("\"steamaudio_reverb_rays\" \"string\" \"333\"") && modified.Contains("\"unrelated\" \"string\" \"素材\\\\path\"") && modified.Contains("// \"EditGameClassProps\""), "Steam Audio preserves other entities, unknown fields, escapes, and comments");
        string removed = reread.WithChanges(new Dictionary<string, string> { { "steamaudio_reverb_rays", null } });
        check(!new SteamAudioText(removed).Values.ContainsKey("steamaudio_reverb_rays"), "Unsetting an audio field removes its override instead of writing a default");
        check(Fails(() => new SteamAudioText(Fixture.Replace("\"prop_static\"", "\"worldspawn\""))), "Duplicate worldspawn is rejected");
        check(Fails(() => new SteamAudioText(Fixture.Replace("\"unrelated\"", "\"steamaudio_reverb_rays\""))), "Duplicate world property is rejected");
        check(Fails(() => new SteamAudioText(Fixture.TrimEnd().TrimEnd('}'))), "Truncated VMAP structure is rejected");
        check(Fails(() => new SteamAudioText(Fixture.Replace("keyvalues2 4", "binary 9"))), "Binary data cannot enter the text editor");
        check(Fails(() => parsed.WithChanges(new Dictionary<string, string> { { "classname", "other" } })), "Steam Audio cannot mutate unrelated world properties");
        check(SteamAudioText.Equivalent(Fixture, Fixture.Replace("prefix-one", "prefix-two")), "Binary round-trip comparison tolerates only the regenerated prefix ID");
        check(!SteamAudioText.Equivalent(Fixture, Fixture.Replace("32768", "32767")), "Binary round-trip comparison catches a changed map value");

        string fgd = Path.Combine(temp, "audio-schema.fgd");
        File.WriteAllText(fgd,
            "steamaudio_reverb_rays(integer) [ group=\"Steam Audio Reverb Settings\" ] : \"Baking Rays\" : \"32768\" : \"Number of rays.\"\n" +
            "steamaudio_customdata_bake_materials(boolean) [group=\"Steam Audio Custom Data Settings\"] : \"Bake Materials\" : \"0\" : \"Materials.\"\n" +
            "steamaudio_pathing_rebake_option(choices) [ group=\"Steam Audio Pathing Settings\" ]: \"Rebake Option\" : \"0\" : \"<b>Cleanup</b><br/>Manual\" =\n[\n\"0\":\"Cleanup\"\n\"1\":\"Manual\"\n\"2\":\"Auto\"\n]\n" +
            "steamaudio_reverb_grid_spacing(float) [group=\"Steam Audio Reverb Settings\"] : \"Grid Spacing\" : \"6\" : \"Meters.\"\n");
        var schema = SteamAudioField.ReadSchema(fgd);
        check(schema.Count == 4 && schema[0].Default == "32768" && schema[2].Choices["2"] == "Auto", "Audio schema reads installed FGD types, defaults, choices, and groups");
        check(schema[2].Description == "Cleanup\r\nManual", "FGD markup becomes readable descriptions");
        check(Fails(() => schema[0].Validate("NaN")) && Fails(() => schema[0].Validate("-1")), "Audio integer validation rejects malformed and negative values");
        check(Fails(() => schema[2].Validate("9")) && Fails(() => schema[3].Validate("0")) && Fails(() => schema[3].Validate("Infinity")), "Audio choices and numerical ranges are validated before writing");

        string map = Path.Combine(temp, "audio-map.vmap");
        File.WriteAllText(map, Fixture, new UTF8Encoding(true));
        byte[] original = File.ReadAllBytes(map);
        using (var document = SteamAudioMap.Read(map, null))
        {
            check(!document.Save(new Dictionary<string, string>(), schema) && document.BackupPath == null && original.SequenceEqual(File.ReadAllBytes(map)), "An unchanged settings dialog never rewrites or backs up the map");
            check(document.Save(changes, schema), "Steam Audio saves an actual change");
            check(File.Exists(document.BackupPath) && original.SequenceEqual(File.ReadAllBytes(document.BackupPath)), "Steam Audio keeps an exact original-file backup before replacement");
            byte[] bytes = File.ReadAllBytes(map);
            check(bytes.Take(3).SequenceEqual(new byte[] { 239, 187, 191 }), "Steam Audio preserves UTF-8 BOM");
            check(document.Save(new Dictionary<string, string> { { "steamaudio_reverb_rays", "8192" } }, schema), "A second save uses the updated snapshot without overwriting its own input");
            check(new SteamAudioText(File.ReadAllText(map)).Values["steamaudio_reverb_rays"] == "8192", "The second save's new value survives a fresh parse");
            File.AppendAllText(map, "// external edit after a successful save\n");
            string previousBackup = document.BackupPath;
            check(Fails(() => document.Save(changes, schema)) && document.BackupPath == previousBackup && File.ReadAllText(map).Contains("external edit after a successful save"),
                "Repeated saves reject conflicting edits made after the preceding successful save");
        }
        using (var document = SteamAudioMap.Read(map, null))
        {
            File.AppendAllText(map, "// external edit\n");
            byte[] externallyEdited = File.ReadAllBytes(map);
            check(Fails(() => document.Save(new Dictionary<string, string> { { "steamaudio_reverb_rays", "4096" } }, schema)), "Steam Audio detects an external edit before replacement");
            check(externallyEdited.SequenceEqual(File.ReadAllBytes(map)) && document.BackupPath == null, "External edits remain intact on conflict");
        }
        File.WriteAllText(map, "<!-- dmx encoding binary 9 format vmap 40 -->\n\0\0");
        bool blocked = false;
        try { using (SteamAudioMap.Read(map, null)) { } } catch (InvalidOperationException) { blocked = true; }
        check(blocked, "Binary maps require the official converter and are never interpreted as text");

        string large = Fixture.Replace("escaped ", new string('x', 131071) + "escaped ");
        File.WriteAllText(map, large, new UTF8Encoding(false));
        using (var document = SteamAudioMap.Read(map, null))
        {
            document.Save(new Dictionary<string, string> { { "steamaudio_reverb_rays", "16384" } }, schema);
            check(File.ReadAllText(map) == large.Replace("\"32768\"", "\"16384\""), "Streaming edits preserve large strings and escapes across buffer boundaries");
        }
        string compare = Path.Combine(temp, "audio-compare.vmap");
        File.WriteAllText(compare, File.ReadAllText(map).Replace("prefix-one", "prefix-two"));
        check(SteamAudioFile.Equivalent(map, compare), "Streaming binary comparison tolerates the generated prefix ID");
        File.WriteAllText(compare, File.ReadAllText(map).Replace("\"16384\"", "\"1024\""));
        check(!SteamAudioFile.Equivalent(map, compare), "Streaming binary comparison rejects a different property value");

        File.WriteAllText(map,Fixture+"}",new UTF8Encoding(false));
        using(var doc=SteamAudioMap.Read(map,null))
        {
            check(doc.Values["steamaudio_reverb_rays"]=="32768", "Text preview returns the property block without tokenizing trailing geometry");
            check(Fails(()=>doc.Save(changes,schema)) && doc.BackupPath==null && File.ReadAllText(map)==Fixture+"}", "Full validation refuses a damaged tail before replacement despite a readable preview");
        }
        File.WriteAllText(map,Fixture,new UTF8Encoding(false));
        var stamp=File.GetLastWriteTimeUtc(map);
        using(var doc=SteamAudioMap.Read(map,null))
        {
            File.WriteAllText(map,Fixture.Replace("32768","32769"),new UTF8Encoding(false));
            File.SetLastWriteTimeUtc(map,stamp);
            check(Fails(()=>doc.Save(changes,schema)) && File.ReadAllText(map).Contains("32769") && doc.BackupPath==null,
                "Fast-open conflict checking detects same-length external changes even when the old modification time is restored");
        }
    }
}
