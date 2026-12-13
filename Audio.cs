// All sound is made by the program: music box carols, clock tick and chime, and the crackling fire.
// A small mixer feeds Windows' own waveOut, so the three can be muted separately.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

class Audio
{
    public const int Rate = 44100;
    const int Frames = 1024, Buffers = 6;

    public volatile bool MusicOn = true, ClockOn = true, FireOn = true;

    readonly object gate = new object();
    Thread thread;
    volatile bool running;

    // ---- music
    float[] song;          // stereo, current carol
    int songPos, songIndex, gap;
    volatile int wanted = 0;
    bool loading;
    float musicGain = 1, clockGain = 1, fireGain = 1;

    // ---- clock
    class Shot { public float[] Data; public int Pos; }
    readonly List<Shot> shots = new List<Shot>();
    readonly float[] tickSound, tockSound, bellSound;
    bool tock;

    // ---- fire
    readonly Random rnd = new Random();
    float rumble, hiss, popLevel, popDecay, popTone, popState;

    public int SongIndex { get { return songIndex; } }
    // true while a carol is actually sounding (not muted, not between carols)
    public bool MusicPlaying { get { return MusicOn && song != null && gap == 0; } }

    public Audio()
    {
        tickSound = Click(2600, .020);
        tockSound = Click(1900, .024);
        bellSound = Bell();
        Load(0);
    }

    // ---------------------------------------------------------------- clock sounds
    float[] Click(double freq, double seconds)
    {
        var r = new Random((int)freq);
        var d = new float[(int)(Rate * seconds)];
        for (int i = 0; i < d.Length; i++)
        {
            double t = (double)i / Rate;
            double env = Math.Exp(-t / (seconds / 5));
            d[i] = (float)(env * (.10 * Math.Sin(2 * Math.PI * freq * t) + .07 * (r.NextDouble() * 2 - 1) + .06 * Math.Sin(2 * Math.PI * 420 * t)));
        }
        return d;
    }

    static float[] Bell()
    {
        double[] ratio = { .5, 1, 1.19, 1.5, 2, 2.74, 3.76 };
        double[] amp = { .35, 1, .45, .25, .35, .18, .10 };
        double[] life = { 2.4, 1.8, 1.3, .9, .8, .5, .35 };
        var d = new float[Rate * 4];
        for (int i = 0; i < d.Length; i++)
        {
            double t = (double)i / Rate, v = 0;
            for (int k = 0; k < ratio.Length; k++)
                v += amp[k] * Math.Exp(-t / life[k]) * Math.Sin(2 * Math.PI * 392 * ratio[k] * t);
            d[i] = (float)(v * .085 * Math.Min(1, t / .004) * Math.Min(1, (4 - t) / .3));
        }
        return d;
    }

    public void Tick()
    {
        if (!ClockOn) return;
        lock (gate) { shots.Add(new Shot { Data = tock ? tockSound : tickSound }); tock = !tock; }
    }

    public void Chime(int strikes)
    {
        if (!ClockOn) return;
        lock (gate)
            for (int i = 0; i < strikes; i++)
                shots.Add(new Shot { Data = bellSound, Pos = -(int)(i * 1.5 * Rate) });
    }

    // ---------------------------------------------------------------- music box
    public void NextSong() { Load((wanted + 1) % Songs.Names.Length); }

    void Load(int index)
    {
        wanted = index;
        lock (gate)
        {
            song = null; songPos = 0; songIndex = index;
            if (loading) return;
            loading = true;
        }
        var worker = new Thread(delegate()
        {
            while (true)
            {
                int i = wanted;
                float[] made = Render(i);
                lock (gate)
                {
                    if (i != wanted) continue;   // skipped on while we were making it
                    song = made; songPos = 0; loading = false;
                    return;
                }
            }
        });
        worker.IsBackground = true;
        worker.Start();
    }

    static void Add(float[] mix, int start, int midi, double life, double level, double pan, bool tine)
    {
        double f = 440 * Math.Pow(2, (midi - 69) / 12.0);
        int n = (int)(Rate * life * 3.5);
        double left = level * (1 - pan), right = level * pan;
        double w = 2 * Math.PI * f / Rate;
        for (int i = 0; i < n && (start + i) * 2 + 1 < mix.Length; i++)
        {
            double t = (double)i / Rate;
            double env = Math.Exp(-t / life) * Math.Min(1, t / .003) * Math.Min(1, (double)(n - i) / (Rate * .05));
            double v = Math.Sin(w * i);
            if (tine)
            {
                v += .22 * Math.Exp(-t / (life * .35)) * Math.Sin(w * i * 2.001);
                v += .08 * Math.Exp(-t / .25) * Math.Sin(w * i * 3.0);
                if (f * 6.27 < 16000) v += .16 * Math.Exp(-t / .035) * Math.Sin(w * i * 6.27);
            }
            v *= env;
            mix[(start + i) * 2] += (float)(v * left);
            mix[(start + i) * 2 + 1] += (float)(v * right);
        }
    }

