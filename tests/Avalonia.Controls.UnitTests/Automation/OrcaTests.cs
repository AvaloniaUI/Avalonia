using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Avalonia.UnitTests;
using Xunit;

namespace Avalonia.Controls.UnitTests.Automation
{
    public class OrcaTests : ScopedTestBase
    {
        private const string WindowTitle = "IntegrationTestApp";

        [Fact]
        public void Announces_Window_When_It_Opens()
        {
            SkipUnlessOrcaIsInstalled();
            using var session = new OrcaSession();

            session.StartApp();

            session.WaitForSpeech(WindowTitle);
        }

        [Fact]
        public void Announces_Control_When_Focus_Moves_To_It()
        {
            SkipUnlessOrcaIsInstalled();
            using var session = new OrcaSession();
            session.StartApp();
            session.WaitForActiveWindow();

            session.PressKey("Tab");

            session.WaitForSpeech("File");
        }

        private static void SkipUnlessOrcaIsInstalled()
        {
            var orcaIsInstalled = OperatingSystem.IsLinux() &&
                (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
                    .Split(Path.PathSeparator)
                    .Any(x => File.Exists(Path.Combine(x, "orca")));

            Assert.SkipUnless(orcaIsInstalled, "Orca is not installed.");
        }

        /// <summary>
        /// Runs Orca and the integration test app in a private X11 display and D-Bus session,
        /// and reads what Orca speaks from its debug output.
        /// </summary>
        private sealed class OrcaSession : IDisposable
        {
            private const string SpeechMarker = "SPEECH OUTPUT: '";
            private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(30);

            private readonly List<Process> _processes = [];
            private readonly List<string> _speech = [];
            private readonly Dictionary<string, string?> _environment = new()
            {
                ["WAYLAND_DISPLAY"] = null,
                ["AT_SPI_BUS_ADDRESS"] = null,
                ["XDG_SESSION_TYPE"] = "x11",
            };

            public OrcaSession()
            {
                var display = Start("Xvfb", "-displayfd", "1", "-screen", "0", "1280x800x24").StandardOutput.ReadLine();
                _environment["DISPLAY"] = $":{display}";
                _environment["DBUS_SESSION_BUS_ADDRESS"] =
                    Start("dbus-daemon", "--session", "--nofork", "--print-address").StandardOutput.ReadLine();
                Start("openbox");

                // Orca writes its debug file only when it exits, unless the file is a terminal.
                var orca = Start("script", "-qefc", "orca --replace --debug-file=/dev/stdout", "/dev/null");
                orca.OutputDataReceived += OnOrcaOutput;
                orca.BeginOutputReadLine();
            }

            public void StartApp()
            {
                WaitForSpeech("Screen reader on");

                var outputDirectory = new DirectoryInfo(AppContext.BaseDirectory);

                Start("dotnet", Path.GetFullPath(Path.Combine(
                    AppContext.BaseDirectory,
                    "../../../../../samples/IntegrationTestApp/bin",
                    outputDirectory.Parent!.Name,
                    outputDirectory.Name,
                    "IntegrationTestApp.dll")));
            }

            public void WaitForActiveWindow()
            {
                Wait(
                    () => RunXdotool("getactivewindow", "getwindowname").Trim() == WindowTitle,
                    $"The window '{WindowTitle}' did not become the active window");
            }

            public void PressKey(string key) => RunXdotool("key", key);

            public void WaitForSpeech(string text)
            {
                Wait(
                    () =>
                    {
                        lock (_speech)
                            return _speech.Any(x => x.Contains(text, StringComparison.Ordinal));
                    },
                    $"Orca did not speak '{text}'");
            }

            public void Dispose()
            {
                for (var i = _processes.Count - 1; i >= 0; i--)
                {
                    var process = _processes[i];

                    if (!process.HasExited)
                    {
                        process.Kill(entireProcessTree: true);
                        process.WaitForExit();
                    }

                    process.Dispose();
                }
            }

            private Process Start(string fileName, params string[] arguments)
            {
                var startInfo = new ProcessStartInfo(fileName, arguments)
                {
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                };

                foreach (var (name, value) in _environment)
                    startInfo.Environment[name] = value;

                var process = Process.Start(startInfo)!;
                process.StandardInput.Close();
                _processes.Add(process);
                return process;
            }

            private string RunXdotool(params string[] arguments)
            {
                var xdotool = Start("xdotool", arguments);
                var output = xdotool.StandardOutput.ReadToEnd();
                xdotool.WaitForExit();
                return output;
            }

            private void OnOrcaOutput(object sender, DataReceivedEventArgs e)
            {
                if (e.Data is not { } line)
                    return;

                var start = line.IndexOf(SpeechMarker, StringComparison.Ordinal);
                if (start < 0)
                    return;

                start += SpeechMarker.Length;
                var end = line.IndexOf('\'', start);

                lock (_speech)
                    _speech.Add(end < 0 ? line[start..] : line[start..end]);
            }

            private void Wait(Func<bool> condition, string failure)
            {
                var stopwatch = Stopwatch.StartNew();

                while (!condition())
                {
                    if (stopwatch.Elapsed > s_timeout)
                    {
                        string spoken;
                        lock (_speech)
                            spoken = string.Join(" | ", _speech);

                        throw new TimeoutException($"{failure} in {s_timeout.TotalSeconds} s. Orca spoke: {spoken}");
                    }

                    Thread.Sleep(100);
                }
            }
        }
    }
}
