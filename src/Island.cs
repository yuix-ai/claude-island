// Claude Island: pil ala Dynamic Island di penjuru kanan bawah.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace ClaudeIsland
{
    static class Theme
    {
        public static Brush B(string hex)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }
        public static readonly Brush Bg = B("#F5000000"), Card = B("#FF141416"), Line = B("#22FFFFFF");
        public static readonly Brush CardHover = B("#FF222226");
        public static readonly Brush Text = B("#FFFFFFFF"), Dim = B("#FF9A9AA2"), Track = B("#FF2C2C30");

        public static Brush Of(State s)
        {
            switch (s)
            {
                case State.Render: return B("#FFBF5AF2");
                case State.Waiting: return B("#FFFFD60A");
                case State.Running: return B("#FF0A84FF");
                case State.Done: return B("#FF30D158");
                default: return B("#FF636366");
            }
        }
        public static string Label(State s)
        {
            switch (s)
            {
                case State.Render: return "RENDER";
                case State.Waiting: return "TUNGGU KAU";
                case State.Running: return "JALAN";
                case State.Done: return "SIAP";
                default: return "IDLE";
            }
        }
        public static TextBlock Txt(double size, Brush color, FontWeight weight)
        {
            return new TextBlock
            {
                FontSize = size, Foreground = color, FontWeight = weight,
                TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center
            };
        }
        public static string Clock(DateTime since)
        {
            var t = DateTime.UtcNow - since;
            if (t.TotalSeconds < 0) t = TimeSpan.Zero;
            return t.TotalHours >= 1
                ? string.Format("{0}j {1:00}m", (int)t.TotalHours, t.Minutes)
                : string.Format("{0}:{1:00}", (int)t.TotalMinutes, t.Seconds);
        }
    }

    // Bar equalizer macam muzik dalam Dynamic Island.
    class Bars : StackPanel
    {
        readonly List<Rectangle> bars = new List<Rectangle>();
        bool? moving;

        public Bars()
        {
            Orientation = Orientation.Horizontal;
            Height = 18;
            VerticalAlignment = VerticalAlignment.Center;
            for (int i = 0; i < 4; i++)
            {
                var r = new Rectangle { Width = 3, Height = 4, RadiusX = 1.5, RadiusY = 1.5, Margin = new Thickness(1.5, 0, 1.5, 0), VerticalAlignment = VerticalAlignment.Center };
                bars.Add(r);
                Children.Add(r);
            }
        }

        public void Set(Brush color, bool move)
        {
            foreach (var b in bars) b.Fill = color;
            if (moving == move) return;
            moving = move;
            for (int i = 0; i < bars.Count; i++)
            {
                if (!move) { bars[i].BeginAnimation(HeightProperty, null); bars[i].Height = 4; continue; }
                var a = new DoubleAnimation(4, 11 + (i * 5) % 8, TimeSpan.FromMilliseconds(330 + i * 70))
                {
                    AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever,
                    BeginTime = TimeSpan.FromMilliseconds(i * 90), EasingFunction = new SineEase()
                };
                Timeline.SetDesiredFrameRate(a, 30);
                bars[i].BeginAnimation(HeightProperty, a);
            }
        }
    }

    class Row : Border
    {
        readonly Ellipse dot = new Ellipse { Width = 8, Height = 8, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        readonly TextBlock name = Theme.Txt(13, Theme.Text, FontWeights.SemiBold);
        readonly TextBlock badge = Theme.Txt(10, Theme.Text, FontWeights.Bold);
        readonly TextBlock time = Theme.Txt(11, Theme.Dim, FontWeights.Normal);
        readonly TextBlock action = Theme.Txt(12, Theme.Dim, FontWeights.Normal);
        readonly TextBlock step = Theme.Txt(11, Theme.Dim, FontWeights.Normal);
        readonly Grid segments = new Grid { Height = 4, Margin = new Thickness(0, 7, 0, 0) };
        bool? pulsing;
        string drawn;

        string hostId;

        public Row()
        {
            Cursor = Cursors.Hand;
            ToolTip = "Klik untuk buka sesi ni";
            MouseEnter += delegate { Background = Theme.CardHover; };
            MouseLeave += delegate { Background = Theme.Card; };
            MouseLeftButtonUp += delegate { Claude.Open(hostId); };
            Background = Theme.Card;
            CornerRadius = new CornerRadius(14);
            Padding = new Thickness(12, 9, 12, 10);
            Margin = new Thickness(0, 6, 0, 0);

            var head = new DockPanel();
            DockPanel.SetDock(dot, Dock.Left);
            DockPanel.SetDock(time, Dock.Right);
            DockPanel.SetDock(badge, Dock.Right);
            time.Margin = new Thickness(8, 0, 0, 0);
            badge.Margin = new Thickness(8, 0, 0, 0);
            head.Children.Add(dot);
            head.Children.Add(time);
            head.Children.Add(badge);
            head.Children.Add(name);

            var box = new StackPanel();
            box.Children.Add(head);
            action.Margin = new Thickness(16, 3, 0, 0);
            step.Margin = new Thickness(16, 6, 0, 0);
            box.Children.Add(action);
            box.Children.Add(segments);
            box.Children.Add(step);
            segments.Margin = new Thickness(16, 7, 0, 0);
            Child = box;
        }

        public void Update(SessionView s)
        {
            hostId = s.HostId;
            var color = Theme.Of(s.State);
            dot.Fill = color;
            badge.Foreground = color;
            badge.Text = Theme.Label(s.State);
            name.Text = s.Name;
            time.Text = s.State == State.Idle || s.State == State.Done ? Theme.Clock(s.Since) + " lepas" : Theme.Clock(s.Since);
            action.Text = s.Agents > 0 ? s.Action + "  (" + s.Agents + " subagent)" : s.Action;
            Opacity = s.State == State.Idle ? 0.55 : 1;

            bool live = s.State == State.Running || s.State == State.Render || s.State == State.Waiting;
            if (pulsing != live)
            {
                pulsing = live;
                var a = live ? new DoubleAnimation(1, 0.25, TimeSpan.FromMilliseconds(700)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever } : null;
                if (a != null) Timeline.SetDesiredFrameRate(a, 20);
                dot.BeginAnimation(OpacityProperty, a);
            }

            bool plan = s.StepsTotal > 0 && s.State != State.Idle;
            segments.Visibility = plan ? Visibility.Visible : Visibility.Collapsed;
            step.Visibility = segments.Visibility;
            if (!plan) return;

            step.Text = "Langkah " + s.StepsDone + "/" + s.StepsTotal + " siap"
                        + (s.CurrentStep.Length > 0 && live ? " · " + s.CurrentStep : "");
            var key = s.State + "/" + s.StepsDone + "/" + s.StepsTotal;
            if (key == drawn) return;
            drawn = key;
            segments.Children.Clear();
            segments.ColumnDefinitions.Clear();
            for (int i = 0; i < s.StepsTotal; i++)
            {
                segments.ColumnDefinitions.Add(new ColumnDefinition());
                var seg = new Border { CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 0, i == s.StepsTotal - 1 ? 0 : 3, 0) };
                seg.Background = i < s.StepsDone ? color : Theme.Track;
                if (i == s.StepsDone && live) { seg.Background = color; seg.Opacity = 0.45; }
                Grid.SetColumn(seg, i);
                segments.Children.Add(seg);
            }
        }
    }

    class IslandWindow : Window
    {
        const double PillWidth = 300, OpenWidth = 390;
        readonly Collector collector = new Collector();
        readonly Border shell = new Border();
        readonly Bars bars = new Bars();
        readonly TextBlock title = Theme.Txt(12.5, Theme.Text, FontWeights.SemiBold);
        readonly TextBlock sub = Theme.Txt(11, Theme.Dim, FontWeights.Normal);
        readonly TextBlock right = Theme.Txt(12, Theme.Dim, FontWeights.SemiBold);
        readonly StackPanel list = new StackPanel();
        readonly StackPanel renders = new StackPanel();
        internal readonly Notes notes = new Notes();
        readonly ScrollViewer scroll;
        readonly StackPanel body = new StackPanel();
        bool expanded;
        double wantWidth = PillWidth;
        int motion;
        readonly MotionBlur blur = MotionBlur.Create();
        readonly System.Diagnostics.Stopwatch moveClock = new System.Diagnostics.Stopwatch();
        bool tracking;
        double lastW, lastH, lastT;
        public int Frames;              // untuk --bench
        public double PeakBlur, FrameSpan;
        readonly Dictionary<string, Row> rows = new Dictionary<string, Row>();
        bool pinned, hover, showIdle = true;
        int busy;

        public IslandWindow()
        {
            Title = "Claude Island";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            ResizeMode = ResizeMode.NoResize;
            Width = OpenWidth + 28;                 // saiz tetap; kawasan lutsinar tembus klik
            Height = SystemParameters.WorkArea.Height;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            UseLayoutRounding = true;

            var head = new DockPanel { Height = 46 };
            DockPanel.SetDock(bars, Dock.Left);
            DockPanel.SetDock(right, Dock.Right);
            bars.Margin = new Thickness(2, 0, 10, 0);
            right.Margin = new Thickness(10, 0, 4, 0);
            var mid = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            mid.Children.Add(title);
            mid.Children.Add(sub);
            head.Children.Add(bars);
            head.Children.Add(right);
            head.Children.Add(mid);
            head.Cursor = Cursors.Hand;
            head.Background = Brushes.Transparent;
            head.MouseLeftButtonUp += delegate { pinned = !pinned; if (!pinned) hover = false; ApplyOpen(); };

            body.Width = OpenWidth - 22;     // lebar tetap supaya teks tak tersusun semula masa animasi
            body.HorizontalAlignment = HorizontalAlignment.Right;
            body.Children.Add(renders);
            body.Children.Add(list);
            scroll = new ScrollViewer
            {
                Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
                MaxHeight = Math.Min(540, SystemParameters.WorkArea.Height - 120), Visibility = Visibility.Collapsed
            };

            var stack = new StackPanel();
            stack.Children.Add(scroll);     // senarai naik ke atas, pil kekal di bawah
            stack.Children.Add(notes);
            stack.Children.Add(head);

            shell.Background = Theme.Bg;
            shell.BorderBrush = Theme.Line;
            shell.BorderThickness = new Thickness(1);
            shell.CornerRadius = new CornerRadius(24);
            shell.Padding = new Thickness(10, 0, 10, 0);
            shell.Margin = new Thickness(14);
            shell.Width = PillWidth;
            shell.HorizontalAlignment = HorizontalAlignment.Right;
            shell.VerticalAlignment = VerticalAlignment.Bottom;
            shell.Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Opacity = 0.45, Color = Colors.Black };
            shell.Child = stack;
            Content = shell;

            var menu = new ContextMenu();
            var top = new MenuItem { Header = "Sentiasa di atas", IsCheckable = true, IsChecked = true };
            top.Click += delegate { Topmost = top.IsChecked; };
            var idle = new MenuItem { Header = "Tunjuk sesi idle", IsCheckable = true, IsChecked = true };
            idle.Click += delegate { showIdle = idle.IsChecked; Tick(); };
            var exit = new MenuItem { Header = "Tutup Claude Island" };
            exit.Click += delegate { Close(); };
            menu.Items.Add(top);
            menu.Items.Add(idle);
            menu.Items.Add(exit);
            shell.ContextMenu = menu;

            // Tangguh sikit sebelum tutup supaya senarai tak berkelip bila mouse lalu di tepi.
            var leave = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
            leave.Tick += delegate { leave.Stop(); if (!shell.IsMouseOver && !menu.IsOpen) { hover = false; ApplyOpen(); } };
            shell.MouseEnter += delegate { leave.Stop(); hover = true; ApplyOpen(); };
            shell.MouseLeave += delegate { leave.Start(); };
            menu.Closed += delegate { leave.Start(); };
            SystemParameters.StaticPropertyChanged += delegate { Dock_(); };
            Loaded += delegate { Dock_(); };

            title.Text = "Claude Island";
            sub.Text = "Baca sesi...";

            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            timer.Tick += delegate { notes.Receive(); ApplyOpen(); Tick(); };
            notes.Changed += delegate { ApplyOpen(); };
            timer.Start();
            Tick();
        }

        void Dock_()
        {
            var area = SystemParameters.WorkArea;
            Height = area.Height;
            Left = area.Right - Width;
            Top = area.Bottom - Height;
        }

        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            var h = new WindowInteropHelper(this).Handle;
            // TOOLWINDOW (tak muncul dalam Alt+Tab) + NOACTIVATE (tak curi fokus kerja)
            SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x80 | 0x08000000);
        }

        void Tick()
        {
            // Sebelum dispatcher jalan (constructor) belum ada context; tick pertama akan isi.
            if (SynchronizationContext.Current == null) return;
            if (Interlocked.Exchange(ref busy, 1) == 1) return;
            var ui = TaskScheduler.FromCurrentSynchronizationContext();
            Task.Factory.StartNew(() => collector.Collect()).ContinueWith(t =>
            {
                Interlocked.Exchange(ref busy, 0);
                if (t.IsFaulted) { sub.Text = "Tak boleh baca: " + t.Exception.GetBaseException().Message; return; }
                Apply(t.Result);
            }, ui);
        }

        public void Apply(Snapshot snap)
        {
            notes.Sync(snap);

            var live = snap.Sessions.Where(s => s.State == State.Running || s.State == State.Render || s.State == State.Waiting).ToList();
            var focus = snap.Sessions.FirstOrDefault(s => s.State == State.Waiting) ?? live.FirstOrDefault();
            bool rendering = snap.Renders.Count > 0 || live.Any(s => s.State == State.Render);
            var mood = focus != null && focus.State == State.Waiting ? State.Waiting
                     : rendering ? State.Render
                     : focus != null ? focus.State
                     : snap.Sessions.Any(s => s.State == State.Done) ? State.Done : State.Idle;

            bars.Set(Theme.Of(mood), live.Count > 0 || snap.Renders.Count > 0);

            if (focus != null)
            {
                title.Text = focus.Name;
                sub.Text = focus.Action;
            }
            else if (snap.Renders.Count > 0) { title.Text = "Render jalan"; sub.Text = string.Join(", ", snap.Renders.Select(r => r.Name).ToArray()); }
            else
            {
                title.Text = snap.Sessions.Count == 0 ? "Tiada sesi Claude Code" : "Semua sesi senyap";
                sub.Text = snap.Sessions.Count + " sesi terbuka";
            }

            if (focus != null && focus.StepsTotal > 0) right.Text = focus.StepsDone + "/" + focus.StepsTotal;
            else if (focus != null) right.Text = Theme.Clock(focus.Since);
            else right.Text = "";
            if (live.Count > 1) right.Text += (right.Text.Length > 0 ? "  " : "") + "+" + (live.Count - 1);
            right.Foreground = Theme.Of(mood);

            while (renders.Children.Count > snap.Renders.Count) renders.Children.RemoveAt(renders.Children.Count - 1);
            for (int i = 0; i < snap.Renders.Count; i++)
            {
                if (i == renders.Children.Count)
                    renders.Children.Add(new Border { Background = Theme.Card, CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 7, 12, 7), Margin = new Thickness(0, 6, 0, 0), Child = Theme.Txt(12, Theme.Of(State.Render), FontWeights.SemiBold) });
                var r = snap.Renders[i];
                ((TextBlock)((Border)renders.Children[i]).Child).Text = "Proses render: " + r.Name + (r.Count > 1 ? " ×" + r.Count : "") + " · " + Theme.Clock(r.Since);
            }

            var shown = snap.Sessions.Where(s => showIdle || s.State != State.Idle).ToList();
            var wanted = new List<Row>();
            foreach (var s in shown)
            {
                Row row;
                if (!rows.TryGetValue(s.Id, out row)) rows[s.Id] = row = new Row();
                row.Update(s);
                wanted.Add(row);
            }
            if (!list.Children.Cast<Row>().SequenceEqual(wanted))
            {
                list.Children.Clear();
                foreach (var row in wanted) list.Children.Add(row);
            }
            ApplyOpen();
        }

        void ApplyOpen()
        {
            bool open = pinned || hover;
            scroll.MaxHeight = Math.Max(120, Math.Min(540, Height - 90 - notes.ActualHeight));

            double width = open || notes.Children.Count > 0 ? OpenWidth : PillWidth;
            if (width != wantWidth)
            {
                wantWidth = width;
                shell.BeginAnimation(WidthProperty, Ease(shell.ActualWidth > 0 ? shell.ActualWidth : shell.Width, width, width > PillWidth));
                Track();
            }

            if (open == expanded) return;
            expanded = open;
            int mine = ++motion;
            double from = scroll.Visibility == Visibility.Visible ? scroll.ActualHeight : 0;
            double to = 0;
            if (open)
            {
                scroll.Visibility = Visibility.Visible;
                body.Measure(new Size(body.Width, double.PositiveInfinity));
                to = Math.Min(body.DesiredSize.Height, scroll.MaxHeight);
            }
            var grow = Ease(from, to, open);
            grow.Completed += delegate
            {
                if (mine != motion) return;                 // dah diganti dengan gerakan baru
                scroll.BeginAnimation(HeightProperty, null); // balik ke tinggi automatik
                if (!expanded) scroll.Visibility = Visibility.Collapsed;
            };
            scroll.BeginAnimation(HeightProperty, grow);
            scroll.BeginAnimation(OpacityProperty, Ease(from > 0 ? scroll.Opacity : 0, open ? 1 : 0, open));
            Track();
        }

        // Buka: laju di awal, mendarat lembut. Tutup: lembut dua-dua hujung.
        static DoubleAnimation Ease(double from, double to, bool opening)
        {
            var a = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(opening ? 460 : 360))
            {
                EasingFunction = opening
                    ? (IEasingFunction)new QuinticEase { EasingMode = EasingMode.EaseOut }
                    : new CubicEase { EasingMode = EasingMode.EaseInOut }
            };
            Timeline.SetDesiredFrameRate(a, 120);   // had sebenar = refresh rate monitor
            return a;
        }

        // Ikut laju gerakan setiap frame untuk tentukan panjang motion blur.
        void Track()
        {
            moveClock.Restart();
            if (tracking) return;
            tracking = true;
            lastW = shell.ActualWidth; lastH = scroll.ActualHeight; lastT = -1;
            CompositionTarget.Rendering += OnFrame;
        }

        void OnFrame(object sender, EventArgs e)
        {
            double t = ((RenderingEventArgs)e).RenderingTime.TotalSeconds;
            if (t == lastT) return;
            double w = shell.ActualWidth, h = scroll.ActualHeight;
            if (lastT >= 0)
            {
                double dt = Math.Max(t - lastT, 0.001);
                Frames++;
                FrameSpan += dt;
                if (blur != null && h > 1)
                {
                    // ~11ms "shutter", had 10px supaya sikit sahaja.
                    double bx = Math.Min(Math.Abs(w - lastW) / dt * 0.011, 8);
                    double by = Math.Min(Math.Abs(h - lastH) / dt * 0.011, 10);
                    PeakBlur = Math.Max(PeakBlur, by);
                    if (bx + by > 0.6)
                    {
                        blur.Amount = new Point(bx / Math.Max(scroll.ActualWidth, 1), by / h);
                        scroll.Effect = blur;
                    }
                    else scroll.Effect = null;
                }
            }
            lastW = w; lastH = h; lastT = t;
            if (moveClock.ElapsedMilliseconds > 560)
            {
                CompositionTarget.Rendering -= OnFrame;
                tracking = false;
                scroll.Effect = null;
            }
        }

        // Kembang terus tanpa animasi (untuk --shot).
        public void Pin()
        {
            pinned = expanded = true;
            shell.Width = wantWidth = OpenWidth;
            scroll.Visibility = Visibility.Visible;
        }

        public void Pin(bool on) { pinned = on; hover = false; ApplyOpen(); }

        // Untuk semakan: lukis UI ke PNG tanpa papar di skrin.
        public void Render_(string path)
        {
            var el = (FrameworkElement)Content;
            el.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            el.Arrange(new Rect(el.DesiredSize));
            el.UpdateLayout();
            var bmp = new RenderTargetBitmap((int)Math.Ceiling(el.DesiredSize.Width * 2), (int)Math.Ceiling(el.DesiredSize.Height * 2), 192, 192, PixelFormats.Pbgra32);
            bmp.Render(el);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using (var fs = File.Create(path)) enc.Save(fs);
        }
    }

    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            if (args.Length == 2 && args[0] == "--shot")
            {
                var w = new IslandWindow();
                w.notes.Receive();
                w.Apply(new Collector().Collect());
                w.Pin();
                w.Render_(args[1]);
                return;
            }
            // Uji animasi tanpa mouse: kembang, kuncup, tulis fps ke fail.
            if (args.Length == 2 && args[0] == "--bench")
            {
                var app = new Application();
                var w = new IslandWindow();
                int step = 0;
                var log = new System.Text.StringBuilder();
                var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
                t.Tick += delegate
                {
                    if (step > 0) log.AppendLine(string.Format("{0}: {1} frame, {2:0} fps, blur puncak {3:0.0}px",
                        step % 2 == 1 ? "kembang" : "kuncup", w.Frames, w.FrameSpan > 0 ? w.Frames / w.FrameSpan : 0, w.PeakBlur));
                    w.Frames = 0; w.FrameSpan = 0; w.PeakBlur = 0;
                    if (step == 4) { File.WriteAllText(args[1], log.ToString()); app.Shutdown(); return; }
                    if (step % 2 == 0) w.Pin(true); else w.Pin(false);
                    step++;
                };
                t.Start();
                app.Run(w);
                return;
            }
            bool first;
            using (new Mutex(true, "ClaudeIsland.Yui", out first))
            {
                if (!first) return;
                new Application().Run(new IslandWindow());
            }
        }
    }
}
