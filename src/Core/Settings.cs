using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

namespace ArtCore.Archive.Core
{
    /// <summary>settings.json. Every public field is saved under its own name; unknown and wrong values fall back to the defaults.</summary>
    public sealed class Settings
    {
        /// <summary>"system", "light", "dark".</summary>
        public string Theme = "system";
        /// <summary>"ru", "en"; "" = as in Windows.</summary>
        public string Language = "";
        /// <summary>The file explorer is opened after an archive was unpacked.</summary>
        public bool OpenAfter = true;
        /// <summary>The unpack window proposes a folder with the name of the archive.</summary>
        public bool OwnFolder = true;
        /// <summary>An archive that has one folder in it gets no second one around it.</summary>
        public bool Smart = true;
        /// <summary>Files from an archive that came from the internet keep that mark: Windows warns before it runs them.</summary>
        public bool KeepWebMark = true;
        public bool SidePanel = true;
        public int SideWidth = 230;
        /// <summary>The look at the chosen file on the right.</summary>
        public bool Preview = true;
        public int PreviewWidth = 300;
        /// <summary>"Remember the password" was on the last time.</summary>
        public bool Remember = true;

        public string Format = "7z";
        public int Level = 5;
        public string Volume = "";
        public bool HideNames = true;

        public bool AutoUpdate = true;
        public string LastUpdateCheck = "";
        public int X = int.MinValue, Y = int.MinValue, W = 1180, H = 720;
        public bool Maximized;
        public List<string> Recent = new List<string>();
        /// <summary>Folders where something was unpacked to.</summary>
        public List<string> Folders = new List<string>();

        static readonly FieldInfo[] Fields = typeof(Settings).GetFields(BindingFlags.Public | BindingFlags.Instance);

        public static string FilePath => AppPaths.DataFile("settings.json");

        public static Settings Load()
        {
            try { return File.Exists(FilePath) ? FromJson(File.ReadAllText(FilePath, Encoding.UTF8)) : new Settings(); }
            catch (Exception ex) when (ex is FormatException || ex is IOException || ex is UnauthorizedAccessException) { return new Settings(); }
        }

        public static Settings FromJson(string json)
        {
            var o = Json.ParseObject(json);
            var s = new Settings();
            foreach (var f in Fields)
            {
                if (!o.TryGetValue(f.Name, out var v)) continue;
                if (f.FieldType == typeof(string) && v is string str) f.SetValue(s, str);
                else if (f.FieldType == typeof(bool) && v is bool b) f.SetValue(s, b);
                else if (f.FieldType == typeof(int) && v is double) f.SetValue(s, o.Int(f.Name));
                else if (f.FieldType == typeof(List<string>)) f.SetValue(s, o.Strings(f.Name));
            }
            s.SideWidth = Math.Min(700, Math.Max(150, s.SideWidth));
            s.PreviewWidth = Math.Min(900, Math.Max(200, s.PreviewWidth));
            if (s.Format != "zip" && s.Format != "exe") s.Format = "7z";
            if (!Formats.Levels.Contains(s.Level)) s.Level = 5;
            if (Formats.VolumeBytes(s.Volume) == null) s.Volume = "";
            return s;
        }

        public string ToJson()
        {
            var o = new JObj();
            foreach (var f in Fields) o[f.Name] = f.GetValue(this);
            return Json.Write(o);
        }

        public void Save() => AppPaths.WriteAtomic(FilePath, new UTF8Encoding(false).GetBytes(ToJson()));

        /// <summary>Each archive has a window and a process of its own: only this change goes to the file, not the old values of the others.</summary>
        public void Change(Action<Settings> change)
        {
            change(this);
            var s = Load();
            change(s);
            try { s.Save(); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
            Recent = s.Recent;
            Folders = s.Folders;
        }

        public static void Push(List<string> list, string value, int max)
        {
            if (value.Length == 0) return;
            list.RemoveAll(x => string.Equals(x, value, StringComparison.OrdinalIgnoreCase));
            list.Insert(0, value);
            if (list.Count > max) list.RemoveRange(max, list.Count - max);
        }
    }

    public sealed class UpdateInfo
    {
        public string Version = "", Notes = "", Url = "", Page = "";
        public long Size;
    }

    /// <summary>The same scheme as the other ArtCore programs: GitHub Releases → Setup.exe → silent install.</summary>
    public static class Updates
    {
        public const string Api = "https://api.github.com/repos/" + AppInfo.Repo + "/releases/latest";
        public const string ReleasesPage = AppInfo.RepoUrl + "/releases/latest";

        public static int[] Parse(string v)
        {
            var r = new List<int>();
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(v ?? "", @"\d{1,9}"))
                if (r.Count < 4) r.Add(int.Parse(m.Value));
            return r.ToArray();
        }

        public static bool IsNewer(string candidate, string current)
        {
            int[] a = Parse(candidate), b = Parse(current);
            for (int i = 0; i < Math.Max(a.Length, b.Length); i++)
            {
                int x = i < a.Length ? a[i] : 0, y = i < b.Length ? b[i] : 0;
                if (x != y) return x > y;
            }
            return false;
        }

        /// <summary>The release from GitHub's answer when it is newer than this build and has an installer (null otherwise).</summary>
        public static UpdateInfo? FromReleaseJson(string json, string current)
        {
            var o = Json.ParseObject(json);
            if (o.Bool("draft") || o.Bool("prerelease") || !IsNewer(o.Str("tag_name"), current)) return null;
            foreach (var a in o.Arr("assets").OfType<JObj>())
            {
                var n = a.Str("name");
                if (!n.StartsWith("ArtCoreArchive-Setup", StringComparison.OrdinalIgnoreCase) || !n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
                return new UpdateInfo
                {
                    Version = o.Str("tag_name").TrimStart('v', 'V'), Notes = o.Str("body"), Page = o.Str("html_url", ReleasesPage),
                    Url = a.Str("browser_download_url"), Size = a.Long("size"),
                };
            }
            return null;
        }
    }
}
