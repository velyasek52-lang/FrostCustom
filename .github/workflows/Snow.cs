using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

class Flake : Form
{
    [StructLayout(LayoutKind.Sequential)] struct PT { public int X, Y; public PT(int x, int y) { X = x; Y = y; } }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct Blend { public byte Op, Flags, Alpha, Format; }
    [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref PT pos, ref PT size, IntPtr src, ref PT srcPos, int key, ref Blend b, int flags);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);

    public float X, Y, Speed, Phase, Sway;

    public Flake()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Location = new Point(-100, -100);
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams p = base.CreateParams;
            // layered, click-through, tool window, topmost, no activate
            p.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x8 | 0x08000000;
            return p;
        }
    }

    public void Paint(int size)
    {
        using (Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb))
        {
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float c = size / 2f, r = c - 1;
                if (size < 12)
                {
                    using (Brush glow = new SolidBrush(Color.FromArgb(70, 200, 225, 255)))
                        g.FillEllipse(glow, 0, 0, size, size);
                    using (Brush core = new SolidBrush(Color.FromArgb(230, 245, 250, 255)))
                        g.FillEllipse(core, size * 0.2f, size * 0.2f, size * 0.6f, size * 0.6f);
                }
                else
                {
                    using (Pen pen = new Pen(Color.FromArgb(220, 215, 235, 255), 1.3f))
                        for (int i = 0; i < 6; i++)
                        {
                            g.ResetTransform();
                            g.TranslateTransform(c, c);
                            g.RotateTransform(i * 60);
                            g.DrawLine(pen, 0, 0, 0, -r);
                            g.DrawLine(pen, 0, -r * 0.55f, -r * 0.28f, -r * 0.82f);
                            g.DrawLine(pen, 0, -r * 0.55f, r * 0.28f, -r * 0.82f);
                        }
                }
            }

            Apply(bmp);
        }
    }

    public void Apply(Bitmap bmp)
    {
            IntPtr dc = CreateCompatibleDC(IntPtr.Zero);
            IntPtr hbmp = bmp.GetHbitmap(Color.FromArgb(0));
            IntPtr old = SelectObject(dc, hbmp);
            PT pos = new PT((int)X, (int)Y), sz = new PT(bmp.Width, bmp.Height), zero = new PT(0, 0);
            Blend b = new Blend { Alpha = 255, Format = 1 };
            UpdateLayeredWindow(Handle, IntPtr.Zero, ref pos, ref sz, dc, ref zero, 0, ref b, 2);
            SelectObject(dc, old);
            DeleteObject(hbmp);
            DeleteDC(dc);
    }

    public void Move2()
    {
        SetWindowPos(Handle, (IntPtr)(-1), (int)X, (int)Y, 0, 0, 0x1 | 0x10);
    }
}

static class Program
{
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    static readonly Random Rnd = new Random();
    static readonly List<Flake> Flakes = new List<Flake>();

    static void Reset(Flake f, bool anywhere)
    {
        Rectangle s = SystemInformation.VirtualScreen;
        f.X = s.Left + Rnd.Next(s.Width);
        f.Y = anywhere ? s.Top + Rnd.Next(s.Height) : s.Top - 30;
    }

    static void SetCount(int count)
    {
        while (Flakes.Count > count)
        {
            Flakes[Flakes.Count - 1].Dispose();
            Flakes.RemoveAt(Flakes.Count - 1);
        }
        while (Flakes.Count < count)
        {
            Flake f = new Flake();
            int size = Rnd.Next(5) == 0 ? Rnd.Next(14, 24) : Rnd.Next(5, 10);
            f.Speed = 0.5f + size * 0.09f;
            f.Phase = (float)(Rnd.NextDouble() * 6.28);
            f.Sway = 0.3f + (float)Rnd.NextDouble() * 0.7f;
            Reset(f, true);
            f.Show();
            f.Paint(size);
            Flakes.Add(f);
        }
    }

    [STAThread]
    static void Main()
    {
        SetProcessDPIAware();
        Timer timer = new Timer();
        timer.Interval = 33;
        timer.Tick += delegate
        {
            int bottom = SystemInformation.VirtualScreen.Bottom;
            foreach (Flake f in Flakes)
            {
                f.Phase += 0.03f;
                f.X += (float)Math.Sin(f.Phase) * f.Sway;
                f.Y += f.Speed;
                if (f.Y > bottom) Reset(f, false);
                f.Move2();
            }
        };

        ContextMenuStrip menu = new ContextMenuStrip();
        menu.Items.Add("Лёгкий снег", null, delegate { SetCount(35); });
        menu.Items.Add("Снегопад", null, delegate { SetCount(70); });
        menu.Items.Add("Метель", null, delegate { SetCount(140); });
        menu.Items.Add("Пауза / продолжить", null, delegate { timer.Enabled = !timer.Enabled; });
        menu.Items.Add("Украшения вкл/выкл", null, delegate { Decor.Toggle(); });
        menu.Items.Add("Выход", null, delegate { Application.Exit(); });

        NotifyIcon tray = new NotifyIcon();
        tray.Icon = SystemIcons.Information;
        tray.Text = "FrostCustom";
        tray.ContextMenuStrip = menu;
        tray.Visible = true;

        SetCount(70);
        Decor.Start();
        new Island().Show();
        timer.Start();
        Application.Run();
        tray.Dispose();
    }
}
