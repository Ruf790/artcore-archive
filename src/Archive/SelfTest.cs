using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using ArtCore.Archive.Core;

namespace ArtCore.Archive
{
    /// <summary>ArtCoreArchive.exe --selftest: the built program checks itself on the CI's Windows machine;
    /// --screenshot DIR also takes pictures. Result: %TEMP%\artcore_archive_selftest.txt, exit code 0 or 1.</summary>
    static class SelfTest
    {
        static readonly StringBuilder Log = new StringBuilder();
        static readonly string LogFile = Path.Combine(Path.GetTempPath(), "artcore_archive_selftest.txt");
        static bool _ok = true;
        static string? _shots;
        static MainWindow W = null!;
        static string _dir = "";
        static readonly Queue<Func<Dialog, Task>> Script = new Queue<Func<Dialog, Task>>();

        [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] static extern void mouse_event(int flags, int x, int y, int data, IntPtr extra);

        static void Check(string name, bool cond, object? detail = null)
        {
            Log.AppendLine((cond ? "OK    " : "FAIL  ") + name + (detail != null ? " — " + detail : ""));
            if (!cond) _ok = false;
            try { File.WriteAllText(LogFile, Log.ToString()); } catch (IOException) { }
        }

        static void Eq<T>(string name, T expected, T got) => Check(name, Equals(expected, got), Equals(expected, got) ? null : "expected <" + expected + "> got <" + got + ">");
        static void Note(string s) => Log.AppendLine("      " + s);

