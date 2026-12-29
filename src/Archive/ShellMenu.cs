using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using ArtCore.Archive.Core;
using Microsoft.Win32;

namespace ArtCore.Archive
{
    /// <summary>The items in Explorer's menu and the file types, in the registry of this user. Written by the program itself, so a portable copy and a change of the language work too.</summary>
    static class ShellMenu
    {
        const string Classes = @"Software\Classes\", Key = "ArtCoreArchive", ProgId = "ArtCoreArchive.File", Capabilities = @"Software\ArtCore\ArtCoreArchive\Capabilities";

        static string Exe => Process.GetCurrentProcess().MainModule!.FileName;

        /// <summary>on = menu and types, types = only the types, menu = only the menu, off = nothing of it stays.</summary>
        public static int Command(List<string> args)
        {
            var a = args.FirstOrDefault() ?? "";
            if (args.Count > 1 && (args[1] == "ru" || args[1] == "en")) { Loc.SetLanguage(args[1]); if (App.Settings.Language != args[1]) App.Settings.Change(s => { if (!System.IO.File.Exists(Settings.FilePath)) s.Language = args[1]; }); }
            if (a == "off") { Menu(false); Types(false); }
            if (a == "on" || a == "menu") Menu(true);
            if (a == "on" || a == "types") Types(true);
            Native.TypesChanged();
            return 0;
        }

        static string ForArchive(string ext) => Classes + @"SystemFileAssociations\." + ext + @"\shell\" + Key;
        static readonly string[] Places = { Classes + @"*\shell\" + Key, Classes + @"Directory\shell\" + Key };

        public static bool MenuOn
        {
            get
            {
                using (var k = Registry.CurrentUser.OpenSubKey(ForArchive("zip") + @"\shell\1here\command")) return k?.GetValue("") is string s && s.StartsWith("\"" + Exe + "\"", StringComparison.OrdinalIgnoreCase);
            }
        }

        public static void Menu(bool on)
        {
            foreach (var p in Formats.Extensions.Select(ForArchive).Concat(Places)) Registry.CurrentUser.DeleteSubKeyTree(p, false);
            if (!on) return;
            var pack = new[] { ("6add", "verb.add", "--add"), ("7zip", "verb.zip", "--zip"), ("87z", "verb.7z", "--7z") };
            foreach (var e in Formats.Extensions)
                Cascade(ForArchive(e), null, new[] { ("1here", "verb.here", "--here"), ("2folder", "verb.folder", "--folder"), ("3open", "verb.open", ""), ("4test", "verb.test", "--test"), pack[0] });
            // an archive has its own menu above, with adding in it
            Cascade(Places[0], "NOT (" + string.Join(" OR ", Formats.Extensions.Select(e => "System.FileExtension:=." + e)) + ")", pack);
            Cascade(Places[1], null, pack);
        }

        static void Cascade(string path, string? applies, (string id, string text, string verb)[] items)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(path))
            {
                k.SetValue("MUIVerb", AppInfo.Name);
                k.SetValue("Icon", Exe + ",0");
                k.SetValue("SubCommands", "");
                k.SetValue("MultiSelectModel", "Player");       // more than 15 files at once
                if (applies != null) k.SetValue("AppliesTo", applies);
                foreach (var i in items)
                    using (var s = k.CreateSubKey(@"shell\" + i.id))
                    {
                        s.SetValue("MUIVerb", Loc.T(i.text));
                        s.SetValue("MultiSelectModel", "Player");
                        if (i.id == "6add" && items.Length > 3) s.SetValue("CommandFlags", 0x20 /* a line above */, RegistryValueKind.DWord);
                        using (var c = s.CreateSubKey("command")) c.SetValue("", "\"" + Exe + "\" " + (i.verb.Length > 0 ? i.verb + " " : "") + "\"%1\"");
                    }
            }
        }

        static string Look(string ext) => Classes + @"SystemFileAssociations\." + ext;

        public static bool TypesOn
        {
            get { using (var k = Registry.CurrentUser.OpenSubKey(Classes + ProgId + @"\shell\open\command")) return k?.GetValue("") is string s && s.StartsWith("\"" + Exe + "\"", StringComparison.OrdinalIgnoreCase); }
        }

        /// <summary>Offers the program for archives: "Open with" and the page "Default apps" of Windows. The choice itself belongs to the user.</summary>
        public static void Types(bool on)
        {
            var cu = Registry.CurrentUser;
            if (!on)
            {
                cu.DeleteSubKeyTree(Classes + ProgId, false);
                cu.DeleteSubKeyTree(Classes + @"Applications\" + AppInfo.ExeName, false);
                cu.DeleteSubKeyTree(@"Software\ArtCore\ArtCoreArchive", false);
                using (var k = cu.OpenSubKey(@"Software\RegisteredApplications", true)) k?.DeleteValue(AppInfo.Name, false);
                foreach (var e in Formats.Extensions)
                {
                    using (var k = cu.OpenSubKey(Classes + "." + e + @"\OpenWithProgids", true)) k?.DeleteValue(ProgId, false);
                    bool mine;
                    using (var k = cu.OpenSubKey(Look(e) + @"\DefaultIcon")) mine = k?.GetValue("") is string s && s.IndexOf("ArtCore", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!mine) continue;
                    cu.DeleteSubKeyTree(Look(e) + @"\DefaultIcon", false);
                    using (var k = cu.OpenSubKey(Look(e), true)) k?.DeleteValue("FriendlyTypeName", false);
                }
                return;
            }
            void set(string path, string name, string value) { using (var k = cu.CreateSubKey(path)) k.SetValue(name, value); }
            var command = "\"" + Exe + "\" \"%1\"";
            // One type for all archives, so that the choice of the user stays. It has no icon and no name of its own:
            // Windows then takes the ones of the extension, each format has its own there. Other programs have icons in their types, theirs stay.
            cu.DeleteSubKeyTree(Classes + ProgId + @"\DefaultIcon", false);
            using (var k = cu.CreateSubKey(Classes + ProgId)) k.DeleteValue("", false);
            set(Classes + ProgId + @"\shell\open\command", "", command);
            set(Classes + @"Applications\" + AppInfo.ExeName, "FriendlyAppName", AppInfo.Name);
            set(Classes + @"Applications\" + AppInfo.ExeName + @"\shell\open\command", "", command);
            set(Capabilities, "ApplicationName", AppInfo.Name);
            set(Capabilities, "ApplicationDescription", Loc.T("type.app"));
            set(Capabilities, "ApplicationIcon", Exe + ",0");
            set(@"Software\RegisteredApplications", AppInfo.Name, Capabilities);
            foreach (var e in Formats.Extensions)
            {
                set(Classes + "." + e + @"\OpenWithProgids", ProgId, "");
                set(Capabilities + @"\FileAssociations", "." + e, ProgId);
                set(Look(e) + @"\DefaultIcon", "", System.IO.Path.Combine(AppPaths.AppDir, "icons", e + ".ico"));
                set(Look(e), "FriendlyTypeName", Loc.T("kind.archive", e.ToUpperInvariant()));
            }
        }

        public static void ChooseDefaults()
        {
            if (!TypesOn) { Types(true); Native.TypesChanged(); }
            Ops.Shell(null, "ms-settings:defaultapps?registeredAppUser=" + Uri.EscapeDataString(AppInfo.Name));
        }
    }
}
