// Christmas Fireside - a little Christmas demo for Windows.
// Created by The Classic Geek using Claude, 2026.
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

[assembly: AssemblyTitle("Christmas Fireside")]
[assembly: AssemblyProduct("Christmas Fireside")]
[assembly: AssemblyCompany("The Classic Geek")]
[assembly: AssemblyVersion("1.0.0.0")]

class Window : Form
{
    readonly Scene scene = new Scene();
    readonly Audio audio = new Audio();
    readonly Bitmap canvas = new Bitmap(Scene.W, Scene.H, PixelFormat.Format32bppRgb);
    readonly Timer timer = new Timer();
    readonly Stopwatch clock = Stopwatch.StartNew();

    readonly Random random = new Random();
    Day? preview;                  // null = follow the PC's calendar
    double santaStart = -100, nextSanta = 6;
    double mouseStart = -100, nextMouse = 25;
    int lastSecond = -1, lastSong = -1;
    bool fullScreen, help;
    Rectangle restoreBounds;
    FormWindowState restoreState;
    string message = "Press H for help";
    double messageUntil = 6;
    ToolStripMenuItem musicItem, clockItem, fireItem, fullItem;

    Window()
    {
        Text = "Christmas Fireside";
        ClientSize = new Size(1280, 720);
        MinimumSize = new Size(480, 300);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.Black;
        KeyPreview = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (Exception) { }

        LoadSettings();
        BuildMenu();
        timer.Interval = 40;
        timer.Tick += delegate { Step(); };
        Step();
        audio.Start();
        timer.Start();
    }

    Day Today()
    {
        if (preview.HasValue) return preview.Value;
        DateTime d = DateTime.Now;
        if (d.Month == 12 && d.Day == 24) return Day.Eve;
        if (d.Month == 12 && d.Day == 25) return Day.Christmas;
        return Day.Ordinary;
    }