        public static async void Run(MainWindow w, string? shots)
        {
            W = w; _shots = shots;
            var dog = new System.Threading.Timer(_ => { File.WriteAllText(LogFile, Log + "FAIL  not finished in time"); Environment.Exit(3); }, null, 360000, -1);
            Dialog.Auto = d =>
            {
                if (d is Work) return;
                if (Script.Count == 0) { Check("a window nobody expected: " + d.Title, false); d.Dispatcher.BeginInvoke(new Action(d.Close)); return; }
                var f = Script.Dequeue();
                d.Dispatcher.BeginInvoke(new Action(async () => { try { await Idle(); await f(d); } catch (Exception ex) { Check("window " + d.Title, false, ex); d.Close(); } }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            };
            Msg.Answer = t => { Check("a question nobody expected", false, t); return -1; };
            try { await All(); }
            catch (Exception ex) { Check("no exception", false, ex); }
            Check("all windows came", Script.Count == 0, Script.Count);
            File.WriteAllText(LogFile, Log.ToString());
            GC.KeepAlive(dog);
            Temp.Clean();
            Environment.Exit(_ok ? 0 : 1);
        }

        static async Task Idle(int ms = 200)
        {
            await Task.Delay(ms);
            await Application.Current.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }

        static async Task Shot(string name, Window? w = null)
        {
            if (_shots == null) return;
            await Idle(450);
            try
            {
                Native.GetWindowRect(new WindowInteropHelper(w ?? W).Handle, out var r);
                using (var b = new System.Drawing.Bitmap(r.Right - r.Left, r.Bottom - r.Top))
                {
                    using (var g = System.Drawing.Graphics.FromImage(b)) g.CopyFromScreen(r.Left, r.Top, 0, 0, b.Size);
                    Directory.CreateDirectory(_shots);
                    b.Save(Path.Combine(_shots, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                }
            }
            catch (Exception ex) { Note("shot " + name + ": " + ex.Message); }
        }

        /// <summary>The next question gets this answer.</summary>
        static void Answer(int n, string has = "")
        {
            var before = Msg.Answer;
            Msg.Answer = t => { Msg.Answer = before; Check("the question is the right one", t.Contains(has), t.Replace("\n", " | ")); return n; };
        }

        static void Write(string path, int size, int seed, bool soft)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var b = new byte[size];
            var r = new Random(seed);
            if (soft) for (int i = 0; i < size; i++) b[i] = (byte)(32 + (i * 7 / (1 + seed) + r.Next(6)) % 60); else r.NextBytes(b);
            File.WriteAllBytes(path, b);
            File.SetLastWriteTime(path, new DateTime(2026, 12, 20 + seed % 9, 10 + seed % 12, 7 * seed % 60, 0));
        }

        static string Files(string d) => string.Join("|", Directory.GetFiles(d, "*", SearchOption.AllDirectories).Select(f => f.Substring(d.Length + 1)).OrderBy(x => x, StringComparer.Ordinal));
        static string Names() => string.Join("|", W.Rows.Select(r => r.Name));
        static void Select(params string[] names)
        {
            var l = List();
            l.SelectedItems.Clear();
            foreach (var r in W.Rows) if (names.Contains(r.Name)) l.SelectedItems.Add(r);
        }
        static ListView List() => W._list;

        static async Task All()
        {
            W.Width = 1180; W.Height = 720; W.Left = 40; W.Top = 40;
            App.Settings.Theme = "light"; App.Theme();
            App.Settings.OpenAfter = false;
            await Idle(700);
            await Shot("welcome");
            _dir = Path.Combine(Path.GetTempPath(), "artcore archive тест");
            if (Directory.Exists(_dir)) Jobs.Remove(_dir);
            var src = Path.Combine(_dir, "ArtCore_Pack");
            Write(Path.Combine(src, "covers", "front.png"), 90000, 1, false);
            Write(Path.Combine(src, "covers", "back.png"), 70000, 2, false);
            Write(Path.Combine(src, "scripts", "getrss.js"), 60000, 3, true);
            Write(Path.Combine(src, "scripts", "css", "style.css"), 30000, 4, true);
            Write(Path.Combine(src, "01 - Hardcore Intro.flac"), 2400000, 5, false);
            Write(Path.Combine(src, "02 - 170 BPM Kick.wav"), 1900000, 6, true);
            Write(Path.Combine(src, "cover.png"), 410000, 7, false);
            Write(Path.Combine(src, "index.php"), 96000, 8, true);
            Write(Path.Combine(src, "читай меня.txt"), 3100, 9, true);
            Write(Path.Combine(src, "clip_4k.mp4"), 5200000, 10, false);
            Write(Path.Combine(src, "backup.sql"), 2120000, 11, true);
            Write(Path.Combine(src, "setup.exe"), 150000, 12, false);
            var top = Directory.GetFileSystemEntries(src).ToList();

            // ------------------------------------------------------------ a new archive through its window
            Script.Enqueue(async d =>
            {
                var c = (CreateWindow)d;
                c.Fill(_dir, "ArtCore_Pack", "zip", "пароль", "пароль");
                c.Accept();
                Eq("a Russian password is no good for ZIP", Loc.T("create.passLatin"), c.Error);
                c.Fill(_dir, "ArtCore_Pack", "7z", "па роль\"1", "другой");
                c.Accept();
                Eq("the passwords differ", Loc.T("create.passDiffer"), c.Error);
                await Shot("create", d);
                c.Fill(_dir, "ArtCore_Pack.zip", "7z", "", "");
                c.Accept();
            });
            W.NewArchive(top);
            await Idle();
            var zip = Path.Combine(_dir, "ArtCore_Pack.zip");
            Check("the archive is there and open", File.Exists(zip) && W._s?.Path == zip, W._s?.Path);
            Eq("nothing else is left beside it", "ArtCore_Pack|ArtCore_Pack.zip", string.Join("|", Directory.GetFileSystemEntries(_dir).Select(Path.GetFileName).OrderBy(x => x, StringComparer.Ordinal)));
            Eq("rows", "covers|scripts|01 - Hardcore Intro.flac|02 - 170 BPM Kick.wav|backup.sql|clip_4k.mp4|cover.png|index.php|setup.exe|читай меня.txt", Names());
            Select("02 - 170 BPM Kick.wav", "cover.png");
            await Shot("light");
            App.Settings.Theme = "dark"; App.Theme();
            await Shot("dark");
            Script.Enqueue(async d => { await Shot("settings-dark", d); d.Close(); });
            new SettingsWindow(W).ShowDialog();
            App.Settings.Theme = "light"; App.Theme();

            // ------------------------------------------------------------ unpacking
            var to = Path.Combine(_dir, "out");
            Script.Enqueue(async d => { await Shot("extract", d); ((ExtractWindow)d).Fill(to, false); });
            W.ExtractTo();
            Eq("only the chosen ones", "02 - 170 BPM Kick.wav|cover.png", Files(to));
            File.WriteAllText(Path.Combine(to, "cover.png"), "old");
            Answer(1, "2 файла уже есть");
            Script.Enqueue(d => { ((ExtractWindow)d).Fill(to, false); return Task.CompletedTask; });
            W.ExtractTo();
            Eq("the old one was kept", "old", File.ReadAllText(Path.Combine(to, "cover.png")));
            Select();
            File.WriteAllText(Path.Combine(src, "index.php"), "changed");
            Answer(0, "12 файлов уже есть");        // into ArtCore_Pack beside the archive: that is where the files came from
            W.ExtractHere();
            await Shot("done");
            Eq("the whole archive over the old files", 96000L, new FileInfo(Path.Combine(src, "index.php")).Length);
            W.Go(W._s!.Root.Find("scripts")!, true);
            await Idle();
            Eq("rows of a folder", "css|getrss.js", Names());
            to = Path.Combine(_dir, "out2");
            Select("css");
            Script.Enqueue(d => { ((ExtractWindow)d).Fill(to, false); return Task.CompletedTask; });
            W.ExtractTo();
            Eq("the open folder is left out of the path", @"css\style.css", Files(to));

            // ------------------------------------------------------------ adding, deleting, looking
            var more = Path.Combine(_dir, "новый файл.txt");
            File.WriteAllText(more, "новый");
            W.AddFiles(new List<string> { more });
            await Idle();
            Eq("added into the open folder", "css|getrss.js|новый файл.txt", Names());
            Select("новый файл.txt");
            W.OpenSelected();
            Eq("a look at a file", "новый", W.LastView.Length > 0 ? File.ReadAllText(W.LastView) : "");
            Check("it can be changed", W.LastView.Length > 0 && !new FileInfo(W.LastView).IsReadOnly && W.Edits == 1);
            File.WriteAllText(W.LastView, "изменён в другой программе");
            await Idle(1600);
            await Shot("edited");
            Check("the changed file goes back", W.UpdateFirst());
            Engine.List(zip, null, out var changed);
            using (var back = new MemoryStream()) { Engine.Read(changed, changed.Entries.First(x => x.Path == "scripts/новый файл.txt").Raw, back, null); Eq("with its new text", "изменён в другой программе", Encoding.UTF8.GetString(back.ToArray())); }
            // a new name, a new folder
            Script.Enqueue(d => { var i = (InputWindow)d; Check("a name that is there already", i.Enter("getrss.js").Length > 0); i.Enter("другое имя.txt"); return Task.CompletedTask; });
            Select("новый файл.txt");
            W.RenameSelected();
            Script.Enqueue(d => { ((InputWindow)d).Enter("пустая папка"); return Task.CompletedTask; });
            W.NewFolder();
            await Idle();
            Eq("renamed, a new folder", "css|пустая папка|getrss.js|другое имя.txt", Names());
            Answer(0, "Удалить из архива");
            Select("пустая папка");
            W.DeleteSelected();
            Script.Enqueue(d => { ((InputWindow)d).Enter("новый файл.txt"); return Task.CompletedTask; });
            Select("другое имя.txt");
            W.RenameSelected();
            Answer(0, "Удалить из архива 1 файл");
            W.DeleteSelected();
            await Idle();
            Eq("deleted", "css|getrss.js", Names());
            W.Go(W._s!.Root, true);
            Select("setup.exe");
            W.LastView = "";
            Answer(0, "«setup.exe» это программа");
            W.OpenSelected();
            Eq("a program does not start without a yes", "", W.LastView);
            var find = W._find;
            find.Text = "ст";
            await Idle(400);
            find.Text = "css";
            await Idle(400);
            Eq("search in all folders", "css|style.css", Names());
            await Shot("search");
            find.Text = "";
            await Idle(400);
            Answer(0, "в порядке");
            Check("test", Ops.Test(W, W._s!));

            // ------------------------------------------------------------ a password and hidden names
            // a job that takes its time: the real window with the real numbers
            Write(Path.Combine(_dir, "big.bin"), 150000000, 13, true);
            double seen = 0;
            Window? running = null;
            var look = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
            look.Tick += async (s, e) =>
            {
                running = Application.Current.Windows.OfType<Work>().FirstOrDefault(x => x.IsVisible);
                if (running == null) return;
                look.Stop();
                await Idle(1500);
                seen = ((Work)running).Percent;
                await Shot("working", running);
                running.Close();        // = Cancel
            };
            look.Start();
            var stopped = Ops.Pack(W, Path.Combine(_dir, "big.7z"), new List<string> { Path.Combine(_dir, "big.bin") }, new CreateOptions { Level = 9 });
            look.Stop();
            Check("a stopped job leaves nothing", stopped == null && !File.Exists(Path.Combine(_dir, "big.7z")) && Directory.GetDirectories(_dir, "~aa*").Length == 0);
            Check("it had percents to show", seen > 0, seen);
            File.Delete(Path.Combine(_dir, "big.bin"));

            var secret = Path.Combine(_dir, "secret.7z");
            Eq("a locked 7z", secret, Ops.Pack(W, secret, top, new CreateOptions { Password = "па роль\"1", HideNames = true }));
            Script.Enqueue(d => { var p = (PasswordWindow)d; p.Field.Value = "нет"; p.Accept(); return Task.CompletedTask; });
            Script.Enqueue(async d => { await Shot("password", d); var p = (PasswordWindow)d; p.Field.Value = "па роль\"1"; p.Accept(); });
            Check("opens with the second password", W.OpenFile(secret));
            Check("names are hidden", W._s!.List.HeadersEncrypted);
            to = Path.Combine(_dir, "secret");
            W.ExtractHere();
            Eq("unpacked with the password", 12, Directory.Exists(to) ? Directory.GetFiles(to, "*", SearchOption.AllDirectories).Length : 0);
            Check("the same bytes", File.ReadAllBytes(Path.Combine(to, "clip_4k.mp4")).SequenceEqual(File.ReadAllBytes(Path.Combine(src, "clip_4k.mp4"))));
            Script.Enqueue(async d => { await Shot("info", d); d.Close(); });
            new InfoWindow(W, W._s.List, true).ShowDialog();

            // ------------------------------------------------------------ RAR
            var samples = Environment.GetEnvironmentVariable("AA_SAMPLES") ?? "";
            if (Directory.Exists(samples))
            {
                var rar = Path.Combine(_dir, "vols.part2.rar");
                foreach (var n in new[] { "1", "2", "3" }) File.Copy(Path.Combine(samples, "rar3-vols.part" + n + ".rar"), Path.Combine(_dir, "vols.part" + n + ".rar"), true);
                Check("a middle volume of a RAR", W.OpenFile(rar));
                await Shot("rar");
                Select();
                W.ExtractHere();
                Eq("RAR volumes are unpacked", "bigfile.txt|smallfile.txt", Files(Path.Combine(_dir, "vols")));
                File.Copy(Path.Combine(samples, "rar5-subdirs.rar"), Path.Combine(_dir, "sub.rar"), true);
                Check("RAR 5", W.OpenFile(Path.Combine(_dir, "sub.rar")));
                Answer(1, "В архив RAR5 нельзя добавить");
                W.AddFiles(new List<string> { more });
            }
            else Note("no RAR samples");

            // ------------------------------------------------------------ 1.1
            Check("the password was remembered", Vault.All().Contains("па роль\"1"));
            Check("on the disk it cannot be read", !File.ReadAllText(AppPaths.DataFile("passwords.json")).Contains("роль"));
            Check("now it opens by itself", W.OpenFile(secret) && W._s!.Password == "па роль\"1");
            Script.Enqueue(async d => { await Shot("vault", d); d.Close(); });
            new PasswordsWindow(W).ShowDialog();
            await Looks();
            await Smart(src);
            await Making(top, samples);

            // ------------------------------------------------------------ dragging out with the real mouse
            W.OpenFile(zip);
            await Idle();
            await Drag();

            // ------------------------------------------------------------ the progress window, English
            var work = Work.Sample(W);
            _ = W.Dispatcher.BeginInvoke(new Action(async () => { await Idle(500); await Shot("progress", work); work.Close(); }));
            work.ShowDialog();
            W.Width = 900;
            await Shot("narrow");
            W.Width = 1180;
            Loc.SetLanguage("en"); W.Rebuild();
            Select("clip_4k.mp4");
            Eq("the archive stays open in another language", 1, W.Selected.Count);
            await Shot("english");
            Loc.SetLanguage("ru"); W.Rebuild();
            await Processes(src, more);
        }

        static async Task Looks()
        {
            var d = Path.Combine(_dir, "look");
            Directory.CreateDirectory(d);
            using (var b = new System.Drawing.Bitmap(1600, 1000))
            {
                using (var g = System.Drawing.Graphics.FromImage(b))
                using (var f = new System.Drawing.Drawing2D.LinearGradientBrush(new System.Drawing.Point(0, 0), new System.Drawing.Point(1600, 1000), System.Drawing.Color.FromArgb(217, 37, 47), System.Drawing.Color.FromArgb(60, 40, 160)))
                { g.FillRectangle(f, 0, 0, 1600, 1000); for (int i = 0; i < 9; i++) g.DrawEllipse(new System.Drawing.Pen(System.Drawing.Color.White, 6), 300 + i * 55, 100 + i * 45, 1000 - i * 110, 800 - i * 90); }
                b.Save(Path.Combine(d, "обложка.png"), System.Drawing.Imaging.ImageFormat.Png);
            }
            File.WriteAllText(Path.Combine(d, "index.php"), "<?php\n\ndefine('IN_TRACKER', true);\nrequire_once 'global.php';\n\n// последние раздачи\n$rows = $db->sql_query_prepared('SELECT id, name FROM torrents ORDER BY id DESC LIMIT 20');\n");
            var line = "▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄▄\r\n█░░░▒▒▒▓▓▓  ArtCore  ▓▓▓▒▒▒░░░█\r\n▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀▀\r\n";
            File.WriteAllBytes(Path.Combine(d, "release.nfo"), Encoding.GetEncoding(437).GetBytes(line + line));
            File.WriteAllBytes(Path.Combine(d, "broken.png"), new byte[500]);
            var arc = Path.Combine(_dir, "Просмотр.zip");
            Ops.Pack(W, arc, Directory.GetFiles(d).ToList(), new CreateOptions { Format = "zip" });
            W.OpenFile(arc);
            foreach (var x in new[] { ("обложка.png", "image"), ("index.php", "text"), ("release.nfo", "text"), ("broken.png", "none") })
            {
                Select(x.Item1);
                await Idle(1500);
                Eq("a look at " + x.Item1, x.Item2, W.LookKind);
                if (x.Item2 != "none") await Shot("look-" + x.Item1.Split('.')[1]);
            }
            Script.Enqueue(async w =>
            {
                var h = (HashWindow)w;
                var sum = Checksums.OfFile(Path.Combine(d, "index.php"));
                Check("the sum of the file in the archive is the one on the disk", h.Try("SHA256: " + sum.Sha256.ToUpperInvariant()).Contains("index.php"));
                await Shot("hash", w);
                Eq("another sum", Loc.T("hash.differ"), h.Try("0123"));
                w.Close();
            });
            Select("index.php", "release.nfo");
            W.Hash();
        }

        static Task Smart(string src)
        {
            var arc = Path.Combine(_dir, "Игра-v1.zip");
            Ops.Pack(W, arc, new List<string> { Path.Combine(src, "covers") }, new CreateOptions { Format = "zip" });
            W.OpenFile(arc);
            Select();
            W.ExtractHere();
            Check("no extra folder around one folder", File.Exists(Path.Combine(_dir, "covers", "front.png")) && !Directory.Exists(Path.Combine(_dir, "Игра-v1")));
            return Task.CompletedTask;
        }

        static async Task Making(List<string> top, string samples)
        {
            await Idle();
            var to = Path.Combine(_dir, "new");
            Directory.CreateDirectory(to);
            Profile? p = null;
            Script.Enqueue(async d =>
            {
                var c = (CreateWindow)d;
                c.Fill(to, "Бэкап", "7z", "пароль", "пароль");
                p = c.StoreProfile("Бэкап трекера");
                await Shot("create-profile", d);
                c.Fill(to, "Сам", "exe", "", "");
                await Shot("create-exe", d);
                c.Accept();
            });
            W.NewArchive(top);
            var exe = Path.Combine(to, "Сам.exe");
            Check("an exe", File.Exists(exe) && W._s!.Path == exe);
            // the program that came out unpacks itself
            using (var x = Process.Start(new ProcessStartInfo(exe, "-y -o\"" + Path.Combine(to, "сам") + "\"") { UseShellExecute = false })!) Check("it ends", x.WaitForExit(30000));
            Eq("it has unpacked itself", 12, Directory.Exists(Path.Combine(to, "сам")) ? Directory.GetFiles(Path.Combine(to, "сам"), "*", SearchOption.AllDirectories).Length : 0);

            // a profile with a password, each file by itself
            Check("the password of the profile is locked", p!.Secret.Length > 0 && !p.Secret.Contains("пароль"));
            var files = new List<string>();
            foreach (var n in new[] { "a.txt", "a.jpg", "b.txt" }) { var f = Path.Combine(to, "по одному", n); Directory.CreateDirectory(Path.GetDirectoryName(f)!); File.WriteAllText(f, n); files.Add(f); }
            p.Each = true; p.Date = true;
            Check("by the profile", Ops.WithProfile(W, p, files));
            var day = Profile.Dated("", DateTime.Today);
            Eq("one archive for each", "a.jpg|a.jpg" + day + ".7z|a.txt|a.txt" + day + ".7z|b.txt|b" + day + ".7z", string.Join("|", Files(Path.Combine(to, "по одному")).Split('|').OrderBy(x => x.Replace(day, "~"), StringComparer.Ordinal).ToArray()).Replace("b" + day + ".7z|b.txt", "b.txt|b" + day + ".7z"));
            Engine.List(Path.Combine(to, "по одному", "b" + day + ".7z"), "пароль", out var l);
            Check("with the password", l.HeadersEncrypted && l.Files == 1);
            p.Secret = "AAAA";
            Answer(0, "не читается");
            Check("a profile whose password is lost packs nothing", !Ops.WithProfile(W, p, new List<string> { files[2] }));

            // RAR to 7z
            if (!Directory.Exists(samples)) return;
            var rar = Path.Combine(to, "из рара.rar");
            File.Copy(Path.Combine(samples, "rar5-subdirs.rar"), rar);
            Script.Enqueue(async d => { await Shot("convert", d); ((ConvertWindow)d).Fill("7z"); });
            var made = Ops.Convert(W, new List<string> { rar });
            Eq("RAR became 7z", Path.Combine(to, "из рара.7z"), made.FirstOrDefault());
            Check("the RAR is still there", File.Exists(rar));
            Engine.List(made[0], null, out l);
            Eq("with all files", 4, l.Files);
        }

        /// <summary>From the list into another window: the files have to be on the disk when they are dropped.</summary>
        static async Task Drag()
        {
            string got = "";
            long size = 0;
            var target = new Window { Width = 300, Height = 300, Left = 1240, Top = 200, AllowDrop = true, Topmost = true, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual, Background = System.Windows.Media.Brushes.LightGray, Content = new Border { Background = System.Windows.Media.Brushes.LightGray } };
            target.DragOver += (s, e) => { e.Effects = DragDropEffects.Copy; e.Handled = true; };
            target.Drop += (s, e) =>
            {
                var f = (string[])e.Data.GetData(DataFormats.FileDrop);
                got = string.Join("|", f.Select(x => Path.GetFileName(x) + (File.Exists(x) ? "+" : Directory.Exists(x) ? "/" : "-")));
                size = f.Where(File.Exists).Sum(x => new FileInfo(x).Length);
                e.Handled = true;
            };
            target.Show();
            await Idle(400);
            Select("covers", "cover.png");
            var l = List();
            await Idle();
            var item = (ListViewItem)l.ItemContainerGenerator.ContainerFromItem(W.Rows.First(r => r.Name == "cover.png"));
            var a = item.PointToScreen(new Point(80, 12));
            var b = target.PointToScreen(new Point(150, 150));
            await Task.Run(async () =>
            {
                SetCursorPos((int)a.X, (int)a.Y); await Task.Delay(150);
                mouse_event(2, 0, 0, 0, IntPtr.Zero); await Task.Delay(150);
                for (int i = 1; i <= 25; i++) { SetCursorPos((int)(a.X + (b.X - a.X) * i / 25), (int)(a.Y + (b.Y - a.Y) * i / 25)); mouse_event(1, 1, 0, 0, IntPtr.Zero); await Task.Delay(25); }
                await Task.Delay(200);
                mouse_event(4, 0, 0, 0, IntPtr.Zero);
            });
            for (int i = 0; i < 40 && (W._dragging || got == ""); i++) await Idle(100);
            Eq("dragged out: a folder and a file, both are there", "covers/|cover.png+", got);
            Eq("with all bytes", 410000L, size);
            target.Close();
        }

        /// <summary>Explorer's menu: the program is started as Explorer does it.</summary>
        static async Task Processes(string src, string more)
        {
            var exe = Process.GetCurrentProcess().MainModule!.FileName;
            Task<int> start(string args) => Task.Run(() =>
            {
                var i = new ProcessStartInfo(exe, args) { UseShellExecute = false };
                i.EnvironmentVariables["ARTCORE_ARCHIVE_DATA"] = Path.Combine(_dir, "data");
                using (var p = Process.Start(i)!)
                {
                    if (p.WaitForExit(40000)) return p.ExitCode;
                    p.Kill();
                    return -100;
                }
            });
            var d = Path.Combine(_dir, "Проводник");
            Directory.CreateDirectory(d);
            foreach (var n in new[] { "a 1.txt", "b.txt", "в.txt" }) File.WriteAllText(Path.Combine(d, n), n);
            // three chosen files: three starts, one archive
            var r = await Task.WhenAll(new[] { "a 1.txt", "b.txt", "в.txt" }.Select(n => start("--zip \"" + Path.Combine(d, n) + "\"")));
            Eq("three starts end well", "0|0|0", string.Join("|", r));
            Eq("one archive for them", "a 1.txt|b.txt|Проводник.zip|в.txt", string.Join("|", Files(d).Split('|').OrderBy(x => x.Contains(".zip") ? 2 : x[0] == 'в' ? 3 : 1)));
            Engine.List(Path.Combine(d, "Проводник.zip"), null, out var l);
            Eq("with three files", 3, l.Files);
            Eq("extract to its own folder", 0, await start("--folder \"" + Path.Combine(d, "Проводник.zip") + "\""));
            Eq("its files", "a 1.txt|b.txt|в.txt", Directory.Exists(Path.Combine(d, "Проводник")) ? Files(Path.Combine(d, "Проводник")) : "");
            Eq("a folder to 7z", 0, await start("--7z \"" + src + "\""));
            Check("the 7z", File.Exists(src + ".7z"));

            // a double click on an archive, "Open" in the menu: a start with a file, the window has to come and stay
            foreach (var f in new[] { Path.Combine(d, "Проводник.zip"), src + ".7z" })
            {
                var i = new ProcessStartInfo(exe, "\"" + f + "\"") { UseShellExecute = false };
                i.EnvironmentVariables["ARTCORE_ARCHIVE_DATA"] = Path.Combine(_dir, "data");
                using (var p = Process.Start(i)!)
                {
                    await Idle(6000);
                    p.Refresh();
                    Check("the program started with an archive stays open", !p.HasExited);
                    if (p.HasExited) continue;
                    Eq("and shows it", Path.GetFileName(f) + " - " + AppInfo.Name, p.MainWindowTitle);
                    p.CloseMainWindow();
                    if (!p.WaitForExit(8000)) { Check("and closes", false); p.Kill(); }
                }
            }

            Profile.Save(new[] { new Profile { Id = "test1", Name = "Мой профиль", Format = "zip" } });
            Environment.SetEnvironmentVariable("ARTCORE_ARCHIVE_DATA", Path.Combine(_dir, "data"));
            File.Copy(AppPaths.DataFile("profiles.json"), Path.Combine(_dir, "data", "profiles.json"), true);
            ShellMenu.Menu(true); ShellMenu.Types(true);
            Check("the menu is on", ShellMenu.MenuOn && ShellMenu.TypesOn);
            Native.TypesChanged();
            var h = new WindowInteropHelper(W).Handle;
            Environment.SetEnvironmentVariable("ARTCORE_ARCHIVE_DATA", Path.Combine(_dir, "data"));      // for the copies that Windows starts
            var e = Path.Combine(_dir, "menu");
            foreach (var n in new[] { "1.txt", "2.txt", "3.txt" }) Write(Path.Combine(e, n), 500, 1, true);
            string[] at(params string[] n) => n.Select(x => Path.Combine(e, x)).ToArray();
            async Task<bool> comes(string f) { for (int i = 0; i < 100; i++) { if (File.Exists(f)) return true; await Idle(100); } return false; }
            var items = ExplorerProbe.Menu(h, at("1.txt", "2.txt", "3.txt"), "Сжать в ZIP", out var top);
            Eq("Explorer's menu for files", "Добавить в архив…|Сжать в ZIP|Сжать в 7z|★ Мой профиль|Контрольные суммы", string.Join("|", items));
            if (items.Count == 0) Note(top);
            Check("a click on Compress to ZIP", await comes(Path.Combine(e, "menu.zip")));
            Engine.List(Path.Combine(e, "menu.zip"), null, out l);
            Eq("all three are in one archive", 3, l.Files);
            foreach (var n in new[] { "1.txt", "2.txt", "3.txt" }) File.Delete(Path.Combine(e, n));
            items = ExplorerProbe.Menu(h, at("menu.zip"), "Извлечь сюда", out top);
            Eq("Explorer's menu for an archive, only once", "Извлечь сюда|Извлечь в свою папку|Открыть|Проверить архив|Преобразовать…|Добавить в архив…|Контрольные суммы", string.Join("|", items));
            if (items.Count == 0) Note(top);
            Check("a click on Extract here", await comes(Path.Combine(e, "3.txt")));
            Eq("Explorer's menu for a folder", "Добавить в архив…|Сжать в ZIP|Сжать в 7z|★ Мой профиль", string.Join("|", ExplorerProbe.Menu(h, new[] { e }, "★ Мой профиль", out _)));
            Check("a click on a profile", await comes(e + ".zip"));
            Check("icons for all types", Formats.Extensions.All(x => File.Exists(Path.Combine(AppPaths.AppDir, "icons", x + ".ico"))));
            ShellMenu.Menu(false); ShellMenu.Types(false);
            Check("the icons are off too", Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Classes\ArtCoreArchive.rar") == null);
            Check("the menu is off", !ShellMenu.MenuOn && !ShellMenu.TypesOn);
            Check("nothing of it stays", Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Classes\*\shell\ArtCoreArchive") == null && Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\ArtCore\ArtCoreArchive") == null);
        }
    }
}