    // soft held note underneath, like a small string pad
    static void Pad(float[] mix, int start, int length, int midi, double level)
    {
        double f = 440 * Math.Pow(2, (midi - 69) / 12.0);
        int fade = Rate / 4, n = length + fade;
        for (int i = 0; i < n && (start + i) * 2 + 1 < mix.Length; i++)
        {
            double env = Math.Min(1, (double)i / fade) * Math.Min(1, (double)(n - i) / fade) * level;
            double t = (double)i / Rate;
            mix[(start + i) * 2] += (float)(env * Math.Sin(2 * Math.PI * f * 1.002 * t));
            mix[(start + i) * 2 + 1] += (float)(env * Math.Sin(2 * Math.PI * f * .998 * t));
        }
    }

    public static float[] Render(int index)
    {
        double unit = Songs.UnitSeconds[index];
        var voices = Songs.Voices[index];
        int total = 0;
        foreach (string note in voices[0].Split(' ')) total += int.Parse(note.Split(':')[1]);
        var mix = new float[(int)((total * unit + 4) * Rate) * 2];
        for (int v = 0; v < 3; v++)
        {
            int at = 0;
            foreach (string note in voices[v].Split(' '))
            {
                string[] p = note.Split(':');
                int midi = int.Parse(p[0]), len = int.Parse(p[1]);
                int start = (int)(at * unit * Rate);
                at += len;
                if (midi == 0) continue;
                if (v == 0)
                {
                    // the tune, up where a music box sings; lower songs go up an octave
                    Add(mix, start, midi < 72 ? midi + 12 : midi, .75, .20, .56, true);
                }
                else if (v == 1) Add(mix, start, midi < 60 ? midi + 12 : midi, .55, .075, .28, true);
                else
                {
                    Add(mix, start, midi + 12, 1.0, .085, .62, true);
                    Pad(mix, start, (int)(len * unit * Rate), midi + 12, .016);
                }
            }
        }
        Reverb(mix, 0, new int[] { 1557, 1617, 1491, 1422 }, new int[] { 556, 225 });
        Reverb(mix, 1, new int[] { 1580, 1640, 1514, 1445 }, new int[] { 579, 248 });
        return mix;
    }

    // Schroeder reverb: four combs, then two all-pass filters
    static void Reverb(float[] mix, int channel, int[] combs, int[] passes)
    {
        int n = mix.Length / 2;
        var wet = new float[n];
        foreach (int d in combs)
        {
            var line = new float[d];
            float low = 0;
            for (int i = 0, p = 0; i < n; i++, p = (p + 1) % d)
            {
                float y = line[p];
                low = y * .7f + low * .3f;
                line[p] = mix[i * 2 + channel] + low * .80f;
                wet[i] += y * .25f;
            }
        }
        foreach (int d in passes)
        {
            var line = new float[d];
            for (int i = 0, p = 0; i < n; i++, p = (p + 1) % d)
            {
                float y = line[p];
                float x = wet[i];
                line[p] = x + y * .5f;
                wet[i] = y - x * .5f;
            }
        }
        for (int i = 0; i < n; i++) mix[i * 2 + channel] = mix[i * 2 + channel] * .85f + wet[i] * .38f;
    }

    // ---------------------------------------------------------------- mixer
    public void Mix(short[] output)
    {
        int frames = output.Length / 2;
        lock (gate)
        {
            for (int i = 0; i < frames; i++)
            {
                // ease the levels so muting never clicks
                musicGain += ((MusicOn ? 1f : 0f) - musicGain) * .002f;
                clockGain += ((ClockOn ? 1f : 0f) - clockGain) * .002f;
                fireGain += ((FireOn ? 1f : 0f) - fireGain) * .002f;
                float l = 0, r = 0;

                if (gap > 0) gap--;
                else if (song != null && (MusicOn || musicGain > .001f))
                {
                    l = song[songPos] * musicGain; r = song[songPos + 1] * musicGain;
                    songPos += 2;
                    if (songPos >= song.Length)
                    {
                        gap = Rate * 2;
                        song = null;
                        int next = (songIndex + 1) % Songs.Names.Length;
                        ThreadPool.QueueUserWorkItem(delegate { Load(next); });
                    }
                }

                // fire: a low rumble, a little hiss, and random pops
                float white = (float)(rnd.NextDouble() * 2 - 1);
                rumble += (white - rumble) * .012f;
                hiss += (white - hiss) * .35f;
                if (rnd.Next(Rate) < 9)
                {
                    bool big = rnd.Next(9) == 0;
                    popLevel = (float)(big ? .16 + rnd.NextDouble() * .16 : .025 + rnd.NextDouble() * .06);
                    popDecay = (float)Math.Exp(-1.0 / (Rate * (big ? .006 : .0018)));
                    popTone = (float)(.15 + rnd.NextDouble() * .6);
                }
                popState += (white - popState) * popTone;
                float f = (rumble * .34f + (white - hiss) * .004f + popState * popLevel) * fireGain;
                popLevel *= popDecay;
                l += f; r += f;

                for (int s = shots.Count - 1; s >= 0; s--)
                {
                    Shot shot = shots[s];
                    if (shot.Pos >= 0 && shot.Pos < shot.Data.Length)
                    {
                        float v = shot.Data[shot.Pos] * clockGain;
                        l += v; r += v;
                    }
                    if (++shot.Pos >= shot.Data.Length) shots.RemoveAt(s);
                }

                output[i * 2] = Clip(l * 1.5f);
                output[i * 2 + 1] = Clip(r * 1.5f);
            }
        }
    }

