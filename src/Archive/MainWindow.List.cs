using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ArtCore.Archive.Core;

namespace ArtCore.Archive
{
    /// <summary>One line of the list, with its texts ready.</summary>
    sealed class Row
    {
        public readonly Node? Folder;
        public readonly Entry? File;
        public string Name { get; }
        /// <summary>In search results: the folder where it is.</summary>
        public string Where { get; }
        public string Glyph { get; }
        public Brush GlyphBrush { get; }
        public string Lock => File?.Encrypted == true ? Fa.Lock : "";
        public string SizeText => Formats.Size(Size);
        public string PackedText => File != null && Packed == 0 && File.Block >= 0 && Size > 0 ? "" : Formats.Size(Packed);
        public Visibility RatioShown => Ratio >= 0 ? Visibility.Visible : Visibility.Collapsed;
        public double RatioWidth => 58.0 * Math.Max(0, Ratio) / 100;
        public string RatioText => Ratio + "%";
        public string DateText => Date?.ToString("dd.MM.yyyy HH:mm") ?? "";
        public string TypeText { get; }
        public long Size { get; }
        public long Packed { get; }
        public int Ratio { get; }
        public DateTime? Date { get; }
        public string Path => Folder?.Path ?? File!.Path;

        static readonly Dictionary<string, Brush> Brushes = new Dictionary<string, Brush>();

        static (string, Brush) Icon(string kind)
        {
            var i = Ui.KindIcon(kind);
            if (!Brushes.TryGetValue(kind, out var b)) Brushes[kind] = b = Ui.Brush(i.color);
            return (i.glyph, b);
        }

        static string Dir(string path) { int i = path.LastIndexOf('/'); return i < 0 ? "" : "    " + path.Substring(0, i); }

        public Row(Node n, bool where = false)
        {
            Folder = n;
            Name = n.Name;
            Where = where ? Dir(n.Path) : "";
            (Glyph, GlyphBrush) = Icon("folder");
            Size = -1; Packed = -1; Ratio = -1;
            Date = n.Entry?.Modified;
            TypeText = Loc.T("kind.folder");
        }

        public Row(Entry e, bool where = false)
        {
            File = e;
            Name = e.Path.Substring(e.Path.LastIndexOf('/') + 1);
            Where = where ? Dir(e.Path) : "";
            (Glyph, GlyphBrush) = Icon(Formats.Kind(Name));
            Size = e.Size; Packed = e.Packed; Ratio = e.Ratio; Date = e.Modified;
            TypeText = Formats.KindTitle(Name);
        }

        public IEnumerable<string> Names => Folder != null ? Folder.Names() : new[] { File!.Raw };
    }

    sealed partial class MainWindow
    {
        string _sort = "name";
        bool _down;
        internal bool _dragging;
        Point _press;
        ListViewItem? _pressed;
        bool _late;

        internal List<Row> Selected => _list.SelectedItems.Cast<Row>().ToList();
        internal List<Row> Rows => _list.Items.Cast<Row>().ToList();

