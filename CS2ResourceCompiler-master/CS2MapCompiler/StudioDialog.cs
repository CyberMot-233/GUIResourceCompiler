using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;

namespace CS2MapCompiler
{
    internal static class StudioDialog
    {
        private static readonly Lazy<Icon> ProductIcon = new Lazy<Icon>(() =>
            (Icon)new ComponentResourceManager(typeof(Form1)).GetObject("$this.Icon"));

        internal static void Brand(Form dialog, Form owner)
        {
            dialog.Icon = owner == null ? ProductIcon.Value : owner.Icon ?? ProductIcon.Value;
            dialog.ShowIcon = true;
            dialog.ShowInTaskbar = false;
            dialog.StartPosition = FormStartPosition.CenterParent;
        }

        internal static StudioButton Button(string caption, DialogResult result, bool primary = false)
        {
            var button = new StudioButton {
                Text = caption, DialogResult = result, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                MinimumSize = new Size(76, 32), FlatStyle = FlatStyle.Flat, UseVisualStyleBackColor = false,
                ForeColor = primary ? StudioTheme.Input : StudioTheme.Text,
                BackColor = primary ? StudioTheme.Cyan : StudioTheme.Button, Cursor = Cursors.Hand,
                Margin = new Padding(8, 0, 0, 0), Padding = new Padding(9, 2, 9, 2)
            };
            button.FlatAppearance.BorderSize = 0;
            return button;
        }
    }
}
