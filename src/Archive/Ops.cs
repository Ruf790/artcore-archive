using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using ArtCore.Archive.Core;

namespace ArtCore.Archive
{
    /// <summary>An open archive.</summary>
    sealed class Session
    {
        public Listing List = new Listing();
        public Node Root = new Node();
        /// <summary>In memory only, until the window is closed.</summary>
        public string? Password;
        public int CodePage;
        public string Path => List.File;
    }

    /// <summary>What the user can do, with the questions that belong to it. Works with the window and without one (Explorer's menu).</summary>
    static class Ops
    {
        public static readonly string[] Verbs = { "--here", "--folder", "--test", "--add", "--zip", "--7z", "--convert", "--hash" };
        /// <summary>A profile from the menu: --profile-ab12cd34.</summary>
        public const string ProfileVerb = "--profile-";

        public static void Shell(Window? owner, string what)
        {
            try { Process.Start(new ProcessStartInfo(what) { UseShellExecute = true })?.Dispose(); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception || ex is InvalidOperationException || ex is FileNotFoundException) { Msg.Ask(owner, ex.Message, "OK"); }
        }

        public static void ShowFolder(string folder) { if (!App.SelfTestMode) Process.Start("explorer.exe", "\"" + folder + "\"")?.Dispose(); }

        /// <summary>null = it could not be opened, or the user gave up at the password. The user has been told.</summary>
        public static Session? Open(Window? owner, string path, string? password = null, int codePage = 0)
        {
            path = Formats.FirstVolume(path);
            var name = Path.GetFileName(path);
            bool wrong = false, tried = false, remember = false;
            while (true)
            {
                Listing l = new Listing();
                var r = Work.Run(owner, Loc.T("work.open"), name, 0, (p, c) => { var x = Engine.List(path, password, out l, codePage, c); return x; });
                if (r.Cancelled) return null;
                if (r.NeedPassword || r.WrongPassword)
                {
                    if (!tried)
                    {
                        tried = true;
                        var known = FromVault(owner, name, (x, c) => { var o = Engine.List(path, x, out _, codePage, c); return o.Usable && !o.NeedPassword; });
                        if (known != null) { password = known; continue; }
                    }
                    password = PasswordWindow.Ask(owner, name, wrong || r.WrongPassword && password != null, out remember);
                    if (password == null) return null;
                    wrong = true;
                    continue;
                }
                if (!r.Usable) { Msg.Error(owner, Loc.T("open.failed", name), r); return null; }
                if (remember && password != null) Vault.Add(password);
                return new Session { List = l, Root = Node.Build(l), Password = password, CodePage = codePage };
            }
        }

        /// <summary>Tries the remembered passwords. null = none of them is the right one.</summary>
        static string? FromVault(Window? owner, string name, Func<string, JobControl, bool> right)
        {
            var all = Vault.All();
            if (all.Count == 0) return null;
            string? found = null;
            Work.Run(owner, Loc.T("work.vault"), name, 0, (p, c) =>
            {
                for (int i = 0; i < all.Count && !c.Cancelled; i++)
                {
                    p(new Step { Percent = 100 * i / all.Count });
                    if (!right(all[i], c) || c.Cancelled) continue;
                    found = all[i];
                    break;
                }
                return new Outcome { Cancelled = c.Cancelled };
            });
            if (found != null) Vault.Add(found);
            return found;
        }

        /// <summary>Asks for the password when the files need one. false = the user gave up.</summary>
        public static bool Unlock(Window? owner, Session s)
        {
            if (s.Password != null || !s.List.AnyEncrypted) return true;
            bool wrong = false;
            s.Password = FromVault(owner, Path.GetFileName(s.Path), (x, c) => Engine.RightPassword(s.List, x, c));
            if (s.Password != null) return true;
            while (true)
            {
                var p = PasswordWindow.Ask(owner, Path.GetFileName(s.Path), wrong, out var remember);
                if (p == null) return false;
                bool good = false;
                var r = Work.Run(owner, Loc.T("work.password"), Path.GetFileName(s.Path), 0, (st, c) => { good = Engine.RightPassword(s.List, p, c); return new Outcome { Cancelled = c.Cancelled }; });
                if (r.Cancelled) return false;
                if (good) { s.Password = p; if (remember) Vault.Add(p); return true; }
                wrong = true;
            }
        }