        ListView MakeList()
        {
            var l = new ListView { SelectionMode = SelectionMode.Extended, ItemContainerStyle = Ui.Find("Rows"), Background = Brushes.Transparent };
            l.SetResourceReference(BackgroundProperty, "c.editor");
            VirtualizingStackPanel.SetIsVirtualizing(l, true);
            VirtualizingStackPanel.SetVirtualizationMode(l, VirtualizationMode.Recycling);
            var v = new GridView { AllowsColumnReorder = false };
            GridViewColumn col(string id, double w, bool right = false)
            {
                var h = new GridViewColumnHeader { Tag = id, HorizontalContentAlignment = right ? HorizontalAlignment.Right : HorizontalAlignment.Left, Focusable = false };
                h.Click += (s, e) => { if (_sort == id) _down = !_down; else { _sort = id; _down = id == "size" || id == "packed" || id == "date"; } Heads(); Fill(); };
                var c = new GridViewColumn { Header = h, Width = w, CellTemplate = (DataTemplate)Application.Current.FindResource("cell." + id) };
                v.Columns.Add(c);
                return c;
            }
            var name = col("name", 320);
            var size = col("size", 92, true);
            var packed = col("packed", 92, true);
            var ratio = col("ratio", 128);
            var date = col("date", 132);
            var type = col("type", 130);
            l.View = v;
            l.SizeChanged += (s, e) =>
            {
                if (!e.WidthChanged) return;
                // a narrow list: the less important columns go, the name stays readable
                var full = new[] { (size, 92.0), (date, 132.0), (ratio, 128.0), (packed, 92.0), (type, 130.0) };
                double room = l.ActualWidth - 21 - 200;
                foreach (var x in full) { bool fits = room >= x.Item2; x.Item1.Width = fits ? x.Item2 : 0; room = fits ? room - x.Item2 : -1; }
                name.Width = Math.Max(180, l.ActualWidth - 21 - full.Sum(x => x.Item1.Width));
            };
            l.SelectionChanged += (s, e) => { State(); Tips(); Look(); };
            l.MouseDoubleClick += (s, e) => { if (e.ChangedButton == MouseButton.Left && ItemAt(e.OriginalSource) != null) { e.Handled = true; OpenSelected(); } };
            l.PreviewMouseLeftButtonDown += (s, e) =>
            {
                _pressed = ItemAt(e.OriginalSource);
                _press = e.GetPosition(l);
                _late = false;
                if (_pressed == null) { if (!OverBar(e.OriginalSource)) { l.SelectedItems.Clear(); l.Focus(); } return; }
                // a press on one of several chosen ones may be the start of a drag: the choice changes only when the button goes up
                if (_pressed.IsSelected && l.SelectedItems.Count > 1 && Keyboard.Modifiers == ModifierKeys.None && e.ClickCount == 1) { _late = true; _pressed.Focus(); e.Handled = true; }
            };
            l.PreviewMouseLeftButtonUp += (s, e) => { if (_late && _pressed != null) { var i = _pressed.Content; l.SelectedItems.Clear(); l.SelectedItem = i; } _pressed = null; _late = false; };
            l.PreviewMouseMove += (s, e) =>
            {
                if (_pressed == null || e.LeftButton != MouseButtonState.Pressed || _dragging) return;
                var d = e.GetPosition(l) - _press;
                if (Math.Abs(d.X) < SystemParameters.MinimumHorizontalDragDistance + 2 && Math.Abs(d.Y) < SystemParameters.MinimumVerticalDragDistance + 2) return;
                _late = false; _pressed = null;
                if (Selected.Count > 0) DragOut();
            };
            l.ContextMenuOpening += (s, e) => { e.Handled = true; RowMenu(); };
            l.ContextMenu = new ContextMenu();
            return l;
        }

        static ListViewItem? ItemAt(object source)
        {
            var d = source as DependencyObject;
            while (d != null && !(d is ListViewItem)) d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            return d as ListViewItem;
        }

        static bool OverBar(object source)
        {
            var d = source as DependencyObject;
            while (d != null)
            {
                if (d is System.Windows.Controls.Primitives.ScrollBar || d is GridViewColumnHeader) return true;
                d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            }
            return false;
        }

        void Heads()
        {
            foreach (var c in ((GridView)_list.View).Columns)
            {
                var h = (GridViewColumnHeader)c.Header;
                var id = (string)h.Tag;
                var p = new StackPanel { Orientation = Orientation.Horizontal };
                p.Children.Add(new TextBlock { Text = Loc.T("col." + id) });
                if (id == _sort) { var i = Ui.Icon(_down ? Fa.CaretDown : Fa.CaretUp, "muted", 10); i.Margin = new Thickness(5, 0, 0, 0); p.Children.Add(i); }
                h.Content = p;
            }
        }

        // ------------------------------------------------------------------ what is shown

