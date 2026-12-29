using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace ArtCore.Archive.Core
{
    /// <summary>The engine's commands with what has to be around them: nothing half-made stays, folders of the archive that are open in the window are left out of the paths.</summary>
    public static class Jobs
    {
        const string Mark = "~aa-";

        static string Staging(string beside)
        {
            var d = Path.Combine(beside, Mark + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(d);
            return d;
        }

        public static void Remove(string dir)
        {
            try
            {
                if (!Directory.Exists(dir)) return;
                foreach (var d in Walk(dir)) if (!IsLink(d)) File.SetAttributes(d, FileAttributes.Normal);
                Directory.Delete(dir, true);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
        }

        static bool IsLink(string p) => (File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0;

        /// <summary>Everything below a folder; it does not go through links.</summary>
        static IEnumerable<string> Walk(string dir)
        {
            foreach (var x in Directory.GetFileSystemEntries(dir))
            {
                yield return x;
                if (Directory.Exists(x) && !IsLink(x)) foreach (var y in Walk(x)) yield return y;
            }
        }

        /// <summary>Volumes "name.7z.001", "name.7z.002" … that belong to this archive.</summary>
        public static List<string> VolumesOf(string archive)
        {
            var dir = Path.GetDirectoryName(archive)!;
            var name = Path.GetFileName(archive);
            return !Directory.Exists(dir) ? new List<string>() : Directory.GetFiles(dir).Where(f => { var n = Path.GetFileName(f); return n.Length > name.Length && n.StartsWith(name, StringComparison.OrdinalIgnoreCase) && Regex.IsMatch(n.Substring(name.Length), @"^\.\d{3,}$"); }).ToList();
        }

        /// <summary>Is there already an archive with this name, in one piece or in volumes?</summary>
        public static bool Exists(string archive) => File.Exists(archive) || VolumesOf(archive).Count > 0;

        /// <summary>Makes the archive beside its place and moves it there when it is whole. An old one with this name is replaced only then. Returns also the file to open.</summary>
        public static Outcome Create(string archive, IReadOnlyCollection<string> files, CreateOptions o, out string made, Action<Step>? progress = null, JobControl? ctl = null)
        {
            made = archive;
            var dir = Path.GetDirectoryName(archive)!;
            Directory.CreateDirectory(dir);
            var tmp = Staging(dir);
            try
            {
                var r = Engine.Create(Path.Combine(tmp, Path.GetFileName(archive)), files, o, progress, ctl);
                var parts = Directory.GetFiles(tmp);
                if (!r.Usable || parts.Length == 0) return r;
                foreach (var old in VolumesOf(archive).Concat(File.Exists(archive) ? new[] { archive } : new string[0])) File.Delete(old);
                foreach (var p in parts.OrderBy(x => x, StringComparer.Ordinal))
                {
                    var to = Path.Combine(dir, Path.GetFileName(p));
                    File.Move(p, to);
                    if (made == archive && to != archive) made = to;
                }
                return r;
            }
            finally { Remove(tmp); }
        }

        /// <summary>Unpacks. sub: the open folder of the archive, its path is left out of the result. names = null: all of it.</summary>
        public static Outcome Extract(Listing l, string sub, IReadOnlyCollection<string>? names, string folder, Overwrite over, string? password, int codePage = 0, bool webMark = false, Action<Step>? progress = null, JobControl? ctl = null)
        {
            var last = "";
            Action<Step> p = s => { if (s.File.Length > 0) last = s.File; progress?.Invoke(s); };
            if (sub.Length == 0)
            {
                var r = Engine.Extract(l, folder, names, over, password, codePage, webMark, p, ctl);
                if (r.Cancelled && last.Length > 0) Cut(l, folder, last);
                return r;
            }
            Directory.CreateDirectory(folder);
            var tmp = Staging(folder);
            try
            {
                var r = Engine.Extract(l, tmp, names, Overwrite.Replace, password, codePage, webMark, p, ctl);
                if (r.Cancelled) return r;
                var from = tmp;
                foreach (var part in sub.Split('/')) from = Path.Combine(from, part);
                if (Directory.Exists(from) && !Walk(tmp).Any(x => Directory.Exists(x) && from.StartsWith(x, StringComparison.Ordinal) && IsLink(x))) Move(from, folder, over, r);
                return r;
            }
            finally { Remove(tmp); }
        }

        /// <summary>
        /// Where the whole archive goes when it should get its own folder. An archive with one folder in it brings that folder along:
        /// around it no second one is made, unless another folder of this name is already there.
        /// </summary>
        /// <returns>to: the folder for the engine, show: the one where the files are then.</returns>
        public static (string to, string show) Place(Node root, string dir, string own, bool smart)
        {
            var inside = Path.Combine(dir, own);
            if (!smart || root.Files.Count > 0 || root.Folders.Count != 1) return (inside, inside);
            var name = root.Folders[0].Name;
            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.EndsWith(".", StringComparison.Ordinal) || name.EndsWith(" ", StringComparison.Ordinal)) return (inside, inside);
            var there = Path.Combine(dir, name);
            if (File.Exists(there) || Directory.Exists(there) && !string.Equals(name, own, StringComparison.OrdinalIgnoreCase)) return (inside, inside);
            return (dir, there);
        }

        /// <summary>Another format for an archive that exists: unpacked beside the new one, packed again, counted. The old one is not touched.</summary>
        public static Outcome Convert(Listing l, string? password, int codePage, string target, CreateOptions o, out string made, Action<Step>? progress = null, JobControl? ctl = null)
        {
            made = target;
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            var tmp = Staging(Path.GetDirectoryName(target)!);
            try
            {
                Action<Step> part(double from, double share) => s => progress?.Invoke(new Step { Percent = (int)(from + s.Percent * share), File = s.File });
                var r = Engine.Extract(l, tmp, null, Overwrite.Replace, password, codePage, false, part(0, 0.3), ctl);
                if (r.Cancelled) return r;
                // a damaged archive must not become a good-looking one
                if (r.Code != 0) { r.Code = Math.Max(r.Code, 2); return r; }
                var all = Directory.GetFileSystemEntries(tmp);
                int files = Walk(tmp).Count(x => !Directory.Exists(x));
                if (all.Length == 0 || files < l.Files) { r.Code = 2; r.Errors.Add(Loc.T("err.names")); return r; }
                r = Create(target, all, o, out made, part(30, 0.7), ctl);
                if (!r.Usable) return r;
                Engine.List(made, o.Password.Length > 0 ? o.Password : null, out var n);
                if (n.Files != files) { r.Code = 2; r.Errors.Add(Loc.T("err.count", n.Files, files)); }
                return r;
            }
            finally { Remove(tmp); }
        }

        /// <summary>Names (without the ending) for one archive for each of these: "a.txt" → "a", but "a.txt" when there is an "a.jpg" too.</summary>
        public static List<string> NamesFor(IEnumerable<string> files)
        {
            var l = files.Select(Engine.Dir).ToList();
            var shorter = l.Select(f => Directory.Exists(f) ? Path.GetFileName(f) : Path.GetFileNameWithoutExtension(f)).Select((n, i) => n.Length > 0 ? n : Path.GetFileName(l[i])).ToList();
            return shorter.Select((n, i) => shorter.Count(x => string.Equals(x, n, StringComparison.OrdinalIgnoreCase)) > 1 ? Path.GetFileName(l[i]) : n).ToList();
        }

        /// <summary>An empty folder in the archive.</summary>
        public static Outcome NewFolder(Listing l, string sub, string name, string? password, Action<Step>? progress = null, JobControl? ctl = null)
        {
            var tmp = Staging(Path.GetTempPath());
            try
            {
                var d = Path.Combine(tmp, name);
                Directory.CreateDirectory(d);
                return Add(l, sub, new[] { d }, 5, password, progress, ctl);
            }
            finally { Remove(tmp); }
        }

        /// <summary>The file that was being written when the job was stopped is not whole: away with it.</summary>
        static void Cut(Listing l, string folder, string name)
        {
            try
            {
                var clean = ListingParser.Clean(name);
                var e = l.Entries.FirstOrDefault(x => x.Path == clean);
                var f = Path.Combine(folder, clean.Replace('/', Path.DirectorySeparatorChar));
                if (e != null && !e.IsDir && e.Size > 0 && File.Exists(f) && new FileInfo(f).Length < e.Size) File.Delete(f);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException) { }
        }

        static void Move(string from, string to, Overwrite over, Outcome r)
        {
            foreach (var x in Directory.GetFileSystemEntries(from))
            {
                var t = Path.Combine(to, Path.GetFileName(x));
                try
                {
                    bool dir = Directory.Exists(x);
                    if (dir && Directory.Exists(t) && !IsLink(x)) { Move(x, t, over, r); continue; }
                    if (File.Exists(t) || Directory.Exists(t))
                    {
                        if (over == Overwrite.Skip) continue;
                        if (over == Overwrite.Rename || Directory.Exists(t) || dir) t = Free(t);
                        else { File.SetAttributes(t, FileAttributes.Normal); File.Delete(t); }
                    }
                    if (dir) Directory.Move(x, t); else File.Move(x, t);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { r.Code = Math.Max(r.Code, 2); r.Errors.Add(Path.GetFileName(x) + ": " + ex.Message); }
            }
        }

        /// <summary>"a.txt" → "a (2).txt", the first name that is free.</summary>
        public static string Free(string path)
        {
            if (!File.Exists(path) && !Directory.Exists(path)) return path;
            var d = Path.GetDirectoryName(path)!;
            string n = Path.GetFileNameWithoutExtension(path), e = Path.GetExtension(path);
            for (int i = 2; ; i++)
            {
                var t = Path.Combine(d, n + " (" + i + ")" + e);
                if (!File.Exists(t) && !Directory.Exists(t)) return t;
            }
        }

        /// <summary>Files that unpacking would meet at their places.</summary>
        public static int Conflicts(Listing l, string sub, ICollection<string>? paths, string folder)
        {
            if (!Directory.Exists(folder)) return 0;
            var start = sub.Length == 0 ? "" : sub + "/";
            int n = 0;
            foreach (var e in l.Entries)
            {
                if (e.IsDir || !e.Path.StartsWith(start, StringComparison.Ordinal)) continue;
                if (paths != null)
                {
                    // the file itself or one of the folders above it was chosen
                    var p = e.Path;
                    while (p.Length > 0 && !paths.Contains(p)) p = p.LastIndexOf('/') is int i && i > 0 ? p.Substring(0, i) : "";
                    if (p.Length == 0) continue;
                }
                try { if (File.Exists(Path.Combine(folder, e.Path.Substring(start.Length).Replace('/', Path.DirectorySeparatorChar)))) n++; }
                catch (ArgumentException) { }       // a name that Windows does not know
            }
            return n;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateHardLink(string to, string from, IntPtr zero);

        static void Bring(string from, string to)
        {
            if (Directory.Exists(from))
            {
                Directory.CreateDirectory(to);
                foreach (var x in Directory.GetFileSystemEntries(from)) if (!IsLink(x)) Bring(x, Path.Combine(to, Path.GetFileName(x)));
                return;
            }
            if (Path.DirectorySeparatorChar != '\\' || !CreateHardLink(to, from, IntPtr.Zero)) File.Copy(from, to);
        }

        /// <summary>Adds files into the archive, into its folder sub.</summary>
        public static Outcome Add(Listing l, string sub, IReadOnlyCollection<string> files, int level, string? password, Action<Step>? progress = null, JobControl? ctl = null)
        {
            if (sub.Length == 0) return Engine.Add(l, files, level, password, progress, ctl);
            // the engine takes the place in the archive from the place on the disk: the same folders are made for it (the files are linked, not copied, when they are on this disk)
            var tmp = Staging(Path.GetPathRoot(Path.GetFullPath(files.First())) == Path.GetPathRoot(Path.GetFullPath(l.File)) ? Path.GetDirectoryName(l.File)! : Path.GetTempPath());
            try
            {
                var parts = sub.Split('/');
                var into = parts.Aggregate(tmp, Path.Combine);
                Directory.CreateDirectory(into);
                foreach (var f in files)
                {
                    if (ctl?.Cancelled == true) return new Outcome { Cancelled = true };
                    Bring(f, Path.Combine(into, Path.GetFileName(Engine.Dir(f))));
                }
                return Engine.Add(l, new[] { Path.Combine(tmp, parts[0]) }, level, password, progress, ctl);
            }
            finally { Unlink(tmp); }
        }

        /// <summary>Like Remove, but the attributes stay: a hard link shares them with the file of the user.</summary>
        static void Unlink(string dir)
        {
            try { Directory.Delete(dir, true); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
        }
    }
}