        /// <summary>over: "ask", "replace", "skip", "rename". names and paths = null: everything.</summary>
        public static bool Extract(Window? owner, Session s, string sub, List<string>? names, HashSet<string>? paths, string folder, string over, bool openAfter, string count = "", string? show = null)
        {
            if (!Unlock(owner, s)) return false;
            var mode = over == "skip" ? Overwrite.Skip : over == "rename" ? Overwrite.Rename : Overwrite.Replace;
            if (over == "ask")
            {
                int n = Jobs.Conflicts(s.List, sub, paths, folder);
                if (n > 0)
                {
                    int a = Msg.Ask(owner, Loc.Plural("over.found", n) + "\n" + folder, Loc.T("over.replaceDo"), Loc.T("over.skipDo"), Loc.T("over.renameDo"), Loc.T("cancel"));
                    if (a < 0 || a == 3) return false;
                    mode = a == 1 ? Overwrite.Skip : a == 2 ? Overwrite.Rename : Overwrite.Replace;
                }
            }
            long total = paths == null ? s.List.TotalSize : 0;
            var r = Work.Run(owner, Loc.T("work.extract") + count, Path.GetFileName(s.Path), total, (p, c) => Jobs.Extract(s.List, sub, names, folder, mode, s.Password, s.CodePage, App.Settings.KeepWebMark, p, c));
            if (r.Cancelled) return false;
            if (r.WrongPassword || r.NeedPassword) s.Password = null;
            if (r.Code != 0) { Msg.Error(owner, Loc.T(r.Usable ? "extract.warn" : "extract.failed", Path.GetFileName(s.Path)), r); if (!r.Usable) return false; }
            App.Settings.Change(x => Settings.Push(x.Folders, folder, 12));
            if (openAfter) ShowFolder(show ?? folder);
            return true;
        }

        public static bool Test(Window? owner, Session s, bool quiet = false, string count = "")
        {
            if (!Unlock(owner, s)) return false;
            var r = Work.Run(owner, Loc.T("work.test") + count, Path.GetFileName(s.Path), s.List.TotalSize, (p, c) => Engine.Test(s.List, s.Password, null, p, c));
            if (r.Cancelled) return false;
            if (!r.Ok) { Msg.Error(owner, Loc.T("test.bad", Path.GetFileName(s.Path)), r); return false; }
            if (!quiet) Msg.Ask(owner, Loc.T("test.good", Path.GetFileName(s.Path)) + "\n" + Loc.Plural("test.files", s.List.Files), "OK");
            return true;
        }

        /// <summary>The window for a new archive, then the archive. Returns its path, null = there is none.</summary>
        public static string? Create(Window? owner, List<string> files)
        {
            files = files.Where(f => File.Exists(f) || Directory.Exists(f)).ToList();
            if (files.Count == 0) return null;
            var w = new CreateWindow(owner, files);
            w.ShowDialog();
            if (!w.Ok) return null;
            if (w.RememberPassword) Vault.Add(w.Options.Password);
            return PackAll(owner, w.Folder, w.Name2, files, w.Options, w.Each, w.Naming).FirstOrDefault();
        }

        /// <summary>One archive for everything, or one for each file and folder.</summary>
        public static List<string> PackAll(Window? owner, string folder, string name, List<string> files, CreateOptions o, bool each, Func<string, string>? naming = null)
        {
            var made = new List<string>();
            if (!each || files.Count == 1) { var one = Pack(owner, Path.Combine(folder, name + "." + o.Format), files, o); if (one != null) made.Add(one); return made; }
            var names = Jobs.NamesFor(files).Select(naming ?? (n => n)).ToList();
            var targets = names.Select(n => Path.Combine(folder, n + "." + o.Format)).ToList();
            int there = targets.Count(Jobs.Exists), a = 0;
            if (there > 0)
            {
                a = Msg.Ask(owner, Loc.Plural("each.exist", there) + "\n" + folder, Loc.T("over.replaceDo"), Loc.T("each.skip"), Loc.T("create.other"), Loc.T("cancel"));
                if (a < 0 || a == 3) return made;
            }
            for (int i = 0; i < files.Count; i++)
            {
                var t = targets[i];
                if (Jobs.Exists(t)) { if (a == 1) continue; if (a == 2) t = Jobs.Free(t); }
                var one = Make(owner, t, new List<string> { files[i] }, o, "  ·  " + Loc.T("work.of", i + 1, files.Count), out bool stop);
                if (one != null) made.Add(one);
                if (stop) break;
            }
            return made;
        }