        /// <summary>Another archive (null = the first page), or the same one after a change.</summary>
        internal void Show(Session? s, string folder)
        {
            if (_s != null && (s == null || s.Path != _s.Path)) Settle();
            LookStop();
            _lookAt = "\0";
            _s = s;
            _message.Visibility = Visibility.Collapsed;
            _root.Tag = s != null;
            _find.Text = "";
            _searchTimer.Stop();
            _name.Text = s != null ? Path.GetFileName(s.Path) : "";
            _name.Margin = new Thickness(0, 0, s != null ? 10 : 0, 0);
            Title = s != null ? Path.GetFileName(s.Path) + " - " + AppInfo.Name : AppInfo.Name;
            Tools();
            _pathBar.Visibility = s != null ? Visibility.Visible : Visibility.Collapsed;
            if (s == null)
            {
                _at = new Node();
                _list.ItemsSource = new List<Row>();
                _tree.Items.Clear();
                _center.Content = Welcome();
                State();
                return;
            }
            if (_center.Content != _body) _center.Content = _body;
            Heads();
            Recent();
            _syncTree = true;
            _tree.Items.Clear();
            var root = TreeItem(s.Root, Path.GetFileName(s.Path));
            _tree.Items.Add(root);
            root.IsExpanded = true;
            _syncTree = false;
            Go(s.Root.Find(folder) ?? s.Root, true);
        }

        TreeViewItem TreeItem(Node n, string name)
        {
            var row = new DockPanel { ToolTip = name };
            var i = Ui.Icon(n.Parent == null ? Fa.BoxArchive : Fa.Folder, n.Parent == null ? "accent" : "muted", 13);
            i.Width = 20;
            i.Margin = new Thickness(0, 0, 6, 0);
            row.Children.Add(i.DockTo(Dock.Left));
            row.Children.Add(Ui.Label(name, "text", 13));
            var t = new TreeViewItem { Header = row, Tag = n };
            if (n.Folders.Count > 0)
            {
                t.Items.Add(new TreeViewItem());       // its folders are made when it is opened
                t.Expanded += (s, e) =>
                {
                    if (e.OriginalSource != t || t.Items.Count != 1 || ((TreeViewItem)t.Items[0]).Tag != null) return;
                    t.Items.Clear();
                    foreach (var f in n.Folders.OrderBy(f => f.Name, Natural.Order)) t.Items.Add(TreeItem(f, f.Name));
                };
            }
            return t;
        }

        internal void Go(Node n, bool tree)
        {
            _at = n;
            if (_find.Text.Length > 0) { _find.Text = ""; _searchTimer.Stop(); }
            Crumbs();
            Fill();
            if (!tree) return;
            _syncTree = true;
            var way = new List<Node>();
            for (Node? x = n; x != null; x = x.Parent) way.Insert(0, x);
            ItemsControl at = _tree;
            TreeViewItem? item = null;
            foreach (var w in way)
            {
                if (item != null) item.IsExpanded = true;
                item = at.Items.Cast<TreeViewItem>().FirstOrDefault(t => t.Tag == w);
                if (item == null) break;
                at = item;
            }
            if (item != null) { item.IsSelected = true; item.BringIntoView(); }
            _syncTree = false;
        }

        void Up()
        {
            if (_at.Parent == null) return;
            var from = _at;
            Go(_at.Parent, true);
            var r = Rows.FirstOrDefault(x => x.Folder == from);
            if (r != null) { _list.SelectedItem = r; _list.ScrollIntoView(r); }
        }

