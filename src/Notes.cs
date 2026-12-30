// Kad notification dalam Island (ganti popup Claude Notifier) dan buka sesi dalam app Claude.
// notify.ps1 letak payload JSON dalam folder inbox\ sebelah exe.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace ClaudeIsland
{
    static class Claude
    {
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h, int c);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);

        // Link sama macam yang Claude Notifier guna untuk buka sesi tepat.
        public static void Open(string hostId)
        {
            if (hostId != null && Regex.IsMatch(hostId, "^local_[0-9a-fA-F-]+$"))
            {
                try { Process.Start("claude://claude.ai/epitaxy/" + hostId); }
                catch (System.ComponentModel.Win32Exception) { }
            }
            foreach (var p in Process.GetProcessesByName("claude"))
            {
                var h = p.MainWindowHandle;
                if (h == IntPtr.Zero) continue;
                if (IsIconic(h)) ShowWindowAsync(h, 9);
                SetForegroundWindow(h);
                break;
            }
        }
    }

    class Note : Border
    {
        public string Session, HostId;
        public DateTime At = DateTime.UtcNow;
        public MediaPlayer Player;
        public double Repeat;
        public int RepeatsLeft;
        public DateTime NextSound;

        public void Play()
        {
            if (Player == null) return;
            Player.Stop();
            Player.Position = TimeSpan.Zero;
            Player.Play();
        }
    }

    class Notes : StackPanel
    {
        readonly string inbox = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "inbox");
        public event Action Changed;

        public void Receive()
        {
            foreach (var n in Children.OfType<Note>())
                if (n.RepeatsLeft > 0 && DateTime.UtcNow >= n.NextSound)
                {
                    n.RepeatsLeft--;
                    n.NextSound = DateTime.UtcNow.AddSeconds(n.Repeat);
                    n.Play();
                }

            if (!Directory.Exists(inbox)) return;
            foreach (var file in Directory.GetFiles(inbox, "*.json").OrderBy(f => f))
            {
                try
                {
                    var fresh = (DateTime.UtcNow - File.GetLastWriteTimeUtc(file)).TotalMinutes < 10;
                    var d = new JavaScriptSerializer().DeserializeObject(File.ReadAllText(file, Encoding.UTF8)) as Dictionary<string, object>;
                    File.Delete(file);
                    if (d != null && fresh) Add(d);
                }
                catch (IOException) { }
                catch (ArgumentException) { File.Delete(file); }
            }
        }

        // Kad hilang sendiri bila sesi tu dah sambung kerja (user dah jawab), dan simpan hostId.
        public void Sync(Snapshot snap)
        {
            foreach (var n in Children.OfType<Note>().ToList())
            {
                if (snap.Cleared.Contains(n.Session)) { Remove(n); continue; }
                var s = snap.Sessions.FirstOrDefault(x => x.Id == n.Session);
                if (s == null) continue;
                n.HostId = s.HostId;
                bool moved = s.State == State.Running || s.State == State.Render;
                if (moved && s.StatusAt > n.At.AddSeconds(2)) Remove(n);
            }
        }

        void Remove(Note n)
        {
            if (n.Player != null) n.Player.Close();
            Children.Remove(n);
            if (Changed != null) Changed();
        }

        static string S(Dictionary<string, object> d, string k)
        {
            object v;
            return d.TryGetValue(k, out v) && v != null ? Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) : "";
        }
        static double D(Dictionary<string, object> d, string k, double fallback)
        {
            double v;
            return double.TryParse(S(d, k), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) ? v : fallback;
        }

        void Add(Dictionary<string, object> d)
        {
            var type = S(d, "type");
            var color = Theme.Of(type == "input" ? State.Waiting : State.Done);
            var note = new Note
            {
                Session = S(d, "session"), Background = Theme.Card, CornerRadius = new CornerRadius(14),
                BorderBrush = color, BorderThickness = new Thickness(1.5), Padding = new Thickness(12, 9, 12, 11),
                Margin = new Thickness(0, 8, 0, 0), Cursor = Cursors.Hand
            };

            // Satu sesi satu kad.
            foreach (var old in Children.OfType<Note>().Where(n => n.Session == note.Session).ToList()) Remove(old);
            while (Children.Count >= 3) Remove((Note)Children[0]);

            var label = Theme.Txt(10, color, FontWeights.Bold);
            label.Text = S(d, "label").ToUpper() + " · " + S(d, "project") + " · " + S(d, "time");
            var title = Theme.Txt(13.5, Theme.Text, FontWeights.SemiBold);
            title.Text = S(d, "title");
            title.Margin = new Thickness(0, 3, 0, 2);
            var body = Theme.Txt(12, Theme.Dim, FontWeights.Normal);
            body.Text = S(d, "body");
            body.TextWrapping = TextWrapping.Wrap;
            body.MaxHeight = 34;

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 9, 0, 0) };
            buttons.Children.Add(Button(S(d, "viewText"), "Tengok", color, Theme.Bg, delegate { Claude.Open(note.HostId); Remove(note); }));
            buttons.Children.Add(Button(S(d, "dismissText"), "Tutup", Theme.Track, Theme.Text, delegate { Remove(note); }));

            var box = new StackPanel();
            box.Children.Add(label);
            box.Children.Add(title);
            box.Children.Add(body);
            box.Children.Add(buttons);
            note.Child = box;
            note.MouseLeftButtonUp += delegate { Claude.Open(note.HostId); Remove(note); };

            var sound = S(d, "sound");
            if (sound.Length > 0 && File.Exists(sound))
            {
                note.Player = new MediaPlayer { Volume = D(d, "volume", 0.8) };
                note.Player.Open(new Uri(sound));
                note.Repeat = D(d, "repeatSeconds", 0);
                note.RepeatsLeft = note.Repeat > 0 ? (int)D(d, "maxRepeats", 0) : 0;
                note.NextSound = DateTime.UtcNow.AddSeconds(note.Repeat);
                note.Play();
            }
            Children.Add(note);
            if (Changed != null) Changed();
        }

        static Border Button(string text, string fallback, Brush bg, Brush fg, Action click)
        {
            var t = Theme.Txt(12, fg, FontWeights.SemiBold);
            t.Text = text.Length > 0 ? text : fallback;
            t.HorizontalAlignment = HorizontalAlignment.Center;
            var b = new Border { Background = bg, CornerRadius = new CornerRadius(13), Width = 100, Height = 26, Margin = new Thickness(0, 0, 8, 0), Child = t };
            b.MouseEnter += delegate { b.Opacity = 0.8; };
            b.MouseLeave += delegate { b.Opacity = 1; };
            b.MouseLeftButtonUp += delegate(object o, MouseButtonEventArgs e) { e.Handled = true; click(); };
            return b;
        }
    }
}