    static short Clip(float v)
    {
        if (v > .98f) v = .98f;
        if (v < -.98f) v = -.98f;
        return (short)(v * 32767);
    }

    // ---------------------------------------------------------------- Windows output
    [StructLayout(LayoutKind.Sequential)]
    struct WaveFormat
    {
        public short Tag, Channels;
        public int SamplesPerSec, AvgBytesPerSec;
        public short BlockAlign, BitsPerSample, Size;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct WaveHeader
    {
        public IntPtr Data;
        public int BufferLength, BytesRecorded;
        public IntPtr User;
        public int Flags, Loops;
        public IntPtr Next, Reserved;
    }

    [DllImport("winmm.dll")] static extern int waveOutOpen(out IntPtr handle, int device, ref WaveFormat format, IntPtr callback, IntPtr instance, int flags);
    [DllImport("winmm.dll")] static extern int waveOutPrepareHeader(IntPtr handle, IntPtr header, int size);
    [DllImport("winmm.dll")] static extern int waveOutUnprepareHeader(IntPtr handle, IntPtr header, int size);
    [DllImport("winmm.dll")] static extern int waveOutWrite(IntPtr handle, IntPtr header, int size);
    [DllImport("winmm.dll")] static extern int waveOutReset(IntPtr handle);
    [DllImport("winmm.dll")] static extern int waveOutClose(IntPtr handle);

    public void Start()
    {
        running = true;
        thread = new Thread(Play);
        thread.IsBackground = true;
        thread.Priority = ThreadPriority.AboveNormal;
        thread.Start();
    }

    public void Stop()
    {
        running = false;
        if (thread != null) thread.Join(500);
    }

    void Play()
    {
        try
        {
            var format = new WaveFormat { Tag = 1, Channels = 2, SamplesPerSec = Rate, BitsPerSample = 16, BlockAlign = 4, AvgBytesPerSec = Rate * 4 };
            IntPtr device;
            if (waveOutOpen(out device, -1, ref format, IntPtr.Zero, IntPtr.Zero, 0) != 0) return;   // no sound card: stay silent
            int headerSize = Marshal.SizeOf(typeof(WaveHeader));
            int flagsAt = (int)Marshal.OffsetOf(typeof(WaveHeader), "Flags");
            var headers = new IntPtr[Buffers];
            var data = new IntPtr[Buffers];
            var samples = new short[Frames * 2];
            for (int i = 0; i < Buffers; i++)
            {
                data[i] = Marshal.AllocHGlobal(Frames * 4);
                headers[i] = Marshal.AllocHGlobal(headerSize);
                var h = new WaveHeader { Data = data[i], BufferLength = Frames * 4 };
                Marshal.StructureToPtr(h, headers[i], false);
                waveOutPrepareHeader(device, headers[i], headerSize);
                Mix(samples);
                Marshal.Copy(samples, 0, data[i], samples.Length);
                waveOutWrite(device, headers[i], headerSize);
            }
            int next = 0;
            while (running)
            {
                if ((Marshal.ReadInt32(headers[next], flagsAt) & 1) == 0) { Thread.Sleep(4); continue; }   // 1 = done playing
                Mix(samples);
                Marshal.Copy(samples, 0, data[next], samples.Length);
                waveOutWrite(device, headers[next], headerSize);
                next = (next + 1) % Buffers;
            }
            waveOutReset(device);
            for (int i = 0; i < Buffers; i++)
            {
                waveOutUnprepareHeader(device, headers[i], headerSize);
                Marshal.FreeHGlobal(headers[i]);
                Marshal.FreeHGlobal(data[i]);
            }
            waveOutClose(device);
        }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }
    }

    // for testing: write some seconds of the mix to a .wav file
    public void Dump(string path, int seconds)
    {
        while (true) { lock (gate) { if (song != null) break; } Thread.Sleep(20); }
        var samples = new short[Frames * 2];
        using (var w = new BinaryWriter(File.Create(path)))
        {
            int blocks = seconds * Rate / Frames, bytes = blocks * Frames * 4;
            w.Write(new char[] { 'R', 'I', 'F', 'F' }); w.Write(36 + bytes); w.Write("WAVEfmt ".ToCharArray());
            w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(Rate); w.Write(Rate * 4); w.Write((short)4); w.Write((short)16);
            w.Write("data".ToCharArray()); w.Write(bytes);
            for (int b = 0; b < blocks; b++)
            {
                if (b % (Rate / Frames) == 0) Tick();
                if (b == 8 * Rate / Frames) Chime(3);
                Mix(samples);
                foreach (short s in samples) w.Write(s);
            }
        }
    }
}
