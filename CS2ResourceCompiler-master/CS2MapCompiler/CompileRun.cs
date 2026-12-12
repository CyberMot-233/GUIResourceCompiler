using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace CS2MapCompiler
{
    internal sealed class CompileRun : IDisposable
    {
        private readonly object gate = new object();
        private readonly Queue<LogLine> pending = new Queue<LogLine>();
        private readonly Process process = new Process();
        private StreamWriter writer;
        private OutputDrive outputDrive;
        public string LaunchedCommand { get; private set; }
        private int omitted, lineNumber;
        private string stage;
        private int highestPriority;
        private bool started;
        public string LogPath { get; private set; }
        public string Problem { get; private set; }
        public bool ReportedFailure { get; private set; }
        public bool Cancelled { get; private set; }
        public int ExitCode { get; private set; } = -1;

        public Task Execute(BuildPlan plan, string logDirectory)
        {
            Directory.CreateDirectory(logDirectory);
            LogPath = Path.Combine(logDirectory, DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".log");
            writer = new StreamWriter(LogPath, false, new UTF8Encoding(true)) { AutoFlush = true };
            outputDrive = OutputDrive.Open(plan.Output);
            string arguments = plan.ArgumentsFor(outputDrive == null ? plan.Output : outputDrive.Root);
            if (outputDrive != null) Write("[outroot] " + outputDrive.Root + " = " + plan.Output);
            LaunchedCommand = BuildPlan.Quote(plan.Exe) + " " + arguments;
            Write(LaunchedCommand);
            process.StartInfo = new ProcessStartInfo(plan.Exe, arguments) {
                WorkingDirectory = plan.WorkingDirectory, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            try
            {
                process.Start();
                started = true;
            }
            catch (Exception ex)
            {
                Write(new LogLine(ex.Message, LogLine.Red));
                throw;
            }
            return Task.Run(async () => {
                var output = new CompilerLogReader(plan.HammerLog, Write);
                var errors = new CompilerLogReader(plan.HammerLog, Write);
                await Task.WhenAll(output.ReadAsync(process.StandardOutput), errors.ReadAsync(process.StandardError)).ConfigureAwait(false);
                process.WaitForExit();
                ExitCode = process.ExitCode;
                Write("[resourcecompiler] Exit " + ExitCode);
            });
        }

        private static readonly Regex FailureSummary = new Regex(@"\b[1-9]\d*\s+failed\b|^\s*FAILED:", RegexOptions.IgnoreCase);
        private static readonly Regex MissingInput = new Regex(@"failed to grok .+ for computing VPK name|^\s*Write .+ Failed!|no (?:matching )?input files|\b0 compiled, 0 failed, \d+ skipped\b", RegexOptions.IgnoreCase);
        private static readonly Regex Fatal = new Regex(@"out of (?:video |device |system )?memory|ran out of memory|failed to allocate|unable to allocate|allocation (?:of .+ )?failed|std::bad_alloc|E_OUTOFMEMORY|fatal error|access violation", RegexOptions.IgnoreCase);
        private static readonly Regex Stage = new Regex(@"Collecting Mesh Edges|Building '([^']+)'|Baking (?:lightmaps|CS2 Bomb Damage)|Building map |Running (?:VRAD3|VIS3)|Packing map", RegexOptions.IgnoreCase);

        private void Write(string text) { Write(LogLine.Plain(text)); }

        private void Write(LogLine line)
        {
            string text = line.Text;
            lock (gate)
            {
                lineNumber++;
                if (writer != null)
                {
                    try { writer.WriteLine(text); }
                    catch (IOException ex)
                    {
                        try { writer.Dispose(); } catch (IOException) { }
                        writer = null;
                        Problem = ex.Message;
                        ReportedFailure = true;
                        highestPriority = 4;
                    }
                }
                var match = Stage.Match(text);
                if (match.Success) stage = match.Value;
                bool failed = FailureSummary.IsMatch(text) || MissingInput.IsMatch(text);
                bool fatal = Fatal.IsMatch(text);
                if (failed || fatal) ReportedFailure = true;
                int priority = fatal ? 3 : failed ? 2 : Regex.IsMatch(text, @"\berror\b|failed loading resource", RegexOptions.IgnoreCase) ? 1 : 0;
                if (priority > highestPriority)
                {
                    Problem = "L" + lineNumber + (string.IsNullOrEmpty(stage) ? "" : "  [" + stage + "]") + "  " + text.Trim();
                    highestPriority = priority;
                }
                if (pending.Count == 1500) { pending.Dequeue(); omitted++; }
                pending.Enqueue(line);
            }
        }

        public LogLine[] Drain()
        {
            lock (gate)
            {
                if (pending.Count == 0) return Array.Empty<LogLine>();
                var lines = new List<LogLine>(pending.Count + 1);
                if (omitted != 0) lines.Add(LogLine.Plain("[… " + omitted + " …]"));
                omitted = 0;
                lines.AddRange(pending);
                pending.Clear();
                return lines.ToArray();
            }
        }

        public void Cancel()
        {
            if (!started || process.HasExited || Cancelled) return;
            using (var kill = new Process())
            {
                // Restrict taskkill to this captured process and its child bakers.
                kill.StartInfo = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "taskkill.exe"), "/PID " + process.Id + " /T /F") {
                    UseShellExecute = false, CreateNoWindow = true
                };
                kill.Start();
                kill.WaitForExit();
                if (kill.ExitCode != 0 && !process.HasExited) throw new Win32Exception("taskkill exit " + kill.ExitCode);
                Cancelled = kill.ExitCode == 0;
            }
        }

        public void Dispose()
        {
            process.Dispose();
            if (outputDrive != null)
            {
                try { outputDrive.Dispose(); }
                catch (Win32Exception ex) { Write("[outroot] " + ex.Message); }
            }
            lock (gate) { if (writer != null) writer.Dispose(); writer = null; }
        }
    }
}
