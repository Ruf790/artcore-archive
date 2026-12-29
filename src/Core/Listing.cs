using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace ArtCore.Archive.Core
{
    /// <summary>One file or folder of an archive, as the engine lists it.</summary>
    public sealed class Entry
    {
        /// <summary>The name exactly as in the archive: this one goes back to the engine.</summary>
        public string Raw = "";
        /// <summary>For the window: "a/b.txt", without "./" and "../".</summary>
        public string Path = "";
        public bool IsDir, Encrypted;
        /// <summary>-1 = the archive does not say.</summary>
        public long Size = -1, Packed = -1;
        public DateTime? Modified;
        public string Crc = "", Method = "", Link = "";
        /// <summary>7z packs files together in blocks; -1 = a file by itself.</summary>
        public int Block = -1;
        /// <summary>Packed size in percent of the size, for a block the one of the whole block; -1 = not known.</summary>
        public int Ratio = -1;
    }

    public sealed class Listing
    {
        /// <summary>The path of the archive (its first volume).</summary>
        public string File = "";
        public string Type = "", Method = "", Comment = "";
        public bool Solid;
        /// <summary>The names are encrypted too: nothing could be listed without the password.</summary>
        public bool HeadersEncrypted;
        /// <summary>A tar inside of this packed file: Entries are the ones of the tar.</summary>
        public bool PackedTar;
        public long PhysicalSize;
        public int Volumes = 1;
        /// <summary>What the engine complained about; the entries may still be complete.</summary>
        public List<string> Warnings = new List<string>();
        public List<Entry> Entries = new List<Entry>();

        public bool AnyEncrypted => HeadersEncrypted || Entries.Any(e => e.Encrypted);
        public int Files => Entries.Count(e => !e.IsDir);
        public long TotalSize => Entries.Where(e => !e.IsDir && e.Size > 0).Sum(e => e.Size);
        /// <summary>The engine can write into it. A split one cannot be changed.</summary>
        public bool CanChange => !PackedTar && !File.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && Volumes <= 1 && (Type == "7z" || Type == "zip" || Type == "tar");

        public string TypeTitle
        {
            get
            {
                if (PackedTar) return "TAR." + (Type == "gzip" ? "GZ" : Type == "bzip2" ? "BZ2" : Type == "zstd" ? "ZST" : Type.ToUpperInvariant());
                return Type.ToUpperInvariant();
            }
        }

        /// <summary>The entries whose test says at once whether the password is right.</summary>
        public Entry? PasswordProbe()
        {
            var l = Entries.Where(e => e.Encrypted && !e.IsDir && e.Size > 0).ToList();
            // in a block everything before a file is unpacked with it: the first file of each block
            return l.GroupBy(e => e.Block).SelectMany(g => g.Key < 0 ? g : g.Take(1)).OrderBy(e => e.Size).FirstOrDefault();
        }
    }

    /// <summary>Reads the output of "7z l -slt" line by line.</summary>
    public sealed class ListingParser
    {
        readonly Listing _l;
        Entry? _e;
        bool _items, _comment;
        long _physical, _total;
        static readonly bool Windows = System.IO.Path.DirectorySeparatorChar == '\\';

        public ListingParser(Listing l) { _l = l; }

        public void Line(string s)
        {
            if (!_items)
            {
                if (_comment) { if (s == "}") _comment = false; else if (s != "{") _l.Comment += (_l.Comment.Length > 0 ? "\n" : "") + s; return; }
                if (s == "----------") { _items = true; return; }
                Header(s);
                return;
            }
            if (s.Length == 0) { End(); return; }
            int i = s.IndexOf(" = ", StringComparison.Ordinal);
            string k, v;
            if (i > 0) { k = s.Substring(0, i); v = s.Substring(i + 3); }
            else if (s.EndsWith(" =", StringComparison.Ordinal)) { k = s.Substring(0, s.Length - 2); v = ""; }
            else return;
            if (k == "Path" && _e == null) { _e = new Entry { Raw = v, Path = Clean(v) }; return; }
            if (_e == null) return;
            switch (k)
            {
                case "Folder": _e.IsDir |= v == "+"; break;
                case "Size": if (long.TryParse(v, out var n)) _e.Size = n; break;
                case "Packed Size": if (long.TryParse(v, out var p)) _e.Packed = p; break;
                case "Modified": _e.Modified = Time(v); break;
                case "Attributes": _e.IsDir |= v.StartsWith("D", StringComparison.Ordinal); break;
                case "Encrypted": _e.Encrypted = v == "+"; break;
                case "CRC": _e.Crc = v; break;
                case "Method": _e.Method = v; break;
                case "Symbolic Link": case "Hard Link": if (v.Length > 0) _e.Link = v; break;
                case "Block": if (int.TryParse(v, out var b)) _e.Block = b; break;
            }
        }

        void Header(string s)
        {
            int i = s.IndexOf(" = ", StringComparison.Ordinal);
            if (i <= 0) { if (s == "Comment = " || s == "Comment =") _comment = true; return; }
            string k = s.Substring(0, i), v = s.Substring(i + 3);
            switch (k)
            {
                // a split archive comes first as "Split", then as itself
                case "Type": _l.Type = v == "Rar" ? "rar" : v == "Rar5" ? "rar5" : v.ToLowerInvariant(); break;
                case "Physical Size": long.TryParse(v, out _physical); break;
                case "Total Physical Size": long.TryParse(v, out _total); break;
                case "Method": _l.Method = v; break;
                case "Solid": _l.Solid = v == "+"; break;
                case "Volumes": if (int.TryParse(v, out var n)) _l.Volumes = Math.Max(_l.Volumes, n); break;
                case "Comment": if (v.Length == 0) _comment = true; else _l.Comment = v; break;
                case "WARNING": case "Warning": case "ERROR": if (v.Length > 0) _l.Warnings.Add(v); break;
            }
        }

        static DateTime? Time(string v) =>
            v.Length >= 19 && DateTime.TryParseExact(v.Substring(0, 19), "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : (DateTime?)null;

        public static string Clean(string raw)
        {
            var p = Windows ? raw.Replace('\\', '/') : raw;
            if (p.IndexOf("./", StringComparison.Ordinal) < 0 && p.IndexOf("//", StringComparison.Ordinal) < 0 && p != "." && p != ".." && !p.StartsWith("/", StringComparison.Ordinal) && !p.EndsWith("/", StringComparison.Ordinal) && !p.EndsWith("/.", StringComparison.Ordinal) && !p.EndsWith("/..", StringComparison.Ordinal)) return p;
            return string.Join("/", p.Split('/').Where(x => x.Length > 0 && x != "." && x != ".."));
        }

        void End()
        {
            if (_e != null && _e.Path.Length > 0) _l.Entries.Add(_e);
            _e = null;
        }

        public void Finish()
        {
            End();
            _l.PhysicalSize = Math.Max(_physical, _total);
            var blocks = new Dictionary<int, long[]>();
            foreach (var e in _l.Entries)
                if (e.Block >= 0)
                {
                    if (!blocks.TryGetValue(e.Block, out var b)) blocks[e.Block] = b = new long[2];
                    b[0] += Math.Max(0, e.Size); b[1] += Math.Max(0, e.Packed);
                }
            foreach (var e in _l.Entries)
            {
                if (e.IsDir || e.Size <= 0) continue;
                if (e.Block >= 0) { var b = blocks[e.Block]; if (b[1] > 0) e.Ratio = Percent(b[1], b[0]); }
                else if (e.Packed >= 0) e.Ratio = Percent(e.Packed, e.Size);
            }
        }

        public static int Percent(long part, long whole) => whole <= 0 ? -1 : (int)Math.Min(100, Math.Max(part > 0 ? 1 : 0, Math.Round(100.0 * part / whole)));
    }

    /// <summary>A folder of the archive with what is in it. Folders that the archive only implies are here too.</summary>
    public sealed class Node
    {
        public string Name = "", Path = "";
        public Node? Parent;
        public Entry? Entry;
        public readonly List<Node> Folders = new List<Node>();
        public readonly List<Entry> Files = new List<Entry>();
        public long Size, Packed;
        public int Count;
        /// <summary>A name below this one is not just the folder's name plus its own ("./x"): the folder cannot be named to the engine.</summary>
        public bool Odd;
        readonly Dictionary<string, Node> _by = new Dictionary<string, Node>(StringComparer.Ordinal);

        public Node? Child(string name) => _by.TryGetValue(name, out var n) ? n : null;

        public Node? Find(string path)
        {
            Node? n = this;
            foreach (var p in path.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries)) { n = n.Child(p); if (n == null) return null; }
            return n;
        }

        Node Make(string name)
        {
            if (_by.TryGetValue(name, out var n)) return n;
            n = new Node { Name = name, Path = Path.Length == 0 ? name : Path + "/" + name, Parent = this };
            _by[name] = n;
            Folders.Add(n);
            return n;
        }

        public static Node Build(Listing l)
        {
            var root = new Node();
            Node last = root;
            string lastPath = "";
            foreach (var e in l.Entries)
            {
                bool odd = !string.Equals(e.Raw.Replace('\\', '/').TrimEnd('/'), e.Path, StringComparison.Ordinal);
                int cut = e.Path.LastIndexOf('/');
                var dir = cut < 0 ? "" : e.Path.Substring(0, cut);
                Node n;
                if (dir == lastPath) n = last;
                else
                {
                    n = root;
                    foreach (var p in dir.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries)) n = n.Make(p);
                    last = n; lastPath = dir;
                }
                if (e.IsDir) { n = n.Make(e.Path.Substring(cut + 1)); n.Entry = e; }
                else n.Files.Add(e);
                for (Node? x = n; x != null; x = x.Parent)
                {
                    if (!e.IsDir) { x.Count++; x.Size += Math.Max(0, e.Size); x.Packed += Math.Max(0, e.Packed); }
                    if (odd) x.Odd = true;
                }
            }
            return root;
        }

        public IEnumerable<Entry> All()
        {
            if (Entry != null) yield return Entry;
            foreach (var f in Files) yield return f;
            foreach (var d in Folders) foreach (var e in d.All()) yield return e;
        }

        /// <summary>What the engine has to be told to get this folder with everything in it.</summary>
        public IEnumerable<string> Names() => Odd || Path.Length == 0 ? All().Select(e => e.Raw) : new[] { Path };
    }
}
