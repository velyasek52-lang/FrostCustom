using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

static class Decor
{
    static readonly Flake garland = new(), drift = new(), tree = new(), snowman = new();
    static readonly Color[] colors = { Color.Tomato, Color.Gold, Color.LimeGreen, Color.DeepSkyBlue, Color.Violet };
    static readonly System.Windows.Forms.Timer blink = new() { Interval = 600 };
    static int step;

    static void Draw(Flake f, int x, int y, int w, int h, Action<Graphics> paint)
    {
        using var bmp = new Bitmap(w, h);
        using (var g = Graphics.FromImage(bmp)) { g.SmoothingMode = SmoothingMode.AntiAlias; paint(g); }
        f.X = x; f.Y = y;
        f.Apply(bmp);
    }

    static void Dot(Graphics g, Color c, float x, float y, float r)
    {
        using var b = new SolidBrush(c);
        g.FillEllipse(b, x - r, y - r, r * 2, r * 2);
    }

    static void Garland()
    {
        var s = Screen.PrimaryScreen.Bounds;
        Draw(garland, s.Left, s.Top, s.Width, 36, g =>
        {
            using var wire = new Pen(Color.FromArgb(200, 40, 70, 50), 2);
            for (int x = 0; x < s.Width; x += 120) g.DrawBezier(wire, x, 2, x + 40, 22, x + 80, 22, x + 120, 2);
            for (int i = 0; i * 30 < s.Width; i++)
            {
                var c = colors[(i + step) % colors.Length];
                float x = i * 30 + 15, y = 22;
                Dot(g, Color.FromArgb(60, c), x, y, 10);
                Dot(g, c, x, y, 5);
            }
        });
    }

    public static void Start()
    {
        foreach (var f in new[] { garland, drift, tree, snowman }) f.Show();
        var a = Screen.PrimaryScreen.WorkingArea;
        Garland();
        Draw(drift, a.Left, a.Bottom - 30, a.Width, 30, g =>
        {
            for (int x = 0; x < a.Width + 80; x += 70)
                Dot(g, Color.FromArgb(235, 240, 248, 255), x, 48 + x % 3 * 5, 42);
        });
        Draw(tree, a.Right - 180, a.Bottom - 225, 160, 210, g =>
        {
            g.FillRectangle(Brushes.SaddleBrown, 70, 180, 20, 30);
            for (int i = 2; i >= 0; i--)
                g.FillPolygon(Brushes.DarkGreen, new[] { new Point(80, 20 + i * 45), new Point(30 - i * 10, 95 + i * 45), new Point(130 + i * 10, 95 + i * 45) });
            for (int i = 0; i < 12; i++) Dot(g, colors[i % 5], 58 + i * 37 % 47, 70 + i * 11, 5);
            Dot(g, Color.Gold, 80, 18, 10);
        });
        Draw(snowman, a.Left + 30, a.Bottom - 165, 100, 150, g =>
        {
            Dot(g, Color.White, 50, 112, 36);
            Dot(g, Color.White, 50, 66, 26);
            Dot(g, Color.White, 50, 32, 19);
            Dot(g, Color.Black, 43, 28, 3);
            Dot(g, Color.Black, 57, 28, 3);
            g.FillPolygon(Brushes.Orange, new[] { new Point(50, 33), new Point(74, 37), new Point(50, 40) });
            g.FillRectangle(Brushes.Firebrick, 32, 47, 36, 8);
            g.FillRectangle(Brushes.Firebrick, 56, 47, 9, 30);
            for (int i = 0; i < 3; i++) Dot(g, Color.Black, 50, 62 + i * 14, 3);
        });
        blink.Tick += delegate { step++; Garland(); };
        blink.Start();
    }

    public static void Toggle()
    {
        foreach (var f in new[] { garland, drift, tree, snowman }) f.Visible = !f.Visible;
        blink.Enabled = garland.Visible;
    }
}