        void Crumbs()
        {
            _path.Children.Clear();
            var up = Ui.IconButton(Fa.ArrowUp, Loc.T("up") + "   Backspace", Up, 13, 30, 28);
            up.IsEnabled = _at.Parent != null;
            _path.Children.Add(up);
            void sep() { var c = Ui.Icon(Fa.ChevronRight, "muted", 9); c.Margin = new Thickness(5, 1, 5, 0); _path.Children.Add(c); }
            var dir = Path.GetDirectoryName(_s!.Path) ?? "";
            var parts = dir.Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries);
            var shown = parts.Length > 4 ? new[] { parts[0], "…" }.Concat(parts.Skip(parts.Length - 2)).ToArray() : parts;
            var place = Ui.Label(string.Join("  ›  ", shown), "muted", 13);
            place.ToolTip = dir;
            place.Margin = new Thickness(6, 0, 0, 0);
            _path.Children.Add(place);
            var way = new List<Node>();
            for (Node? x = _at; x != null; x = x.Parent) way.Insert(0, x);
            foreach (var n in way)
            {
                sep();
                var t = Ui.Label(n.Parent == null ? Path.GetFileName(_s.Path) : n.Name, "text", 13);
                if (n == _at) t.FontWeight = FontWeights.SemiBold;
                var b = new Button { Content = t, Style = Ui.Find("Flat"), Height = 26, Padding = new Thickness(5, 0, 5, 0), Focusable = false };
                b.Click += (s, e) => Go(n, true);
                _path.Children.Add(b);
            }
        }

        internal void Fill()
        {
            if (_s == null) return;
            var q = _find.Text.Trim();
            IEnumerable<Row> folders, files;
            if (q.Length == 0) { folders = _at.Folders.Select(f => new Row(f)); files = _at.Files.Select(f => new Row(f)); }
            else
            {
                bool hit(string name) => name.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0;
                IEnumerable<Node> below(Node n) => n.Folders.SelectMany(f => new[] { f }.Concat(below(f)));
                folders = below(_s.Root).Where(f => hit(f.Name)).Select(f => new Row(f, true));
                files = _s.List.Entries.Where(e => !e.IsDir && hit(e.Path.Substring(e.Path.LastIndexOf('/') + 1))).Select(e => new Row(e, true));
            }
            var keep = new HashSet<string>(Selected.Select(r => r.Path));
            var rows = Sorted(folders, true).Concat(Sorted(files, false)).ToList();
            _list.ItemsSource = rows;
            if (keep.Count > 0) foreach (var r in rows) if (keep.Contains(r.Path)) _list.SelectedItems.Add(r);
            if (rows.Count > 0 && keep.Count == 0) _list.ScrollIntoView(rows[0]);
            State();
            Tips();
            Look();
        }

        IEnumerable<Row> Sorted(IEnumerable<Row> r, bool folders)
        {
            Comparison<Row> by;
            switch (folders && _sort != "date" ? "name" : _sort)
            {
                case "size": by = (a, b) => a.Size.CompareTo(b.Size); break;
                case "packed": by = (a, b) => a.Packed.CompareTo(b.Packed); break;
                case "ratio": by = (a, b) => a.Ratio.CompareTo(b.Ratio); break;
                case "date": by = (a, b) => Nullable.Compare(a.Date, b.Date); break;
                case "type": by = (a, b) => string.Compare(a.TypeText, b.TypeText, StringComparison.CurrentCultureIgnoreCase); break;
                default: by = (a, b) => 0; break;
            }
            int sign = _down ? -1 : 1;
            bool name = _sort == "name";
            var l = r.ToList();
            l.Sort((a, b) => { int c = sign * by(a, b); return c != 0 ? c : (name ? sign : 1) * Natural.Order.Compare(a.Name, b.Name); });
            return l;
        }

