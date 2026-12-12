using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using CS2MapCompiler;

internal static class AudioDialogRegressions
{
    private static T Find<T>(Form form, string name) where T : Control
    {
        return (T)form.Controls.Find(name, true).Single();
    }
    private static void Until(Func<bool> predicate)
    {
        var watch = Stopwatch.StartNew();
        while (!predicate() && watch.ElapsedMilliseconds < 7000) { Application.DoEvents(); Thread.Sleep(5); }
        if (!predicate()) throw new TimeoutException("Audio dialog did not reach the expected state.");
    }
    internal static void Run(Action<bool, string> check, string temp)
    {
        const string a = "steamaudio_reverb_rays", b = "steamaudio_pathing_grid_spacing";
        string folder = Path.Combine(temp, "audio-dialog"), game = Path.Combine(folder, "game");
        string bin = Path.Combine(game, "bin", "win64"), mod = Path.Combine(game, "csgo");
        Directory.CreateDirectory(bin); Directory.CreateDirectory(mod);
        File.WriteAllText(Path.Combine(bin, "cs2.exe"), ""); File.WriteAllText(Path.Combine(bin, "resourcecompiler.exe"), "");
        File.WriteAllText(Path.Combine(mod, "gameinfo.gi"), "");
        File.WriteAllText(Path.Combine(mod, "csgo.fgd"), a + "(integer) [group=\"Steam Audio Reverb Settings\"] : \"Rays\" : \"7\" : \"Rays\"\n"
            + b + "(float) [group=\"Steam Audio Pathing Settings\"] : \"Spacing\" : \"5\" : \"Spacing\"\n");
        string path = Path.Combine(folder, "small.vmap");
        const string original = "<!-- dmx encoding keyvalues2 4 format vmap 40 -->\n\"EditGameClassProps\" { \"classname\" \"string\" \"worldspawn\" \"" + a + "\" \"string\" \"8\" }\n";
        File.WriteAllText(path, original);
        var tools = ToolInstall.FromSelection(folder);
        using (var owner = new Form { Icon = SystemIcons.Application })
        {
            using (var d = new SteamAudioDialog(owner, path, tools))
            {
                d.ShowInTaskbar = false; d.StartPosition = FormStartPosition.Manual; d.Location = new Point(-8000, -8000);
                check(d.Icon.Handle == owner.Icon.Handle, "Audio popup inherits the exact owner's icon");
                var tabs = Find<TabControl>(d, "audioTabs");
                check(tabs.TabCount == 0 && !Find<Button>(d, "saveAudio").Enabled && Find<Button>(d, "closeAudio").Enabled,
                    "Shell exists with working Cancel before doing any FGD or map I/O");
                d.Show(); Until(() => tabs.TabCount == 3 && tabs.Visible);
                check(d.Controls.Find(a,true).Length == 1 && d.Controls.Find(b,true).Length == 0, "Only the first tab allocates editor controls on load (active=" + tabs.SelectedIndex + ", editors=" + d.Controls.Find(a,true).Length + "/" + d.Controls.Find(b,true).Length + ")");
                var rays = Find<TextBox>(d, a); var save = Find<Button>(d, "saveAudio");
                check(rays.Text == "8" && !save.Enabled, "Map value is shown and saving is idle without edits");
                rays.Text = "12"; check(save.Enabled, "Editing enables Save");
                rays.Text = "8"; check(!save.Enabled, "Restoring the original value disables Save");
                rays.Text = "12"; tabs.SelectedIndex = 1;
                check(d.Controls.Find(b, true).Length == 1 && save.Enabled, "Switching groups materializes the selected group and retains pending edits");
                save.PerformClick(); Until(() => File.Exists(path) && Find<Button>(d,"closeAudio").DialogResult == DialogResult.OK);
                string backup = Directory.GetFiles(folder, "small.vmap.audio-*.bak").Single();
                check(File.ReadAllText(backup) == original && File.ReadAllText(path).Contains("\"12\""), "Saving retains an exact backup; inline completion appears only after real writes");
                d.Close();
            }
            string otherMap = Path.Combine(folder, "other.vmap");
            File.WriteAllText(otherMap, original.Replace("\"8\"", "\"64\""));
            using (var d = new SteamAudioDialog(owner, otherMap, tools))
            {
                d.ShowInTaskbar = false; d.StartPosition = FormStartPosition.Manual; d.Location = new Point(-8000, -8000);
                d.Show(); Until(() => d.Controls.Find(a, true).Length == 1);
                check(Find<TextBox>(d, a).Text == "64" && !Find<Button>(d, "saveAudio").Enabled,
                    "Opening a different map uses that map's value and no old edits");
                d.Close();
            }
            File.WriteAllText(path, original.Replace("\"8\"", "\"16\""));
            using (var d = new SteamAudioDialog(owner, path, tools))
            {
                d.ShowInTaskbar = false; d.StartPosition = FormStartPosition.Manual; d.Location = new Point(-8000, -8000);
                d.Show(); Until(() => d.Controls.Find(a, true).Length == 1);
                check(Find<TextBox>(d, a).Text == "16" && !Find<Button>(d, "saveAudio").Enabled,
                    "Reopening after an external edit never shows stale metadata");
                d.Close();
            }
            using (var d = new SteamAudioDialog(owner, Path.Combine(folder, "missing.vmap"), tools))
            {
                d.ShowInTaskbar = false; d.StartPosition = FormStartPosition.Manual; d.Location = new Point(-8000, -8000);
                d.Show(); Until(() => !Find<ProgressBar>(d,"audioProgress").Visible);
                check(!Find<Button>(d,"saveAudio").Enabled && Find<Button>(d,"closeAudio").Enabled, "A loading error leaves the popup closable and Save unavailable");
                d.Close();
            }
            using (var d = new SteamAudioDialog(owner, path, tools))
            {
                d.ShowInTaskbar = false; d.StartPosition = FormStartPosition.Manual; d.Location = new Point(-8000,-8000);
                d.Show(); d.Close(); Application.DoEvents();
                check(d.IsDisposed && File.Exists(path), "Closing while metadata is pending does not require the read to complete");
            }
        }
    }
}
