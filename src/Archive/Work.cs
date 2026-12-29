using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Shell;
using System.Windows.Threading;
using ArtCore.Archive.Core;

namespace ArtCore.Archive
{
    /// <summary>The window of a running job: percent, file, speed, time left, Pause and Cancel. It appears only when the job takes longer than a moment.</summary>
    sealed class Work : Dialog
    {
        readonly JobControl _c = new JobControl();
        readonly TextBlock _file = Ui.Label("", "muted", 12.5), _percent = Ui.Label("", "text", 13), _speed = Ui.Label("", "muted", 12), _left = Ui.Label("", "muted", 12);
        readonly Border _bar = new Border { CornerRadius = new CornerRadius(4), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 }.Bg("accent");
        readonly Grid _track = new Grid { Height = 8, Margin = new Thickness(0, 9, 0, 9) };
        readonly Button _pause;
        readonly Meter _meter;
        readonly Stopwatch _clock = Stopwatch.StartNew();
        readonly DispatcherTimer _tick;
        readonly TaskbarItemInfo _bar2 = new TaskbarItemInfo();
        volatile Step? _last;
        bool _done;

        Work(Window? owner, string title, string name, long total) : base(owner, title, 470)
        {
            _meter = new Meter { Total = total };
            var h = new TextBlock { Text = name, FontSize = 15, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 4, 0, 6) };
            Body.Children.Add(h);
            var a = new DockPanel();
            a.Children.Add(_percent.DockTo(Dock.Right));
            a.Children.Add(_file);
            Body.Children.Add(a);
            _track.Children.Add(new Border { CornerRadius = new CornerRadius(4) }.Bg("track"));
            _track.Children.Add(_bar);
            Body.Children.Add(_track);
            var b = new DockPanel();
            b.Children.Add(_left.DockTo(Dock.Right));
            b.Children.Add(_speed);
            Body.Children.Add(b);
            _pause = Ui.TextButton(Loc.T("work.pause"), Pause);
            Buttons.Children.Add(_pause);
            Buttons.Children.Add(Ui.TextButton(Loc.T("cancel"), Stop));
            Body.Children.Add(Buttons);
            (Owner ?? this).TaskbarItemInfo = _bar2;
            _tick = new DispatcherTimer(TimeSpan.FromMilliseconds(120), DispatcherPriority.Normal, (s, e) => Draw(), Dispatcher);
            Closing += (s, e) => { if (!_done) { e.Cancel = true; Stop(); } };
            Closed += (s, e) => { _tick.Stop(); _bar2.ProgressState = TaskbarItemProgressState.None; };
        }

        internal double Percent => _meter.Percent;

        void Pause()
        {
            bool on = !_c.Paused;
            _c.Pause(on);
            _meter.Pause(on, _clock.Elapsed.TotalSeconds);
            _pause.Content = Loc.T(on ? "work.go" : "work.pause");
            _bar2.ProgressState = on ? TaskbarItemProgressState.Paused : TaskbarItemProgressState.Normal;
            if (on) { _speed.Text = Loc.T("work.paused"); _left.Text = ""; }
        }

        void Stop()
        {
            _file.Text = Loc.T("work.stopping");
            Buttons.IsEnabled = false;
            _c.Cancel();
        }

        void Draw()
        {
            var s = _last;
            if (s == null) { _bar2.ProgressState = TaskbarItemProgressState.Indeterminate; if (_file.Text.Length == 0) _file.Text = Loc.T("work.reading"); return; }
            if (_c.Paused || _c.Cancelled) return;
            if (_meter.Total == 0) _meter.Total = s.Total;
            _meter.Set(s.Percent, _clock.Elapsed.TotalSeconds);
            _bar2.ProgressState = TaskbarItemProgressState.Normal;
            _bar2.ProgressValue = _meter.Percent / 100;
            _bar.Width = _track.ActualWidth * _meter.Percent / 100;
            _percent.Text = (int)_meter.Percent + "%";
            _file.Text = s.File;
            _speed.Text = _meter.Speed > 0 ? Loc.T("work.speed", Formats.Size((long)_meter.Speed)) : "";
            _left.Text = _meter.Percent >= 100 ? Loc.T("work.finishing") : _meter.Left >= 0 ? Loc.T("work.left", Formats.Time(_meter.Left)) : "";
        }

        /// <summary>The self-test draws a state that a small file would never stay in.</summary>
        public static Work Sample(Window owner)
        {
            var w = new Work(owner, Loc.T("work.extract"), "ArtCore_Pack.rar", 1_560_000_000) { _done = true };
            for (int i = 0; i <= 64; i++) { w._meter.Set(i, i / 26.0); }
            w._last = new Step { Percent = 64, File = "clip_4k.mp4" };
            w._clock.Reset();
            return w;
        }

        /// <summary>Runs the job on another thread. The window that asked waits, but it is drawn.</summary>
        public static Outcome Run(Window? owner, string title, string name, long total, Func<Action<Step>, JobControl, Outcome> job)
        {
            var w = new Work(owner, title, name, total);
            Outcome r = new Outcome { Code = 2 };
            var t = Task.Run(() =>
            {
                try { r = job(s => w._last = s.File.Length > 0 || w._last == null ? s : new Step { Percent = s.Percent, Total = s.Total, File = w._last.File }, w._c); }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.ComponentModel.Win32Exception || ex is ArgumentException || ex is NotSupportedException)
                {
                    r = new Outcome { Code = 2 };
                    r.Errors.Add(ex.Message);
                }
            });
            var h = w.Owner != null ? new WindowInteropHelper(w.Owner).Handle : IntPtr.Zero;
            // a moment without a window: most jobs are over by then
            var f = new DispatcherFrame();
            var wait = new DispatcherTimer(TimeSpan.FromMilliseconds(300), DispatcherPriority.Normal, (s, e) => f.Continue = false, w.Dispatcher);
            t.ContinueWith(_ => w.Dispatcher.BeginInvoke(new Action(() => f.Continue = false)));
            if (h != IntPtr.Zero) Native.EnableWindow(h, false);
            if (!t.IsCompleted) Dispatcher.PushFrame(f);
            wait.Stop();
            if (h != IntPtr.Zero) Native.EnableWindow(h, true);
            if (!t.IsCompleted)
            {
                t.ContinueWith(_ => w.Dispatcher.BeginInvoke(new Action(() => { w._done = true; w.Close(); })));
                w.ShowDialog();
            }
            w._done = true;
            w._tick.Stop();
            w._bar2.ProgressState = TaskbarItemProgressState.None;
            if (!w.IsLoaded) w.Close();
            t.Wait();
            return r;
        }
    }
}