        void State()
        {
            _state.Text = _total.Text = _format.Text = _lock.Text = _lockIcon.Text = "";
            if (_s == null) return;
            var sel = Selected;
            if (sel.Count > 0)
            {
                int n = sel.Sum(r => r.Folder?.Count ?? 1);
                _state.Text = Loc.T("state.selected") + " " + Loc.Plural("count.files", n) + ", " + Formats.Size(sel.Sum(r => r.Folder?.Size ?? Math.Max(0, r.Size)));
            }
            else if (_find.Text.Trim().Length > 0) _state.Text = Loc.T("state.found", _list.Items.Count);
            _state.Margin = new Thickness(16, 0, _state.Text.Length > 0 ? 26 : 0, 0);
            var l = _s.List;
            _total.Text = Loc.T("state.total") + " " + Loc.Plural("count.files", l.Files) + ", " + Formats.Size(l.TotalSize) + " → " + Formats.Size(l.PhysicalSize);
            _lock.Text = Loc.T(l.HeadersEncrypted ? "state.hidden" : l.AnyEncrypted ? "state.password" : "state.open");
            _lockIcon.Text = l.AnyEncrypted ? Fa.Lock : Fa.LockOpen;
            _format.Text = l.TypeTitle + (l.Volumes > 1 ? "  ·  " + Loc.Plural("count.volumes", l.Volumes) : "");
        }

        // ------------------------------------------------------------------ actions

        string[]? Ask(string title, string filter, bool many)
        {
            var d = new Microsoft.Win32.OpenFileDialog { Title = title, Filter = filter, Multiselect = many, CheckFileExists = true };
            return d.ShowDialog(this) == true ? d.FileNames : null;
        }

        void PickArchive()
        {
            var f = Ask(Loc.T("open"), Loc.T("filter.archives") + "|" + string.Join(";", Formats.Extensions.Select(e => "*." + e)) + ";*.r00;*.jar;*.apk|" + Loc.T("filter.all") + "|*.*", false);
            if (f != null) OpenFile(f[0]);
        }

        List<string>? PickFiles() => Ask(Loc.T("add.files"), Loc.T("filter.all") + "|*.*", true)?.ToList();

        void PickNew()
        {
            var f = PickFiles();
            if (f != null) NewArchive(f);
        }

        internal void NewArchive(List<string> files)
        {
            var made = Ops.Create(this, files);
            if (made != null) OpenFile(made);
        }

        internal bool OpenFile(string path)
        {
            if (Directory.Exists(path)) { NewArchive(new List<string> { path }); return false; }
            var s = Ops.Open(this, path);
            if (s == null) return false;
            S.Change(x => Settings.Push(x.Recent, s.Path, 12));
            Show(s, "");
            return true;
        }

        internal void Reload()
        {
            if (_s == null) return;
            var s = Ops.Open(this, _s.Path, _s.Password, _s.CodePage);
            Show(s, s != null ? _at.Path : "");
        }

        internal void Dropped(List<string> files)
        {
            bool archive = files.Count == 1 && File.Exists(files[0]) && Formats.CanTry(files[0]);
            if (_s == null) { if (archive) OpenFile(files[0]); else NewArchive(files); return; }
            if (archive)
            {
                if (!_s.List.CanChange) { OpenFile(files[0]); return; }
                int a = Msg.Ask(this, Loc.T("drop.ask", Path.GetFileName(files[0]), Path.GetFileName(_s.Path)), Loc.T("drop.open"), Loc.T("drop.add"), Loc.T("cancel"));
                if (a == 0) OpenFile(files[0]); else if (a == 1) AddFiles(files);
                return;
            }
            AddFiles(files);
        }

        internal void AddFiles(List<string> files) { if (_s != null && Ops.Add(this, _s, _at.Path, files)) Reload(); }

        /// <summary>The chosen rows as names for the engine, null = nothing is chosen, so everything.</summary>
        (List<string>? names, HashSet<string>? paths) Chosen()
        {
            var r = Selected;
            return r.Count == 0 ? (null, null) : (r.SelectMany(x => x.Names).ToList(), new HashSet<string>(r.Select(x => x.Path)));
        }

        /// <summary>From search results the whole path is kept: they come from many folders.</summary>
        string Sub => _find.Text.Trim().Length > 0 ? "" : _at.Path;

