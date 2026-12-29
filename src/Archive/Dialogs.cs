using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using ArtCore.Archive.Core;

namespace ArtCore.Archive
{
    /// <summary>A small window in the colours of the theme. Without an owner (a command from Explorer) it stands by itself in the taskbar.</summary>
    class Dialog : Window
    {
        protected readonly StackPanel Body = new StackPanel { Margin = new Thickness(20, 4, 20, 18) };
        protected readonly StackPanel Buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
        /// <summary>The self-test takes a picture of the window and answers it.</summary>
        public static Action<Dialog>? Auto;

        protected Dialog(Window? owner, string title, double width)
        {
            if (owner != null && owner.IsVisible) Owner = owner;
            Title = title.TrimEnd('…');
            Width = width;
            SizeToContent = SizeToContent.Height;
            MaxHeight = Math.Max(400, SystemParameters.WorkArea.Height - 40);
            WindowStartupLocation = Owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = Owner == null;
            Look(this);
            SetResourceReference(BackgroundProperty, "c.panel");
            WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 40, ResizeBorderThickness = new Thickness(0), GlassFrameThickness = new Thickness(0, 0, 0, 1), UseAeroCaptionButtons = false });
            var all = new DockPanel();
            var head = new DockPanel { Height = 40, Margin = new Thickness(20, 0, 6, 0) };
            head.Children.Add(Ui.IconButton(Fa.Xmark, Loc.T("close"), Close, 14, 36, 30).InChrome().DockTo(Dock.Right));
            var t = Ui.Label(Title, "text", 13);
            t.FontWeight = FontWeights.SemiBold;
            head.Children.Add(t);
            all.Children.Add(head.DockTo(Dock.Top));
            all.Children.Add(new ScrollViewer { Content = Body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
            Content = new Border { Child = all }.Line(new Thickness(1));
            SourceInitialized += (s, e) => Native.Frame(new WindowInteropHelper(this).Handle, Ui.Theme.Dark);
            Loaded += (s, e) => { if (Owner == null) Activate(); if (Auto != null) Auto(this); };
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) { Close(); e.Handled = true; } };
        }

        public static void Look(Window w)
        {
            w.FontFamily = new FontFamily("Segoe UI");
            w.FontSize = 13;
            w.UseLayoutRounding = true;
            w.Icon = BitmapFrame.Create(new Uri("pack://application:,,,/assets/icon.ico"));
            TextOptions.SetTextFormattingMode(w, TextFormattingMode.Display);
            w.SetResourceReference(ForegroundProperty, "c.text");
        }

        protected Button Main(string text, Action click)
        {
            var b = Ui.TextButton(text, click, true);
            b.IsDefault = true;
            Buttons.Children.Add(b);
            return b;
        }

        protected void Cancel() => Buttons.Children.Add(Ui.TextButton(Loc.T("cancel"), Close));

        /// <summary>A name on the left, the field on the right.</summary>
        protected static Grid Row(string name, FrameworkElement field, double left = 130)
        {
            var g = new Grid { Margin = new Thickness(0, 10, 0, 0) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(left) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.Children.Add(Ui.Label(name, "text", 13));
            g.Children.Add(field.At(0, 1));
            return g;
        }

        protected static CheckBox Check(string text, bool on, Action<bool>? change = null)
        {
            var c = new CheckBox { Content = text, IsChecked = on, Margin = new Thickness(0, 11, 0, 0) };
            c.Click += (s, e) => change?.Invoke(c.IsChecked == true);
            return c;
        }

        protected static TextBlock Note(string text, string color = "muted") => new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 12, LineHeight = 17, Margin = new Thickness(0, 8, 0, 0) }.Fg(color);

        protected static ComboBox Combo(IEnumerable<(string id, string title)> items, string on, Action<string>? change = null)
        {
            var c = new ComboBox();
            foreach (var x in items)
            {
                var i = new ComboBoxItem { Content = x.title, Tag = x.id };
                c.Items.Add(i);
                if (x.id == on) c.SelectedItem = i;
            }
            if (c.SelectedItem == null) c.SelectedIndex = 0;
            c.SelectionChanged += (s, e) => change?.Invoke(Chosen(c));
            return c;
        }

        protected static string Chosen(ComboBox c) => (string)((ComboBoxItem)c.SelectedItem).Tag;

        /// <summary>A field for a folder with a button that opens the picker of Windows.</summary>
        protected DockPanel FolderField(TextBox box, Action<string>? got = null)
        {
            var d = new DockPanel();
            var b = Ui.IconButton(Fa.FolderOpen, Loc.T("browse"), () =>
            {
                var p = Native.PickFolder(new WindowInteropHelper(this).Handle, Loc.T("browse"), box.Text);
                if (p != null) { box.Text = p; got?.Invoke(p); }
            }, 14, 34, 28);
            d.Children.Add(b.DockTo(Dock.Right));
            d.Children.Add(box);
            return d;
        }
    }

    /// <summary>A question with named buttons. Answers with the number of the button, -1 = closed.</summary>
    sealed class Msg : Dialog
    {
        int _answer = -1;
        public static Func<string, int>? Answer;
        /// <summary>The last text, for the self-test.</summary>
        public static string Last = "";

        Msg(Window? owner, string text, IReadOnlyList<string> details, string[] buttons) : base(owner, AppInfo.Name, 480)
        {
            Body.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 13, LineHeight = 20, Margin = new Thickness(0, 6, 0, 0) });
            if (details.Count > 0)
            {
                var box = new TextBox { Text = string.Join("\n", details), IsReadOnly = true, Height = Math.Min(170, 26 + details.Count * 17), Margin = new Thickness(0, 12, 0, 0), FontSize = 12, TextWrapping = TextWrapping.Wrap, AcceptsReturn = true, VerticalContentAlignment = VerticalAlignment.Top, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(6, 5, 2, 5) };
                Body.Children.Add(box);
            }
            for (int i = 0; i < buttons.Length; i++)
            {
                int n = i;
                var b = Ui.TextButton(buttons[i], () => { _answer = n; Close(); }, i == 0);
                if (i == 0) { b.IsDefault = true; Loaded += (s, e) => b.Focus(); }
                Buttons.Children.Add(b);
            }
            Body.Children.Add(Buttons);
        }

        public static int Ask(Window? owner, string text, params string[] buttons) => Show(owner, text, new string[0], buttons);

        public static int Show(Window? owner, string text, IReadOnlyList<string> details, params string[] buttons)
        {
            Last = text;
            if (Answer != null) return Answer(text);
            var m = new Msg(owner, text, details, buttons);
            m.ShowDialog();
            return m._answer;
        }

        /// <summary>What went wrong, in a sentence, with the words of the engine below.</summary>
        public static void Error(Window? owner, string what, Outcome r)
        {
            var details = r.Errors.Where(e => e != r.Reason).Take(100).ToList();
            Show(owner, what + "\n\n" + r.Reason, details, "OK");
        }
    }

    /// <summary>A password field with an eye.</summary>
    sealed class PassField : DockPanel
    {
        readonly PasswordBox _p = new PasswordBox();
        readonly TextBox _t = new TextBox { Visibility = Visibility.Collapsed };
        public event Action? Changed;
        /// <summary>The second field of a new password shows and hides with the first one.</summary>
        public PassField? Twin;

        public PassField(bool eye = true)
        {
            if (eye)
            {
                System.Windows.Controls.Primitives.ToggleButton b = null!;
                b = Ui.Toggle(Ui.Icon(Fa.Eye, "muted", 13), Loc.T("pass.show"), false, on => { b.Content = Ui.Icon(on ? Fa.EyeSlash : Fa.Eye, on ? "accentText" : "muted", 13); Shown(on); Twin?.Shown(on); }, 34, 28);
                b.Margin = new Thickness(4, 0, 0, 0);
                Children.Add(b.DockTo(Dock.Right));
            }
            var g = new Grid();
            g.Children.Add(_p);
            g.Children.Add(_t);
            Children.Add(g);
            _p.PasswordChanged += (s, e) => { if (_p.Visibility == Visibility.Visible) Changed?.Invoke(); };
            _t.TextChanged += (s, e) => { if (_t.Visibility == Visibility.Visible) Changed?.Invoke(); };
        }

        void Shown(bool on)
        {
            var v = Value;
            _p.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
            _t.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            Value = v;
        }

        public string Value
        {
            get => _t.Visibility == Visibility.Visible ? _t.Text : _p.Password;
            set { if (_t.Visibility == Visibility.Visible) _t.Text = value; else _p.Password = value; }
        }

        public void Enter() { if (_t.Visibility == Visibility.Visible) _t.Focus(); else _p.Focus(); }
    }

    sealed class PasswordWindow : Dialog
    {
        public readonly PassField Field = new PassField();
        readonly CheckBox _remember = Check(Loc.T("pass.remember"), App.Settings.Remember);
        bool _ok;

        PasswordWindow(Window? owner, string name, bool wrong) : base(owner, Loc.T("pass.title"), 430)
        {
            Body.Children.Add(Note(Loc.T("pass.for", name)));
            if (wrong) Body.Children.Add(Note(Loc.T("pass.wrong"), "error"));
            Field.Margin = new Thickness(0, 10, 0, 0);
            Body.Children.Add(Field);
            Body.Children.Add(_remember);
            Main("OK", Accept);
            Cancel();
            Body.Children.Add(Buttons);
            Loaded += (s, e) => Field.Enter();
        }

        public void Accept() { if (Field.Value.Length == 0) return; _ok = true; Close(); }

        public static string? Ask(Window? owner, string name, bool wrong, out bool remember)
        {
            var w = new PasswordWindow(owner, name, wrong);
            w.ShowDialog();
            remember = w._remember.IsChecked == true;
            var on = remember;
            if (w._ok && on != App.Settings.Remember) App.Settings.Change(s => s.Remember = on);
            return w._ok ? w.Field.Value : null;
        }
    }

    /// <summary>Where to unpack, what to do with files that are there.</summary>
    sealed class ExtractWindow : Dialog
    {
        readonly TextBox _folder = new TextBox();
        readonly CheckBox _own, _open;
        readonly RadioButton? _sel;
        readonly ComboBox _over;
        readonly string _name;
        public bool Ok;

        public bool Selected => _sel?.IsChecked == true;
        public string Over => Chosen(_over);
        public bool OpenAfter => _open.IsChecked == true;
        public string Base => _folder.Text.Trim();

        /// <summary>The folder for the files, "" = what stands in the field is no folder.</summary>
        public string Folder
        {
            get
            {
                var t = Environment.ExpandEnvironmentVariables(_folder.Text.Trim().Trim('"'));
                try
                {
                    if (t.Length == 0 || !Path.IsPathRooted(t)) return "";
                    return Path.GetFullPath(_own.IsChecked == true ? Path.Combine(t, _name) : t);
                }
                catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException) { return ""; }
            }
        }

        readonly Node _tree;
        readonly int _selected;

        /// <summary>to: for the engine, show: where the files are then. An archive that brings its own folder gets no second one.</summary>
        public (string to, string show) Place
        {
            get
            {
                var f = Folder;
                if (f.Length == 0 || _own.IsChecked != true || _selected > 0 && Selected) return (f, f);
                return Jobs.Place(_tree, Path.GetDirectoryName(f)!, Path.GetFileName(f), App.Settings.Smart);
            }
        }

        public ExtractWindow(Window? owner, string archive, int selected, Node tree) : base(owner, Loc.T("extract.title"), 520)
        {
            _tree = tree;
            _selected = selected;
            _name = Formats.BaseName(archive);
            _folder.Text = Path.GetDirectoryName(archive) ?? "";
            var head = Ui.Label(Path.GetFileName(archive), "muted", 12.5);
            head.Margin = new Thickness(0, 4, 0, 4);
            Body.Children.Add(head);
            Body.Children.Add(Row(Loc.T("extract.folder"), FolderField(_folder)));
            var full = Note("");
            full.Margin = new Thickness(130, 5, 0, 0);
            var last = App.Settings.Folders.Where(f => !string.Equals(f, _folder.Text, StringComparison.OrdinalIgnoreCase)).Take(3).ToList();
            _own = Check(Loc.T("extract.own", _name), App.Settings.OwnFolder, on => { App.Settings.Change(s => s.OwnFolder = on); show(); });
            void show() => full.Text = Folder.Length > 0 ? "→ " + Place.show : Loc.T("extract.noFolder");
            _folder.TextChanged += (s, e) => show();
            Body.Children.Add(full);
            foreach (var f in last)
            {
                var b = new Button { Content = Ui.Label(f, "muted", 12), Style = Ui.Find("Flat"), HorizontalContentAlignment = HorizontalAlignment.Left, Height = 24, Padding = new Thickness(6, 0, 6, 0), Margin = new Thickness(124, 2, 0, 0) };
                b.Click += (s, e) => _folder.Text = f;
                Body.Children.Add(b);
            }
            Body.Children.Add(_own);
            if (selected > 0)
            {
                _sel = new RadioButton { Content = Loc.T("extract.selected", selected), IsChecked = true, GroupName = "what", Margin = new Thickness(0, 0, 22, 0) };
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                row.Children.Add(_sel);
                var every = new RadioButton { Content = Loc.T("extract.all"), GroupName = "what" };
                _sel.Checked += (s, e) => show();
                every.Checked += (s, e) => show();
                row.Children.Add(every);
                Body.Children.Add(Row(Loc.T("extract.what"), row));
            }
            _over = Combo(new[] { ("ask", Loc.T("over.ask")), ("replace", Loc.T("over.replace")), ("skip", Loc.T("over.skip")), ("rename", Loc.T("over.rename")) }, "ask");
            Body.Children.Add(Row(Loc.T("extract.over"), _over));
            _open = Check(Loc.T("extract.open"), App.Settings.OpenAfter, on => App.Settings.Change(s => s.OpenAfter = on));
            Body.Children.Add(_open);
            Main(Loc.T("extract"), () => { if (Folder.Length == 0) { _folder.Focus(); return; } Ok = true; Close(); });
            Cancel();
            Body.Children.Add(Buttons);
            show();
            Loaded += (s, e) => { _folder.Focus(); _folder.SelectAll(); };
        }

        /// <summary>For the self-test.</summary>
        public void Fill(string folder, bool own) { _folder.Text = folder; _own.IsChecked = own; Ok = true; Close(); }
    }

    /// <summary>A new archive: name, format, level, password, volumes.</summary>
    sealed class CreateWindow : Dialog
    {
        readonly TextBox _name = new TextBox(), _folder = new TextBox();
        public readonly PassField Pass = new PassField(), Again = new PassField(false);
        readonly ComboBox _level, _volume;
        readonly CheckBox _hide;
        readonly Border _formats = new Border();
        readonly TextBlock _error = Note("", "error"), _hint = Note(""), _levelHint = Note("");
        readonly TextBox _own = new TextBox { Visibility = Visibility.Collapsed, Width = 110, Margin = new Thickness(8, 0, 0, 0) };
        string _format = App.Settings.Format;
        public bool Ok;
        readonly CheckBox _each, _date, _remember;
        readonly ComboBox _profile;
        readonly bool _many;
        List<Profile> _profiles = Profile.Load();

        public CreateWindow(Window? owner, IReadOnlyList<string> files) : base(owner, Loc.T("create.title"), 540)
        {
            var first = Engine.Dir(files[0]);
            var dir = Path.GetDirectoryName(first) ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            // one thing: its name; several: the name of the folder where they are
            var name = files.Count == 1 ? (Directory.Exists(first) ? Path.GetFileName(first) : Path.GetFileNameWithoutExtension(first)) : Path.GetFileName(dir);
            _name.Text = string.IsNullOrEmpty(name) || name == "." ? Loc.T("create.name") : name;
            _folder.Text = dir;
            var what = Ui.Label(files.Count == 1 ? Path.GetFileName(first) : Loc.Plural("create.files", files.Count) + ": " + string.Join(", ", files.Take(4).Select(f => Path.GetFileName(Engine.Dir(f)))) + (files.Count > 4 ? "…" : ""), "muted", 12.5);
            what.Margin = new Thickness(0, 4, 0, 4);
            Body.Children.Add(what);
            _many = files.Count > 1;
            _profile = Combo(new[] { ("", Loc.T("profile.none")) }, "", v => { var p = _profiles.FirstOrDefault(x => x.Id == v); if (p != null) Take(p); _dropProfile!.IsEnabled = p != null; });
            var prof = new DockPanel();
            _dropProfile = Ui.IconButton(Fa.Trash, Loc.T("profile.delete"), DropProfile, 13, 34, 28);
            _dropProfile.IsEnabled = false;
            prof.Children.Add(_dropProfile.DockTo(Dock.Right));
            prof.Children.Add(Ui.IconButton(Fa.FloppyDisk, Loc.T("profile.save"), SaveProfile, 14, 34, 28).DockTo(Dock.Right));
            prof.Children.Add(_profile);
            Body.Children.Add(Row(Loc.T("profile"), prof));
            Body.Children.Add(Row(Loc.T("create.nameField"), _name));
            _date = Check(Loc.T("create.date", Profile.Dated("", DateTime.Today).Trim()), false);
            _date.Margin = new Thickness(130, 8, 0, 0);
            Body.Children.Add(_date);
            _each = Check(Loc.T("create.each"), false, on => _name.IsEnabled = !on);
            _each.Margin = new Thickness(130, 8, 0, 0);
            if (!_many) _each.Visibility = Visibility.Collapsed;
            Body.Children.Add(_each);
            Body.Children.Add(Row(Loc.T("create.folder"), FolderField(_folder)));
            _formats.HorizontalAlignment = HorizontalAlignment.Left;
            Body.Children.Add(Row(Loc.T("create.format"), _formats));
            _level = Combo(Formats.Levels.Select(l => (l.ToString(), Loc.T("level." + l))), App.Settings.Level.ToString(), _ => Refresh());
            Body.Children.Add(Row(Loc.T("create.level"), _level));
            _levelHint.Margin = new Thickness(130, 4, 0, 0);
            Body.Children.Add(_levelHint);
            var sizes = new[] { "", "25m", "100m", "700m", "2g", "4092m" };
            var vol = new DockPanel();
            _volume = Combo(sizes.Select(v => (v, Loc.T("vol." + (v.Length == 0 ? "none" : v)))).Concat(new[] { ("own", Loc.T("vol.own")) }), sizes.Contains(App.Settings.Volume) ? App.Settings.Volume : "own", v => { _own.Visibility = v == "own" ? Visibility.Visible : Visibility.Collapsed; if (v == "own") _own.Focus(); Refresh(); });
            if (Chosen(_volume) == "own") { _own.Visibility = Visibility.Visible; _own.Text = App.Settings.Volume; }
            _own.ToolTip = Loc.T("vol.tip");
            vol.Children.Add(_own.DockTo(Dock.Right));
            vol.Children.Add(_volume);
            Body.Children.Add(Row(Loc.T("create.volume"), vol));
            Body.Children.Add(Row(Loc.T("create.pass"), Pass));
            Again.Margin = new Thickness(0, 0, 38, 0);
            Pass.Twin = Again;
            var again = Row(Loc.T("create.again"), Again);
            Body.Children.Add(again);
            _hide = Check(Loc.T("create.hide"), App.Settings.HideNames);
            Body.Children.Add(_hide);
            _remember = Check(Loc.T("pass.remember"), App.Settings.Remember);
            Body.Children.Add(_remember);
            Body.Children.Add(_hint);
            Body.Children.Add(_error);
            void pass() { bool on = Pass.Value.Length > 0; again.Visibility = on ? Visibility.Visible : Visibility.Collapsed; Refresh(); }
            Pass.Changed += pass;
            Again.Changed += Refresh;
            Main(Loc.T("create.do"), Accept);
            Cancel();
            Body.Children.Add(Buttons);
            FillProfiles("");
            pass();
            Loaded += (s, e) => { _name.Focus(); _name.SelectAll(); };
        }

        void Refresh()
        {
            _formats.Child = Ui.Segments(("7z", _format == "7z", () => { _format = "7z"; Refresh(); }), ("ZIP", _format == "zip", () => { _format = "zip"; Refresh(); }), ("EXE", _format == "exe", () => { _format = "exe"; Refresh(); }));
            bool pass = Pass.Value.Length > 0;
            _remember.Visibility = pass ? Visibility.Visible : Visibility.Collapsed;
            _volume.IsEnabled = _own.IsEnabled = _format != "exe";
            _hide.Visibility = pass && _format != "zip" ? Visibility.Visible : Visibility.Collapsed;
            _hint.Text = _format == "exe" ? Loc.T("create.exe") : pass && _format == "zip" ? Loc.T("create.zipPass") : "";
            _hint.Visibility = _hint.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            _levelHint.Text = Loc.T("levelHint." + Chosen(_level));
            _error.Visibility = Visibility.Collapsed;
        }

        Button? _dropProfile;

        public string Folder => _folder.Text.Trim();
        public bool Each => _many && _each.IsChecked == true;
        public bool RememberPassword => Pass.Value.Length > 0 && _remember.IsChecked == true;
        /// <summary>The name of the archive without its ending.</summary>
        public string Name2 => _date.IsChecked == true ? Profile.Dated(_name.Text.Trim(), DateTime.Today) : _name.Text.Trim();
        /// <summary>With "for each": the date goes to every name.</summary>
        public Func<string, string> Naming => n => _date.IsChecked == true ? Profile.Dated(n, DateTime.Today) : n;

        void FillProfiles(string on)
        {
            _profile.SelectedIndex = 0;
            while (_profile.Items.Count > 1) _profile.Items.RemoveAt(1);
            foreach (var p in _profiles) _profile.Items.Add(new ComboBoxItem { Content = p.Name, Tag = p.Id, IsSelected = p.Id == on });
        }

        static void Pick(ComboBox c, string id) { foreach (ComboBoxItem i in c.Items) if ((string)i.Tag == id) { c.SelectedItem = i; return; } }

        /// <summary>Everything as the profile says.</summary>
        void Take(Profile p)
        {
            _format = p.Format;
            Pick(_level, p.Level.ToString());
            Pick(_volume, "");
            if (p.Volume.Length > 0) { Pick(_volume, p.Volume); if (Chosen(_volume) != p.Volume) { Pick(_volume, "own"); _own.Text = p.Volume; } }
            var pass = Vault.Unlock(p.Secret);
            Pass.Value = pass ?? "";
            Again.Value = pass ?? "";
            _hide.IsChecked = p.HideNames;
            _date.IsChecked = p.Date;
            _each.IsChecked = p.Each;
            _name.IsEnabled = !Each;
            Refresh();
            if (pass == null) { _error.Text = Loc.T("profile.locked", p.Name); _error.Visibility = Visibility.Visible; }
        }

        void SaveProfile()
        {
            var bad = Problem();
            if (bad != null) { _error.Text = bad; _error.Visibility = Visibility.Visible; return; }
            var old = _profiles.FirstOrDefault(x => x.Id == Chosen(_profile));
            var n = InputWindow.Ask(this, Loc.T("profile.save"), Loc.T("profile.text"), old?.Name ?? "", x => x.Length == 0 || x.Length > 40 ? Loc.T("name.bad") : null);
            if (n == null) return;
            StoreProfile(n);
        }

        internal Profile StoreProfile(string n)
        {
            // the same name: the same profile with new settings
            var p = _profiles.FirstOrDefault(x => string.Equals(x.Name, n, StringComparison.CurrentCultureIgnoreCase));
            if (p == null) _profiles.Add(p = new Profile());
            p.Name = n; p.Format = _format; p.Level = int.Parse(Chosen(_level)); p.Volume = VolumeText; p.HideNames = _hide.IsChecked == true; p.Each = Each; p.Date = _date.IsChecked == true; p.Secret = Vault.Lock(Pass.Value);
            KeepProfiles(p.Id);
            return p;
        }

        void DropProfile()
        {
            var p = _profiles.FirstOrDefault(x => x.Id == Chosen(_profile));
            if (p == null || Msg.Ask(this, Loc.T("profile.ask", p.Name), Loc.T("delete"), Loc.T("cancel")) != 0) return;
            _profiles.Remove(p);
            KeepProfiles("");
        }

        void KeepProfiles(string on)
        {
            try { Profile.Save(_profiles); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { Msg.Ask(this, ex.Message, "OK"); }
            FillProfiles(on);
            // they are in Explorer's menu too
            if (ShellMenu.MenuOn) { ShellMenu.Menu(true); Native.TypesChanged(); }
        }

        public CreateOptions Options => new CreateOptions { Format = _format, Level = int.Parse(Chosen(_level)), Password = Pass.Value, HideNames = _hide.IsChecked == true, Volume = _format == "exe" ? 0 : Formats.VolumeBytes(VolumeText) ?? 0 };

        string VolumeText => Chosen(_volume) == "own" ? _own.Text.Trim() : Chosen(_volume);

        string? Problem()
        {
            var n = _name.Text.Trim();
            if (!Each && (n.Length == 0 || n.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)) return Loc.T("create.badName");
            try { if (!Path.IsPathRooted(_folder.Text.Trim())) return Loc.T("extract.noFolder"); } catch (ArgumentException) { return Loc.T("extract.noFolder"); }
            if (Pass.Value.Length > 0 && Pass.Value != Again.Value) return Loc.T("create.passDiffer");
            if (_format == "zip" && Pass.Value.Any(c => c < 32 || c > 126)) return Loc.T("create.passLatin");
            if (Formats.VolumeBytes(VolumeText) == null) return Loc.T("vol.bad");
            return null;
        }

        public void Accept()
        {
            // "photos.zip" typed by hand: the ending says the format
            var e = Path.GetExtension(_name.Text.Trim()).ToLowerInvariant();
            if (!Each && (e == ".7z" || e == ".zip" || e == ".exe")) { _format = e.Substring(1); _name.Text = Path.GetFileNameWithoutExtension(_name.Text.Trim()); Refresh(); }
            var p = Problem();
            if (p != null) { _error.Text = p; _error.Visibility = Visibility.Visible; return; }
            Ok = true;
            App.Settings.Change(s => { s.Format = _format; s.Level = int.Parse(Chosen(_level)); s.Volume = VolumeText; if (Pass.Value.Length > 0) s.Remember = _remember.IsChecked == true; if (Pass.Value.Length > 0 && _format != "zip") s.HideNames = _hide.IsChecked == true; });
            Close();
        }

        /// <summary>For the self-test.</summary>
        public void Fill(string folder, string name, string format, string pass, string again) { _folder.Text = folder; _name.Text = name; _format = format; Pass.Value = pass; Again.Value = again; Refresh(); }
        public string Error => _error.Visibility == Visibility.Visible ? _error.Text : "";
    }

    sealed class InfoWindow : Dialog
    {
        public InfoWindow(Window owner, Listing l, bool password) : base(owner, Loc.T("info.title"), 480)
        {
            void row(string name, string value) { if (value.Length > 0) Body.Children.Add(Row(name, new TextBlock { Text = value, TextWrapping = TextWrapping.Wrap }, 170)); }
            row(Loc.T("info.name"), Path.GetFileName(l.File));
            row(Loc.T("info.folder"), Path.GetDirectoryName(l.File) ?? "");
            row(Loc.T("info.type"), l.TypeTitle);
            row(Loc.T("info.method"), l.Method);
            row(Loc.T("info.files"), l.Files.ToString("N0", Loc.Culture));
            row(Loc.T("info.size"), Formats.Size(l.TotalSize));
            row(Loc.T("info.packed"), Formats.Size(l.PhysicalSize) + (l.TotalSize > 0 ? "  (" + ListingParser.Percent(l.PhysicalSize, l.TotalSize) + "%)" : ""));
            if (l.Volumes > 1) row(Loc.T("info.volumes"), l.Volumes.ToString());
            row(Loc.T("info.solid"), Loc.T(l.Solid ? "yes" : "no"));
            row(Loc.T("info.password"), Loc.T(l.HeadersEncrypted ? "info.hidden" : l.AnyEncrypted ? "yes" : "no"));
            if (l.Comment.Trim().Length > 0)
            {
                var h = Ui.Head(Loc.T("info.comment"));
                h.Margin = new Thickness(0, 16, 0, 0);
                Body.Children.Add(h);
                Body.Children.Add(new TextBox { Text = l.Comment.Trim(), IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 110, Margin = new Thickness(0, 6, 0, 0), VerticalContentAlignment = VerticalAlignment.Top, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(6, 5, 2, 5) });
            }
            if (l.Warnings.Count > 0) Body.Children.Add(Note(string.Join("\n", l.Warnings.Select(w => Outcome.Friendly(w) ?? w).Distinct().Take(6)), "error"));
            Main("OK", Close);
            Body.Children.Add(Buttons);
        }
    }

    sealed class SettingsWindow : Dialog
    {
        public SettingsWindow(MainWindow owner) : base(owner, Loc.T("settings"), 540)
        {
            var s = App.Settings;
            void head(string key) { var h = Ui.Head(Loc.T(key)); h.Margin = new Thickness(0, Body.Children.Count > 0 ? 20 : 6, 0, 0); Body.Children.Add(h); }
            head("set.look");
            Body.Children.Add(Row(Loc.T("set.theme"), Combo(new[] { ("system", Loc.T("theme.system")), ("light", Loc.T("theme.light")), ("dark", Loc.T("theme.dark")) }, s.Theme, v => { s.Change(x => x.Theme = v); App.Theme(); }), 170));
            Body.Children.Add(Row(Loc.T("set.lang"), Combo(new[] { ("ru", "Русский"), ("en", "English") }, s.Language, v =>
            {
                s.Change(x => x.Language = v);
                Loc.SetLanguage(v);
                if (!App.SelfTestMode && ShellMenu.MenuOn) ShellMenu.Menu(true);
                if (!App.SelfTestMode && ShellMenu.TypesOn) { ShellMenu.Types(true); Native.TypesChanged(); }
                Close();
                owner.Rebuild();
                new SettingsWindow(owner).ShowDialog();
            }), 170));
            head("set.windows");
            Body.Children.Add(Check(Loc.T("set.menu"), ShellMenu.MenuOn, on => { ShellMenu.Menu(on); Native.TypesChanged(); }));
            Body.Children.Add(Note(Loc.T("set.menuNote")));
            var types = Ui.TextButton(Loc.T("set.types"), () => ShellMenu.ChooseDefaults());
            types.HorizontalAlignment = HorizontalAlignment.Left;
            types.Margin = new Thickness(0, 12, 0, 0);
            Body.Children.Add(types);
            Body.Children.Add(Note(Loc.T("set.typesNote")));
            head("set.extract");
            Body.Children.Add(Check(Loc.T("set.smart"), s.Smart, on => s.Change(x => x.Smart = on)));
            Body.Children.Add(Check(Loc.T("extract.open"), s.OpenAfter, on => s.Change(x => x.OpenAfter = on)));
            Body.Children.Add(Check(Loc.T("set.webMark"), s.KeepWebMark, on => s.Change(x => x.KeepWebMark = on)));
            Body.Children.Add(Note(Loc.T("set.webMarkNote")));
            head("set.other");
            var pw = Ui.TextButton(Loc.T("vault") + "…", () => new PasswordsWindow(this).ShowDialog());
            pw.HorizontalAlignment = HorizontalAlignment.Left;
            pw.Margin = new Thickness(0, 12, 0, 0);
            Body.Children.Add(pw);
            Body.Children.Add(Check(Loc.T("set.update"), s.AutoUpdate, on => s.Change(x => x.AutoUpdate = on)));
            Main("OK", Close);
            Body.Children.Add(Buttons);
        }
    }

    sealed class AboutWindow : Dialog
    {
        public AboutWindow(MainWindow owner) : base(owner, Loc.T("about"), 440)
        {
            var row = new DockPanel { Margin = new Thickness(0, 8, 0, 12) };
            row.Children.Add(MainWindow.Logo(54, 22).DockTo(Dock.Left));
            var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0) };
            t.Children.Add(new TextBlock { Text = AppInfo.Name, FontSize = 18, FontWeight = FontWeights.SemiBold });
            t.Children.Add(Ui.Label(Loc.T("about.version", AppInfo.Version), "muted"));
            row.Children.Add(t);
            Body.Children.Add(row);
            Body.Children.Add(Note(Loc.T("about.text"), "text"));
            Body.Children.Add(Note(Loc.T("about.engine")));
            Buttons.Children.Add(Ui.TextButton(Loc.T("about.update"), () => { Close(); _ = owner.CheckUpdate(false); }));
            Buttons.Children.Add(Ui.TextButton("GitHub", () => Ops.Shell(owner, AppInfo.RepoUrl)));
            Main("OK", Close);
            Body.Children.Add(Buttons);
        }
    }
}
