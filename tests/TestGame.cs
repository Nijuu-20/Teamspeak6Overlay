using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Teamspeak6Overlay.Core;

namespace Teamspeak6Overlay.Tests;

// Opt-in external test. The running HUD supplies demo data via its regular
// foreground detection and preview path. This process draws only a dark
// background and a purple waveform. No desktop capture, saved frames, game
// access, RTSS configuration or privileged operations are required.
internal static unsafe class TestGame
{
    [DllImport("d3d9.dll", ExactSpelling = true)]
    private static extern nint Direct3DCreate9(uint sdkVersion);

    [StructLayout(LayoutKind.Sequential)]
    private struct Mode { public int Width, Height, Hz, Format; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Parameters
    {
        public int Width, Height, Format, Count, Samples, Quality, Swap;
        public nint Window;
        public int Windowed, Depth, DepthFormat, Flags, Rate, Interval;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Locked { public int Pitch; public byte* Pixels; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Vertex(float x, float y)
    {
        public float X = x, Y = y, Z = 0, Rhw = 1;
        public uint Color = 0xff9383f7;
    }

    private static nint Method(nint instance, int index) => (*(nint**)instance)[index];
    private static void Release(nint obj)
    {
        if (obj != 0) ((delegate* unmanaged[Stdcall]<nint, uint>)Method(obj, 2))(obj);
    }

    private static void Verify(int hr)
    {
        if (hr < 0) Marshal.ThrowExceptionForHR(hr);
    }

    private static void Draw(nint dev, int w, int h, long milliseconds)
    {
        // IDirect3DDevice9::Clear, BeginScene, SetRenderState, SetFVF.
        Verify(((delegate* unmanaged[Stdcall]<nint, int, nint, int, uint, float, int, int>)Method(dev, 43))
            (dev, 0, 0, 1, 0xff131723, 1, 0));
        Verify(((delegate* unmanaged[Stdcall]<nint, int>)Method(dev, 41))(dev));
        Verify(((delegate* unmanaged[Stdcall]<nint, int, int, int>)Method(dev, 57))(dev, 137, 0));
        Verify(((delegate* unmanaged[Stdcall]<nint, int, int>)Method(dev, 89))(dev, 0x44));
        Vertex* vertices = stackalloc Vertex[4];
        for (int i = -2; i <= 2; i++)
        {
            float x = w * .5f + i * 14, y = h * .5f;
            float size = 28 - 7 * Math.Abs(i) + 5 * MathF.Sin(i + milliseconds * .005f);
            vertices[0] = new(x - 4, y - size);
            vertices[1] = new(x + 4, y - size);
            vertices[2] = new(x - 4, y + size);
            vertices[3] = new(x + 4, y + size);
            Verify(((delegate* unmanaged[Stdcall]<nint, int, int, nint, int, int>)Method(dev, 83))
                (dev, 5, 2, (nint)vertices, sizeof(Vertex))); // DrawPrimitiveUP
        }
        Verify(((delegate* unmanaged[Stdcall]<nint, int>)Method(dev, 42))(dev)); // EndScene
    }

    // Inspect only our own lockable back buffer. Some drivers discard or
    // restore it at Present. Lack of evidence is therefore inconclusive.
    private static (int Mint, int Light) CountPixels(nint back, int width, int height)
    {
        Locked frame;
        Verify(((delegate* unmanaged[Stdcall]<nint, Locked*, nint, int, int>)Method(back, 13))(back, &frame, 0, 0x10));
        try
        {
            int mint = 0, light = 0;
            if (frame.Pixels == null || frame.Pitch < width * 4) return default;
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                byte* c = frame.Pixels + y * frame.Pitch + x * 4;
                if (c[1] > 165 && c[1] - c[2] > 55 && c[0] > c[2] + 30) mint++;
                if (c[0] > 170 && c[1] > 170 && c[2] > 170) light++;
            }
            return (mint, light);
        }
        finally { ((delegate* unmanaged[Stdcall]<nint, int>)Method(back, 14))(back); }
    }