        /// <summary>A profile was chosen: no more questions.</summary>
        public static bool WithProfile(Window? owner, Profile p, List<string> files)
        {
            files = files.Where(f => File.Exists(f) || Directory.Exists(f)).ToList();
            if (files.Count == 0) return false;
            var pass = Vault.Unlock(p.Secret);
            // never without the password that was meant to be there
            if (pass == null) { Msg.Ask(owner, Loc.T("profile.locked", p.Name), "OK"); return false; }
            var first = Engine.Dir(files[0]);
            var dir = Path.GetDirectoryName(first);
            if (dir == null) return Create(owner, files) != null;
            var name = files.Count > 1 ? Path.GetFileName(dir) : Jobs.NamesFor(files)[0];
            if (string.IsNullOrEmpty(name)) name = Loc.T("create.name");
            string dated(string n) => p.Date ? Profile.Dated(n, DateTime.Today) : n;
            var o = new CreateOptions { Format = p.Format, Level = p.Level, Password = pass, HideNames = p.HideNames, Volume = Formats.VolumeBytes(p.Volume) ?? 0 };
            return PackAll(owner, dir, dated(name), files, o, p.Each, dated).Count > 0;
        }

        /// <summary>Other formats for these archives. open: one of them that is open already, with its password.</summary>
        public static List<string> Convert(Window? owner, List<string> archives, Session? open = null)
        {
            archives = archives.Where(File.Exists).Select(f => Formats.FirstVolume(f)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var made = new List<string>();
            if (archives.Count == 0) return made;
            var w = new ConvertWindow(owner, archives);
            w.ShowDialog();
            if (!w.Ok) return made;
            for (int i = 0; i < archives.Count; i++)
            {
                var s = open != null && string.Equals(open.Path, archives[i], StringComparison.OrdinalIgnoreCase) ? open : Open(owner, archives[i]);
                if (s == null || !Unlock(owner, s)) continue;
                var o = new CreateOptions { Format = w.Format, Level = w.Level, Password = w.Password ?? s.Password ?? "", HideNames = w.Password != null ? App.Settings.HideNames : s.List.HeadersEncrypted };
                if (o.Format == "zip" && o.Password.Any(c => c < 32 || c > 126)) { Msg.Ask(owner, Path.GetFileName(s.Path) + "\n\n" + Loc.T("create.passLatin"), "OK"); continue; }
                // the old archive stays, so a new one of the same name gets another
                var to = Path.Combine(Path.GetDirectoryName(archives[i])!, Formats.BaseName(archives[i]) + "." + o.Format);
                if (Jobs.Exists(to)) to = Jobs.Free(to);
                var result = to;
                var r = Work.Run(owner, Loc.T("work.convert") + (archives.Count > 1 ? "  ·  " + Loc.T("work.of", i + 1, archives.Count) : ""), Path.GetFileName(archives[i]), 0, (p, c) => Jobs.Convert(s.List, s.Password, s.CodePage, to, o, out result, p, c));
                if (r.Cancelled) break;
                if (r.Code != 0) Msg.Error(owner, Loc.T("convert.failed", Path.GetFileName(archives[i])), r);
                if (r.Usable) made.Add(result);
            }
            if (archives.Count > 1) Msg.Ask(owner, Loc.T("convert.done", made.Count, archives.Count), "OK");
            return made;
        }

        /// <summary>Sums of files on the disk.</summary>
        public static void Hash(Window? owner, List<string> files)
        {
            files = files.Where(File.Exists).ToList();
            var rows = new List<(string, string, string)>();
            if (files.Count == 0) return;
            var r = Work.Run(owner, Loc.T("work.hash"), Path.GetFileName(files[0]), 0, (p, c) =>
            {
                foreach (var f in files) { var h = Checksums.OfFile(f, c, files.Count == 1 ? p : null); if (c.Cancelled) return new Outcome { Cancelled = true }; rows.Add((Path.GetFileName(f), h.Crc32, h.Sha256)); }
                return new Outcome();
            });
            if (r.Cancelled) return;
            if (!r.Ok) { Msg.Error(owner, Loc.T("hash.failed"), r); return; }
            new HashWindow(owner, rows).ShowDialog();
        }

        /// <summary>Sums of files in the archive.</summary>
        public static void Hash(Window? owner, Session s, List<Entry> files)
        {
            if (!Unlock(owner, s)) return;
            var rows = new List<(string, string, string)>();
            var r = Work.Run(owner, Loc.T("work.hash"), Path.GetFileName(files[0].Path), 0, (p, c) =>
            {
                foreach (var f in files)
                    using (var h = new Checksums())
                    {
                        var x = Engine.Read(s.List, f.Raw, h, s.Password, s.CodePage, files.Count == 1 ? p : null, c);
                        if (!x.Ok) return x;
                        rows.Add((Path.GetFileName(f.Path), h.Crc32, h.Sha256));
                    }
                return new Outcome();
            });
            if (r.Cancelled) return;
            if (!r.Ok) { Msg.Error(owner, Loc.T("hash.failed"), r); return; }
            new HashWindow(owner, rows).ShowDialog();
        }

        /// <summary>A small change in the archive: a name, a folder.</summary>
        public static bool Change(Window? owner, Session s, string title, Func<Action<Step>, JobControl, Outcome> job)
        {
            if (!Unlock(owner, s)) return false;
            var r = Work.Run(owner, title, Path.GetFileName(s.Path), 0, job);
            if (r.Cancelled) return false;
            if (r.Code != 0) Msg.Error(owner, Loc.T("change.failed", Path.GetFileName(s.Path)), r);
            return r.Usable;
        }

        /// <summary>A file that was changed in another program goes back into the archive.</summary>
        public static bool Update(Window? owner, Session s, string sub, string file) => Change(owner, s, Loc.T("work.update"), (p, c) => Jobs.Add(s.List, sub, new[] { file }, App.Settings.Level, s.Password, p, c));

        public static string? Pack(Window? owner, string archive, List<string> files, CreateOptions o)
        {
            if (Jobs.Exists(archive))
            {
                int a = Msg.Ask(owner, Loc.T("create.exists", Path.GetFileName(archive)), Loc.T("over.replaceDo"), Loc.T("create.other"), Loc.T("cancel"));
                if (a == 1) archive = Jobs.Free(archive);
                else if (a != 0) return null;
            }
            return Make(owner, archive, files, o, "", out _);
        }

        static string? Make(Window? owner, string archive, List<string> files, CreateOptions o, string count, out bool stop)
        {
            var made = archive;
            var r = Work.Run(owner, Loc.T("work.create") + count, Path.GetFileName(archive), 0, (p, c) => Jobs.Create(archive, files, o, out made, p, c));
            stop = r.Cancelled;
            if (r.Cancelled) return null;
            if (r.Code != 0) Msg.Error(owner, Loc.T(r.Usable ? "create.warn" : "create.failed", Path.GetFileName(archive)), r);
            return r.Usable ? made : null;
        }

        public static bool Add(Window? owner, Session s, string sub, List<string> files)
        {
            files = files.Where(f => (File.Exists(f) || Directory.Exists(f)) && !string.Equals(f, s.Path, StringComparison.OrdinalIgnoreCase)).ToList();
            if (files.Count == 0) return false;
            if (!s.List.CanChange)
            {
                if (Msg.Ask(owner, Loc.T("add.cannot", s.List.TypeTitle), Loc.T("add.new"), Loc.T("cancel")) == 0) Create(owner, files);
                return false;
            }
            if (!Unlock(owner, s)) return false;
            if (s.List.Type == "zip" && s.Password != null && s.Password.Any(c => c < 32 || c > 126)) { Msg.Ask(owner, Loc.T("create.passLatin"), "OK"); return false; }
            var r = Work.Run(owner, Loc.T("work.add"), Path.GetFileName(s.Path), 0, (p, c) => Jobs.Add(s.List, sub, files, App.Settings.Level, s.Password, p, c));
            if (r.Cancelled) return false;
            if (r.Code != 0) Msg.Error(owner, Loc.T("add.failed", Path.GetFileName(s.Path)), r);
            return r.Usable;
        }

        public static bool Delete(Window? owner, Session s, List<string> names, int count)
        {
            if (!s.List.CanChange) { Msg.Ask(owner, Loc.T("delete.cannot", s.List.TypeTitle), "OK"); return false; }
            if (Msg.Ask(owner, Loc.Plural("delete.ask", count) + (count >= s.List.Files ? "\n\n" + Loc.T("delete.all") : ""), Loc.T("delete"), Loc.T("cancel")) != 0) return false;
            var r = Work.Run(owner, Loc.T("work.delete"), Path.GetFileName(s.Path), 0, (p, c) => Engine.Delete(s.List, names, s.Password, p, c));
            if (r.Cancelled) return false;
            if (r.Code != 0) Msg.Error(owner, Loc.T("delete.failed", Path.GetFileName(s.Path)), r);
            return r.Usable;
        }

        /// <summary>Unpacks one file for a look at it. null = did not work, the user knows.</summary>
        public static string? ForView(Window? owner, Session s, Entry e)
        {
            if (!Unlock(owner, s)) return null;
            var dir = Temp.New();
            var r = Work.Run(owner, Loc.T("work.extract"), Path.GetFileName(e.Path), Math.Max(0, e.Size), (p, c) => Engine.Extract(s.List, dir, new[] { e.Raw }, Overwrite.Replace, s.Password, s.CodePage, App.Settings.KeepWebMark, p, c));
            if (r.Cancelled) return null;
            var f = Directory.GetFiles(dir, "*", SearchOption.AllDirectories).FirstOrDefault();
            if (!r.Usable || f == null) { Msg.Error(owner, Loc.T("extract.failed", Path.GetFileName(e.Path)), r); return null; }
            return f;
        }

        // ------------------------------------------------------------------ Explorer

        public static int FromExplorer(string verb, List<string> files)
        {
            if (verb.StartsWith(ProfileVerb, StringComparison.Ordinal))
            {
                var p = Profile.Load().FirstOrDefault(x => x.Id == verb.Substring(ProfileVerb.Length));
                if (p == null) { Msg.Ask(null, Loc.T("profile.gone"), "OK"); return 1; }
                return WithProfile(null, p, files) ? 0 : 1;
            }
            if (verb == "--convert") return Convert(null, files).Count > 0 ? 0 : 1;
            if (verb == "--hash") { Hash(null, files); return 0; }
            if (verb == "--add") return Create(null, files) != null ? 0 : 1;
            if (verb == "--zip" || verb == "--7z")
            {
                var first = Engine.Dir(files[0]);
                var dir = Path.GetDirectoryName(first);
                if (dir == null) return Create(null, files) != null ? 0 : 1;
                var name = files.Count > 1 ? Path.GetFileName(dir) : Directory.Exists(first) ? Path.GetFileName(first) : Path.GetFileNameWithoutExtension(first);
                var o = new CreateOptions { Format = verb.TrimStart('-'), Level = App.Settings.Level };
                return Pack(null, Path.Combine(dir, (string.IsNullOrEmpty(name) ? Loc.T("create.name") : name) + "." + o.Format), files, o) != null ? 0 : 1;
            }
            // volumes of one archive chosen together are one archive
            var archives = files.Where(File.Exists).Select(f => Formats.FirstVolume(f)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            int good = 0;
            for (int i = 0; i < archives.Count; i++)
            {
                var count = archives.Count > 1 ? "  ·  " + Loc.T("work.of", i + 1, archives.Count) : "";
                var s = Open(null, archives[i]);
                if (s == null) continue;
                var dir = Path.GetDirectoryName(archives[i])!;
                if (verb == "--test" ? Test(null, s, archives.Count > 1, count) : Extract(null, s, "", null, null, verb == "--folder" ? Jobs.Place(s.Root, dir, Formats.BaseName(archives[i]), App.Settings.Smart).to : dir, "ask", false, count)) good++;
            }
            if (verb == "--test" && archives.Count > 1) Msg.Ask(null, Loc.T("test.many", good, archives.Count), "OK");
            return good == archives.Count ? 0 : 1;
        }
    }
}
