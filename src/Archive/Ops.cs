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
        public static readonly string[] Verbs = { "--here", "--folder", "--test", "--add", "--zip", "--7z" };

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
            bool wrong = false;
            while (true)
            {
                Listing l = new Listing();
                var r = Work.Run(owner, Loc.T("work.open"), name, 0, (p, c) => { var x = Engine.List(path, password, out l, codePage, c); return x; });
                if (r.Cancelled) return null;
                if (r.NeedPassword || r.WrongPassword)
                {
                    password = PasswordWindow.Ask(owner, name, wrong || r.WrongPassword && password != null);
                    if (password == null) return null;
                    wrong = true;
                    continue;
                }
                if (!r.Usable) { Msg.Error(owner, Loc.T("open.failed", name), r); return null; }
                return new Session { List = l, Root = Node.Build(l), Password = password, CodePage = codePage };
            }
        }

        /// <summary>Asks for the password when the files need one. false = the user gave up.</summary>
        public static bool Unlock(Window? owner, Session s)
        {
            if (s.Password != null || !s.List.AnyEncrypted) return true;
            bool wrong = false;
            while (true)
            {
                var p = PasswordWindow.Ask(owner, Path.GetFileName(s.Path), wrong);
                if (p == null) return false;
                bool good = false;
                var r = Work.Run(owner, Loc.T("work.password"), Path.GetFileName(s.Path), 0, (st, c) => { good = Engine.RightPassword(s.List, p, c); return new Outcome { Cancelled = c.Cancelled }; });
                if (r.Cancelled) return false;
                if (good) { s.Password = p; return true; }
                wrong = true;
            }
        }

        /// <summary>over: "ask", "replace", "skip", "rename". names and paths = null: everything.</summary>
        public static bool Extract(Window? owner, Session s, string sub, List<string>? names, HashSet<string>? paths, string folder, string over, bool openAfter, string count = "")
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
            if (openAfter) ShowFolder(folder);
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
            return w.Ok ? Pack(owner, w.Archive, files, w.Options) : null;
        }

        public static string? Pack(Window? owner, string archive, List<string> files, CreateOptions o)
        {
            if (Jobs.Exists(archive))
            {
                int a = Msg.Ask(owner, Loc.T("create.exists", Path.GetFileName(archive)), Loc.T("over.replaceDo"), Loc.T("create.other"), Loc.T("cancel"));
                if (a == 1) archive = Jobs.Free(archive);
                else if (a != 0) return null;
            }
            var made = archive;
            var r = Work.Run(owner, Loc.T("work.create"), Path.GetFileName(archive), 0, (p, c) => Jobs.Create(archive, files, o, out made, p, c));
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
                if (verb == "--test" ? Test(null, s, archives.Count > 1, count) : Extract(null, s, "", null, null, verb == "--folder" ? Path.Combine(dir, Formats.BaseName(archives[i])) : dir, "ask", false, count)) good++;
            }
            if (verb == "--test" && archives.Count > 1) Msg.Ask(null, Loc.T("test.many", good, archives.Count), "OK");
            return good == archives.Count ? 0 : 1;
        }
    }
}
