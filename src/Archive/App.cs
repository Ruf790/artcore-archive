using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Net;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using ArtCore.Archive.Core;
using Microsoft.Win32;

namespace ArtCore.Archive
{
    public static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Crash(e.ExceptionObject as Exception);
            try { return new App().Start(args); }
            catch (Exception ex) { Crash(ex); return 2; }
        }

        public static void Crash(Exception? ex)
        {
            try { File.AppendAllText(Path.Combine(Path.GetTempPath(), "artcore_archive_crash.txt"), DateTime.Now + " " + AppInfo.Version + " " + ex + Environment.NewLine); }
            catch (Exception) { }
        }
    }

    sealed class App : Application
    {
        public static Settings Settings { get; private set; } = new Settings();
        public static bool SelfTestMode;
        static Mutex? _mutex;

        /// <summary>
        /// ArtCoreArchive.exe [archive]                                   the window
        /// --here | --folder | --test FILE, --add | --zip | --7z FILE     the menu of Explorer
        /// --shell on|types|off                                           the installer
        /// </summary>
        public int Start(string[] argv)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            DispatcherUnhandledException += (s, e) =>
            {
                Program.Crash(e.Exception);
                if (SelfTestMode) return;
                e.Handled = true;
                Msg.Ask(MainWindow, Loc.T("app.error", e.Exception.Message), "OK");
            };
            var args = argv.ToList();
            bool self = args.Remove("--selftest");
            string? shots = null;
            int si = args.IndexOf("--screenshot");
            if (si >= 0 && si + 1 < args.Count) { shots = args[si + 1]; args.RemoveRange(si, 2); }
            SelfTestMode = self || shots != null;
            if (SelfTestMode)
            {
                var dir = Path.Combine(Path.GetTempPath(), "artcore_archive_selftest_data");
                try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch (IOException) { }
                AppPaths.Override(dir);
            }
            else _mutex = new Mutex(false, "ArtCoreArchiveMutex");      // setup.iss closes the program before updating

            Settings = Settings.Load();
            if (Settings.Language.Length == 0)
                Settings.Language = SelfTestMode || "ru uk be bg".Contains(System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName) ? "ru" : "en";
            Loc.SetLanguage(Settings.Language);
            if (args.Count > 0 && args[0] == "--shell") return ShellMenu.Command(args.Skip(1).ToList());

            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            Engine.Started = Native.Tie;
            Theme();
            Ui.LoadStyles();
            Temp.Sweep();
            try
            {
                if (args.Count > 1 && (Ops.Verbs.Contains(args[0]) || args[0].StartsWith(Ops.ProfileVerb, StringComparison.Ordinal)))
                {
                    var files = Collector.Gather(args[0], args.Skip(1).Select(FullPath).ToList());
                    return files == null ? 0 : Ops.FromExplorer(args[0], files);
                }
                var w = new MainWindow();
                MainWindow = w;
                ShutdownMode = ShutdownMode.OnMainWindowClose;
                w.Show();
                if (SelfTestMode) Dispatcher.BeginInvoke(new Action(() => SelfTest.Run(w, shots)));
                else
                {
                    // from inside the message loop: before it runs an await comes back on another thread
                    var files = args.Select(FullPath).ToList();
                    Dispatcher.BeginInvoke(new Action(() => w.Started(files)));
                }
                return Run();
            }
            finally { Temp.Clean(); }
        }

        static string FullPath(string p) { try { return Path.GetFullPath(p); } catch (Exception) { return p; } }

        public static void Theme() => Ui.SetTheme(ThemeDef.Pick(Settings.Theme, SystemDark()));

        public static bool SystemDark()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                    return k?.GetValue("AppsUseLightTheme") is int v && v == 0;
            }
            catch (Exception) { return false; }
        }
    }

    /// <summary>Explorer starts the program once for each chosen file. The first copy waits a moment for the others and takes their files, they go.</summary>
    static class Collector
    {
        /// <summary>null = another copy has them.</summary>
        public static List<string>? Gather(string verb, List<string> files)
        {
            var name = "ArtCoreArchive_" + WindowsIdentity.GetCurrent().User?.Value + "_" + Process.GetCurrentProcess().SessionId + "_" + verb.TrimStart('-');
            for (int attempt = 0; attempt < 3; attempt++)
            {
                using (var m = new Mutex(true, @"Local\" + name, out bool first))
                {
                    if (first)
                    {
                        try { return Listen(name, files); }
                        finally { m.ReleaseMutex(); }
                    }
                }
                if (Send(name, files)) return null;      // the other one stopped waiting just now: this copy starts a group of its own
            }
            return files;
        }

        static bool Send(string name, List<string> files)
        {
            try
            {
                using (var p = new NamedPipeClientStream(".", name, PipeDirection.InOut))
                {
                    p.Connect(1500);
                    var b = Encoding.UTF8.GetBytes(string.Join("\n", files) + "\0");
                    p.Write(b, 0, b.Length);
                    p.Flush();
                    return p.ReadByte() == 1;
                }
            }
            catch (Exception ex) when (ex is IOException || ex is TimeoutException || ex is UnauthorizedAccessException || ex is InvalidOperationException) { return false; }
        }

        static List<string> Listen(string name, List<string> files)
        {
            var all = new List<string>(files);
            while (true)
            {
                using (var p = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous))
                {
                    var c = p.BeginWaitForConnection(null, null);
                    if (!c.AsyncWaitHandle.WaitOne(450)) return all.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase).ToList();
                    try
                    {
                        p.EndWaitForConnection(c);
                        var b = new List<byte>();
                        int x;
                        while ((x = p.ReadByte()) > 0) b.Add((byte)x);
                        if (x < 0) continue;
                        all.AddRange(Encoding.UTF8.GetString(b.ToArray()).Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries));
                        p.WriteByte(1);
                        p.WaitForPipeDrain();
                    }
                    catch (IOException) { }
                }
            }
        }
    }

    /// <summary>Files that are looked at or dragged out live here until the window is closed.</summary>
    static class Temp
    {
        static string Root => Path.Combine(Path.GetTempPath(), "ArtCoreArchive");
        static readonly string Mine = Path.Combine(Path.GetTempPath(), "ArtCoreArchive", Process.GetCurrentProcess().Id.ToString());

        public static string New()
        {
            var d = Path.Combine(Mine, Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(d);
            return d;
        }

        public static void Clean() => Jobs.Remove(Mine);

        /// <summary>What copies that are gone could not delete (a file was still open in another program).</summary>
        public static void Sweep()
        {
            try
            {
                if (!Directory.Exists(Root)) return;
                var alive = new HashSet<string>(Process.GetProcessesByName(Process.GetCurrentProcess().ProcessName).Select(p => p.Id.ToString()));
                foreach (var d in Directory.GetDirectories(Root)) if (!alive.Contains(Path.GetFileName(d))) Jobs.Remove(d);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException) { }
        }
    }

    static class Updater
    {
        static WebClient Client()
        {
            var c = new WebClient { Encoding = Encoding.UTF8 };
            c.Headers[HttpRequestHeader.UserAgent] = "ArtCoreArchive/" + AppInfo.Version;
            return c;
        }

        /// <summary>Null = this is the newest version.</summary>
        public static Task<UpdateInfo?> Check() => Task.Run(() =>
        {
            using (var c = Client())
            {
                c.Headers[HttpRequestHeader.Accept] = "application/vnd.github+json";
                try { return Updates.FromReleaseJson(c.DownloadString(Updates.Api), AppInfo.Version); }
                catch (WebException ex) when ((ex.Response as HttpWebResponse)?.StatusCode == HttpStatusCode.NotFound) { return null; }     // no releases yet
            }
        });

        public static async Task<string> Download(UpdateInfo u, Action<int> progress)
        {
            var path = Path.Combine(Path.GetTempPath(), "ArtCoreArchive-Setup-" + string.Join(".", Updates.Parse(u.Version)) + ".exe");
            using (var c = Client())
            {
                c.DownloadProgressChanged += (s, e) => progress(e.ProgressPercentage);
                await c.DownloadFileTaskAsync(new Uri(u.Url), path);
            }
            if (u.Size > 0 && new FileInfo(path).Length != u.Size) { File.Delete(path); throw new IOException(Loc.T("update.incomplete")); }
            return path;
        }

        /// <summary>Starts the installer a moment after the program has gone; setup.iss starts the program again.</summary>
        public static void Install(string path)
        {
            // every archive has a window of its own, the installer needs all of them closed
            var me = Process.GetCurrentProcess();
            foreach (var p in Process.GetProcessesByName(me.ProcessName)) if (p.Id != me.Id) p.CloseMainWindow();
            Process.Start(new ProcessStartInfo("cmd.exe", "/d /s /c \"ping -n 3 127.0.0.1 >nul & start \"\" \"" + path + "\" /SILENT /SP- /NOCANCEL /CLOSEAPPLICATIONS\"")
                { CreateNoWindow = true, UseShellExecute = false, WindowStyle = ProcessWindowStyle.Hidden });
        }
    }
}
