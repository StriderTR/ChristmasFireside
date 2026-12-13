// Draws the room. The still artwork is built in as pictures; everything that moves is drawn here,
// on a 640x360 canvas, then lit, dithered and scaled up by the window.
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;

enum Day { Ordinary, Eve, Christmas }

class Scene
{
    public const int W = 640, H = 360;
    const float K = 4f / 3f;   // layout units (480x270) to canvas pixels
    const double Tau = Math.PI * 2;

    readonly byte[][] rooms = new byte[5][];   // day0 day1 eve0 eve1 xmas (BGRA)
    readonly byte[] back, front, santa, mask;
    bool behindStockings;
    int santaW, santaH;

    readonly float[] a = new float[W * H * 3];        // working picture, BGR
    readonly float[] lit = new float[W * H * 3];      // light that never changes
    readonly float[] fire = new float[W * H];         // falloff of the main fire light
    readonly byte[] room = new byte[W * H * 4];
    public readonly int[] Pixels = new int[W * H];

    static readonly float[] Bayer = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };
    static readonly int[,] Lights = {
        {74,48},{86,66},{68,64},{62,88},{80,86},{96,108},{72,108},{54,116},{92,132},{64,130},{110,156},{82,146},
        {46,152},{60,166},{108,172},{78,182},{130,196},{48,196},{102,194},{28,214},{74,212},{112,214},{138,218},{46,218} };
    static readonly Color[] LightColors = {
        Color.FromArgb(255,70,60), Color.FromArgb(70,255,110), Color.FromArgb(80,160,255),
        Color.FromArgb(255,220,70), Color.FromArgb(255,100,220) };

    struct Flake { public double X, Y; public int Speed; public bool Big; }
    readonly Flake[] snow = new Flake[120];
    Random rnd = new Random();

    public Scene()
    {
        int w, h;
        string[] names = { "day0", "day1", "eve0", "eve1", "xmas" };
        for (int i = 0; i < 5; i++) rooms[i] = Load(names[i], out w, out h);
        back = Load("back", out w, out h);
        front = Load("front", out w, out h);
        santa = Load("santa", out santaW, out santaH);
        mask = Load("mask", out w, out h);

        Random r = new Random(5);
        for (int i = 0; i < snow.Length; i++)
        {
            snow[i].X = 356 + r.NextDouble() * 92;
            snow[i].Y = r.NextDouble() * 96;
            snow[i].Speed = r.NextDouble() < .65 ? 1 : 2;
            snow[i].Big = r.NextDouble() < .15;
        }

        for (int i = 0; i < W * H; i++) { lit[i * 3] = .52f; lit[i * 3 + 1] = .40f; lit[i * 3 + 2] = .40f; }
        AddLight(240, 232, 70, .30f, .15f, .04f, 2.0f);
        AddLight(171, 78, 22, .42f, .30f, .13f, 1);
        AddLight(183, 85, 22, .42f, .30f, .13f, 1);
        AddLight(299, 85, 22, .42f, .30f, .13f, 1);
        AddLight(311, 78, 22, .42f, .30f, .13f, 1);
        AddLight(78, 150, 58, .34f, .34f, .30f, .7f);
        AddLight(403, 150, 60, .02f, .06f, .16f, 1);
        AddLight(456, 170, 26, .36f, .28f, .16f, 1);
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++) fire[y * W + x] = Falloff(x - 240 * K, y - 196 * K, 92 * K, 1);
    }

    static byte[] Load(string name, out int w, out int h)
    {
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name + ".png"))
        using (var src = new Bitmap(stream))
        using (var bmp = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb))
        {
            using (var g = Graphics.FromImage(bmp)) g.DrawImage(src, new Rectangle(0, 0, src.Width, src.Height));
            w = bmp.Width; h = bmp.Height;
            var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            var bytes = new byte[w * h * 4];
            for (int y = 0; y < h; y++) Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), bytes, y * w * 4, w * 4);
            bmp.UnlockBits(data);
            return bytes;
        }
    }

    static float Falloff(float dx, float dy, float r, float sy)
    {
        float q = (dx * dx + dy * sy * dy * sy) / (r * r);
        return (float)(1.0 / (1.0 + Math.Pow(q, 1.6)));
    }

    void AddLight(float cx, float cy, float r, float red, float green, float blue, float sy)
    {
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float f = Falloff(x - cx * K, y - cy * K, r * K, sy);
                int i = (y * W + x) * 3;
                lit[i] += f * blue; lit[i + 1] += f * green; lit[i + 2] += f * red;
            }
    }

    // ---------------------------------------------------------------- drawing primitives (canvas pixels)
    void Put(int x, int y, Color c, int alpha)
    {
        if (x < 0 || y < 0 || x >= W || y >= H) return;
        if (behindStockings && mask[(y * W + x) * 4 + 3] != 0) return;
        if (behindCat && catCover != null && catCover[y * W + x]) return;
        int i = (y * W + x) * 3;
        float t = alpha / 255f;
        a[i] += (c.B - a[i]) * t; a[i + 1] += (c.G - a[i + 1]) * t; a[i + 2] += (c.R - a[i + 2]) * t;
    }

    void Box(int x0, int y0, int x1, int y1, Color c)
    {
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++) Put(x, y, c, 255);
    }

    void Disc(double cx, double cy, double r, Color c, int alpha)
    {
        for (int y = (int)(cy - r); y <= (int)(cy + r + 1); y++)
            for (int x = (int)(cx - r); x <= (int)(cx + r + 1); x++)
                if ((x - cx) * (x - cx) + (y - cy) * (y - cy) <= r * r + .4) Put(x, y, c, alpha);
    }

    // Filled polygon; points are x,y pairs in layout units
    void Poly(Color c, params double[] p)
    {
        int n = p.Length / 2;
        double minY = 1e9, maxY = -1e9;
        for (int i = 0; i < n; i++) { minY = Math.Min(minY, p[i * 2 + 1] * K); maxY = Math.Max(maxY, p[i * 2 + 1] * K); }
        var xs = new double[n];
        for (int y = (int)Math.Floor(minY); y <= (int)Math.Ceiling(maxY); y++)
        {
            int m = 0;
            double sy = y + .01;
            for (int i = 0; i < n; i++)
            {
                double x0 = p[i * 2] * K, y0 = p[i * 2 + 1] * K, x1 = p[(i + 1) % n * 2] * K, y1 = p[(i + 1) % n * 2 + 1] * K;
                if ((y0 <= sy && y1 > sy) || (y1 <= sy && y0 > sy)) xs[m++] = x0 + (sy - y0) / (y1 - y0) * (x1 - x0);
            }
            Array.Sort(xs, 0, m);
            for (int i = 0; i + 1 < m; i += 2)
                for (int x = (int)Math.Round(xs[i]); x <= (int)Math.Round(xs[i + 1]); x++) Put(x, y, c, 255);
        }
    }

    static int Px(double v) { return (int)Math.Round(v * K); }

    void Over(byte[] layer)
    {
        for (int i = 0, j = 0; i < W * H * 4; i += 4, j += 3)
        {
            int al = layer[i + 3];
            if (al == 0) continue;
            float t = al / 255f;
            a[j] += (layer[i] - a[j]) * t; a[j + 1] += (layer[i + 1] - a[j + 1]) * t; a[j + 2] += (layer[i + 2] - a[j + 2]) * t;
        }
    }

    void Bloom(double cx, double cy, double r, float red, float green, float blue)
    {
        float px = (float)cx * K, py = (float)cy * K, pr = (float)r * K;
        int reach = (int)(pr * 2.6f);
        for (int y = Math.Max(0, (int)py - reach); y < Math.Min(H, (int)py + reach); y++)
            for (int x = Math.Max(0, (int)px - reach); x < Math.Min(W, (int)px + reach); x++)
            {
                float f = (float)Math.Exp(-((x - px) * (x - px) + (y - py) * (y - py)) / (pr * pr));
                int i = (y * W + x) * 3;
                a[i] += f * blue; a[i + 1] += f * green; a[i + 2] += f * red;
            }
    }

    // A line in layout units, painted into the unlit room picture (used by the clock)
    void RoomLine(double x0, double y0, double x1, double y1, Color c, int width)
    {
        double ax = x0 * K, ay = y0 * K, bx = x1 * K, by = y1 * K;
        int steps = (int)Math.Max(Math.Abs(bx - ax), Math.Abs(by - ay)) * 2 + 1;
        for (int s = 0; s <= steps; s++)
        {
            int x = (int)Math.Round(ax + (bx - ax) * s / steps), y = (int)Math.Round(ay + (by - ay) * s / steps);
            for (int oy = 0; oy < width; oy++)
                for (int ox = 0; ox < width; ox++) RoomDot(x + ox, y + oy, c);
        }
    }

    void RoomDot(int x, int y, Color c)
    {
        x += shiftX; y += shiftY;
        if (x < 0 || y < 0 || x >= W || y >= H) return;
        if (marking) catCover[y * W + x] = true;
        int i = (y * W + x) * 4;
        room[i] = c.B; room[i + 1] = c.G; room[i + 2] = c.R;
    }

    void Flame(double cx, double by, double w, double h, Color c, double phase)
    {
        h *= .86 + rnd.NextDouble() * .26;
        var p = new double[34];
        int n = 0;
        p[n++] = cx - w; p[n++] = by;
        for (int i = 1; i < 8; i++)
        {
            double t = i / 8.0;
            p[n++] = cx - w * Math.Pow(1 - t, .7) + Jitter(2) + Math.Sin(t * 7 + cx - phase) * 3 * t;
            p[n++] = by - h * t;
        }
        p[n++] = cx + Jitter(3); p[n++] = by - h - 3;
        for (int i = 7; i > 0; i--)
        {
            double t = i / 8.0;
            p[n++] = cx + w * Math.Pow(1 - t, .7) + Jitter(2) + Math.Sin(t * 7 + cx - phase) * 3 * t;
            p[n++] = by - h * t;
        }
        p[n++] = cx + w; p[n++] = by;
        Poly(c, p);
    }

    double Jitter(double range) { return (rnd.NextDouble() * 2 - 1) * range; }

    // ---------------------------------------------------------------- one frame
    // t: seconds since start; santaT: 0..1 while Santa is crossing, otherwise negative
    public void Render(double t, DateTime now, Day day, double santaT, bool playing, double mouseT)
    {
        // flames change 12 times a second, so they flicker rather than shimmer
        int tick = (int)(t * 12);
        bool special = day != Day.Ordinary;
        int breathing = Math.Sin(t * Tau / 4) > 0 ? 1 : 0;
        bool presents = day == Day.Christmas;   // the cat and mouse open theirs
        Buffer.BlockCopy(rooms[presents ? 4 : (special ? 2 : 0) + breathing], 0, room, 0, room.Length);

        // pendulum and clock hands
        double swing = .34 * Math.Sin(t * Tau / 2);
        double bx = 240 + 11 * Math.Sin(swing), by = 89 + 10 * Math.Cos(swing);
        RoomLine(240, 89, bx, by, Color.FromArgb(200, 160, 70), 1);
        for (int y = -5; y <= 5; y++)
            for (int x = -5; x <= 5; x++)
                if (x * x + y * y <= 22) RoomDot(Px(bx) + x, Px(by) + y, Color.FromArgb(236, 190, 80));
        Hand((now.Hour % 12 + now.Minute / 60.0) * Tau / 12, 6, Color.FromArgb(30, 20, 20), 2);
        Hand((now.Minute + now.Second / 60.0) * Tau / 60, 9, Color.FromArgb(30, 20, 20), 2);
        Hand(now.Second * Tau / 60, 10, Color.FromArgb(200, 40, 30), 1);

        double step = Math.Max(0, Math.Min(.25, t - lastTime));
        lastTime = t;
        if (playing) spin += step;
        MusicBox(spin);
        if (catCover != null) Array.Clear(catCover, 0, catCover.Length);
        if (presents)
        {
            MouseDoor(true);
            CheeseMouse(t);
            PlayfulCat(t);
        }
        else
        {
            double mx, my;
            int facing;
            bool running;
            bool mouseOut = MousePath(mouseT, out mx, out my, out facing, out running);
            MouseDoor(mouseT >= 0 && mouseT < MouseVisit - .1);
            CatEyes(t, step, mouseOut, mx);
            if (mouseOut) Mouse(mx, my, facing, running, mouseT);
        }

        rnd = new Random(1000 + tick);
        float fl = (float)(1 + .05 * Math.Sin(t * Tau * 1.25) + .035 * Math.Sin(t * Tau * 2.75 + 1) + Jitter(.02));
        for (int i = 0; i < W * H; i++)
        {
            float f = fire[i] * fl;
            int j = i * 3, k = i * 4;
            a[j] = room[k] * Math.Min(lit[j] + .30f * f, 1.35f);
            a[j + 1] = room[k + 1] * Math.Min(lit[j + 1] + .62f * f, 1.35f);
            a[j + 2] = room[k + 2] * Math.Min(lit[j + 2] + 1.0f * f, 1.35f);
        }

        // ---- fire (the stockings hang in front of it)
        behindStockings = true;
        double phase = t * Tau * 1.5;
        Color red = Color.FromArgb(214, 66, 22), orange = Color.FromArgb(250, 140, 30), yellow = Color.FromArgb(255, 222, 90);
        Flame(224, 202, 9, 24, red, phase); Flame(240, 202, 14, 40, red, phase); Flame(256, 202, 10, 30, red, phase);
        Flame(232, 202, 8, 30, red, phase); Flame(250, 202, 7, 22, red, phase);
        Flame(226, 202, 6, 16, orange, phase); Flame(240, 202, 9, 28, orange, phase); Flame(255, 202, 6, 20, orange, phase);
        Flame(230, 202, 4, 10, yellow, phase); Flame(241, 202, 5, 17, yellow, phase); Flame(252, 202, 3, 10, yellow, phase);
        Flame(241, 202, 2, 8, Color.FromArgb(255, 250, 200), phase);
        for (int i = 0; i < 14; i++) Put(Px(rnd.Next(216, 266)), Px(rnd.Next(156, 182)), Color.FromArgb(255, 170, 60), 255);
        for (int x = 214; x < 268; x += 3)
            Put(Px(x + rnd.Next(2)), Px(207 + rnd.Next(3)), rnd.Next(2) == 0 ? Color.FromArgb(255, 120, 30) : Color.FromArgb(220, 60, 20), 255);

        behindStockings = false;

        // ---- candles
        int[] cx = { 168, 180, 296, 308 }, ch = { 22, 15, 15, 22 };
        for (int i = 0; i < 4; i++)
        {
            double x = cx[i], h = ch[i];
            double j = new double[] { -.8, 0, 0, .8 }[rnd.Next(4)];
            Poly(Color.FromArgb(255, 166, 44), x + 3 + j, 95 - h + rnd.Next(2), x + 6, 101 - h, x + 4, 104 - h, x + 2, 104 - h, x, 101 - h);
            Box(Px(x + 3), Px(99 - h), Px(x + 3), Px(103 - h), Color.FromArgb(255, 246, 190));
        }

        Over(back);
        Smoke(t);
        CabinLights(t);
        if (santaT >= 0) Santa(santaT);
        Snow(t);
        Over(front);
        TreeLights(t);
        if (!special) Steam(t);
        Notes(step, playing);

        // ---- glows
        Bloom(240, 184, 28, 70, 32, 4);
        for (int i = 0; i < 4; i++) Bloom(cx[i] + 3, 99 - ch[i], 7, 95, 62, 20);
        for (int i = 0; i < Lights.GetLength(0); i++)
        {
            Color c = LightColors[i % 5];
            float s = Lit(t, i) ? .38f : .05f;
            Bloom(Lights[i, 0] + .5, Lights[i, 1] + 1, 4.5, c.R * s, c.G * s, c.B * s);
        }
        Bloom(78, 34, 13, 80, 60, 14);
        Bloom(427, 71, 13, 36, 40, 50);

        // ---- ordered dither, for the pixel art look
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                int i = (y * W + x) * 3;
                float d = Bayer[(y & 3) * 4 + (x & 3)] / 16f;
                Pixels[y * W + x] = unchecked((int)0xFF000000) | (Step(a[i + 2], d) << 16) | (Step(a[i + 1], d) << 8) | Step(a[i], d);
            }
    }

    static int Step(float v, float d)
    {
        int q = (int)(v / 8f + d) * 8;
        return q < 0 ? 0 : q > 255 ? 255 : q;
    }

    void Hand(double angle, double length, Color c, int width)
    {
        RoomLine(240, 74, 240 + length * Math.Sin(angle), 74 - length * Math.Cos(angle), c, width);
    }

    void Smoke(double t)
    {
        const int X = 545, Y = 158;
        for (int i = 0; i < 7; i++)
        {
            double ph = (t / 4 + i / 7.0) % 1;
            Disc(X + 34 + 9 * ph + 2.5 * Math.Sin(ph * 9 + i), Y - 20 - 30 * ph, 1 + 3 * ph,
                 Color.FromArgb(188, 196, 222), (int)(170 * (1 - ph)));
        }
    }

    void CabinLights(double t)
    {
        const int X = 545, Y = 158;
        Color[] c = { Color.FromArgb(255, 80, 70), Color.FromArgb(90, 240, 120), Color.FromArgb(110, 170, 255), Color.FromArgb(255, 214, 80) };
        for (int i = 0, dx = 2; dx < 42; i++, dx += 4)
        {
            int yy = Y + 2 - (int)Math.Round(15 * (1 - Math.Abs(dx - 21) / 21.0)) + 1;
            if ((i + (int)(t * 2)) % 4 != 0) Box(X + dx, yy, X + dx, yy + 1, c[i % 4]);
        }
    }

    void Santa(double s)
    {
        // from left of the window to right of it, clipped to the glass
        int left = Px(356), top = Px(52), right = Px(451) - 1, bottom = Px(149) - 1;
        int ox = (int)Math.Round((356 - 60 + s * 158) * K);
        int oy = (int)Math.Round((74 - 10 * Math.Sin(s * Math.PI)) * K) - 10;
        for (int y = 0; y < santaH; y++)
            for (int x = 0; x < santaW; x++)
            {
                int i = (y * santaW + x) * 4, px = ox + x, py = oy + y;
                if (santa[i + 3] == 0 || px < left || px > right || py < top || py > bottom) continue;
                Put(px, py, Color.FromArgb(santa[i + 2], santa[i + 1], santa[i]), santa[i + 3]);
            }
    }

    void Snow(double t)
    {
        Color white = Color.FromArgb(236, 242, 255);
        for (int i = 0; i < snow.Length; i++)
        {
            Flake f = snow[i];
            double y = 52 + (f.Y + f.Speed * 96 * t / 4) % 96;
            double x = f.X + 1.5 * Math.Sin(t * Tau / 4 * f.Speed + i);
            x = Math.Max(356, Math.Min(x, 449));
            Put(Px(x), Px(y), white, 255);
            if (f.Big) Put(Px(x + 1), Px(y), white, 255);
        }
    }

    // ---------------------------------------------------------------- the music box
    const int BoxX = 608;          // middle of the box, in canvas pixels
    double spin, lastTime, nextNote;
    struct Note { public double Age; public int Side, Shape; }
    readonly System.Collections.Generic.List<Note> notes = new System.Collections.Generic.List<Note>();
    int noteCount;

    void Fill(int x0, int y0, int x1, int y1, Color c)
    {
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++) RoomDot(x, y, c);
    }

    void Oval(double cx, double cy, double rx, double ry, Color c)
    {
        for (int y = (int)(cy - ry); y <= (int)Math.Ceiling(cy + ry); y++)
            for (int x = (int)(cx - rx); x <= (int)Math.Ceiling(cx + rx); x++)
            {
                double dx = (x - cx) / (rx + .3), dy = (y - cy) / (ry + .3);
                if (dx * dx + dy * dy <= 1) RoomDot(x, y, c);
            }
    }

    void MusicBox(double turned)
    {
        Color edge = Color.FromArgb(34, 16, 12), wood = Color.FromArgb(150, 62, 40), light = Color.FromArgb(196, 98, 58),
              dark = Color.FromArgb(104, 40, 28), gold = Color.FromArgb(240, 196, 80), shine = Color.FromArgb(255, 236, 160);
        // the box
        Fill(BoxX - 22, 231, BoxX + 22, 252, edge);
        Fill(BoxX - 21, 232, BoxX + 21, 236, light);
        Fill(BoxX - 21, 237, BoxX + 21, 251, wood);
        Fill(BoxX + 12, 237, BoxX + 21, 251, dark);
        Fill(BoxX - 21, 237, BoxX + 21, 237, gold);
        Fill(BoxX - 21, 249, BoxX + 21, 249, gold);
        for (int x = -15; x <= 15; x += 10) { Fill(BoxX + x - 1, 243, BoxX + x + 1, 243, gold); Fill(BoxX + x, 242, BoxX + x, 244, gold); }
        // winding crank, turning with the music
        double wind = turned * Tau / 2;
        int hx = BoxX + 25 + (int)Math.Round(3 * Math.Cos(wind)), hy = 243 + (int)Math.Round(4 * Math.Sin(wind));
        Fill(BoxX + 23, 242, BoxX + 25, 244, gold);
        Fill(Math.Min(BoxX + 25, hx), Math.Min(243, hy), Math.Max(BoxX + 25, hx), Math.Max(243, hy), gold);
        Oval(hx, hy, 1.5, 1.5, shine);
        // turntable
        Oval(BoxX, 231, 16, 3.5, edge);
        Oval(BoxX, 230, 15, 3, gold);
        for (int i = 0; i < 6; i++)
        {
            double at = turned * Tau / 6 + i * Tau / 6;
            RoomDot(BoxX + (int)Math.Round(12 * Math.Sin(at)), 230 + (int)Math.Round(2.2 * Math.Cos(at)), shine);
        }
        Santa3D(turned * Tau / 6, edge);
    }

    // Santa turning on the spot: whatever is on his far side is drawn first
    void Santa3D(double angle, Color edge)
    {
        double side = Math.Sin(angle), facing = Math.Cos(angle);
        Color suit = Color.FromArgb(214, 40, 44), shade = Color.FromArgb(150, 22, 34), fur = Color.FromArgb(248, 246, 240),
              skin = Color.FromArgb(244, 184, 148), black = Color.FromArgb(36, 28, 34), sack = Color.FromArgb(128, 92, 52),
              gold = Color.FromArgb(250, 206, 80), green = Color.FromArgb(50, 130, 70);
        int x = BoxX;
        double sackX = x - 9 * side;
        if (facing >= 0) Sack(sackX, sack, edge, green);
        // boots
        double foot = 4 * facing;
        Oval(x - foot + 2 * side, 226, 3, 2, black);
        Oval(x + foot + 2 * side, 226, 3, 2, black);
        // body
        Oval(x, 216, 10, 9.5, edge);
        Oval(x, 216, 9, 8.5, suit);
        Oval(x + 4, 217, 4, 6, shade);
        Fill(x - 8, 219, x + 8, 221, black);
        Fill(x - 7, 224, x + 7, 224, fur);
        if (facing > -.25)
        {
            int bx = x + (int)Math.Round(8 * side);
            Fill(bx - 2, 219, bx + 2, 221, gold);
            Fill(bx - 1, 212, bx, 218, fur);
        }
        // arms swing round his sides
        foreach (int hand in new int[] { -1, 1 })
        {
            double ax = x + hand * 10 * facing;
            Oval(ax, 214, 2.8, 4.5, edge);
            Oval(ax, 214, 2, 4, shade);
            Oval(ax, 219, 2, 2, fur);
        }
        // head, face and beard
        Oval(x, 205, 6.5, 6, edge);
        Oval(x, 205, 5.5, 5, facing > 0 ? skin : fur);
        if (facing > -.35)
        {
            double f = x + 4.5 * side;
            double wide = 2.5 + 3 * Math.Max(0, facing);
            Oval(f, 204, wide * .8, 3, skin);
            Oval(f, 209.5, wide, 3.5, fur);
            RoomDot((int)Math.Round(f - 2 * Math.Max(.3, facing)), 203, black);
            RoomDot((int)Math.Round(f + 2 * Math.Max(.3, facing)), 203, black);
            Oval(f, 206, 1, 1, Color.FromArgb(236, 120, 110));
        }
        // hat, flopping to one side as he turns
        Fill(x - 7, 199, x + 7, 201, fur);
        double tip = 7 * facing;
        for (int i = 0; i < 8; i++)
        {
            double u = i / 7.0;
            int mid = x + (int)Math.Round(tip * u * u);
            int half = (int)Math.Round(5.5 * (1 - u) + .8);
            Fill(mid - half, 198 - i, mid + half, 198 - i, suit);
        }
        Oval(x + tip, 190, 2, 2, fur);
        if (facing < 0) Sack(sackX, sack, edge, green);
    }

    void Sack(double cx, Color sack, Color edge, Color tie)
    {
        Oval(cx, 215, 7.5, 8, edge);
        Oval(cx, 215, 6.5, 7, sack);
        Oval(cx - 2, 212, 2, 2.5, Color.FromArgb(160, 120, 72));
        Fill((int)cx - 2, 206, (int)cx + 2, 208, tie);
    }

    void Notes(double step, bool playing)
    {
        const double life = 3.2;
        for (int i = notes.Count - 1; i >= 0; i--)
        {
            Note n = notes[i];
            n.Age += step;
            if (n.Age >= life) notes.RemoveAt(i); else notes[i] = n;
        }
        if (playing)
        {
            nextNote -= step;
            if (nextNote <= 0)
            {
                notes.Add(new Note { Side = noteCount % 2 == 0 ? -1 : 1, Shape = noteCount % 3 == 2 ? 1 : 0 });
                noteCount++;
                nextNote = .8;
            }
        }
        Color[] tint = { Color.FromArgb(255, 224, 120), Color.FromArgb(150, 220, 255), Color.FromArgb(255, 160, 190) };
        foreach (Note n in notes)
        {
            double u = n.Age / life;
            int x = (int)Math.Round(BoxX + n.Side * (13 + 9 * u) + 4 * Math.Sin(n.Age * 3 + n.Side));
            int y = (int)Math.Round(206 - 66 * u);
            int al = (int)(255 * Math.Min(1, n.Age * 3) * Math.Min(1, (1 - u) * 2.2));
            DrawNote(x + 1, y + 1, n.Shape, Color.FromArgb(20, 12, 30), al * 3 / 4);
            DrawNote(x, y, n.Shape, tint[(n.Shape + (n.Side + 1) / 2) % 3], al);
        }
    }

    void DrawNote(int x, int y, int shape, Color c, int alpha)
    {
        string[] one = { "...##.", "...#.#", "...#..", "...#..", "...#..", ".###..", "####..", ".##..." };
        string[] two = { "..######", "..######", "..#....#", "..#....#", "..#....#", "###..###", "###..###" };
        string[] art = shape == 0 ? one : two;
        for (int r = 0; r < art.Length; r++)
            for (int k = 0; k < art[r].Length; k++)
                if (art[r][k] == '#') Put(x + k - 3, y + r - 4, c, alpha);
    }

    // ---------------------------------------------------------------- the mouse and the cat
    public const double MouseVisit = 16.6;   // seconds from door opening to door closing

    // when, x, y (canvas pixels): out of the door, past the cat, over to the presents and home again
    static readonly double[,] Route = {
        { .7, 476, 279 }, { 2.0, 476, 281 }, { 2.9, 508, 318 }, { 3.7, 500, 349 }, { 4.9, 438, 351 }, { 7.6, 438, 351 },
        { 9.4, 232, 347 }, { 11.4, 232, 347 }, { 14.0, 498, 350 }, { 15.0, 506, 316 }, { 15.9, 476, 279 } };

    static bool MousePath(double t, out double x, out double y, out int facing, out bool running)
    {
        x = 0; y = 0; facing = 1; running = false;
        int last = Route.GetLength(0) - 1;
        if (t < Route[0, 0] || t >= Route[last, 0]) return false;
        for (int i = 0; i < last; i++)
        {
            double dx = Route[i + 1, 1] - Route[i, 1];
            if (Math.Abs(dx) > 1) facing = dx > 0 ? 1 : -1;
            if (t >= Route[i + 1, 0]) continue;
            double u = (t - Route[i, 0]) / (Route[i + 1, 0] - Route[i, 0]);
            u = u * u * (3 - 2 * u);   // quick start, soft stop
            x = Route[i, 1] + dx * u;
            y = Route[i, 2] + (Route[i + 1, 2] - Route[i, 2]) * u;
            running = Math.Abs(dx) + Math.Abs(Route[i + 1, 2] - Route[i, 2]) > 4;
            break;
        }
        return true;
    }

    void MouseDoor(bool open)
    {
        Color edge = Color.FromArgb(40, 20, 12), frame = Color.FromArgb(206, 146, 84), wood = Color.FromArgb(150, 90, 50),
              gap = Color.FromArgb(14, 6, 8), gold = Color.FromArgb(250, 210, 90);
        const int X = 476;
        // arched frame
        Oval(X, 266, 13, 11, edge); Fill(X - 13, 266, X + 13, 280, edge);
        Oval(X, 266, 11.5, 9.5, frame); Fill(X - 11, 266, X + 11, 280, frame);
        Color inside = open ? gap : wood;
        Oval(X, 267, 9, 8, inside); Fill(X - 9, 267, X + 9, 280, inside);
        if (open)
        {
            // the door itself, swung back to one side
            Fill(X - 17, 262, X - 12, 280, edge);
            Fill(X - 16, 263, X - 13, 279, wood);
        }
        else
        {
            for (int px = X - 4; px <= X + 4; px += 4) Fill(px, 261, px, 280, Color.FromArgb(112, 64, 36));
            Oval(X, 267, 3.5, 3.5, Color.FromArgb(52, 130, 66));      // tiny wreath
            Oval(X, 267, 1.5, 1.5, wood);
            RoomDot(X, 270, Color.FromArgb(230, 50, 50));
            Fill(X + 5, 272, X + 6, 273, gold);                       // knob
        }
        Fill(X - 13, 281, X + 13, 282, Color.FromArgb(120, 76, 44));  // step
    }

    void Mouse(double x, double y, int face, bool running, double t)
    {
        // a little smaller at the back of the room than at the front
        double k = .8 + .45 * Math.Max(0, Math.Min(1, (y - 280) / 70));
        bool atDoor = y < 284;
        Color edge = Color.FromArgb(44, 34, 38), fur = Color.FromArgb(176, 160, 158), belly = Color.FromArgb(218, 204, 198),
              pink = Color.FromArgb(240, 156, 160), black = Color.FromArgb(20, 14, 18);
        double cy = y - 6 * k;
        if (running) cy -= Math.Abs(Math.Sin(t * 22)) * 1.5;
        if (!atDoor)
        {
            // shadow and tail
            Oval(x, y + 1, 11 * k, 2, Color.FromArgb(60, 30, 26));
            for (int i = 0; i < 18; i++)
            {
                double u = i / 17.0;
                double tx = x - face * (9 + 14 * u) * k;
                double ty = cy + 3 * k + Math.Sin(u * 5 - t * (running ? 14 : 3)) * 2.5 * u * k - 3 * u * u * k;
                Fill((int)Math.Round(tx), (int)Math.Round(ty), (int)Math.Round(tx) + 1, (int)Math.Round(ty) + 1, pink);
            }
            // feet, scampering
            int stride = running && Math.Sin(t * 22) > 0 ? 2 : 0;
            Oval(x - face * (5 - stride) * k, y - 1, 2 * k, 1.5, pink);
            Oval(x + face * (5 - stride) * k, y - 1, 2 * k, 1.5, pink);
            // body
            Oval(x - face * 2 * k, cy, 9.5 * k, 6.5 * k, edge);
            Oval(x - face * 2 * k, cy, 8.5 * k, 5.5 * k, fur);
            Oval(x - face * 1 * k, cy + 2.5 * k, 6 * k, 2.5 * k, belly);
        }
        // head, with a twitching nose
        double hx = x + face * 8 * k, hy = cy - 1 * k;
        if (atDoor) hx = x + face * 2;
        Oval(hx, hy, 6 * k, 5 * k, edge);
        Oval(hx, hy, 5 * k, 4 * k, fur);
        double twitch = !running && Math.Sin(t * 16) > 0 ? 1 : 0;
        Oval(hx + face * 5 * k, hy + 1 * k - twitch, 3 * k, 2.2 * k, fur);
        Oval(hx + face * 7.5 * k, hy + 1 * k - twitch, 1.3, 1.3, pink);
        Oval(hx - face * 2 * k, hy - 5 * k, 3.6 * k, 3.6 * k, edge);
        Oval(hx - face * 2 * k, hy - 5 * k, 2.8 * k, 2.8 * k, fur);
        Oval(hx - face * 2 * k, hy - 5 * k, 1.6 * k, 1.6 * k, pink);
        Fill((int)Math.Round(hx + face * 2 * k), (int)Math.Round(hy - 1.5 * k), (int)Math.Round(hx + face * 2 * k) + 1, (int)Math.Round(hy - 1.5 * k) + 1, black);
    }

    double eyes;   // 0 closed .. 1 wide open

    // the cat is drawn asleep; open eyes are painted over the closed ones
    void CatEyes(double t, double step, bool mouseOut, double mouseX)
    {
        eyes = Math.Max(0, Math.Min(1, eyes + step * (mouseOut ? 1.6 : -.6)));
        double open = eyes;
        if (open > .9 && (t % 4.3) < .14) open = 0;   // blink
        if (open < .2) return;
        Color lid = Color.FromArgb(120, 66, 26), iris = Color.FromArgb(196, 232, 90), black = Color.FromArgb(20, 16, 10);
        int look = mouseOut ? (mouseX < 390 ? -1 : mouseX > 450 ? 1 : 0) : 0;
        int tall = open > .6 ? 3 : 1;
        foreach (int ex in new int[] { 413, 429 })
        {
            Oval(ex, 321, 4.5, tall + .8, lid);
            Oval(ex, 321, 3.5, tall, iris);
            Fill(ex + look * 2, 321 - tall + 1, ex + look * 2 + 1, 321 + tall - 1, black);
            if (tall > 1) RoomDot(ex + look * 2, 320, Color.White);
        }
    }

    // ---------------------------------------------------------------- Christmas Day presents
    void PixelLine(double x0, double y0, double x1, double y1, Color c, int width)
    {
        int steps = (int)Math.Max(Math.Abs(x1 - x0), Math.Abs(y1 - y0)) * 2 + 1;
        for (int s = 0; s <= steps; s++)
        {
            int x = (int)Math.Round(x0 + (x1 - x0) * s / steps), y = (int)Math.Round(y0 + (y1 - y0) * s / steps);
            for (int oy = 0; oy < width; oy++)
                for (int ox = 0; ox < width; ox++) RoomDot(x + ox, y + oy, c);
        }
    }

    void Triangle(double ax, double ay, double bx, double by, double cx, double cy, Color c)
    {
        for (int i = 0; i <= 30; i++)
            PixelLine(ax + (bx - ax) * i / 30.0, ay + (by - ay) * i / 30.0, cx, cy, c, 1);
    }

    // sitting up by his door, nibbling a wedge of cheese
    void CheeseMouse(double t)
    {
        Color edge = Color.FromArgb(44, 34, 38), fur = Color.FromArgb(176, 160, 158), belly = Color.FromArgb(218, 204, 198),
              pink = Color.FromArgb(240, 156, 160), black = Color.FromArgb(20, 14, 18), cheese = Color.FromArgb(255, 208, 64),
              rind = Color.FromArgb(206, 140, 30), hole = Color.FromArgb(216, 156, 36);
        const int X = 512, Y = 285;
        bool chewing = (t % 3.4) < 2.3;                        // nibble, then pause
        int bob = chewing && Math.Sin(t * 15) > 0 ? 1 : 0;
        Oval(X, Y + 1, 14, 2, Color.FromArgb(60, 30, 26));
        for (int i = 0; i < 18; i++)                           // tail
        {
            double u = i / 17.0;
            int tx = (int)Math.Round(X + 5 + 14 * u), ty = (int)Math.Round(Y - 2 - Math.Sin(u * 3.1) * (2 + 2 * Math.Sin(t * 2)));
            Fill(tx, ty, tx + 1, ty + 1, pink);
        }
        Oval(X + 2, Y - 8, 8, 9, edge);                        // body, upright
        Oval(X + 2, Y - 8, 7, 8, fur);
        Oval(X - 1, Y - 7, 4, 5.5, belly);
        Oval(X - 3, Y - 1, 3, 1.5, pink);
        Oval(X + 4, Y - 1, 3, 1.5, pink);
        int hx = X - 1, hy = Y - 19 + bob;
        Oval(hx + 7, hy - 7, 4.5, 4.5, edge); Oval(hx + 7, hy - 7, 3.5, 3.5, fur); Oval(hx + 7, hy - 7, 2, 2, pink);
        Oval(hx, hy, 7, 6, edge); Oval(hx, hy, 6, 5, fur);
        Oval(hx - 5, hy + 2, 3.5, 2.6, fur);
        Oval(hx - 8, hy + 2, 1.3, 1.3, pink);
        Oval(hx + 1, hy - 8, 4.5, 4.5, edge); Oval(hx + 1, hy - 8, 3.5, 3.5, fur); Oval(hx + 1, hy - 8, 2, 2, pink);
        if (chewing) Fill(hx - 2, hy - 1, hx - 1, hy - 1, black);      // happy closed eye
        else Fill(hx - 2, hy - 2, hx - 1, hy - 1, black);
        // the cheese, held up to his mouth
        int kx = X - 9, ky = Y - 10 + bob;
        Triangle(kx - 11, ky + 1, kx + 4, ky - 7, kx + 4, ky + 3, edge);
        Triangle(kx - 9, ky + 1, kx + 3, ky - 5, kx + 3, ky + 2, cheese);
        Fill(kx - 9, ky + 2, kx + 4, ky + 5, edge);
        Fill(kx - 8, ky + 2, kx + 3, ky + 4, rind);
        Oval(kx - 2, ky, 1.3, 1.3, hole); Oval(kx + 1, ky - 3, 1, 1, hole); Oval(kx - 1, ky + 3, 1, 1, cheese);
        Oval(X - 6, Y - 7 + bob, 2.2, 2, pink);                // paws
        Oval(X - 3, Y - 8 + bob, 2.2, 2, pink);
        if (chewing)                                           // crumbs
            for (int i = 0; i < 3; i++)
            {
                double u = (t * 1.3 + i / 3.0) % 1;
                RoomDot(X - 12 - i * 3, (int)(Y - 8 + 9 * u), cheese);
            }
    }

    // sitting on his rug, patting a ball of yarn from paw to paw
    void YarnCat(double t, bool loose)
    {
        Color edge = Color.FromArgb(96, 46, 22), fur = Color.FromArgb(226, 138, 54), dark = Color.FromArgb(168, 90, 34),
              light = Color.FromArgb(246, 198, 132), pink = Color.FromArgb(236, 150, 140), black = Color.FromArgb(20, 16, 10),
              iris = Color.FromArgb(196, 232, 90), white = Color.FromArgb(250, 240, 224);
        const int X = 432;
        double swing = Math.Sin(t * Math.PI / .9);                     // -1 left paw .. 1 right paw
        double ball = 21 * Math.Sin(swing * Math.PI / 2);
        double hopL = Math.Max(0, -swing - .55) / .45, hopR = Math.Max(0, swing - .55) / .45;
        int lean = (int)Math.Round(swing * 2.5);

        Oval(X, 343, 30, 4, Color.FromArgb(70, 24, 28));               // shadow
        // tail, swishing
        for (int i = 0; i <= 30; i++)
        {
            double u = i / 30.0;
            double tx = X + 16 + 28 * u, ty = 337 - 22 * u * u + Math.Sin(t * 2.2) * 6 * u * u;
            Oval(tx, ty, 5, 4.5, edge);
        }
        for (int i = 0; i <= 30; i++)
        {
            double u = i / 30.0;
            double tx = X + 16 + 28 * u, ty = 337 - 22 * u * u + Math.Sin(t * 2.2) * 6 * u * u;
            Oval(tx, ty, 3.8, 3.3, i > 25 ? white : (i / 4) % 2 == 0 ? fur : dark);
        }
        // haunches and body
        Oval(X - 16, 329, 13, 13, edge); Oval(X + 16, 329, 13, 13, edge);
        Oval(X, 318, 19, 24, edge);
        Oval(X - 16, 329, 12, 12, fur); Oval(X + 16, 329, 12, 12, fur);
        Oval(X, 318, 18, 23, fur);
        Oval(X, 320, 10, 16, light);
        for (int i = 0; i < 3; i++)
        {
            PixelLine(X - 27, 323 + i * 6, X - 20, 325 + i * 6, dark, 2);
            PixelLine(X + 26, 323 + i * 6, X + 19, 325 + i * 6, dark, 2);
        }
        // head
        int hx = X + lean, hy = 290;
        Triangle(hx - 18, hy - 4, hx - 15, hy - 24, hx - 3, hy - 12, edge);
        Triangle(hx + 18, hy - 4, hx + 15, hy - 24, hx + 3, hy - 12, edge);
        Triangle(hx - 16, hy - 5, hx - 14, hy - 21, hx - 5, hy - 12, fur);
        Triangle(hx + 16, hy - 5, hx + 14, hy - 21, hx + 5, hy - 12, fur);
        Triangle(hx - 13, hy - 9, hx - 13, hy - 18, hx - 7, hy - 12, pink);
        Triangle(hx + 13, hy - 9, hx + 13, hy - 18, hx + 7, hy - 12, pink);
        Oval(hx, hy, 19, 15, edge); Oval(hx, hy, 18, 14, fur);
        for (int i = -1; i <= 1; i++) PixelLine(hx + i * 5, hy - 13, hx + i * 4, hy - 8 + Math.Abs(i), dark, 2);
        Oval(hx, hy + 6, 9, 6, light);
        bool blink = (t % 4.1) < .14;
        int look = ball < -8 ? -1 : ball > 8 ? 1 : 0;
        foreach (int ex in new int[] { hx - 8, hx + 8 })
        {
            if (blink) { PixelLine(ex - 4, hy - 1, ex + 3, hy - 1, edge, 1); continue; }
            Oval(ex, hy - 1, 4.5, 4.5, edge); Oval(ex, hy - 1, 3.5, 3.5, iris);
            Oval(ex + look * 1.5, hy, 1.6, 2.5, black);
            RoomDot(ex + look - 1, hy - 3, Color.White);
        }
        Fill(hx - 2, hy + 3, hx + 1, hy + 4, pink);
        PixelLine(hx, hy + 5, hx, hy + 7, edge, 1);
        PixelLine(hx, hy + 7, hx - 3, hy + 9, edge, 1); PixelLine(hx, hy + 7, hx + 3, hy + 9, edge, 1);
        for (int i = 0; i < 2; i++)
        {
            PixelLine(hx - 9, hy + 5 + i * 3, hx - 25, hy + 3 + i * 5, white, 1);
            PixelLine(hx + 9, hy + 5 + i * 3, hx + 25, hy + 3 + i * 5, white, 1);
        }
        // the yarn, with a loose end, rolling between his paws
        Color yarn = Color.FromArgb(70, 180, 226), deep = Color.FromArgb(34, 110, 170), shine = Color.FromArgb(166, 226, 250);
        double bx = X + ball, by = 342, turn = ball / 8;
        for (int i = 0; loose && i < 34; i++)
        {
            double u = i / 33.0;
            double sx = bx + (X - 46 - bx) * u, sy = 348 + 3 * Math.Sin(u * 9 + turn);
            Fill((int)sx, (int)sy, (int)sx + 1, (int)sy, deep);
        }
        Oval(bx, by, 9, 9, edge); Oval(bx, by, 8, 8, yarn);
        for (int i = -1; i <= 1; i++)
        {
            double a = turn + i * .9;
            PixelLine(bx - 6.5 * Math.Cos(a), by - 6.5 * Math.Sin(a), bx + 6.5 * Math.Cos(a), by + 6.5 * Math.Sin(a), deep, 1);
        }
        Oval(bx - 3, by - 3, 2, 2, shine);
        // front legs; the paw on the ball's side reaches out and pats it
        Paw(X - 8, X - 24, hopL, edge, fur, light);
        Paw(X + 8, X + 24, hopR, edge, fur, light);
    }

    void Paw(double rest, double reach, double pat, Color edge, Color fur, Color light)
    {
        double px = rest + (reach - rest) * pat, py = 340 - 9 * Math.Sin(pat * Math.PI * .75);
        double top = rest + (reach - rest) * .15;
        for (int i = 0; i <= 14; i++) Oval(top + (px - top) * i / 14.0, 317 + (py - 317) * i / 14.0, 5.5, 5, edge);
        for (int i = 0; i <= 14; i++) Oval(top + (px - top) * i / 14.0, 317 + (py - 317) * i / 14.0, 4.5, 4, fur);
        Oval(px, py, 6, 4.5, edge); Oval(px, py, 5, 3.5, light);
        Fill((int)px - 2, (int)py + 1, (int)px - 2, (int)py + 2, edge);
        Fill((int)px + 1, (int)py + 1, (int)px + 1, (int)py + 2, edge);
    }

    // ---------------------------------------------------------------- the cat's Christmas game
    int shiftX, shiftY;
    bool[] catCover;          // where the cat is this frame, so tree lights don't shine through him
    bool marking, behindCat;

    // where he stops to play (middle of the cat, the floor under him) and for how long
    static readonly double[,] Spots = {
        { 432, 343, 7.2 }, { 300, 349, 3.6 }, { 62, 348, 3.6 }, { 238, 348, 1.8 },
        { 588, 346, 5.4 }, { 344, 350, 1.8 }, { 160, 349, 3.6 }, { 560, 348, 1.8 } };

    static double Smooth(double u)
    {
        u = Math.Max(0, Math.Min(1, u));
        return u * u * (3 - 2 * u);
    }

    static double ChaseTime(int i)
    {
        int j = (i + 1) % Spots.GetLength(0);
        return 1.3 + Math.Abs(Spots[j, 0] - Spots[i, 0]) / 170.0;
    }

    void PlayfulCat(double t)
    {
        int n = Spots.GetLength(0);
        double cycle = 0;
        for (int i = 0; i < n; i++) cycle += Spots[i, 2] + ChaseTime(i);
        double s = t % cycle;
        int at = 0;
        while (s >= Spots[at, 2] + ChaseTime(at)) { s -= Spots[at, 2] + ChaseTime(at); at++; }

        if (catCover == null) catCover = new bool[W * H];
        marking = true;
        if (s < Spots[at, 2])
        {
            shiftX = (int)Spots[at, 0] - 432;
            shiftY = (int)Spots[at, 1] - 343;
            YarnCat(s, true);
            shiftX = shiftY = 0;
        }
        else
        {
            int to = (at + 1) % n;
            double ax = Spots[at, 0], ay = Spots[at, 1], bx = Spots[to, 0], by = Spots[to, 1];
            double u = (s - Spots[at, 2]) / ChaseTime(at);
            int face = bx > ax ? 1 : -1;
            // the ball gets away first, bouncing; the cat follows and pounces on it
            double ub = 1 - Math.Pow(1 - Math.Min(1, u / .8), 2);
            double ballX = ax + (bx - ax) * ub;
            double high = Math.Min(70, 14 + Math.Abs(bx - ax) * .14);
            double hop = high * Math.Abs(Math.Sin(ub * Math.PI * 3)) * (1 - ub);
            double ballY = ay + (by - ay) * ub - 1 - hop;
            double v = Smooth((u - .14) / .86);
            double catX = ax + (bx - ax) * v, catY = ay + (by - ay) * v;
            double leap = u > .74 ? Math.Sin((u - .74) / .26 * Math.PI) * 26 : 0;
            marking = false;
            Strand(ax, ay + 4, ballX, ay + (by - ay) * ub + 4, t);
            marking = true;
            RunningCat(catX, catY - leap, catY, face, s * 3.1, leap > 3);
            Yarn(ballX, ballY, ballX / 8);
        }
        marking = false;
    }

    // the loose end the ball leaves behind it
    void Strand(double fromX, double fromY, double toX, double toY, double t)
    {
        double len = Math.Min(110, Math.Abs(toX - fromX));
        int dir = toX > fromX ? -1 : 1;
        for (int i = 0; i < (int)len; i++)
        {
            int x = (int)(toX + dir * i), y = (int)(toY + 2.5 * Math.Sin((toX + dir * i) / 9.0));
            Fill(x, y, x + 1, y, Color.FromArgb(34, 110, 170));
        }
    }

    void Yarn(double bx, double by, double turn)
    {
        Color edge = Color.FromArgb(96, 46, 22), yarn = Color.FromArgb(70, 180, 226),
              deep = Color.FromArgb(34, 110, 170), shine = Color.FromArgb(166, 226, 250);
        Oval(bx, by, 9, 9, edge); Oval(bx, by, 8, 8, yarn);
        for (int i = -1; i <= 1; i++)
        {
            double a = turn + i * .9;
            PixelLine(bx - 6.5 * Math.Cos(a), by - 6.5 * Math.Sin(a), bx + 6.5 * Math.Cos(a), by + 6.5 * Math.Sin(a), deep, 1);
        }
        Oval(bx - 3, by - 3, 2, 2, shine);
    }

    // side view, galloping; face is 1 for right and -1 for left
    void RunningCat(double x, double y, double floor, int face, double stride, bool leaping)
    {
        Color edge = Color.FromArgb(96, 46, 22), fur = Color.FromArgb(226, 138, 54), dark = Color.FromArgb(168, 90, 34),
              light = Color.FromArgb(246, 198, 132), pink = Color.FromArgb(236, 150, 140), black = Color.FromArgb(20, 16, 10),
              iris = Color.FromArgb(196, 232, 90), white = Color.FromArgb(250, 240, 224);
        double wave = Math.Sin(stride * Tau);
        double bob = leaping ? 0 : Math.Abs(wave) * 3;
        double cy = y - 21 - bob;
        Oval(x, floor + 2, 30, 3, Color.FromArgb(58, 30, 24));
        // tail, held high
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i <= 24; i++)
            {
                double u = i / 24.0;
                double tx = x - face * (22 + 16 * u - 8 * u * u), ty = cy - 2 - 28 * u + wave * 3 * u;
                if (pass == 0) Oval(tx, ty, 4.5, 4.5, edge);
                else Oval(tx, ty, 3.3, 3.3, i > 19 ? white : (i / 4) % 2 == 0 ? fur : dark);
            }
        double reach = leaping ? 14 : 11 * wave;
        Leg(x - face * 13, cy + 6, x - face * (13 + reach), y - (leaping ? 9 : Math.Max(0, -wave) * 7), edge, dark, light);
        Leg(x + face * 14, cy + 6, x + face * (14 + reach), y - (leaping ? 9 : Math.Max(0, wave) * 7), edge, dark, light);
        Oval(x, cy, 25, 13, edge); Oval(x, cy, 24, 12, fur);
        Oval(x + face * 4, cy + 6, 15, 5, light);
        for (int i = -2; i <= 1; i++) PixelLine(x + face * i * 8, cy - 11, x + face * (i * 8 + 3), cy - 3, dark, 2);
        Leg(x - face * 17, cy + 7, x - face * (17 - reach), y - (leaping ? 5 : Math.Max(0, wave) * 7), edge, fur, light);
        Leg(x + face * 18, cy + 7, x + face * (18 - reach), y - (leaping ? 5 : Math.Max(0, -wave) * 7), edge, fur, light);
        double hx = x + face * 25, hy = cy - 10;
        Triangle(hx - 11, hy - 3, hx - 9, hy - 19, hx, hy - 9, edge);
        Triangle(hx + 11, hy - 3, hx + 9, hy - 19, hx, hy - 9, edge);
        Triangle(hx - 9, hy - 4, hx - 8, hy - 16, hx - 2, hy - 9, fur);
        Triangle(hx + 9, hy - 4, hx + 8, hy - 16, hx + 2, hy - 9, fur);
        Oval(hx, hy, 13, 11, edge); Oval(hx, hy, 12, 10, fur);
        Oval(hx + face * 6, hy + 4, 6, 4, light);
        Oval(hx + face * 4, hy - 2, 3.5, 3.5, edge); Oval(hx + face * 4, hy - 2, 2.6, 2.6, iris);
        Oval(hx + face * 5, hy - 2, 1.2, 2, black);
        Oval(hx + face * 11, hy + 2, 1.3, 1.1, pink);
        PixelLine(hx + face * 8, hy + 4, hx + face * 19, hy + 2, white, 1);
        PixelLine(hx + face * 8, hy + 6, hx + face * 18, hy + 9, white, 1);
    }

    void Leg(double x0, double y0, double x1, double y1, Color edge, Color fur, Color paw)
    {
        for (int i = 0; i <= 12; i++) Oval(x0 + (x1 - x0) * i / 12.0, y0 + (y1 - 3 - y0) * i / 12.0, 4.5, 4.5, edge);
        for (int i = 0; i <= 12; i++) Oval(x0 + (x1 - x0) * i / 12.0, y0 + (y1 - 3 - y0) * i / 12.0, 3.5, 3.5, fur);
        Oval(x1, y1 - 2, 5, 3.5, edge); Oval(x1, y1 - 2, 4, 2.5, paw);
    }

    static bool Lit(double t, int i) { return Math.Sin(t * Tau / 2 + i * 2.4) > -.45; }

    void TreeLights(double t)
    {
        behindCat = true;
        for (int i = 0; i < Lights.GetLength(0); i++)
        {
            int x = Lights[i, 0], y = Lights[i, 1];
            Color c = LightColors[i % 5];
            bool on = Lit(t, i);
            if (!on) c = Color.FromArgb(c.R * 4 / 10, c.G * 4 / 10, c.B * 4 / 10);
            Box(Px(x), Px(y), Px(x + 2) - 1, Px(y + 3) - 1, c);
            if (on) Put(Px(x), Px(y), Color.FromArgb(255, 255, 240), 255);
        }
        behindCat = false;
    }

    void Steam(double t)
    {
        Color c = Color.FromArgb(226, 226, 236);
        for (int n = 0; n < 2; n++)
            for (int h = 0; h < 34; h++)
            {
                double f = h / 34.0;
                int x = (int)Math.Round((n == 0 ? 545 : 552) + (1 + 3.5 * f) * Math.Sin(h * .24 - t * Tau / 2 + n * 2.1));
                int al = (int)(190 * (1 - f) * Math.Min(1.0, h / 4.0 + .3));
                Put(x, 224 - h, c, al); Put(x + 1, 224 - h, c, al);
            }
    }
}
