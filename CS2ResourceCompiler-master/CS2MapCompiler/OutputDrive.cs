using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace CS2MapCompiler
{
    // This version of Valve's packer can report success while failing to write a
    // non-ASCII -outroot. A temporary DOS device points at the real folder, so
    // existing VPKs and incremental data stay available to the compiler.
    internal sealed class OutputDrive : IDisposable
    {
        private const uint RawTarget = 1, RemoveDefinition = 2, ExactMatch = 4, NoBroadcast = 8;
        private readonly string device, target;

        public string Root { get { return device + "\\"; } }

        public static bool Needed(string path)
        {
            if (path == null) return false;
            foreach (char c in path) if (c > 127) return true;
            return false;
        }

        private OutputDrive(string device, string target)
        {
            this.device = device;
            this.target = target;
        }

        public static OutputDrive Open(string output)
        {
            if (!Needed(output)) return null;
            string target = output.StartsWith(@"\\", StringComparison.Ordinal)
                ? @"\??\UNC\" + output.Substring(2)
                : @"\??\" + output;
            // Serialize allocation between GUI instances. Exact-match removal also
            // prevents releasing a mapping owned by another application.
            using (var guard = new System.Threading.Mutex(false, @"Local\CS2MapCompiler.OutputDrive"))
            {
                try { guard.WaitOne(); } catch (System.Threading.AbandonedMutexException) { }
                try
                {
                    for (char letter = 'Z'; letter >= 'D'; letter--)
                    {
                        string device = letter + ":";
                        var buffer = new StringBuilder(4096);
                        if (QueryDosDevice(device, buffer, buffer.Capacity) != 0 || Marshal.GetLastWin32Error() != 2) continue;
                        if (!DefineDosDevice(RawTarget | NoBroadcast, device, target)) throw new Win32Exception(Marshal.GetLastWin32Error());
                        return new OutputDrive(device, target);
                    }
                }
                finally { guard.ReleaseMutex(); }
            }
            throw new IOException(Localization.T("No free drive letter for the compiler's Unicode output alias.", "没有可用于中文输出目录的临时盘符。"));
        }

        public void Dispose()
        {
            if (!DefineDosDevice(RemoveDefinition | ExactMatch | RawTarget | NoBroadcast, device, target)) throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint QueryDosDevice(string device, StringBuilder target, int length);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DefineDosDevice(uint flags, string device, string target);
    }
}
