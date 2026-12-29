using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace ArtCore.Archive
{
    static class Native
    {
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern bool EnableWindow(IntPtr h, bool on);
        [DllImport("user32.dll")] public static extern bool IsWindowEnabled(IntPtr h);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("shell32.dll")] static extern void SHChangeNotify(int id, int flags, IntPtr a, IntPtr b);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);

        /// <summary>Explorer reads the file types and its menu again.</summary>
        public static void TypesChanged() => SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);

        public static void Frame(IntPtr h, bool dark)
        {
            int d = dark ? 1 : 0, round = 2;
            DwmSetWindowAttribute(h, 20, ref d, 4);
            DwmSetWindowAttribute(h, 33, ref round, 4);
        }

        // ------------------------------------------------------------------ the engine ends with the program, however that ends

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateJobObject(IntPtr a, string? name);
        [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(IntPtr job, int cls, ref LIMITS info, int size);
        [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

        [StructLayout(LayoutKind.Sequential)]
        struct LIMITS
        {
            public long PerProcess, PerJob; public uint Flags; public UIntPtr Min, Max; public uint Active; public UIntPtr Affinity; public uint Priority, Scheduling;
            public ulong Io1, Io2, Io3, Io4, Io5, Io6;
            public UIntPtr ProcessMemory, JobMemory, PeakProcess, PeakJob;
        }

        static IntPtr _job;

        public static void Tie(Process p)
        {
            if (_job == IntPtr.Zero)
            {
                _job = CreateJobObject(IntPtr.Zero, null);
                var l = new LIMITS { Flags = 0x2000 /* kill on close */ };
                SetInformationJobObject(_job, 9, ref l, Marshal.SizeOf(l));
            }
            try { AssignProcessToJobObject(_job, p.Handle); } catch (InvalidOperationException) { }
        }

        // ------------------------------------------------------------------ the folder picker of Windows (WPF on .NET Framework has none)

        [ComImport, Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")] class FileOpenDialogCls { }

        [ComImport, Guid("42f85136-db7e-439c-85f1-e4075d135fc8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileDialog
        {
            [PreserveSig] int Show(IntPtr parent);
            void SetFileTypes(uint n, IntPtr types);
            void SetFileTypeIndex(uint i);
            void GetFileTypeIndex(out uint i);
            void Advise(IntPtr events, out uint cookie);
            void Unadvise(uint cookie);
            void SetOptions(uint o);
            void GetOptions(out uint o);
            void SetDefaultFolder(IShellItem i);
            void SetFolder(IShellItem i);
            void GetFolder(out IShellItem i);
            void GetCurrentSelection(out IShellItem i);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string n);
            void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string n);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string t);
            void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string t);
            void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string t);
            void GetResult(out IShellItem i);
        }

        [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem
        {
            void BindToHandler(IntPtr bc, ref Guid bhid, ref Guid riid, out IntPtr ppv);
            void GetParent(out IShellItem i);
            void GetDisplayName(uint sigdn, [MarshalAs(UnmanagedType.LPWStr)] out string name);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        static extern void SHCreateItemFromParsingName(string path, IntPtr bc, ref Guid riid, out IShellItem item);

        public static string? PickFolder(IntPtr owner, string title, string start)
        {
            var d = (IFileDialog)new FileOpenDialogCls();
            try
            {
                d.GetOptions(out var o);
                d.SetOptions(o | 0x20 /* folders */ | 0x40 /* file system only */);
                d.SetTitle(title);
                if (start.Length > 0 && System.IO.Directory.Exists(start))
                {
                    var g = typeof(IShellItem).GUID;
                    SHCreateItemFromParsingName(start, IntPtr.Zero, ref g, out var si);
                    d.SetFolder(si);
                }
                if (d.Show(owner) != 0) return null;
                d.GetResult(out var r);
                r.GetDisplayName(0x80058000 /* file system path */, out var path);
                return path;
            }
            finally { Marshal.ReleaseComObject(d); }
        }
    }
}
