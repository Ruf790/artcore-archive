using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ArtCore.Archive.Core;

namespace ArtCore.Archive
{
    /// <summary>The look at a file on the right, files that are changed in other programs, new names and folders, sums.</summary>
    sealed partial class MainWindow
    {
        // ------------------------------------------------------------------ the look at a file

        /// <summary>More than this is unpacked only when asked to.</summary>
        const long ByItself = 200L << 20;
        const int TextStart = 256 << 10;

        Border _look = null!;
        DispatcherTimer? _lookTimer;
        JobControl? _lookJob;
        string _lookAt = "\0";
        /// <summary>What is shown, for the self-test: "image", "text", "locked", "big", "none", "".</summary>
        internal string LookKind = "";

        void ShowLook(bool on)
        {
            S.Change(s => s.Preview = on);
            Arrange();
            Look(true);
        }

        /// <summary>The width of the part on the right, 0 when it is switched off.</summary>
        void Arrange()
        {
            var c = _body.ColumnDefinitions;
            if (c[4].ActualWidth > 0) S.PreviewWidth = (int)c[4].ActualWidth;
            c[3].Width = new GridLength(S.Preview ? 1 : 0);
            c[4].MinWidth = S.Preview ? 200 : 0;
            c[4].Width = new GridLength(S.Preview ? S.PreviewWidth : 0);
        }

        /// <summary>The choice has changed: a moment later the file is shown, when the choice stays.</summary>
        void Look(bool force = false)
        {
            if (_look == null || _s == null || !S.Preview) { LookStop(); return; }
            var r = Selected;
            var key = r.Count == 1 ? r[0].Path + (r[0].Folder != null ? "/" : "") : "\0" + r.Count;
            if (!force && key == _lookAt) return;
            _lookAt = key;
            LookStop();
            if (r.Count != 1) { LookKind = ""; _look.Child = Centered(Fa.Eye, Loc.T(r.Count == 0 ? "look.none" : "look.many")); return; }
            LookKind = "none";
            if (_lookTimer == null)
            {
                _lookTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
                _lookTimer.Tick += (s, e) => { _lookTimer.Stop(); if (_s != null && Selected.Count == 1) LookAt(Selected[0], false); };
            }
            _look.Child = Card(r[0], null);
            _lookTimer.Start();
        }

        void LookStop() { _lookTimer?.Stop(); _lookJob?.Cancel(); _lookJob = null; }