        /// <summary>The big button: into a folder with the name of the archive, beside it.</summary>
        internal void ExtractHere()
        {
            if (_s == null) return;
            var c = Chosen();
            var dir = Path.GetDirectoryName(_s.Path)!;
            var to = Path.Combine(dir, Formats.BaseName(_s.Path));
            var p = c.names == null ? Jobs.Place(_s.Root, dir, Formats.BaseName(_s.Path), S.Smart) : (to: to, show: to);
            if (Ops.Extract(this, _s, c.names == null ? "" : Sub, c.names, c.paths, p.to, "ask", S.OpenAfter, "", p.show)) Good(Loc.T("extract.done", p.show), (Loc.T("extract.show"), () => Ops.ShowFolder(p.show)));
        }

        internal void ExtractTo()
        {
            if (_s == null) return;
            var c = Chosen();
            var w = new ExtractWindow(this, _s.Path, Selected.Count, _s.Root);
            w.ShowDialog();
            if (!w.Ok) return;
            var (to, show) = w.Place;
            if (!w.Selected) c = (null, null);
            if (Ops.Extract(this, _s, c.names == null ? "" : Sub, c.names, c.paths, to, w.Over, w.OpenAfter, "", show)) Good(Loc.T("extract.done", show), (Loc.T("extract.show"), () => Ops.ShowFolder(show)));
        }

        internal void OpenSelected()
        {
            var r = Selected;
            if (_s == null || r.Count != 1) return;
            if (r[0].Folder != null) { Go(r[0].Folder!, true); if (_list.Items.Count > 0) _list.Focus(); return; }
            var e = r[0].File!;
            bool inner = Formats.IsArchiveName(r[0].Name);
            if (!inner && Formats.CanRun(r[0].Name) && Msg.Ask(this, Loc.T("view.run", r[0].Name), Loc.T("cancel"), Loc.T("view.runDo")) != 1) return;
            var f = Ops.ForView(this, _s, e);
            if (f == null) return;
            LastView = f;
            if (!inner && !Formats.CanRun(f))
            {
                if (CanEdit(e, f)) Watch(e, f);
                // a changed copy could not go back into this archive: the program that opens it says "read only"
                else File.SetAttributes(f, FileAttributes.ReadOnly);
            }
            if (App.SelfTestMode) return;
            if (inner) System.Diagnostics.Process.Start(System.Diagnostics.Process.GetCurrentProcess().MainModule!.FileName, "\"" + f + "\"");
            else Ops.Shell(this, f);
        }

        internal string LastView = "";

        internal void DeleteSelected()
        {
            var r = Selected;
            if (_s == null || r.Count == 0) return;
            if (Ops.Delete(this, _s, r.SelectMany(x => x.Names).ToList(), r.Sum(x => x.Folder?.Count ?? 1))) Reload();
        }

        void CopyNames()
        {
            try { if (Selected.Count > 0) Clipboard.SetDataObject(string.Join("\r\n", Selected.Select(r => r.Path)), true); }
            catch (System.Runtime.InteropServices.COMException) { }
        }

        void Info() { if (_s != null) new InfoWindow(this, _s.List, _s.Password != null).ShowDialog(); }

        void RowMenu()
        {
            if (_s == null) return;
            var r = Selected;
            var m = new ContextMenu();
            if (r.Count == 1) m.Items.Add(Item(Loc.T(r[0].Folder != null ? "row.open" : "view"), r[0].Folder != null ? Fa.FolderOpen : Fa.Eye, OpenSelected, "Enter"));
            m.Items.Add(Item(Loc.T("extract"), Fa.BoxOpen, ExtractHere, "Ctrl+E"));
            m.Items.Add(Item(Loc.T("extractTo"), Fa.FolderTree, ExtractTo, "Ctrl+Shift+E"));
            if (r.Count > 0)
            {
                m.Items.Add(new Separator());
                m.Items.Add(Item(Loc.T("row.copy"), Fa.Copy, CopyNames, "Ctrl+C"));
                if (r.Any(x => x.File != null)) m.Items.Add(Item(Loc.T("hash"), Fa.Fingerprint, Hash));
                if (r.Count == 1) m.Items.Add(Item(Loc.T("rename") + "…", Fa.Pen, RenameSelected, "F2", _s.List.CanChange && _find.Text.Trim().Length == 0));
                m.Items.Add(Item(Loc.T("deleteFrom"), Fa.Trash, DeleteSelected, "Del", _s.List.CanChange));
            }
            else if (_s.List.CanChange) m.Items.Add(Item(Loc.T("newFolder") + "…", Fa.FolderPlus, NewFolder, "Ctrl+Shift+N"));
            m.PlacementTarget = _list;
            m.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
            m.IsOpen = true;
        }

