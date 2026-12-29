using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace ArtCore.Archive
{
    /// <summary>For the self-test: asks Windows for the menu that Explorer shows for these files, and chooses from it.</summary>
    static class ExplorerProbe
    {
        [ComImport, Guid("000214E6-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellFolder
        {
            void ParseDisplayName(IntPtr h, IntPtr bc, [MarshalAs(UnmanagedType.LPWStr)] string n, IntPtr eaten, out IntPtr pidl, IntPtr attr);
            void EnumObjects(IntPtr h, int f, out IntPtr e);
            void BindToObject(IntPtr pidl, IntPtr bc, ref Guid iid, out IntPtr o);
            void BindToStorage(IntPtr pidl, IntPtr bc, ref Guid iid, out IntPtr o);
            [PreserveSig] int CompareIDs(IntPtr l, IntPtr a, IntPtr b);
            void CreateViewObject(IntPtr h, ref Guid iid, out IntPtr o);
            void GetAttributesOf(uint n, [MarshalAs(UnmanagedType.LPArray)] IntPtr[] p, ref uint a);
            void GetUIObjectOf(IntPtr h, uint n, [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] IntPtr[] p, ref Guid iid, IntPtr r, [MarshalAs(UnmanagedType.Interface)] out object o);
        }

        [ComImport, Guid("BCFCE0A0-EC17-11D0-8D10-00A0C90F2719"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IContextMenu3
        {
            [PreserveSig] int QueryContextMenu(IntPtr menu, uint index, uint first, uint last, uint flags);
            [PreserveSig] int InvokeCommand(ref INVOKE i);
            [PreserveSig] int GetCommandString(IntPtr id, uint type, IntPtr r, StringBuilder name, uint max);
            [PreserveSig] int HandleMenuMsg(uint msg, IntPtr w, IntPtr l);
            [PreserveSig] int HandleMenuMsg2(uint msg, IntPtr w, IntPtr l, out IntPtr r);
        }

        [StructLayout(LayoutKind.Sequential)]
        struct INVOKE { public int size, mask; public IntPtr hwnd, verb, parameters, directory; public int show, hot; public IntPtr icon; }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)] static extern void SHParseDisplayName(string n, IntPtr bc, out IntPtr pidl, uint i, out uint o);
        [DllImport("shell32.dll", PreserveSig = false)] static extern void SHBindToParent(IntPtr pidl, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IShellFolder f, out IntPtr last);
        [DllImport("user32.dll")] static extern IntPtr CreatePopupMenu();
        [DllImport("user32.dll")] static extern bool DestroyMenu(IntPtr m);
        [DllImport("user32.dll")] static extern int GetMenuItemCount(IntPtr m);
        [DllImport("user32.dll")] static extern int GetMenuItemID(IntPtr m, int i);
        [DllImport("user32.dll")] static extern IntPtr GetSubMenu(IntPtr m, int i);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetMenuString(IntPtr m, uint i, StringBuilder s, int max, uint flags);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEINFO { public IntPtr icon; public int index; public uint attr; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string name; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string type; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SHGetFileInfo(string path, uint attr, ref SHFILEINFO i, int size, uint flags);

        /// <summary>The icon file and the name of the type that Explorer shows for this file.</summary>
        public static string Look(string file)
        {
            var i = new SHFILEINFO();
            SHGetFileInfo(file, 0, ref i, Marshal.SizeOf(i), 0x1000 /* where the icon is */);
            var icon = i.name;
            i = new SHFILEINFO();
            SHGetFileInfo(file, 0, ref i, Marshal.SizeOf(i), 0x400 /* type */);
            return System.IO.Path.GetFileName(icon ?? "") + "|" + i.type;
        }

        /// <summary>A picture of the icon as Explorer draws it.</summary>
        public static System.Drawing.Bitmap? Picture(string file)
        {
            var i = new SHFILEINFO();
            SHGetFileInfo(file, 0, ref i, Marshal.SizeOf(i), 0x100);
            return i.icon == IntPtr.Zero ? null : System.Drawing.Icon.FromHandle(i.icon).ToBitmap();
        }

        static string Text(IntPtr m, int i) { var s = new StringBuilder(300); GetMenuString(m, (uint)i, s, 300, 0x400); return s.ToString().Replace("&", ""); }

        /// <summary>The items of the submenu "ArtCore Archive" ("" first when there are more submenus of that name). choose: this one is clicked.</summary>
        public static List<string> Menu(IntPtr window, string[] files, string? choose, out string top)
        {
            var pidls = new List<IntPtr>();
            IShellFolder folder = null!;
            foreach (var f in files)
            {
                SHParseDisplayName(f, IntPtr.Zero, out var p, 0, out _);
                var iid = typeof(IShellFolder).GUID;
                SHBindToParent(p, ref iid, out folder, out var last);
                pidls.Add(last);
            }
            var id = new Guid("000214E4-0000-0000-C000-000000000046");
            folder.GetUIObjectOf(window, (uint)pidls.Count, pidls.ToArray(), ref id, IntPtr.Zero, out var o);
            var c = (IContextMenu3)o;
            var m = CreatePopupMenu();
            c.QueryContextMenu(m, 0, 1, 0x7fff, 0);
            var r = new List<string>();
            var all = new List<string>();
            int found = 0;
            for (int i = 0; i < GetMenuItemCount(m); i++)
            {
                var t = Text(m, i);
                if (t.Length > 0) all.Add(t);
                if (t != Core.AppInfo.Name) continue;
                found++;
                var sub = GetSubMenu(m, i);
                c.HandleMenuMsg(0x117 /* WM_INITMENUPOPUP */, sub, new IntPtr(i));
                for (int j = 0; j < GetMenuItemCount(sub); j++)
                {
                    var x = Text(sub, j);
                    if (x.Length == 0) continue;
                    r.Add(x);
                    if (x != choose) continue;
                    var inv = new INVOKE { hwnd = window, verb = new IntPtr(GetMenuItemID(sub, j) - 1), show = 1 };
                    inv.size = Marshal.SizeOf(inv);
                    c.InvokeCommand(ref inv);
                }
            }
            if (found > 1) r.Insert(0, "");
            top = string.Join(" / ", all);
            DestroyMenu(m);
            return r;
        }
    }
}
