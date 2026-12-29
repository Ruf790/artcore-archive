using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace ArtCore.Archive.Core
{
    public enum Overwrite { Replace, Skip, Rename }

    public sealed class Outcome
    {
        /// <summary>The exit code of 7-Zip: 0 = good, 1 = with warnings, 2 and more = errors.</summary>
        public int Code;
        public bool Cancelled, NeedPassword, WrongPassword;
        /// <summary>The engine wanted a password, whether it got one or not.</summary>
        public bool Asked;
        /// <summary>Messages of the engine as it wrote them.</summary>
        public List<string> Errors = new List<string>();
        public bool Ok => Code == 0 && !Cancelled;
        /// <summary>Everything there is was done, some file could not be read or was changed meanwhile.</summary>
        public bool Usable => (Code == 0 || Code == 1) && !Cancelled;

        /// <summary>One sentence for the user.</summary>
        public string Reason => NeedPassword ? Loc.T("err.needPassword") : WrongPassword ? Loc.T("err.password") : Errors.Select(Friendly).FirstOrDefault(x => x != null) ?? (Errors.Count > 0 ? Errors[0] : Loc.T("err.code", Code));

        static readonly (string find, string key)[] Known =
        {
            ("Missing volume", "err.volume"), ("Unexpected end of archive", "err.end"), ("Cannot open the file as", "err.notArchive"), ("Can not open the file as", "err.notArchive"), ("Is not archive", "err.notArchive"),
            ("not enough space", "err.space"), ("Недостаточно места", "err.space"), ("No space left", "err.space"), ("CRC Failed", "err.data"), ("Data Error", "err.data"), ("Headers Error", "err.data"), ("Unsupported Method", "err.method"), ("Access is denied", "err.access"), ("Permission denied", "err.access"),
            ("Dangerous link", "err.link"), ("cannot find the file", "err.gone"), ("No such file", "err.gone"), ("being used by another", "err.busy"), ("Duplicate filename", "err.duplicate"), ("Can't allocate", "err.memory"), ("E_OUTOFMEMORY", "err.memory"),
        };

        public static string? Friendly(string error)
        {
            foreach (var k in Known) if (error.IndexOf(k.find, StringComparison.OrdinalIgnoreCase) >= 0) return Loc.T(k.key);
            return null;
        }
    }

    /// <summary>Stop and pause of a running job. The same object may serve several runs one after another.</summary>
    public sealed class JobControl
    {
        readonly object _lock = new object();
        readonly List<Process> _running = new List<Process>();
        public bool Cancelled { get; private set; }
        public bool Paused { get; private set; }

        [DllImport("ntdll.dll")] static extern int NtSuspendProcess(IntPtr h);
        [DllImport("ntdll.dll")] static extern int NtResumeProcess(IntPtr h);

        internal void Add(Process p)
        {
            lock (_lock) { _running.Add(p); if (Cancelled) Kill(p); else if (Paused) Hold(p, true); }
        }

        internal void Remove(Process p) { lock (_lock) _running.Remove(p); }

        public void Cancel() { lock (_lock) { Cancelled = true; foreach (var p in _running) Kill(p); } }

        public void Pause(bool on) { lock (_lock) { if (Paused == on) return; Paused = on; foreach (var p in _running) Hold(p, on); } }

        static void Kill(Process p) { try { p.Kill(); } catch (Exception ex) when (ex is InvalidOperationException || ex is System.ComponentModel.Win32Exception) { } }

        static void Hold(Process p, bool on)
        {
            try
            {
                if (Path.DirectorySeparatorChar == '\\') { if (on) NtSuspendProcess(p.Handle); else NtResumeProcess(p.Handle); }
                else using (var k = Process.Start("kill", (on ? "-STOP " : "-CONT ") + p.Id)) k.WaitForExit();
            }
            catch (Exception ex) when (ex is InvalidOperationException || ex is System.ComponentModel.Win32Exception) { }
        }
    }

    public sealed class Step
    {
        public int Percent;
        /// <summary>The file in work; "" = not said.</summary>
        public string File = "";
        /// <summary>How much there is to do in bytes, when the engine has said it; 0 = not known.</summary>
        public long Total;
    }

    public sealed class CreateOptions
    {
        /// <summary>"7z", "zip" or "exe": a 7z that unpacks itself.</summary>
        public string Format = "7z";
        public int Level = 5;
        public string Password = "";
        public bool HideNames = true;
        /// <summary>Bytes of a volume; 0 = one file.</summary>
        public long Volume;
    }

    /// <summary>
    /// 7z.exe of 7-Zip as the engine. It runs as a process of its own: a broken archive can only bring down the engine, not the window.
    /// Passwords go through its input and never stand in the command line, where every program could read them.
    /// </summary>
    public static class Engine
    {
        static string? _exe;
        public static string Exe
        {
            get
            {
                if (_exe != null) return _exe;
                var here = Path.Combine(AppPaths.AppDir, "7z.exe");
                return _exe = Environment.GetEnvironmentVariable("ARTCORE_7Z") ?? (File.Exists(here) ? here : "7z");
            }
        }

        /// <summary>The part of 7-Zip that is put before an archive to make it a program.</summary>
        public static string Sfx => Environment.GetEnvironmentVariable("ARTCORE_SFX") ?? Path.Combine(AppPaths.AppDir, "7z.sfx");

        /// <summary>Called with each started process: the window ties it to its own life.</summary>
        public static Action<Process>? Started;

        /// <summary>The engine's own rule: quotes switch, a backslash before one means nothing. So no path ends with a backslash.</summary>
        public static string Quote(string a) => a.Length > 0 && a.IndexOfAny(new[] { ' ', '\t', ';', '\'' }) < 0 ? a : "\"" + a + "\"";

        /// <summary>"D:\" → "D:\.", "D:\x\" → "D:\x".</summary>
        public static string Dir(string d)
        {
            if (Path.DirectorySeparatorChar != '\\') return d.Length > 1 ? d.TrimEnd('/') : d;
            var t = d.TrimEnd('\\', '/');
            return t.EndsWith(":", StringComparison.Ordinal) ? t + "\\." : t;
        }

        static Process Start(IEnumerable<string> args, bool rawOut = false)
        {
            var i = new ProcessStartInfo(Exe, string.Join(" ", args.Select(Quote)))
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardErrorEncoding = new UTF8Encoding(false), WorkingDirectory = Path.GetTempPath(),
            };
            if (!rawOut) i.StandardOutputEncoding = new UTF8Encoding(false);
            var p = Process.Start(i)!;
            Started?.Invoke(p);
            return p;
        }

        /// <summary>Pieces of the output between line ends and backspaces (the engine draws its percents over each other).</summary>
        static void Read(TextReader r, Action<string> piece)
        {
            var b = new char[8192];
            var s = new StringBuilder();
            int n;
            bool ended = false;     // the line went out at "\r": a "\n" after it belongs to it. On Windows the percents are separated by "\r" alone
            try
            {
                while ((n = r.Read(b, 0, b.Length)) > 0)
                    for (int i = 0; i < n; i++)
                    {
                        char c = b[i];
                        if (c == '\n') { if (!ended || s.Length > 0) piece(s.ToString()); s.Clear(); ended = false; }
                        else if (c == '\r' || c == '\b') { if (s.Length > 0) { piece(s.ToString()); s.Clear(); ended = c == '\r'; } }
                        else { s.Append(c); ended = false; }
                    }
            }
            catch (Exception ex) when (ex is IOException || ex is ObjectDisposedException) { }
            if (s.Length > 0) piece(s.ToString());
        }

        static readonly Regex Percent = new Regex(@"^\s*(\d{1,3})%(?:\s+\d+)?(?:\s+[-+UTRD=.]\s(.*))?$", RegexOptions.Compiled);
        /// <summary>"0M Scan D:\\", "12M 3 - name": the engine counts what it cannot give in percents.</summary>
        static readonly Regex Counting = new Regex(@"^\d+[KMG]?( Scan| Open| \d+ | [-+T] |$)", RegexOptions.Compiled);
        static readonly Regex Bytes = new Regex(@"(?:^|, )(\d+) bytes", RegexOptions.Compiled);

        /// <summary>One percent of the engine's output; null = something else.</summary>
        public static Step? ParseStep(string piece)
        {
            var m = Percent.Match(piece);
            return m.Success ? new Step { Percent = Math.Min(100, int.Parse(m.Groups[1].Value)), File = m.Groups[2].Value.TrimEnd() } : null;
        }

        sealed class Watcher
        {
            public readonly Outcome Out = new Outcome();
            public Action<Step>? Progress;
            /// <summary>Lines that are neither progress nor an error.</summary>
            public Action<string>? Line;
            long _total;
            bool _more;

            public void Piece(string s, bool err)
            {
                var st = ParseStep(s);
                if (st != null) { st.Total = _total; Progress?.Invoke(st); return; }
                var t = s.Trim();
                if (Counting.IsMatch(t)) return;
                if (t.StartsWith("Enter password", StringComparison.Ordinal)) { Out.Asked = true; Line?.Invoke(s); return; }
                bool head = t.StartsWith("ERROR", StringComparison.Ordinal) || t.StartsWith("WARNING", StringComparison.Ordinal) || t.StartsWith("System ERROR", StringComparison.Ordinal) || t.StartsWith("Open ERROR", StringComparison.Ordinal);
                if (err || head)
                {
                    lock (Out)
                    {
                        if (t.IndexOf("Wrong password", StringComparison.Ordinal) >= 0) Out.WrongPassword = true;
                        if (t.Length > 0 && !Regex.IsMatch(t, @"^(System ERROR:?|ERRORS:?|WARNINGS:?|Break signaled)$") && Out.Errors.Count < 500 && !Out.Errors.Contains(t)) Out.Errors.Add(t);
                    }
                    _more = !err;
                    if (!err) return;
                }
                else if (_more && t.Length > 0 && Outcome.Friendly(t) != null) { lock (Out) if (!Out.Errors.Contains(t)) Out.Errors.Add(t); }
                if (err) return;
                if (_total == 0 && !t.Contains("=")) { var m = Bytes.Match(t); if (m.Success) long.TryParse(m.Groups[1].Value, out _total); }
                Line?.Invoke(s);
            }

            public Outcome End(int code, bool cancelled, bool hadPassword)
            {
                Out.Code = code;
                Out.Cancelled = cancelled;
                // it asked and got nothing: that is no wrong password yet
                if (Out.Asked && !hadPassword && code != 0) { Out.NeedPassword = true; Out.WrongPassword = false; }
                if (code == 0) Out.WrongPassword = false;
                return Out;
            }
        }

        static void Password(Process p, string? password)
        {
            try
            {
                if (password != null)
                {
                    // twice: some versions ask again when they create
                    var b = new UTF8Encoding(false).GetBytes(password + "\n" + password + "\n");
                    p.StandardInput.BaseStream.Write(b, 0, b.Length);
                    p.StandardInput.BaseStream.Flush();
                }
                p.StandardInput.Close();
            }
            catch (IOException) { }      // it has ended without asking
        }

        /// <summary>Switches go right after the command: behind "--" everything is a name.</summary>
        static IEnumerable<string> With(IEnumerable<string> args, params string[] more) => args.Take(1).Concat(more).Concat(args.Skip(1));

        static Outcome Run(IEnumerable<string> args, string? password, Action<Step>? progress, JobControl? ctl, Action<string>? line = null, Stream? sink = null)
        {
            var w = new Watcher { Progress = progress, Line = line };
            using (var p = Start(With(args, "-sccUTF-8", "-scsUTF-16LE", sink != null ? "-bso0" : "-bso1", "-bse2", progress == null ? "-bsp0" : sink != null ? "-bsp2" : "-bsp1"), sink != null))
            {
                ctl?.Add(p);
                var e = Task.Run(() => Read(p.StandardError, s => w.Piece(s, true)));
                var o = Task.Run(() => { if (sink != null) p.StandardOutput.BaseStream.CopyTo(sink); else Read(p.StandardOutput, s => w.Piece(s, false)); });
                Password(p, password);
                Task.WaitAll(e, o);
                p.WaitForExit();
                ctl?.Remove(p);
                return w.End(p.ExitCode, ctl?.Cancelled == true, !string.IsNullOrEmpty(password));
            }
        }

        /// <summary>backup.tar.gz: one engine unpacks the outer file straight into another one that reads the tar. Nothing is written in between.</summary>
        static Outcome Pipe(string archive, IEnumerable<string> args, Action<Step>? progress, JobControl? ctl, Action<string>? line = null, Stream? sink = null)
        {
            var first = new Watcher { Progress = progress };
            var second = new Watcher { Line = line };
            using (var a = Start(new[] { "x", "-so", "-sccUTF-8", "-bse2", progress != null ? "-bsp2" : "-bsp0", "--", archive }, true))
            using (var b = Start(args.Concat(new[] { "-si", "-ttar", "-sccUTF-8", "-scsUTF-16LE", sink != null ? "-bso0" : "-bso1", "-bse2", "-bsp0" }), sink != null))
            {
                ctl?.Add(a); ctl?.Add(b);
                a.StandardInput.Close();
                var jobs = new[]
                {
                    Task.Run(() => Read(a.StandardError, s => first.Piece(s, true))),
                    Task.Run(() => Read(b.StandardError, s => second.Piece(s, true))),
                    Task.Run(() => { if (sink != null) b.StandardOutput.BaseStream.CopyTo(sink); else Read(b.StandardOutput, s => second.Piece(s, false)); }),
                    Task.Run(() =>
                    {
                        try
                        {
                            var buf = new byte[1 << 17];
                            int n;
                            while ((n = a.StandardOutput.BaseStream.Read(buf, 0, buf.Length)) > 0) b.StandardInput.BaseStream.Write(buf, 0, n);
                        }
                        catch (IOException) { try { a.Kill(); } catch (Exception) { } }      // the second one has all it wants
                        try { b.StandardInput.Close(); } catch (IOException) { }
                    }),
                };
                Task.WaitAll(jobs);
                a.WaitForExit(); b.WaitForExit();
                ctl?.Remove(a); ctl?.Remove(b);
                var r = second.End(b.ExitCode, ctl?.Cancelled == true, true);
                var x = first.End(a.ExitCode, r.Cancelled, true);
                // a damaged outer file: the tar may look complete, the data is not
                if (r.Code <= 1 && x.Errors.Count > 0) { r.Code = 2; r.Errors.InsertRange(0, x.Errors); }
                return r;
            }
        }

        /// <summary>The names for the engine in a file: UTF-16, in UTF-8 it refuses emoji.</summary>
        sealed class Names : IDisposable
        {
            readonly string _file = Path.Combine(Path.GetTempPath(), "aa-" + Guid.NewGuid().ToString("N") + ".lst");
            public readonly string Arg;
            public Names(IEnumerable<string> names)
            {
                File.WriteAllText(_file, "\uFEFF" + string.Join("\n", names) + "\n", new UnicodeEncoding(false, false));
                Arg = "@" + _file;
            }
            public void Dispose() { try { File.Delete(_file); } catch (IOException) { } }
        }

        // ------------------------------------------------------------------ what the program asks for

        /// <summary>Lists an archive. codePage: how names of an old ZIP are written, 0 = as the engine thinks.</summary>
        public static Outcome List(string archive, string? password, out Listing listing, int codePage = 0, JobControl? ctl = null)
        {
            var l = listing = new Listing { File = archive };
            var parser = new ListingParser(l);
            var r = Run(new[] { "l", "-slt" }.Concat(CodePage(codePage)).Concat(new[] { "--", archive }), password, null, ctl, parser.Line);
            parser.Finish();
            try { if (l.PhysicalSize == 0) l.PhysicalSize = new FileInfo(archive).Length; } catch (IOException) { }
            l.HeadersEncrypted = r.Asked;        // to show the names it needs a password only when they are encrypted
            if (r.Code > 1 && l.Entries.Count > 0 && !r.NeedPassword && !r.WrongPassword) { l.Warnings.AddRange(r.Errors); r.Code = 1; }
            if (r.Usable && l.Entries.Count == 1 && !l.Entries[0].IsDir && (l.Type == "gzip" || l.Type == "bzip2" || l.Type == "xz" || l.Type == "zstd" || l.Type == "lzma" || l.Type == "z") &&
                (Formats.IsPackedTar(archive) || l.Entries[0].Path.EndsWith(".tar", StringComparison.OrdinalIgnoreCase)))
            {
                var t = new Listing { File = archive, Type = l.Type, PackedTar = true };
                var tp = new ListingParser(t);
                var tr = Pipe(archive, new[] { "l", "-slt" }, null, ctl, tp.Line);
                tp.Finish();
                if (tr.Cancelled) return tr;
                if (tr.Usable && t.Entries.Count > 0)
                {
                    t.Type = l.Type;
                    t.PhysicalSize = l.PhysicalSize;
                    t.Method = l.Method;
                    // in the tar everything has its full size: only the whole is packed
                    foreach (var e in t.Entries) { e.Packed = -1; e.Ratio = -1; }
                    listing = t;
                }
            }
            return r;
        }

        static IEnumerable<string> CodePage(int cp) => cp > 0 ? new[] { "-mcp=" + cp } : new string[0];

        /// <summary>Unpacks with the folders of the archive. names = null: everything.</summary>
        public static Outcome Extract(Listing l, string folder, IEnumerable<string>? names, Overwrite over, string? password, int codePage = 0, bool webMark = false, Action<Step>? progress = null, JobControl? ctl = null)
        {
            Directory.CreateDirectory(folder);
            var a = new List<string> { "x", "-y", over == Overwrite.Skip ? "-aos" : over == Overwrite.Rename ? "-aou" : "-aoa", "-spd", "-o" + Dir(folder) };
            if (webMark && Path.DirectorySeparatorChar == '\\') a.Add("-snz");
            using (var n = names != null ? new Names(names) : null)
            {
                if (l.PackedTar) { if (n != null) a.Add("-i" + n.Arg); return Pipe(l.File, a, progress, ctl); }
                a.AddRange(CodePage(codePage));
                if (n != null) a.Add("-i" + n.Arg);
                a.Add("--"); a.Add(l.File);
                return Run(a, password, progress ?? (_ => { }), ctl);
            }
        }

        public static Outcome Test(Listing l, string? password, IEnumerable<string>? names = null, Action<Step>? progress = null, JobControl? ctl = null)
        {
            if (l.PackedTar) return Pipe(l.File, new[] { "t" }, progress, ctl);
            using (var n = names != null ? new Names(names) : null)
            {
                var a = new List<string> { "t", "-spd" };
                if (n != null) a.Add("-i" + n.Arg);
                a.Add("--"); a.Add(l.File);
                return Run(a, password, progress ?? (_ => { }), ctl);
            }
        }

        /// <summary>Is this the password? Tries it on one small file.</summary>
        public static bool RightPassword(Listing l, string password, JobControl? ctl = null)
        {
            var e = l.PasswordProbe();
            return e == null || Test(l, password, new[] { e.Raw }, null, ctl).Code == 0;
        }

        /// <summary>Creates an archive from files and folders. The file must not exist yet.</summary>
        public static Outcome Create(string archive, IEnumerable<string> files, CreateOptions o, Action<Step>? progress = null, JobControl? ctl = null)
        {
            bool exe = o.Format == "exe";
            var a = new List<string> { "a", "-t" + (exe ? "7z" : o.Format), "-mx=" + o.Level, "-ssw", "-spd" };
            if (exe) a.Add("-sfx" + Sfx);
            if (o.Format == "zip") a.Add("-mcu=on");
            if (o.Password.Length > 0)
            {
                a.Add("-p");
                if (o.Format == "zip") a.Add("-mem=AES256");
                else if (o.HideNames) a.Add("-mhe=on");
            }
            if (o.Volume > 0 && !exe) a.Add("-v" + o.Volume + "b");
            using (var n = new Names(files.Select(Dir)))
            {
                a.Add("-i" + n.Arg);
                a.Add("--"); a.Add(archive);
                return Run(a, o.Password.Length > 0 ? o.Password : null, progress ?? (_ => { }), ctl);
            }
        }

        /// <summary>Adds files into an archive that exists. password: new files are encrypted like the ones that are there.</summary>
        public static Outcome Add(Listing l, IEnumerable<string> files, int level, string? password, Action<Step>? progress = null, JobControl? ctl = null)
        {
            var a = new List<string> { "a", "-t" + l.Type, "-ssw", "-spd" };
            if (l.Type != "tar") a.Add("-mx=" + level);
            if (l.Type == "zip") a.Add("-mcu=on");
            bool lockIt = !string.IsNullOrEmpty(password) && l.AnyEncrypted && l.Type != "tar";
            if (lockIt)
            {
                a.Add("-p");
                if (l.Type == "zip") a.Add("-mem=AES256");
                else if (l.HeadersEncrypted) a.Add("-mhe=on");
            }
            using (var n = new Names(files.Select(Dir)))
            {
                a.Add("-i" + n.Arg);
                a.Add("--"); a.Add(l.File);
                return Run(a, lockIt ? password : null, progress ?? (_ => { }), ctl);
            }
        }

        /// <summary>Another name (with its path) for a file or a folder with all that is in it.</summary>
        public static Outcome Rename(Listing l, string old, string now, string? password, Action<Step>? progress = null, JobControl? ctl = null)
        {
            var a = new List<string> { "rn", "-t" + l.Type, "-spd" };
            if (l.HeadersEncrypted) a.Add("-mhe=on");
            a.AddRange(new[] { "--", l.File, old, now });
            return Run(a, password, progress ?? (_ => { }), ctl);
        }

        /// <summary>The content of one file, without writing it to the disk.</summary>
        public static Outcome Read(Listing l, string name, Stream to, string? password, int codePage = 0, Action<Step>? progress = null, JobControl? ctl = null)
        {
            using (var n = new Names(new[] { name }))
            {
                var a = new List<string> { "x", "-so", "-spd", "-i" + n.Arg };
                if (l.PackedTar) return Pipe(l.File, a, progress, ctl, null, to);
                a.AddRange(CodePage(codePage));
                a.Add("--"); a.Add(l.File);
                return Run(a, password, progress, ctl, null, to);
            }
        }

        public static Outcome Delete(Listing l, IEnumerable<string> names, string? password, Action<Step>? progress = null, JobControl? ctl = null)
        {
            using (var n = new Names(names))
            {
                var a = new List<string> { "d", "-t" + l.Type, "-spd", "-i" + n.Arg };
                if (l.HeadersEncrypted) a.Add("-mhe=on");
                a.Add("--"); a.Add(l.File);
                return Run(a, password, progress ?? (_ => { }), ctl);
            }
        }
    }

    /// <summary>Speed and the time that is left, from the percents of the engine.</summary>
    public sealed class Meter
    {
        readonly Queue<(double t, double done)> _q = new Queue<(double, double)>();
        double _pausedAt = -1, _skip;
        public long Total;
        /// <summary>0..100.</summary>
        public double Percent { get; private set; }
        /// <summary>Bytes a second of the last seconds; 0 = not known.</summary>
        public double Speed { get; private set; }
        /// <summary>Seconds; -1 = not known.</summary>
        public double Left { get; private set; } = -1;

        /// <summary>now: seconds of a clock that only goes on.</summary>
        public void Set(double percent, double now)
        {
            Percent = Math.Max(Percent, percent);
            now -= _skip;
            double done = Percent / 100 * Total;
            _q.Enqueue((now, Percent));
            while (_q.Count > 2 && now - _q.Peek().t > 8) _q.Dequeue();
            var a = _q.Peek();
            double dt = now - a.t, dp = Percent - a.done;
            if (dt < 0.7 || dp <= 0) return;
            Speed = Total > 0 ? dp / 100 * Total / dt : 0;
            Left = (100 - Percent) / (dp / dt);
        }

        public void Pause(bool on, double now)
        {
            if (on && _pausedAt < 0) _pausedAt = now;
            else if (!on && _pausedAt >= 0) { _skip += now - _pausedAt; _pausedAt = -1; }
        }
    }
}
