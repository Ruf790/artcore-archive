using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace ArtCore.Archive.Core
{
    /// <summary>Settings for a new archive under a name: "Backup: 7z, strong, with a password". Used with one click.</summary>
    public sealed class Profile
    {
        /// <summary>For the command line of Explorer's menu: letters and digits only.</summary>
        public string Id = Guid.NewGuid().ToString("N").Substring(0, 8);
        public string Name = "", Format = "7z", Volume = "";
        public int Level = 5;
        public bool HideNames = true, Each, Date;
        /// <summary>The password, locked by Windows for this user; "" = none.</summary>
        public string Secret = "";

        public static List<Profile> FromJson(string json)
        {
            var l = new List<Profile>();
            foreach (var o in Json.ParseObject(json).Arr("profiles").OfType<JObj>())
            {
                var p = new Profile
                {
                    Id = new string(o.Str("Id").Where(c => c < 128 && char.IsLetterOrDigit(c)).ToArray()), Name = o.Str("Name").Trim(), Format = o.Str("Format"), Volume = o.Str("Volume"), Secret = o.Str("Secret"),
                    Level = o.Int("Level", 5), HideNames = o.Bool("HideNames", true), Each = o.Bool("Each"), Date = o.Bool("Date"),
                };
                if (p.Id.Length == 0 || p.Name.Length == 0 || l.Any(x => x.Id == p.Id)) continue;
                if (p.Format != "zip" && p.Format != "exe") p.Format = "7z";
                if (!Formats.Levels.Contains(p.Level)) p.Level = 5;
                if (Formats.VolumeBytes(p.Volume) == null) p.Volume = "";
                l.Add(p);
            }
            return l;
        }

        public static string ToJson(IEnumerable<Profile> l)
        {
            var o = new JObj();
            o["profiles"] = l.Select(p => (object?)new JObj { ["Id"] = p.Id, ["Name"] = p.Name, ["Format"] = p.Format, ["Level"] = p.Level, ["Volume"] = p.Volume, ["HideNames"] = p.HideNames, ["Each"] = p.Each, ["Date"] = p.Date, ["Secret"] = p.Secret }).ToList();
            return Json.Write(o);
        }

        static string FilePath => AppPaths.DataFile("profiles.json");

        public static List<Profile> Load()
        {
            try { return File.Exists(FilePath) ? FromJson(File.ReadAllText(FilePath, Encoding.UTF8)) : new List<Profile>(); }
            catch (Exception ex) when (ex is FormatException || ex is IOException || ex is UnauthorizedAccessException) { return new List<Profile>(); }
        }

        public static void Save(IEnumerable<Profile> l) => AppPaths.WriteAtomic(FilePath, new UTF8Encoding(false).GetBytes(ToJson(l)));

        /// <summary>"Backup" → "Backup 2026-12-29".</summary>
        public static string Dated(string name, DateTime day) => name + " " + day.ToString("yyyy-MM-dd");
    }
}