        // ------------------------------------------------------------------ dragging files out

        /// <summary>The names are given at once, the files are unpacked when the mouse button goes up: nothing is unpacked for a drag that comes to nothing.</summary>
        void DragOut()
        {
            if (_s == null) return;
            var s = _s;
            var sub = Sub;
            var rows = Selected;
            if (sub.Length == 0 && _find.Text.Trim().Length > 0) rows = rows.GroupBy(r => r.Name, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
            if (!Ops.Unlock(this, s)) return;
            var dir = Temp.New();
            bool search = _find.Text.Trim().Length > 0, done = false, good = false;
            var data = new DataObject();
            var list = new System.Collections.Specialized.StringCollection();
            foreach (var r in rows) list.Add(Path.Combine(dir, r.Name));
            data.SetFileDropList(list);
            var effect = DragDropEffects.None;
            GiveFeedbackEventHandler feed = (o, e) => effect = e.Effects;
            QueryContinueDragEventHandler ask = (o, e) =>
            {
                if (e.EscapePressed) { e.Action = DragAction.Cancel; e.Handled = true; return; }
                if ((e.KeyStates & DragDropKeyStates.LeftMouseButton) != 0) return;
                e.Handled = true;
                if (!done)
                {
                    done = true;
                    if (effect != DragDropEffects.None && effect != DragDropEffects.Scroll) good = ForDrop(s, sub, rows, dir, search);
                }
                e.Action = good ? DragAction.Drop : DragAction.Cancel;
            };
            _list.GiveFeedback += feed;
            _list.QueryContinueDrag += ask;
            _dragging = true;
            try { DragDrop.DoDragDrop(_list, data, DragDropEffects.Copy | DragDropEffects.Move); }
            catch (System.Runtime.InteropServices.COMException ex) { Msg.Ask(this, ex.Message, "OK"); }
            finally { _dragging = false; _list.GiveFeedback -= feed; _list.QueryContinueDrag -= ask; }
        }

        /// <summary>Puts each row as a file or a folder straight into dir.</summary>
        internal bool ForDrop(Session s, string sub, List<Row> rows, string dir, bool search)
        {
            Outcome r = new Outcome();
            var groups = search ? rows.GroupBy(x => { int i = x.Path.LastIndexOf('/'); return i < 0 ? "" : x.Path.Substring(0, i); }).ToList() : rows.GroupBy(x => sub).ToList();
            foreach (var g in groups)
            {
                r = Work.Run(this, Loc.T("work.extract"), Path.GetFileName(s.Path), 0, (p, c) => Jobs.Extract(s.List, g.Key, g.SelectMany(x => x.Names).ToList(), dir, Overwrite.Replace, s.Password, s.CodePage, S.KeepWebMark, p, c));
                if (r.Cancelled) return false;
                if (r.Code != 0) { Msg.Error(this, Loc.T(r.Usable ? "extract.warn" : "extract.failed", Path.GetFileName(s.Path)), r); if (!r.Usable) return false; }
            }
            return true;
        }
    }

    /// <summary>"file2" before "file10", as in Explorer.</summary>
    sealed class Natural : IComparer<string>
    {
        [System.Runtime.InteropServices.DllImport("shlwapi.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int StrCmpLogicalW(string a, string b);
        public static readonly IComparer<string> Order = new Natural();
        int IComparer<string>.Compare(string? a, string? b) => StrCmpLogicalW(a ?? "", b ?? "");
    }
}