    public static int Run(bool full)
    {
        if (Options.Load(Files.Settings).Output != OutputMode.Rtss ||
            !EventWaitHandle.TryOpenExisting(TeamSpeakProcess.ShowPreview, out var preview))
        {
            Console.Error.WriteLine("Start Teamspeak6Overlay, select RTSS and let it save before this interactive test.");
            return 2;
        }
        using var request = preview;
        using var form = new Form
        {
            Text = "Teamspeak6Overlay · Direct3D 9 · Esc",
            StartPosition = full ? FormStartPosition.Manual : FormStartPosition.CenterScreen,
            FormBorderStyle = full ? FormBorderStyle.None : FormBorderStyle.FixedSingle,
            BackColor = Color.FromArgb(19, 23, 35), KeyPreview = true
        };
        bool quit = false;
        form.KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) quit = true; };
        nint d3d = 0, dev = 0, chain = 0;
        try
        {
            d3d = Direct3DCreate9(32);
            if (d3d == 0) throw new InvalidOperationException("Direct3D 9 unavailable");
            Mode mode;
            Verify(((delegate* unmanaged[Stdcall]<nint, int, Mode*, int>)Method(d3d, 8))(d3d, 0, &mode));
            int w = full ? mode.Width : Math.Min(1056, mode.Width - 64);
            int h = full ? mode.Height : Math.Min(660, mode.Height - 116);
            if (w < 320 || h < 240) throw new InvalidOperationException("Display too small");
            form.ClientSize = new Size(w, h);
            if (full) form.Location = Point.Empty;
            form.Show();
            form.Activate();
            Application.DoEvents();
            nint hwnd = form.Handle;
            Parameters pp = new()
            {
                Width = w, Height = h, Format = mode.Format, Count = 1, Swap = full ? 1 : 3, Window = hwnd,
                Windowed = full ? 0 : 1, Flags = 1, Rate = full ? mode.Hz : 0, Interval = 1
            };
            // IDirect3D9::CreateDevice, GetSwapChain and GetPresentParameters.
            Verify(((delegate* unmanaged[Stdcall]<nint, int, int, nint, int, Parameters*, nint*, int>)Method(d3d, 16))
                (d3d, 0, 1, hwnd, 0x20, &pp, &dev));
            Verify(((delegate* unmanaged[Stdcall]<nint, int, nint*, int>)Method(dev, 14))(dev, 0, &chain));
            Parameters actual;
            Verify(((delegate* unmanaged[Stdcall]<nint, Parameters*, int>)Method(chain, 9))(chain, &actual));
            Console.WriteLine($"D3D9 {actual.Width}x{actual.Height}, Windowed={actual.Windowed}, refresh={actual.Rate}");
            if ((actual.Windowed != 0) == full || actual.Width != w || actual.Height != h)
                throw new InvalidOperationException("Unexpected swap chain mode");

            var clock = Stopwatch.StartNew();
            int count = 0, positive = 0;
            bool requested = false;
            while (!quit && !form.IsDisposed && clock.ElapsedMilliseconds < 4800)
            {
                Application.DoEvents();
                if (quit || form.IsDisposed || Desktop.GetForegroundWindow() != hwnd) break;
                if (!requested && clock.ElapsedMilliseconds > 200) requested = request.Set();
                nint back = 0;
                Verify(((delegate* unmanaged[Stdcall]<nint, int, int, int, nint*, int>)Method(dev, 18))(dev, 0, 0, 0, &back));
                try
                {
                    Draw(dev, w, h, clock.ElapsedMilliseconds);
                    Verify(((delegate* unmanaged[Stdcall]<nint, nint, nint, nint, nint, int>)Method(dev, 17))(dev, 0, 0, 0, 0));
                    if (clock.ElapsedMilliseconds > 1100 && ++count % 24 == 0)
                    {
                        var (mint, light) = CountPixels(back, w, h);
                        if (mint > 35 && light > 40) positive++;
                    }
                }
                finally { Release(back); }
                Thread.Sleep(18);
            }
            Console.WriteLine($"Frames with overlay colors after Present: {positive}/{count / 24}");
            if (requested && positive >= 2) return 0;
            Console.Error.WriteLine("Inconclusive. Inspect the visible game preview and RTSS OSD status.");
            return 3;
        }
        catch (Exception e) { Console.Error.WriteLine(e.Message); return 1; }
        finally { Release(chain); Release(dev); Release(d3d); }
    }
}
