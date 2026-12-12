using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace CS2MapCompiler
{
    // Keep native child windows from painting a partially translated / formatted view.
    internal sealed class RedrawScope : IDisposable
    {
        private readonly IntPtr window;
        private const int WM_SETREDRAW = 0x000B;
        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr value, IntPtr unused);
        [DllImport("user32.dll")]
        private static extern bool RedrawWindow(IntPtr hwnd, IntPtr rect, IntPtr region, uint flags);

        public RedrawScope(Control control)
        {
            if (!control.Visible || !control.IsHandleCreated) return;
            window = control.Handle;
            SendMessage(window, WM_SETREDRAW, IntPtr.Zero, IntPtr.Zero);
        }
        public void Dispose()
        {
            if (window == IntPtr.Zero) return;
            SendMessage(window, WM_SETREDRAW, new IntPtr(1), IntPtr.Zero);
            // RDW_INVALIDATE | RDW_ERASE | RDW_FRAME | RDW_ALLCHILDREN
            RedrawWindow(window, IntPtr.Zero, IntPtr.Zero, 0x0485);
        }
    }
}
