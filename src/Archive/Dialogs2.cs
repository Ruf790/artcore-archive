using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using ArtCore.Archive.Core;

namespace ArtCore.Archive
{
    /// <summary>One line of text: a new name, the name of a folder or of a profile.</summary>
    sealed class InputWindow : Dialog
    {
        readonly TextBox _box = new TextBox();
        readonly TextBlock _error = Note("", "error");
        readonly Func<string, string?> _check;
        bool _ok;

        InputWindow(Window? owner, string title, string label, string value, Func<string, string?> check) : base(owner, title, 430)
        {
            _check = check;
            Body.Children.Add(Note(label));
            _box.Text = value;
            _box.Margin = new Thickness(0, 8, 0, 0);
            Body.Children.Add(_box);
            _error.Visibility = Visibility.Collapsed;
            Body.Children.Add(_error);
            Main("OK", Accept);
            Cancel();
            Body.Children.Add(Buttons);
            Loaded += (s, e) => { _box.Focus(); int dot = value.LastIndexOf('.'); _box.Select(0, dot > 0 ? dot : value.Length); };
        }

        void Accept()
        {
            var p = _check(_box.Text.Trim());
            if (p != null) { _error.Text = p; _error.Visibility = Visibility.Visible; return; }
            _ok = true;
            Close();
        }

        /// <summary>For the self-test: returns what is wrong with this text, "" = accepted.</summary>
        public string Enter(string text) { _box.Text = text; Accept(); return _ok ? "" : _error.Text; }

        /// <summary>check: what is wrong with the text, null = nothing.</summary>
        public static string? Ask(Window? owner, string title, string label, string value, Func<string, string?> check)
        {
            var w = new InputWindow(owner, title, label, value, check);
            w.ShowDialog();
            return w._ok ? w._box.Text.Trim() : null;
        }
    }

    /// <summary>The remembered passwords: look, add, delete.</summary>
    sealed class PasswordsWindow : Dialog
    {
        readonly StackPanel _list = new StackPanel();