        static FrameworkElement Centered(string icon, string text, Button? b = null)
        {
            var p = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(16) };
            var i = Ui.Icon(icon, "border", 34);
            i.HorizontalAlignment = HorizontalAlignment.Center;
            p.Children.Add(i);
            p.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, FontSize = 12.5, Margin = new Thickness(0, 10, 0, 0) }.Fg("muted"));
            if (b != null) { b.HorizontalAlignment = HorizontalAlignment.Center; b.Margin = new Thickness(0, 12, 0, 0); p.Children.Add(b); }
            return p;
        }

        /// <summary>The name and what the archive says about the file, the content above it.</summary>
        FrameworkElement Card(Row r, FrameworkElement? content)
        {
            var d = new DockPanel();
            var info = new StackPanel { Margin = new Thickness(14, 10, 14, 12) };
            info.Children.Add(new TextBlock { Text = r.Name, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, MaxHeight = 54, Margin = new Thickness(0, 0, 0, 4) }.Fg("text"));
            void line(string name, string value)
            {
                if (value.Length == 0) return;
                var g = new DockPanel { Margin = new Thickness(0, 2, 0, 0) };
                var n = Ui.Label(name, "muted", 12);
                n.Width = 78;
                g.Children.Add(n.DockTo(Dock.Left));
                g.Children.Add(new TextBlock { Text = value, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = value }.Fg("text"));
                info.Children.Add(g);
            }
            line(Loc.T("col.type"), r.TypeText);
            line(Loc.T("col.size"), r.Folder != null ? Formats.Size(r.Folder.Size) : r.SizeText);
            if (r.Folder != null) line(Loc.T("look.inside"), Loc.Plural("count.files", r.Folder.Count));
            line(Loc.T("col.date"), r.DateText);
            if (r.File != null) line("CRC32", r.File.Crc);
            d.Children.Add(new Border { Child = info }.Line(new Thickness(0, 1, 0, 0)).DockTo(Dock.Bottom));
            d.Children.Add(content ?? Centered(r.Glyph, ""));
            return d;
        }

        /// <summary>What has to be unpacked to get at this file: in a 7z block everything before it too.</summary>
        long Cost(Entry e) => _s!.List.PackedTar ? _s.List.TotalSize : e.Block >= 0 ? _s.List.Entries.Where(x => x.Block == e.Block && x.Size > 0).Sum(x => x.Size) : Math.Max(0, e.Size);

        async void LookAt(Row r, bool asked)
        {
            var e = r.File;
            var s = _s;
            if (e == null || s == null) return;
            var kind = Formats.Kind(r.Name);
            bool image = kind == "image", text = kind == "text" || kind == "code" || r.Name.EndsWith(".sql", StringComparison.OrdinalIgnoreCase) || r.Name.EndsWith(".csv", StringComparison.OrdinalIgnoreCase) || r.Name.EndsWith(".diz", StringComparison.OrdinalIgnoreCase);
            if (!image && !text || image && e.Size > 100L << 20) return;
            if (e.Encrypted && s.Password == null)
            {
                LookKind = "locked";
                _look.Child = Card(r, Centered(Fa.Lock, Loc.T("err.needPassword"), Ui.TextButton(Loc.T("look.password"), () => { if (Ops.Unlock(this, s)) Look(true); })));
                return;
            }
            if (!asked && Cost(e) > ByItself)
            {
                LookKind = "big";
                _look.Child = Card(r, Centered(r.Glyph, Loc.T("look.big"), Ui.TextButton(Loc.T("look.show"), () => LookAt(r, true))));
                return;
            }
            var job = _lookJob = new JobControl();
            _look.Child = Card(r, Centered(r.Glyph, Loc.T("work.reading")));
            var data = new Head(image ? int.MaxValue : TextStart, job);
            var o = await Task.Run(() => { try { return Engine.Read(s.List, e.Raw, data, s.Password, s.CodePage, null, job); } catch (Exception ex) when (ex is IOException || ex is System.ComponentModel.Win32Exception || ex is InvalidOperationException) { return new Outcome { Code = 2 }; } });
            if (_lookJob != job || _s != s) return;      // another file was chosen meanwhile
            _lookJob = null;
            if (!o.Usable && !data.Full) { _look.Child = Card(r, Centered(Fa.CircleExclamation, o.Reason)); return; }
            try { _look.Child = Card(r, image ? Picture(data.ToArray()) : Letters(data.ToArray(), r.Name, data.Full)); LookKind = image ? "image" : "text"; }
            catch (Exception ex) when (ex is NotSupportedException || ex is FormatException || ex is IOException || ex is ArgumentException || ex is OverflowException || ex is System.Runtime.InteropServices.COMException || ex is InvalidOperationException) { _look.Child = Card(r, Centered(r.Glyph, Loc.T("look.cannot"))); }
        }

        /// <summary>Keeps the beginning; when it has enough, the engine is stopped.</summary>
        sealed class Head : MemoryStream
        {
            readonly int _max;
            readonly JobControl _job;
            public bool Full;
            public Head(int max, JobControl job) { _max = max; _job = job; }
            public override void Write(byte[] b, int offset, int count)
            {
                if (Full) return;
                int n = (int)Math.Min(count, _max - Length);
                base.Write(b, offset, n);
                if (Length >= _max) { Full = true; _job.Cancel(); }
            }
        }

        FrameworkElement Picture(byte[] b)
        {
            int w, h;
            using (var m = new MemoryStream(b)) { var size = BitmapFrame.Create(m, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None); w = size.PixelWidth; h = size.PixelHeight; }
            var i = new BitmapImage();
            i.BeginInit();
            i.CacheOption = BitmapCacheOption.OnLoad;
            i.StreamSource = new MemoryStream(b);
            if (w > 1400 && w >= h) i.DecodePixelWidth = 1400; else if (h > 1400) i.DecodePixelHeight = 1400;
            i.EndInit();
            i.Freeze();
            var d = new DockPanel { Margin = new Thickness(12) };
            var t = Ui.Label(w + " × " + h, "muted", 12);
            t.HorizontalAlignment = HorizontalAlignment.Center;
            t.Margin = new Thickness(0, 8, 0, 0);
            d.Children.Add(t.DockTo(Dock.Bottom));
            var p = new Image { Source = i, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly };
            RenderOptions.SetBitmapScalingMode(p, BitmapScalingMode.HighQuality);
            d.Children.Add(p);
            return d;
        }

        FrameworkElement Letters(byte[] b, string name, bool cut)
        {
            var t = TextGuess.Read(b, name);
            if (t == null) return Centered(Fa.File, Loc.T("look.cannot"));
            bool art = name.EndsWith(".nfo", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".diz", StringComparison.OrdinalIgnoreCase);
            var x = new TextBox
            {
                Text = t + (cut ? "\n…" : ""), IsReadOnly = true, AcceptsReturn = true, TextWrapping = art ? TextWrapping.NoWrap : TextWrapping.Wrap, FontFamily = new FontFamily("Consolas"), FontSize = art ? 10 : 12, Height = double.NaN,
                BorderThickness = new Thickness(0), VerticalContentAlignment = VerticalAlignment.Top, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = art ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled, Padding = new Thickness(10, 8, 4, 8), Margin = new Thickness(6),
            };
            // the blocks of a picture touch each other
            if (art) { TextBlock.SetLineHeight(x, 10); TextBlock.SetLineStackingStrategy(x, LineStackingStrategy.BlockLineHeight); }
            return x;
        }

        // ------------------------------------------------------------------ files that were opened from the archive and changed

        sealed class Edit { public string Archive = "", Path = "", File = ""; public DateTime Stamp; public long Length; public bool Asked; }
        readonly List<Edit> _edits = new List<Edit>();
        DispatcherTimer? _editTimer;
        internal int Edits => _edits.Count;

        /// <summary>Can this file go back to its place in the archive?</summary>
        bool CanEdit(Entry e, string file) => _s!.List.CanChange && ListingParser.Clean(e.Raw) == e.Raw.Replace('\\', '/') && Path.GetFileName(file) == e.Path.Substring(e.Path.LastIndexOf('/') + 1);

        void Watch(Entry e, string file)
        {
            var i = new FileInfo(file);
            _edits.RemoveAll(x => x.Archive == _s!.Path && x.Path == e.Path);
            _edits.Add(new Edit { Archive = _s!.Path, Path = e.Path, File = file, Stamp = i.LastWriteTimeUtc, Length = i.Length });
            if (_editTimer == null) { _editTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; _editTimer.Tick += (s, a) => LookForEdits(); }
            _editTimer.Start();
        }

        static bool Changed(Edit x)
        {
            var i = new FileInfo(x.File);
            return i.Exists && (i.LastWriteTimeUtc != x.Stamp || i.Length != x.Length);
        }

        static void Seen(Edit x) { var i = new FileInfo(x.File); x.Stamp = i.LastWriteTimeUtc; x.Length = i.Length; x.Asked = false; }

        void LookForEdits()
        {
            if (_s == null || !Native.IsWindowEnabled(Hwnd)) return;
            var x = _edits.FirstOrDefault(e => !e.Asked && e.Archive == _s.Path && Changed(e));
            if (x == null) return;
            x.Asked = true;
            var name = Path.GetFileName(x.File);
            Say(Loc.T("edit.changed", name), (Loc.T("edit.update"), () => Update(x)), (Loc.T("edit.skip"), () => Seen(x)));
        }

        /// <summary>The changed file goes back to its place.</summary>
        bool Update(Edit x)
        {
            if (_s == null || _s.Path != x.Archive) return false;
            int cut = x.Path.LastIndexOf('/');
            Seen(x);
            if (!Ops.Update(this, _s, cut < 0 ? "" : x.Path.Substring(0, cut), x.File)) { x.Stamp = DateTime.MinValue; return false; }
            Reload();
            Good(Loc.T("edit.done", Path.GetFileName(x.File)));
            return true;
        }

        internal bool UpdateFirst() => _edits.Count > 0 && Update(_edits[0]);

        /// <summary>Before the archive is closed: what was changed and did not go back yet.</summary>
        void Settle()
        {
            if (_s == null) return;
            foreach (var x in _edits.Where(e => e.Archive == _s.Path).ToList())
            {
                if (Changed(x) && Msg.Ask(this, Loc.T("edit.last", Path.GetFileName(x.File), Path.GetFileName(x.Archive)), Loc.T("edit.update"), Loc.T("edit.lose")) == 0)
                {
                    int cut = x.Path.LastIndexOf('/');
                    Ops.Update(this, _s, cut < 0 ? "" : x.Path.Substring(0, cut), x.File);
                }
                _edits.Remove(x);
            }
        }

        // ------------------------------------------------------------------ names and folders

        string? BadName(string n, string? old)
        {
            if (n.Length == 0 || n == "." || n == ".." || n.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || n.EndsWith(".", StringComparison.Ordinal)) return Loc.T("name.bad");
            if (n != old && !string.Equals(n, old, StringComparison.OrdinalIgnoreCase) && (_at.Folders.Any(f => string.Equals(f.Name, n, StringComparison.OrdinalIgnoreCase)) || _at.Files.Any(f => string.Equals(f.Path.Substring(f.Path.LastIndexOf('/') + 1), n, StringComparison.OrdinalIgnoreCase)))) return Loc.T("name.taken");
            return null;
        }

        void ChooseByPath(string path) { var r = Rows.FirstOrDefault(x => x.Path == path); if (r != null) { _list.SelectedItem = r; _list.ScrollIntoView(r); } }

        internal void RenameSelected()
        {
            var r = Selected;
            if (_s == null || r.Count != 1 || !_s.List.CanChange || _find.Text.Trim().Length > 0) return;
            if (r[0].Folder?.Odd == true || r[0].File != null && ListingParser.Clean(r[0].File!.Raw) != r[0].File!.Raw.Replace('\\', '/')) { Msg.Ask(this, Loc.T("name.odd"), "OK"); return; }
            var old = r[0].Name;
            var n = InputWindow.Ask(this, Loc.T("rename"), Loc.T("rename.text", old), old, x => BadName(x, old));
            if (n == null || n == old) return;
            var dir = _at.Path.Length > 0 ? _at.Path + "/" : "";
            if (Ops.Change(this, _s, Loc.T("work.rename"), (p, c) => Engine.Rename(_s.List, dir + old, dir + n, _s.Password, p, c))) { Reload(); ChooseByPath(dir + n); }
        }

        internal void NewFolder()
        {
            if (_s == null || !_s.List.CanChange) return;
            var n = InputWindow.Ask(this, Loc.T("newFolder"), Loc.T("newFolder.text"), Loc.T("newFolder"), x => BadName(x, null));
            if (n == null) return;
            var sub = _at.Path;
            if (Ops.Change(this, _s, Loc.T("work.add"), (p, c) => Jobs.NewFolder(_s.List, sub, n, _s.Password, p, c))) { Reload(); ChooseByPath(sub.Length > 0 ? sub + "/" + n : n); }
        }

        // ------------------------------------------------------------------ sums, another format

        /// <summary>Of the chosen files; when nothing is chosen, of the archive itself.</summary>
        internal void Hash()
        {
            if (_s == null) return;
            var files = Selected.Where(r => r.File != null).Select(r => r.File!).Take(200).ToList();
            if (files.Count == 0) Ops.Hash(this, new List<string> { _s.Path });
            else Ops.Hash(this, _s, files);
        }

        void ConvertThis()
        {
            if (_s != null) { var made = Ops.Convert(this, new List<string> { _s.Path }, _s); if (made.Count == 1) OpenFile(made[0]); return; }
            var f = Ask(Loc.T("convert.pick"), Loc.T("filter.archives") + "|" + string.Join(";", Formats.Extensions.Select(e => "*." + e)), true);
            if (f != null) Ops.Convert(this, f.ToList());
        }
    }
}
