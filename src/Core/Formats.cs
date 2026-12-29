using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace ArtCore.Archive.Core
{
    /// <summary>Names: what is an archive, which volume is the first one, how the folder for the files is called.</summary>
    public static class Formats
    {
        /// <summary>The types that the program offers itself for in Windows.</summary>
        public static readonly string[] Extensions =
        {
            "rar", "7z", "zip", "tar", "gz", "tgz", "bz2", "tbz2", "tbz", "xz", "txz", "zst", "tzst", "lzma", "z", "cab", "iso", "img", "wim", "arj", "lzh", "lha", "rpm", "deb", "cpio", "001",
        };

        /// <summary>Opened when asked to, but they belong to other programs: a double click in Explorer stays theirs.</summary>
        static readonly string[] Also = { "jar", "apk", "xpi", "epub", "docx", "xlsx", "pptx", "odt", "ods", "msi", "dmg", "vhd", "vhdx", "vmdk", "squashfs", "swm", "esd", "chm", "nupkg", "cbz", "cbr", "cb7", "udf", "ar", "a", "taz", "exe" };

        public static readonly int[] Levels = { 0, 1, 5, 7, 9 };

        static string Ext(string path) => Path.GetExtension(path).TrimStart('.').ToLowerInvariant();

        public static bool IsArchiveName(string path) => Array.IndexOf(Extensions, Ext(path)) >= 0 || Regex.IsMatch(path, @"\.(r\d\d|z\d\d|\d{3})$", RegexOptions.IgnoreCase);

        /// <summary>Also the kinds that only contain an archive: asked for by hand.</summary>
        public static bool CanTry(string path) => IsArchiveName(path) || Array.IndexOf(Also, Ext(path)) >= 0;

        const string TarPacked = @"\.(tar\.(gz|bz2|xz|zst|lzma|z)|tgz|tbz2?|txz|tzst|taz)$";

        /// <summary>backup.tar.gz: a tar inside of a packed file, shown as one archive.</summary>
        public static bool IsPackedTar(string path) => Regex.IsMatch(path, TarPacked, RegexOptions.IgnoreCase);

        /// <summary>The first volume when another one of the set was chosen; otherwise the same path.</summary>
        public static string FirstVolume(string path, Func<string, bool>? exists = null)
        {
            exists = exists ?? File.Exists;
            string? first = null;
            var m = Regex.Match(path, @"^(.*\.part)(\d+)(\.(?:rar|exe))$", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            if (m.Success)
            {
                first = m.Groups[1].Value + "1".PadLeft(m.Groups[2].Length, '0') + m.Groups[3].Value;
                if (!exists(first)) first = m.Groups[1].Value + "1".PadLeft(m.Groups[2].Length, '0') + ".exe";
            }
            else if ((m = Regex.Match(path, @"^(.*)\.([rz])\d\d$", RegexOptions.IgnoreCase | RegexOptions.Singleline)).Success) first = m.Groups[1].Value + (char.ToLowerInvariant(m.Groups[2].Value[0]) == 'r' ? ".rar" : ".zip");
            else if ((m = Regex.Match(path, @"^(.*)\.(\d{3,})$", RegexOptions.Singleline)).Success) first = m.Groups[1].Value + "." + "1".PadLeft(m.Groups[2].Length, '0');
            return first != null && exists(first) ? first : path;
        }

        /// <summary>"D:\x\Pack.part1.rar" → "Pack": the name of the folder for its files.</summary>
        public static string BaseName(string path)
        {
            var n = Path.GetFileName(path);
            var full = n;
            n = Regex.Replace(n, @"\.\d{3,}$", "");
            n = Regex.Replace(n, @"\.part\d+\.(rar|exe)$", "", RegexOptions.IgnoreCase);
            if (Regex.IsMatch(n, TarPacked, RegexOptions.IgnoreCase)) n = Regex.Replace(n, TarPacked, "", RegexOptions.IgnoreCase);
            else if (n == full || CanTry(n)) n = Path.GetFileNameWithoutExtension(n);
            n = n.TrimEnd('.', ' ');
            // a folder cannot have the name of the file beside it
            return n.Length == 0 ? "archive" : string.Equals(n, full, StringComparison.OrdinalIgnoreCase) ? n + "_" : n;
        }

        /// <summary>"4g", "700m", "100 MB", "1,5 ГБ" → bytes; null = not a size; "" = 0, not split.</summary>
        public static long? VolumeBytes(string text)
        {
            var t = text.Trim();
            if (t.Length == 0) return 0;
            var m = Regex.Match(t, @"^(\d{1,7}(?:[.,]\d{1,3})?)\s*(b|б|k|кб?|kb|m|мб?|mb|g|гб?|gb)?$", RegexOptions.IgnoreCase);
            if (!m.Success) return null;
            double v = double.Parse(m.Groups[1].Value.Replace(',', '.'), CultureInfo.InvariantCulture);
            var u = m.Groups[2].Value.ToLowerInvariant();
            double k = u.Length == 0 ? 1 << 20 : u[0] == 'b' || u[0] == 'б' ? 1 : u[0] == 'k' || u[0] == 'к' ? 1 << 10 : u[0] == 'm' || u[0] == 'м' ? 1 << 20 : 1 << 30;
            long r = (long)(v * k);
            return r >= 64 * 1024 ? r : (long?)null;      // smaller parts would make thousands of files
        }

        static readonly string[][] Kinds =
        {
            new[] { "audio", "mp3 flac wav ogg opus m4a aac wma ape alac aiff mid" },
            new[] { "video", "mp4 mkv avi mov wmv webm m4v ts flv mpg mpeg m2ts" },
            new[] { "image", "png jpg jpeg gif webp bmp ico tif tiff avif svg psd" },
            new[] { "code", "php js ts css scss html htm xml json yml yaml cs c cpp h hpp py java go rs rb lua sh ps1 bat cmd tpl vue" },
            new[] { "data", "sql db sqlite sqlite3 mdb csv" },
            new[] { "text", "txt md log ini cfg conf nfo srt ass rtf" },
            new[] { "doc", "pdf doc docx xls xlsx ppt pptx odt ods epub fb2" },
            new[] { "app", "exe msi dll sys com scr apk jar so" },
            new[] { "font", "ttf otf woff woff2 eot" },
        };

        static readonly Dictionary<string, string> KindOf = Kinds.SelectMany(k => k[1].Split(' ').Select(e => (e, k[0]))).GroupBy(x => x.e).ToDictionary(g => g.Key, g => g.First().Item2);

        /// <summary>audio, video, image, code, data, text, doc, app, font, archive, file.</summary>
        public static string Kind(string name)
        {
            var e = Ext(name);
            return KindOf.TryGetValue(e, out var k) ? k : IsArchiveName(name) ? "archive" : "file";
        }

        public static string KindTitle(string name)
        {
            var e = Ext(name).ToUpperInvariant();
            return e.Length > 0 && e.Length < 9 ? Loc.T("kind." + Kind(name), e) : Loc.T("kind.none");
        }

        static readonly HashSet<string> Runs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "exe", "com", "scr", "pif", "bat", "cmd", "ps1", "psm1", "vbs", "vbe", "js", "jse", "wsf", "wsh", "hta", "msi", "msp", "mst", "reg", "lnk", "url", "cpl", "jar", "gadget", "application", "appref-ms", "inf", "scf", "msc", "chm", "settingcontent-ms", "iso", "img", "vhd", "vhdx", "xll", "docm", "xlsm", "pptm", "library-ms", "search-ms", "appx", "msix", "msixbundle", "appinstaller", "py", "pyw", "rdp" };

        /// <summary>Opening such a file does something instead of showing it.</summary>
        public static bool CanRun(string name) => Runs.Contains(Ext(name.TrimEnd('.', ' ')));

        public static string Size(long b)
        {
            if (b < 0) return "";
            if (b < 1024) return b.ToString("N0", Loc.Culture) + " " + Loc.T("size.b");
            double v = b;
            int i = 0;
            while (v >= 1023.5 && i < 4) { v /= 1024; i++; }
            return v.ToString(v < 10 ? "0.##" : v < 100 ? "0.#" : "0", Loc.Culture) + " " + Loc.T("size." + "bkmgt"[i]);
        }

        /// <summary>The time that is left, in words: "2 минуты", "15 секунд".</summary>
        public static string Time(double seconds)
        {
            if (seconds < 60) return Loc.Plural("time.sec", Math.Max(1, (int)Math.Ceiling(seconds)));
            int m = (int)Math.Round(seconds / 60);
            return m < 60 ? Loc.Plural("time.min", m) : Loc.Plural("time.hour", m / 60) + (m % 60 > 0 ? " " + Loc.Plural("time.min", m % 60) : "");
        }
    }
}
