using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;
using ArtCore.Archive.Core;

namespace ArtCore.Archive
{
    /// <summary>The window: the bar, the way to the open folder, the tree and recent archives on the left, files, the state below.</summary>
    sealed partial class MainWindow : Window
    {
        static Settings S => App.Settings;
        internal Session? _s;
        /// <summary>The open folder of the archive.</summary>
        internal Node _at = new Node();
        DockPanel _root = null!;
        readonly DispatcherTimer _searchTimer;

        IntPtr Hwnd => new WindowInteropHelper(this).Handle;

        public MainWindow()
        {
            Dialog.Look(this);
            Title = AppInfo.Name;
            SetResourceReference(BackgroundProperty, "c.window");
            WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 44, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0, 0, 0, 1), UseAeroCaptionButtons = false, CornerRadius = new CornerRadius(0) });
            MinWidth = 880; MinHeight = 420;
            Width = Math.Max(MinWidth, S.W); Height = Math.Max(MinHeight, S.H);
            var area = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
            if (S.X != int.MinValue && area.Contains(new Point(S.X + 80, S.Y + 20))) { Left = S.X; Top = S.Y; WindowStartupLocation = WindowStartupLocation.Manual; }
            else WindowStartupLocation = WindowStartupLocation.CenterScreen;
            if (S.Maximized && !App.SelfTestMode) WindowState = WindowState.Maximized;
            _searchTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(180), DispatcherPriority.Background, (s, e) => { _searchTimer!.Stop(); Fill(); }, Dispatcher);
            _searchTimer.Stop();
            AllowDrop = true;
            DragOver += (s, e) => { e.Effects = !_dragging && e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };
            Drop += (s, e) =>
            {
                if (_dragging || !(e.Data.GetData(DataFormats.FileDrop) is string[] f)) return;
                e.Handled = true;
                // Explorer waits until the drop is answered: the questions come after that
                Dispatcher.BeginInvoke(new Action(() => { Activate(); Dropped(f.ToList()); }));
            };
            SourceInitialized += (s, e) => { Native.Frame(Hwnd, Ui.Theme.Dark); Edges(); };
            StateChanged += (s, e) => Edges();
            SizeChanged += (s, e) => Narrow();
            Closing += (s, e) => { Settle(); LookStop(); Remember(); };
            PreviewKeyDown += Keys;
            SystemEventsTheme();
            Build();
        }

        void SystemEventsTheme()
        {
            Microsoft.Win32.UserPreferenceChangedEventHandler h = (s, e) => { if (S.Theme == "system") Dispatcher.BeginInvoke(new Action(() => { App.Theme(); Native.Frame(Hwnd, Ui.Theme.Dark); })); };
            Microsoft.Win32.SystemEvents.UserPreferenceChanged += h;
            Closed += (s, e) => Microsoft.Win32.SystemEvents.UserPreferenceChanged -= h;
        }

        /// <summary>A maximized window of this kind goes over the edges of the screen by the width of its frame.</summary>
        void Edges()
        {
            var b = SystemParameters.WindowResizeBorderThickness;
            _root.Margin = WindowState == WindowState.Maximized ? new Thickness(b.Left + 4, b.Top + 4, b.Right + 4, b.Bottom + 4) : new Thickness(0);
            if (_max != null) _max.Content = WindowState == WindowState.Maximized ? Ui.Icon(Fa.WindowRestore, "muted", 11) : (UIElement)Ui.Box();
        }

        void Remember()
        {
            var r = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
            S.Change(s =>
            {
                if (!r.IsEmpty) { s.X = (int)r.X; s.Y = (int)r.Y; s.W = (int)r.Width; s.H = (int)r.Height; }
                s.Maximized = WindowState == WindowState.Maximized;
                if (_side != null && _side.ActualWidth > 0) s.SideWidth = (int)_side.ActualWidth;
                if (S.Preview && _look != null && _look.ActualWidth > 0) s.PreviewWidth = (int)_look.ActualWidth;
            });
        }

        // ------------------------------------------------------------------ layout

        TextBlock _name = null!, _state = null!, _total = null!, _format = null!, _lock = null!, _lockIcon = null!;
        Button? _max;
        StackPanel _tools = null!, _path = null!, _recent = null!;
        internal TextBox _find = null!;
        ContentControl _center = null!;
        Border _side = null!;
        TreeView _tree = null!;
        internal ListView _list = null!;
        Grid _body = null!;
        Border _pathBar = null!, _message = null!;
        bool _syncTree;

        public static Border Logo(double size, double font) => new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(size / 4.4), VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = "AA", FontSize = font, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }.Fg("accentText"),
        }.Bg("accent");

        /// <summary>Everything again: another language.</summary>
        public void Rebuild() { var s = _s; var at = _at.Path; _s = null; Build(); Edges(); Show(s, at); }

        void Build()
        {
            _root = new DockPanel();
            // the title
            var bar = new DockPanel { Height = 46 }.Bg("chrome");
            var close = new Button { Content = Ui.Icon(Fa.Xmark, "muted", 14), Width = 46, Height = 46, Focusable = false, Style = Ui.Find("CaptionClose"), ToolTip = Loc.T("win.close") }.InChrome();
            close.Click += (s, e) => Close();
            _max = new Button { Content = Ui.Box(), Width = 46, Height = 46, Focusable = false, Style = Ui.Find("Caption"), ToolTip = Loc.T("win.max") }.InChrome();
            _max.Click += (s, e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            var min = new Button { Content = Ui.Icon(Fa.Minus, "muted", 12), Width = 46, Height = 46, Focusable = false, Style = Ui.Find("Caption"), ToolTip = Loc.T("win.min") }.InChrome();
            min.Click += (s, e) => WindowState = WindowState.Minimized;
            bar.Children.Add(close.DockTo(Dock.Right));
            bar.Children.Add(_max.DockTo(Dock.Right));
            bar.Children.Add(min.DockTo(Dock.Right));
            var logo = Logo(24, 10.5);
            logo.Margin = new Thickness(14, 0, 10, 0);
            bar.Children.Add(logo.DockTo(Dock.Left));
            var titles = new StackPanel { Orientation = Orientation.Horizontal };
            _name = Ui.Label("", "text", 14);
            _name.FontWeight = FontWeights.SemiBold;
            _name.MaxWidth = 620;
            _name.Margin = new Thickness(0, 0, 10, 0);
            titles.Children.Add(_name);
            titles.Children.Add(Ui.Label(AppInfo.Name, "muted", 13));
            bar.Children.Add(titles);
            _root.Children.Add(bar.DockTo(Dock.Top));

            // the buttons
            var tools = new DockPanel { Height = 48, LastChildFill = false }.Bg("chrome");
            _tools = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(14, 0, 0, 6), VerticalAlignment = VerticalAlignment.Center };
            tools.Children.Add(_tools.DockTo(Dock.Left));
            var more = Ui.IconButton(Fa.EllipsisVertical, Loc.T("menu"), () => { }, 15, 32, 34);
            more.Margin = new Thickness(2, 0, 10, 6);
            more.Click += (s, e) => MainMenu(more);
            var gear = Ui.IconButton(Fa.Gear, Loc.T("settings"), () => new SettingsWindow(this).ShowDialog(), 15, 32, 34);
            gear.Margin = new Thickness(6, 0, 0, 6);
            tools.Children.Add(more.DockTo(Dock.Right));
            tools.Children.Add(gear.DockTo(Dock.Right));
            var look = Ui.IconButton(Fa.TableColumns, Loc.T("look.toggle") + "   F3", () => ShowLook(!S.Preview), 15, 32, 34);
            look.Margin = new Thickness(6, 0, -4, 6);
            tools.Children.Add(look.DockTo(Dock.Right));
            var search = new Grid { Width = 210, Margin = new Thickness(4, 0, 0, 6), VerticalAlignment = VerticalAlignment.Center };
            _find = new TextBox { Height = 32, Padding = new Thickness(28, 0, 6, 0) };
            var glass = Ui.Icon(Fa.MagnifyingGlass, "muted", 13);
            glass.HorizontalAlignment = HorizontalAlignment.Left;
            glass.Margin = new Thickness(11, 0, 0, 0);
            glass.IsHitTestVisible = false;
            var hint = Ui.Label(Loc.T("find"), "muted", 13);
            hint.Margin = new Thickness(33, 0, 0, 0);
            hint.IsHitTestVisible = false;
            _find.TextChanged += (s, e) => { hint.Visibility = _find.Text.Length > 0 ? Visibility.Collapsed : Visibility.Visible; _searchTimer.Stop(); _searchTimer.Start(); };
            search.Children.Add(_find);
            search.Children.Add(glass);
            search.Children.Add(hint);
            _find.SetBinding(IsEnabledProperty, new Binding("Tag") { Source = _root });
            tools.Children.Add(search.DockTo(Dock.Right));
            _root.Children.Add(new Border { Child = tools }.Line(new Thickness(0, 0, 0, 1)).DockTo(Dock.Top));

            // the state
            var foot = new DockPanel { Height = 30, LastChildFill = false }.Bg("chrome");
            _state = Ui.Label("", "muted", 12.5);
            _state.Margin = new Thickness(16, 0, 26, 0);
            _total = Ui.Label("", "muted", 12.5);
            foot.Children.Add(_state.DockTo(Dock.Left));
            foot.Children.Add(_total.DockTo(Dock.Left));
            _format = Ui.Label("", "muted", 12.5);
            _format.Margin = new Thickness(18, 0, 16, 0);
            foot.Children.Add(_format.DockTo(Dock.Right));
            _lock = Ui.Label("", "muted", 12.5);
            _lockIcon = Ui.Icon("", "muted", 12);
            _lockIcon.Margin = new Thickness(0, 0, 7, 0);
            foot.Children.Add(_lock.DockTo(Dock.Right));
            foot.Children.Add(_lockIcon.DockTo(Dock.Right));
            _root.Children.Add(new Border { Child = foot }.Line(new Thickness(0, 1, 0, 0)).DockTo(Dock.Bottom));

            _message = new Border { Padding = new Thickness(16, 8, 10, 8), Visibility = Visibility.Collapsed }.Bg("chrome").Line(new Thickness(0, 1, 0, 0));
            _root.Children.Add(_message.DockTo(Dock.Bottom));

            // the path
            _path = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 0, 10, 0) };
            _pathBar = new Border { Child = _path, Height = 38 }.Bg("window").Line(new Thickness(0, 0, 0, 1));
            _root.Children.Add(_pathBar.DockTo(Dock.Top));

            // the tree and the files
            _body = new Grid();
            _body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(S.SideWidth), MinWidth = 150, MaxWidth = 600 });
            _body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1) });
            _body.ColumnDefinitions.Add(new ColumnDefinition { MinWidth = 300 });
            _body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1) });
            _body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(S.PreviewWidth), MaxWidth = 900 });
            _side = new Border().Bg("chrome");
            var left = new DockPanel { Margin = new Thickness(8, 12, 8, 6) };
            _recent = new StackPanel { Margin = new Thickness(0, 10, 0, 4) };
            left.Children.Add(_recent.DockTo(Dock.Bottom));
            var h = Ui.Head(Loc.T("side.archive"));
            h.Margin = new Thickness(10, 0, 0, 6);
            left.Children.Add(h.DockTo(Dock.Top));
            _tree = new TreeView();
            VirtualizingStackPanel.SetIsVirtualizing(_tree, true);
            _tree.SelectedItemChanged += (s, e) => { if (!_syncTree && _tree.SelectedItem is TreeViewItem i && i.Tag is Node n) Go(n, false); };
            left.Children.Add(_tree);
            _side.Child = left;
            _body.Children.Add(_side);
            _body.Children.Add(new Border().Bg("border").At(0, 1));
            var split = new GridSplitter { Width = 7, HorizontalAlignment = HorizontalAlignment.Left, Background = Brushes.Transparent, Margin = new Thickness(-3, 0, 0, 0), ResizeBehavior = GridResizeBehavior.PreviousAndNext, ResizeDirection = GridResizeDirection.Columns, Focusable = false };
            _list = MakeList();
            _body.Children.Add(_list.At(0, 2));
            _body.Children.Add(split.At(0, 1));
            Panel.SetZIndex(split, 5);
            _look = new Border().Bg("window");
            _body.Children.Add(_look.At(0, 4));
            _body.Children.Add(new Border().Bg("border").At(0, 3));
            var split2 = new GridSplitter { Width = 7, HorizontalAlignment = HorizontalAlignment.Left, Background = Brushes.Transparent, Margin = new Thickness(-3, 0, 0, 0), ResizeBehavior = GridResizeBehavior.PreviousAndNext, ResizeDirection = GridResizeDirection.Columns, Focusable = false };
            _body.Children.Add(split2.At(0, 3));
            Panel.SetZIndex(split2, 5);
            Arrange();
            _center = new ContentControl { Focusable = false };
            _root.Children.Add(_center);
            Content = _root;
            Show(null, "");
        }

        void Tools()
        {
            _tools.Children.Clear();
            if (_s == null)
            {
                _tools.Children.Add(Ui.ToolButton(Fa.FolderOpen, 0xe8a33a, Loc.T("open"), PickArchive, true));
                _tools.Children.Add(Ui.ToolButton(Fa.FileCirclePlus, 0x15885a, Loc.T("new"), PickNew));
                return;
            }
            _tools.Children.Add(Ui.ToolButton(Fa.BoxOpen, 0, Loc.T("extract"), ExtractHere, true));
            _tools.Children.Add(Ui.ToolButton(Fa.FolderTree, 0xe8a33a, Loc.T("extractTo"), ExtractTo));
            Button add = null!;
            add = Ui.ToolButton(Fa.Plus, 0x15a06a, Loc.T("add"), () => AddMenu(add));
            _tools.Children.Add(add);
            _tools.Children.Add(Ui.ToolButton(Fa.ShieldHalved, 0x3b82f6, Loc.T("test"), () => { if (_s != null) Ops.Test(this, _s); }));
            _tools.Children.Add(_viewButton = Ui.ToolButton(Fa.Eye, 0x8b5cf6, Loc.T("view"), OpenSelected));
            _tools.Children.Add(_deleteButton = Ui.ToolButton(Fa.Trash, 0xe11d48, Loc.T("deleteFrom"), DeleteSelected));
            Tips();
            Narrow();
        }

        /// <summary>A narrow window has no room for the words: only the icons stay, the words are in the hints.</summary>
        void Narrow()
        {
            for (int i = 1; _s != null && i < _tools.Children.Count; i++)
            {
                var b = (Button)_tools.Children[i];
                var t = (TextBlock)((StackPanel)b.Content).Children[1];
                t.Visibility = ActualWidth > 0 && ActualWidth < 1150 ? Visibility.Collapsed : Visibility.Visible;
                ((TextBlock)((StackPanel)b.Content).Children[0]).Margin = new Thickness(0, 0, t.Visibility == Visibility.Visible ? 8 : 0, 0);
                if (b.ToolTip == null) b.ToolTip = t.Text;
            }
        }

        Button? _viewButton, _deleteButton;

        void Tips()
        {
            if (_s == null || _tools.Children.Count < 6) return;
            int n = Selected.Count;
            ((Button)_tools.Children[0]).ToolTip = Loc.T(n > 0 ? "extract.tipSel" : "extract.tip", Formats.BaseName(_s.Path), n) + "   Ctrl+E";
            ((Button)_tools.Children[1]).ToolTip = Loc.T("extractTo.tip") + "   Ctrl+Shift+E";
            _viewButton!.IsEnabled = n == 1;
            _deleteButton!.IsEnabled = n > 0 && _s.List.CanChange;
        }

        // ------------------------------------------------------------------ the first page

        FrameworkElement Welcome()
        {
            var p = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Width = 560 };
            var zone = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            zone.Children.Add(Ui.Icon(Fa.BoxOpen, "accent", 46));
            var t = Ui.Label(Loc.T("welcome.title"), "text", 18);
            t.FontWeight = FontWeights.SemiBold;
            t.HorizontalAlignment = HorizontalAlignment.Center;
            t.Margin = new Thickness(0, 16, 0, 6);
            zone.Children.Add(t);
            var n = Ui.Label(Loc.T("welcome.text"), "muted", 13);
            n.HorizontalAlignment = HorizontalAlignment.Center;
            zone.Children.Add(n);
            var g = new Grid { Height = 220 };
            var line = new System.Windows.Shapes.Rectangle { RadiusX = 14, RadiusY = 14, StrokeThickness = 1.5, StrokeDashArray = new DoubleCollection { 5, 4 } };
            line.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "c.border");
            line.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "c.chrome");
            g.Children.Add(line);
            g.Children.Add(zone);
            p.Children.Add(g);
            var recent = S.Recent.Where(File.Exists).Take(6).ToList();
            if (recent.Count > 0)
            {
                var h = Ui.Head(Loc.T("side.recent"));
                h.Margin = new Thickness(10, 22, 0, 6);
                p.Children.Add(h);
                foreach (var r in recent) p.Children.Add(RecentButton(r, true));
            }
            return p;
        }

        Button RecentButton(string path, bool where)
        {
            var d = new DockPanel();
            var i = Ui.Icon(Fa.FileZipper, "muted", 13);
            i.Width = 22;
            d.Children.Add(i.DockTo(Dock.Left));
            var n = Ui.Label(Path.GetFileName(path), "text", 13);
            n.Margin = new Thickness(6, 0, 10, 0);
            d.Children.Add(n.DockTo(Dock.Left));
            if (where) d.Children.Add(Ui.Label(Path.GetDirectoryName(path) ?? "", "muted", 12));
            var b = new Button { Content = d, Height = 29, Style = Ui.Find("Flat"), HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(6, 0, 6, 0), Focusable = false, ToolTip = path };
            b.Click += (s, e) => OpenFile(path);
            return b;
        }

        void Recent()
        {
            _recent.Children.Clear();
            var l = S.Recent.Where(r => !string.Equals(r, _s?.Path, StringComparison.OrdinalIgnoreCase)).Where(File.Exists).Take(5).ToList();
            if (l.Count == 0) return;
            var h = Ui.Head(Loc.T("side.recent"));
            h.Margin = new Thickness(10, 0, 0, 6);
            _recent.Children.Add(h);
            foreach (var r in l) _recent.Children.Add(RecentButton(r, false));
        }

        /// <summary>A line above the state of the window; it goes by itself.</summary>
        public void Say(string text, params (string title, Action act)[] buttons) => Tell(Fa.CircleInfo, "muted", text, buttons);
        void Good(string text, params (string title, Action act)[] buttons) => Tell(Fa.CircleCheck, "good", text, buttons);

        void Tell(string icon, string color, string text, (string title, Action act)[] buttons)
        {
            var d = new DockPanel();
            var x = Ui.IconButton(Fa.Xmark, Loc.T("close"), () => _message.Visibility = Visibility.Collapsed, 12, 28, 26);
            d.Children.Add(x.DockTo(Dock.Right));
            foreach (var b in buttons.Reverse()) d.Children.Add(Ui.TextButton(b.title, () => { _message.Visibility = Visibility.Collapsed; b.act(); }).DockTo(Dock.Right));
            var sign = Ui.Icon(icon, color, 16);
            sign.Margin = new Thickness(0, 0, 10, 0);
            d.Children.Add(sign.DockTo(Dock.Left));
            d.Children.Add(Ui.Label(text, "text", 13));
            _message.Child = d;
            _message.Visibility = Visibility.Visible;
            if (buttons.Length > 0) return;
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
            t.Tick += (s, e) => { t.Stop(); if (_message.Child == d) _message.Visibility = Visibility.Collapsed; };
            t.Start();
        }

        // ------------------------------------------------------------------ keys and menus

        void Keys(object sender, KeyEventArgs e)
        {
            bool ctrl = Keyboard.Modifiers == ModifierKeys.Control, ctrlShift = Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift), none = Keyboard.Modifiers == ModifierKeys.None;
            var k = e.Key == Key.System ? e.SystemKey : e.Key;
            bool text = Keyboard.FocusedElement is TextBox;
            Action? a = null;
            if (ctrl && k == Key.O) a = PickArchive;
            else if (ctrl && k == Key.N) a = PickNew;
            else if (_s == null) return;
            else if (ctrl && k == Key.F) a = () => { _find.Focus(); _find.SelectAll(); };
            else if (ctrl && k == Key.E) a = ExtractHere;
            else if (ctrlShift && k == Key.E) a = ExtractTo;
            else if (ctrl && k == Key.T) a = () => Ops.Test(this, _s);
            else if (ctrl && k == Key.I) a = Info;
            else if (none && k == Key.F5) a = Reload;
            else if (none && k == Key.F3) a = () => ShowLook(!S.Preview);
            else if (none && k == Key.F2) a = RenameSelected;
            else if (ctrlShift && k == Key.N) a = NewFolder;
            else if (none && k == Key.Escape && _find.Text.Length > 0) a = () => { _find.Text = ""; _list.Focus(); };
            else if (text) return;
            else if (none && k == Key.Enter) a = OpenSelected;
            else if (none && k == Key.Back || Keyboard.Modifiers == ModifierKeys.Alt && k == Key.Up) a = Up;
            else if (none && k == Key.Delete) a = DeleteSelected;
            else if (ctrl && k == Key.C) a = CopyNames;
            if (a == null) return;
            e.Handled = true;
            a();
        }

        static MenuItem Item(string text, string icon, Action act, string keys = "", bool on = true)
        {
            var m = new MenuItem { Header = text, InputGestureText = keys, IsEnabled = on };
            if (icon.Length > 0) m.Icon = Ui.Icon(icon, "muted", 13);
            m.Click += (s, e) => act();
            return m;
        }

        static void Open(ContextMenu m, UIElement at)
        {
            m.PlacementTarget = at;
            m.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            m.VerticalOffset = 4;
            m.IsOpen = true;
        }

        void MainMenu(UIElement at)
        {
            var m = new ContextMenu();
            m.Items.Add(Item(Loc.T("open"), Fa.FolderOpen, PickArchive, "Ctrl+O"));
            m.Items.Add(Item(Loc.T("new"), Fa.FileCirclePlus, PickNew, "Ctrl+N"));
            if (_s != null)
            {
                m.Items.Add(new Separator());
                m.Items.Add(Item(Loc.T("convert"), Fa.Shuffle, ConvertThis));
                m.Items.Add(Item(Loc.T("info"), Fa.CircleInfo, Info, "Ctrl+I"));
                m.Items.Add(Item(Loc.T("hash"), Fa.Fingerprint, Hash));
                m.Items.Add(Item(Loc.T("showInFolder"), Fa.FolderOpen, () => System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + _s.Path + "\"")));
                if (_s.List.Type == "zip")
                {
                    var c = new MenuItem { Header = Loc.T("codepage"), Icon = Ui.Icon(Fa.Language, "muted", 13) };
                    foreach (var p in new[] { 0, 866, 1251, 855, 437, 850, 932, 936, 65001 })
                    {
                        var i = Item(Loc.T("cp." + p), "", () => { var s = Ops.Open(this, _s.Path, _s.Password, p); if (s != null) Show(s, ""); });
                        i.IsChecked = _s.CodePage == p;
                        c.Items.Add(i);
                    }
                    m.Items.Add(c);
                }
                m.Items.Add(Item(Loc.T("reload"), Fa.ArrowRotateRight, Reload, "F5"));
                m.Items.Add(Item(Loc.T("closeArchive"), Fa.Xmark, () => Show(null, "")));
            }
            else m.Items.Add(Item(Loc.T("convert"), Fa.Shuffle, ConvertThis));
            m.Items.Add(new Separator());
            m.Items.Add(Item(Loc.T("vault"), Fa.Key, () => new PasswordsWindow(this).ShowDialog()));
            m.Items.Add(Item(Loc.T("settings"), Fa.Gear, () => new SettingsWindow(this).ShowDialog()));
            m.Items.Add(Item(Loc.T("about"), Fa.CircleInfo, () => new AboutWindow(this).ShowDialog()));
            Open(m, at);
        }

        void AddMenu(UIElement at)
        {
            var m = new ContextMenu();
            bool can = _s?.List.CanChange == true;
            m.Items.Add(Item(Loc.T("add.files"), Fa.FileCirclePlus, () => { var f = PickFiles(); if (f != null) AddFiles(f); }, "", can));
            m.Items.Add(Item(Loc.T("add.folder"), Fa.FolderPlus, () => { var f = Native.PickFolder(Hwnd, Loc.T("add.folder"), ""); if (f != null) AddFiles(new List<string> { f }); }, "", can));
            m.Items.Add(Item(Loc.T("newFolder") + "…", Fa.FolderPlus, NewFolder, "Ctrl+Shift+N", can));
            if (!can && _s != null) m.Items.Add(new MenuItem { Header = Loc.T("add.no", _s.List.TypeTitle), IsEnabled = false });
            m.Items.Add(new Separator());
            m.Items.Add(Item(Loc.T("new"), Fa.BoxArchive, PickNew, "Ctrl+N"));
            Open(m, at);
        }

        // ------------------------------------------------------------------ updates

        public async void Started(List<string> files)
        {
            // drawn first, then the archive: a big one takes a moment
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            if (files.Count > 0) OpenFile(files[0]);
            if (!S.AutoUpdate || S.LastUpdateCheck == DateTime.Today.ToString("yyyy-MM-dd")) return;
            await Task.Delay(5000);
            await CheckUpdate(true);
        }

        public async Task CheckUpdate(bool quiet)
        {
            try
            {
                var u = await Updater.Check();
                S.Change(s => s.LastUpdateCheck = DateTime.Today.ToString("yyyy-MM-dd"));
                if (u == null) { if (!quiet) Say(Loc.T("update.none", AppInfo.Version)); return; }
                if (AppPaths.IsPortable) Say(Loc.T("update.found", u.Version), (Loc.T("update.page"), () => Ops.Shell(this, u.Page)));
                else Say(Loc.T("update.found", u.Version), (Loc.T("update.install"), () => InstallUpdate(u)), (Loc.T("update.notes"), () => Ops.Shell(this, u.Page)));
            }
            catch (Exception ex) when (ex is System.Net.WebException || ex is IOException || ex is FormatException) { if (!quiet) Say(Loc.T("update.failed", ex.Message)); }
        }

        async void InstallUpdate(UpdateInfo u)
        {
            try
            {
                Say(Loc.T("update.loading"));
                var path = await Updater.Download(u, _ => { });
                Updater.Install(path);
                Close();
            }
            catch (Exception ex) when (ex is System.Net.WebException || ex is IOException || ex is UnauthorizedAccessException) { Say(Loc.T("update.failed", ex.Message)); }
        }
    }
}