    void Step()
    {
        double t = clock.Elapsed.TotalSeconds;
        DateTime now = DateTime.Now;
        Day day = Today();

        if (now.Second != lastSecond)
        {
            if (lastSecond >= 0)
            {
                audio.Tick();
                if (now.Minute == 0 && now.Second == 0) audio.Chime((now.Hour + 11) % 12 + 1);
            }
            lastSecond = now.Second;
        }
        if (audio.SongIndex != lastSong)
        {
            if (lastSong >= 0 && audio.MusicOn) Say(Songs.Names[audio.SongIndex]);
            lastSong = audio.SongIndex;
        }
        // on Christmas Eve Santa flies past now and then
        if (day == Day.Eve && t >= nextSanta) Fly(t);
        double santa = (t - santaStart) / 12;
        if (santa > 1) santa = -1;

        // and the mouse comes out every minute or two
        if (t >= nextMouse) SendMouse(t);   // (on Christmas Day he stays by his door with his cheese)
        double mouse = t - mouseStart;
        if (mouse > Scene.MouseVisit) mouse = -1;

        scene.Render(t, now, day, santa, audio.MusicPlaying, mouse);
        var data = canvas.LockBits(new Rectangle(0, 0, Scene.W, Scene.H), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
        for (int y = 0; y < Scene.H; y++) Marshal.Copy(scene.Pixels, y * Scene.W, IntPtr.Add(data.Scan0, y * data.Stride), Scene.W);
        canvas.UnlockBits(data);
        if (WindowState != FormWindowState.Minimized) Invalidate();
    }

    void Fly(double t)
    {
        santaStart = t;
        nextSanta = t + 45;
    }

    void SendMouse(double t)
    {
        mouseStart = t;
        nextMouse = t + 60 + random.Next(60);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(Color.Black);
        // keep the 16:9 shape, with black bars if the window is another shape
        double scale = Math.Min(ClientSize.Width / (double)Scene.W, ClientSize.Height / (double)Scene.H);
        int w = (int)Math.Round(Scene.W * scale), h = (int)Math.Round(Scene.H * scale);
        var area = new Rectangle((ClientSize.Width - w) / 2, (ClientSize.Height - h) / 2, w, h);
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.CompositingMode = CompositingMode.SourceCopy;
        g.DrawImage(canvas, area);
        g.CompositingMode = CompositingMode.SourceOver;

        float size = Math.Max(9, h / 55f);
        using (var font = new Font("Consolas", size, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var shade = new SolidBrush(Color.FromArgb(200, 12, 10, 20)))
        using (var ink = new SolidBrush(Color.FromArgb(255, 240, 210)))
        {
            if (help)
            {
                string text = "CHRISTMAS FIRESIDE\n" +
                    "by The Classic Geek, using Claude\n\n" +
                    "F11        full screen (or double-click)\n" +
                    "Esc        leave full screen\n" +
                    "M          music on / off\n" +
                    "N          next carol\n" +
                    "C          clock tick and chime on / off\n" +
                    "F          fire crackle on / off\n" +
                    "B          hear the clock chime\n" +
                    "S          send Santa past the window\n" +
                    "P          call the mouse out\n" +
                    "E / D      preview Christmas Eve / Day\n" +
                    "0          back to today\n" +
                    "H          close this help\n\n" +
                    "Now playing: " + (audio.MusicOn ? Songs.Names[audio.SongIndex] : "(music off)");
                SizeF s = g.MeasureString(text, font);
                var box = new RectangleF((ClientSize.Width - s.Width) / 2 - size, (ClientSize.Height - s.Height) / 2 - size, s.Width + size * 2, s.Height + size * 2);
                g.FillRectangle(shade, box);
                g.DrawString(text, font, ink, box.X + size, box.Y + size);
            }
            else if (clock.Elapsed.TotalSeconds < messageUntil)
            {
                SizeF s = g.MeasureString(message, font);
                var box = new RectangleF((ClientSize.Width - s.Width) / 2 - size / 2, area.Bottom - s.Height - size, s.Width + size, s.Height + size / 3);
                g.FillRectangle(shade, box);
                g.DrawString(message, font, ink, box.X + size / 2, box.Y + size / 6);
            }
        }
    }

    void Say(string text)
    {
        message = text;
        messageUntil = clock.Elapsed.TotalSeconds + 3;
    }

    // ---------------------------------------------------------------- commands
    void ToggleMusic() { audio.MusicOn = !audio.MusicOn; Say("Music " + (audio.MusicOn ? "on" : "off")); Changed(); }
    void ToggleClock() { audio.ClockOn = !audio.ClockOn; Say("Clock sounds " + (audio.ClockOn ? "on" : "off")); Changed(); }
    void ToggleFire() { audio.FireOn = !audio.FireOn; Say("Fire sounds " + (audio.FireOn ? "on" : "off")); Changed(); }

    void Changed()
    {
        musicItem.Checked = audio.MusicOn;
        clockItem.Checked = audio.ClockOn;
        fireItem.Checked = audio.FireOn;
        SaveSettings();
    }

    void SetFullScreen(bool on)
    {
        if (on == fullScreen) return;
        fullScreen = on;
        if (on)
        {
            restoreState = WindowState;
            WindowState = FormWindowState.Normal;
            restoreBounds = Bounds;
            FormBorderStyle = FormBorderStyle.None;
            Bounds = Screen.FromControl(this).Bounds;
            Cursor.Hide();
        }
        else
        {
            FormBorderStyle = FormBorderStyle.Sizable;
            Bounds = restoreBounds;
            WindowState = restoreState;
            Cursor.Show();
        }
        fullItem.Checked = on;
    }

    ToolStripMenuItem Item(ContextMenuStrip menu, string text, string keys, Action action)
    {
        var item = new ToolStripMenuItem(text);
        item.ShortcutKeyDisplayString = keys;
        item.Click += delegate { action(); };
        menu.Items.Add(item);
        return item;
    }

    void BuildMenu()
    {
        var menu = new ContextMenuStrip();
        fullItem = Item(menu, "Full screen", "F11", delegate { SetFullScreen(!fullScreen); });
        menu.Items.Add(new ToolStripSeparator());
        musicItem = Item(menu, "Music", "M", ToggleMusic);
        Item(menu, "Next carol", "N", delegate { audio.NextSong(); });
        clockItem = Item(menu, "Clock tick and chime", "C", ToggleClock);
        fireItem = Item(menu, "Fire crackle", "F", ToggleFire);
        menu.Items.Add(new ToolStripSeparator());
        Item(menu, "Help", "H", delegate { help = !help; });
        Item(menu, "Exit", "Alt+F4", Close);
        musicItem.Checked = audio.MusicOn;
        clockItem.Checked = audio.ClockOn;
        fireItem.Checked = audio.FireOn;
        menu.Opening += delegate { if (fullScreen) Cursor.Show(); };
        menu.Closed += delegate { if (fullScreen) Cursor.Hide(); };
        ContextMenuStrip = menu;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        switch (e.KeyCode)
        {
            case Keys.F11: SetFullScreen(!fullScreen); break;
            case Keys.Escape: if (help) help = false; else SetFullScreen(false); break;
            case Keys.M: ToggleMusic(); break;
            case Keys.N: audio.NextSong(); break;
            case Keys.C: ToggleClock(); break;
            case Keys.F: ToggleFire(); break;
            case Keys.B: if (audio.ClockOn) audio.Chime(3); else Say("Clock sounds are off (C)"); break;
            case Keys.S: Fly(clock.Elapsed.TotalSeconds); break;
            case Keys.P: if (Today() == Day.Christmas) Say("He's busy with his cheese"); else if (clock.Elapsed.TotalSeconds - mouseStart > Scene.MouseVisit) SendMouse(clock.Elapsed.TotalSeconds); break;
            case Keys.H: case Keys.F1: help = !help; break;
            case Keys.E: preview = Day.Eve; nextSanta = clock.Elapsed.TotalSeconds + 2; Say("Preview: Christmas Eve"); break;
            case Keys.D: preview = Day.Christmas; Say("Preview: Christmas Day"); break;
            case Keys.D0: case Keys.NumPad0: preview = null; Say("Back to today"); break;
            default: base.OnKeyDown(e); return;
        }
        e.Handled = true;
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left) SetFullScreen(!fullScreen);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        timer.Stop();
        audio.Stop();
        base.OnFormClosed(e);
    }

    // ---------------------------------------------------------------- which sounds are muted
    static string SettingsPath { get { return Path.Combine(Application.StartupPath, "settings.txt"); } }

    void LoadSettings()
    {
        try
        {
            foreach (string line in File.ReadAllLines(SettingsPath))
            {
                if (line == "music=off") audio.MusicOn = false;
                if (line == "clock=off") audio.ClockOn = false;
                if (line == "fire=off") audio.FireOn = false;
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    void SaveSettings()
    {
        try
        {
            File.WriteAllLines(SettingsPath, new string[] {
                "music=" + (audio.MusicOn ? "on" : "off"), "clock=" + (audio.ClockOn ? "on" : "off"), "fire=" + (audio.FireOn ? "on" : "off") });
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    [STAThread]
    static void Main(string[] args)
    {
        // test switches: --frame file.png seconds day|eve, and --wav file.wav seconds
        if (args.Length == 4 && args[0] == "--frame")
        {
            var s = new Scene();
            double t = double.Parse(args[2]);
            var watch = Stopwatch.StartNew();
            for (int i = 0; i <= (int)(t * 25); i++) s.Render(i / 25.0, new DateTime(2026, 12, 12, 22, 18, 37), args[3] == "eve" ? Day.Eve : args[3] == "xmas" ? Day.Christmas : Day.Ordinary, args[3] == "eve" ? .55 : -1, true, t);
            Console.WriteLine("ms per frame: " + watch.ElapsedMilliseconds / (t * 25 + 1));
            using (var b = new Bitmap(Scene.W, Scene.H, PixelFormat.Format32bppRgb))
            {
                var d = b.LockBits(new Rectangle(0, 0, Scene.W, Scene.H), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
                Marshal.Copy(s.Pixels, 0, d.Scan0, s.Pixels.Length);
                b.UnlockBits(d);
                b.Save(args[1], ImageFormat.Png);
            }
            return;
        }
        if (args.Length == 3 && args[0] == "--wav")
        {
            new Audio().Dump(args[1], int.Parse(args[2]));
            return;
        }
        try { SetProcessDPIAware(); } catch (DllNotFoundException) { } catch (EntryPointNotFoundException) { }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new Window());
    }
}