        public PasswordsWindow(Window? owner) : base(owner, Loc.T("vault.title"), 480)
        {
            Body.Children.Add(Note(Loc.T("vault.text")));
            var add = new DockPanel { Margin = new Thickness(0, 12, 0, 8) };
            var box = new TextBox();
            void put() { if (box.Text.Length == 0) return; Vault.Add(box.Text); box.Text = ""; Fill(); }
            var b = Ui.TextButton(Loc.T("add"), put);
            b.IsDefault = true;
            add.Children.Add(b.DockTo(Dock.Right));
            add.Children.Add(box);
            Body.Children.Add(add);
            Body.Children.Add(new ScrollViewer { Content = _list, MaxHeight = 300, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
            Buttons.Children.Add(Ui.TextButton(Loc.T("close"), Close));
            Body.Children.Add(Buttons);
            Fill();
        }

        void Fill()
        {
            _list.Children.Clear();
            var all = Vault.All();
            if (all.Count == 0) { _list.Children.Add(Note(Loc.T("vault.empty"))); return; }
            foreach (var p in all)
            {
                var row = new DockPanel { Height = 32 };
                row.Children.Add(Ui.IconButton(Fa.Trash, Loc.T("delete"), () => { Vault.Remove(p); Fill(); }, 13, 32, 28).DockTo(Dock.Right));
                var t = Ui.Label("••••••••", "text", 13);
                bool on = false;
                row.Children.Add(Ui.IconButton(Fa.Eye, Loc.T("pass.show"), () => { on = !on; t.Text = on ? p : "••••••••"; }, 13, 32, 28).DockTo(Dock.Right));
                t.Margin = new Thickness(8, 0, 0, 0);
                row.Children.Add(t);
                _list.Children.Add(new Border { Child = row }.Line(new Thickness(0, 0, 0, 1)));
            }
        }
    }

    /// <summary>Another format for archives that exist.</summary>
    sealed class ConvertWindow : Dialog
    {
        readonly Border _formats = new Border { HorizontalAlignment = HorizontalAlignment.Left };
        readonly ComboBox _level, _pass;
        readonly PassField _new = new PassField();
        readonly TextBlock _error = Note("", "error");
        string _format;
        public bool Ok;

        public string Format => _format;
        public int Level => int.Parse(Chosen(_level));
        /// <summary>null = the one that the old archive has.</summary>
        public string? Password => Chosen(_pass) == "keep" ? null : Chosen(_pass) == "new" ? _new.Value : "";

        public ConvertWindow(Window? owner, IReadOnlyList<string> archives) : base(owner, Loc.T("convert.title"), 480)
        {
            _format = archives.All(a => a.EndsWith(".7z", StringComparison.OrdinalIgnoreCase)) ? "zip" : "7z";
            Body.Children.Add(Note(archives.Count == 1 ? Path.GetFileName(archives[0]) : Loc.Plural("convert.count", archives.Count) + ": " + string.Join(", ", archives.Take(4).Select(Path.GetFileName)) + (archives.Count > 4 ? "…" : "")));
            Body.Children.Add(Row(Loc.T("convert.to"), _formats));
            _level = Combo(Formats.Levels.Select(l => (l.ToString(), Loc.T("level." + l))), App.Settings.Level.ToString());
            Body.Children.Add(Row(Loc.T("create.level"), _level));
            _new.Visibility = Visibility.Collapsed;
            _pass = Combo(new[] { ("keep", Loc.T("convert.keep")), ("none", Loc.T("convert.none")), ("new", Loc.T("convert.new")) }, "keep", v => { _new.Visibility = v == "new" ? Visibility.Visible : Visibility.Collapsed; if (v == "new") _new.Enter(); });
            Body.Children.Add(Row(Loc.T("create.pass"), _pass));
            _new.Margin = new Thickness(130, 8, 0, 0);
            Body.Children.Add(_new);
            Body.Children.Add(Note(Loc.T("convert.note")));
            _error.Visibility = Visibility.Collapsed;
            Body.Children.Add(_error);
            Main(Loc.T("convert.do"), Accept);
            Cancel();
            Body.Children.Add(Buttons);
            Draw();
        }

        void Draw() => _formats.Child = Ui.Segments(("7z", _format == "7z", () => { _format = "7z"; Draw(); }), ("ZIP", _format == "zip", () => { _format = "zip"; Draw(); }));

        void Accept()
        {
            string? p = Chosen(_pass) != "new" ? null : _new.Value.Length == 0 ? Loc.T("convert.empty") : _format == "zip" && _new.Value.Any(c => c < 32 || c > 126) ? Loc.T("create.passLatin") : null;
            if (p != null) { _error.Text = p; _error.Visibility = Visibility.Visible; return; }
            Ok = true;
            Close();
        }

        /// <summary>For the self-test.</summary>
        public void Fill(string format) { _format = format; Draw(); Accept(); }
    }

    /// <summary>CRC32 and SHA-256 of files, and whether they are the ones that somebody has published.</summary>
    sealed class HashWindow : Dialog
    {
        readonly TextBlock _answer = Note("");
        readonly TextBox _other = new TextBox();
        readonly List<(string name, string crc, string sha)> _rows;

        public HashWindow(Window? owner, List<(string name, string crc, string sha)> rows) : base(owner, Loc.T("hash.title"), 620)
        {
            _rows = rows;
            var list = new StackPanel();
            foreach (var r in rows)
            {
                var n = new TextBlock { Text = r.name, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 2), TextTrimming = TextTrimming.CharacterEllipsis };
                list.Children.Add(n);
                foreach (var x in new[] { ("CRC32", r.crc), ("SHA-256", r.sha) })
                {
                    var d = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
                    var name = Ui.Label(x.Item1, "muted", 12.5);
                    name.Width = 66;
                    d.Children.Add(name.DockTo(Dock.Left));
                    d.Children.Add(Ui.IconButton(Fa.Copy, Loc.T("copy"), () => Copy(x.Item2), 13, 32, 28).DockTo(Dock.Right));
                    d.Children.Add(new TextBox { Text = x.Item2, IsReadOnly = true, FontFamily = new System.Windows.Media.FontFamily("Consolas"), FontSize = 12.5 });
                    list.Children.Add(d);
                }
            }
            Body.Children.Add(new ScrollViewer { Content = list, MaxHeight = 340, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
            var h = Note(Loc.T("hash.compare"));
            h.Margin = new Thickness(0, 16, 0, 6);
            Body.Children.Add(h);
            Body.Children.Add(_other);
            _answer.Visibility = Visibility.Collapsed;
            Body.Children.Add(_answer);
            _other.TextChanged += (s, e) => Compare();
            Main("OK", Close);
            Body.Children.Add(Buttons);
        }

        void Compare()
        {
            var t = _other.Text.Trim();
            _answer.Visibility = t.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            var hit = _rows.Where(r => Checksums.Match(t, r.crc, r.sha)).Select(r => r.name).ToList();
            _answer.Text = hit.Count > 0 ? Loc.T("hash.same", string.Join(", ", hit)) : Loc.T("hash.differ");
            _answer.Fg(hit.Count > 0 ? "good" : "error");
        }

        static void Copy(string text) { try { Clipboard.SetDataObject(text, true); } catch (System.Runtime.InteropServices.COMException) { } }

        /// <summary>For the self-test.</summary>
        public string Try(string text) { _other.Text = text; return _answer.Text; }
    }
}
