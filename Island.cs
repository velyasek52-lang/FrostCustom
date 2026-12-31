using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Windows.Media.Control;

static class Program
{
    [STAThread]
    static void Main()
    {
        Application.SetHighDpiMode(HighDpiMode.SystemAware);
        var island = new Island();
        using var tray = new NotifyIcon { Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath), Text = "FrostCustom", ContextMenuStrip = island.BuildMenu(), Visible = true };
        island.Show();
        Application.Run();
    }
}

class Island : Form
{
    readonly HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 300 };
    List<(double At, string Text)> lines = new();
    GlobalSystemMediaTransportControlsSessionManager manager;
    string track = "", title = "", text = "";
    bool busy, estimated;
    double own;                      // свой отсчёт, если сайт не отдаёт позицию
    DateTime last = DateTime.Now;

    public Island()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        http.DefaultRequestHeaders.UserAgent.ParseAdd("FrostCustom/1.0");
        timer.Tick += async delegate
        {
            if (busy) return;
            busy = true;
            try { await Update2(); }
            catch { Say("Нет связи"); }
            busy = false;
        };
        timer.Start();
        // клик по островку: считать, что песня началась сейчас
        MouseClick += (o, e) => { if (e.Button == MouseButtons.Left) own = 0; };
        ContextMenuStrip = BuildMenu();
        frame.Tick += delegate { Tick(); };
        Shown += delegate { frame.Start(); };
    }

    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get { var p = base.CreateParams; p.ExStyle |= 0x80000 | 0x80 | 0x8 | 0x08000000; return p; }
    }

    class Bit { public float X, Y, VX, VY, Size, Angle, Spin, Life; }
    [StructLayout(LayoutKind.Sequential)] struct PT { public int X, Y; public PT(int x, int y) { X = x; Y = y; } }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct Blend { public byte Op, Flags, Alpha, Format; }
    [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref PT pos, ref PT size, IntPtr src, ref PT srcPos, int key, ref Blend b, int flags);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);

    const int W = 900, H = 220;
    static readonly (string Name, Color A, Color B, Color Glow)[] themes =
    {
        ("Лёд", Color.FromArgb(14, 26, 52), Color.FromArgb(30, 62, 100), Color.FromArgb(140, 215, 255)),
        ("Аврора", Color.FromArgb(8, 34, 40), Color.FromArgb(46, 24, 78), Color.FromArgb(110, 255, 200)),
        ("Закат", Color.FromArgb(52, 14, 40), Color.FromArgb(96, 40, 30), Color.FromArgb(255, 160, 120)),
        ("Неон", Color.FromArgb(10, 6, 24), Color.FromArgb(34, 8, 52), Color.FromArgb(255, 80, 230)),
        ("Чёрный", Color.Black, Color.FromArgb(18, 18, 18), Color.White)
    };
    readonly List<Bit> bits = new();
    readonly Random rnd = new();
    readonly System.Windows.Forms.Timer frame = new() { Interval = 25 };
    int theme, effect, size = 18;
    string face = "Segoe UI";
    bool bottom;
    float appear = 1, width = 260;

    void Say(string value)
    {
        if (value == text) return;
        if (effect != 3 && text.Length > 0) Shatter();
        text = value;
        appear = 0;
        frame.Start();
    }

    GraphicsPath TextPath(string value, float dy, out float textWidth)
    {
        var path = new GraphicsPath();
        using var family = new FontFamily(face);
        path.AddString(value, family, (int)FontStyle.Bold, size, PointF.Empty, StringFormat.GenericTypographic);
        var r = path.GetBounds();
        float fit = r.Width > W - 80 ? (W - 80) / r.Width : 1;
        textWidth = r.Width * fit;
        using var m = new Matrix();
        m.Translate(W / 2f, (bottom ? H - 40 : 40) + dy);
        m.Scale(fit, fit);
        m.Translate(-r.X - r.Width / 2, -r.Y - r.Height / 2);
        path.Transform(m);
        return path;
    }

    void Shatter()
    {
        using var path = TextPath(text, 0, out _);
        var r = path.GetBounds();
        for (float x = r.Left; x < r.Right; x += 3.5f)
            for (float y = r.Top; y < r.Bottom; y += 3.5f)
                if (bits.Count < 700 && path.IsVisible(x, y))
                    bits.Add(new Bit
                    {
                        X = x, Y = y, Life = 1,
                        VX = (float)(rnd.NextDouble() - 0.5) * 5,
                        VY = (float)(rnd.NextDouble() - (bottom ? 0.8 : 0.35)) * 4,
                        Size = 1.5f + (float)rnd.NextDouble() * 2.5f,
                        Angle = rnd.Next(360), Spin = rnd.Next(-15, 16)
                    });
    }

    void Tick()
    {
        appear = Math.Min(1, appear + 0.07f);
        foreach (var b in bits)
        {
            b.X += b.VX; b.Y += b.VY; b.Angle += b.Spin;
            b.VY += bottom ? -0.1f : 0.1f;
            b.Life -= 0.028f;
        }
        bits.RemoveAll(b => b.Life <= 0);
        Render();
        if (appear >= 1 && bits.Count == 0 && Math.Abs(width - target) < 1) frame.Stop();
    }

    float target = 260;

    void Render()
    {
        float k = DeviceDpi / 96f, ease = 1 - (float)Math.Pow(1 - appear, 3);
        using var bmp = new Bitmap((int)(W * k), (int)(H * k));
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.ScaleTransform(k, k);
            var t = themes[theme];
            using var path = TextPath(text, (1 - ease) * 14, out float tw);
            target = Math.Clamp(tw + 70, 260, W - 20);
            width += (target - width) * 0.25f;

            float h = size + 30, left = (W - width) / 2, top = (bottom ? H - 40 : 40) - h / 2;
            using var pill = new GraphicsPath();
            pill.AddArc(left, top, h, h, 90, 180);
            pill.AddArc(left + width - h, top, h, h, 270, 180);
            pill.CloseFigure();
            for (int i = 4; i > 0; i--)
            {
                using var glow = new Pen(Color.FromArgb(14, t.Glow), i * 4);
                g.DrawPath(glow, pill);
            }
            using (var fill = new LinearGradientBrush(new RectangleF(left - 1, top - 1, width + 2, h + 2), Color.FromArgb(240, t.A), Color.FromArgb(240, t.B), 15f))
                g.FillPath(fill, pill);
            using (var edge = new Pen(Color.FromArgb(150, t.Glow), 1.2f))
                g.DrawPath(edge, pill);

            using (var halo = new Pen(Color.FromArgb((int)(60 * ease), t.Glow), 4) { LineJoin = LineJoin.Round })
                g.DrawPath(halo, path);
            using (var ink = new SolidBrush(Color.FromArgb((int)(255 * ease), Color.White)))
                g.FillPath(ink, path);

            foreach (var b in bits)
            {
                var state = g.Save();
                g.TranslateTransform(b.X, b.Y);
                g.RotateTransform(b.Angle);
                var c = Color.FromArgb((int)(255 * b.Life), b.Size > 2.8f ? Color.White : t.Glow);
                float s = b.Size * 1.6f;
                if (effect == 0)
                {
                    using var br = new SolidBrush(c);
                    g.FillPolygon(br, new[] { new PointF(0, -s), new PointF(s * 0.5f, 0), new PointF(0, s), new PointF(-s * 0.5f, 0) });
                }
                else if (effect == 1)
                {
                    using var pen = new Pen(c, 0.9f);
                    for (int i = 0; i < 3; i++) { g.DrawLine(pen, -s, 0, s, 0); g.RotateTransform(60); }
                }
                else
                {
                    using var br = new SolidBrush(c);
                    g.FillEllipse(br, -b.Size / 2, -b.Size / 2, b.Size, b.Size);
                }
                g.Restore(state);
            }
        }
        var screen = Screen.PrimaryScreen.WorkingArea;
        var pos = new PT(screen.Left + (screen.Width - bmp.Width) / 2, bottom ? screen.Bottom - bmp.Height : screen.Top);
        var sz = new PT(bmp.Width, bmp.Height);
        var zero = new PT(0, 0);
        var blend = new Blend { Alpha = 255, Format = 1 };
        IntPtr dc = CreateCompatibleDC(IntPtr.Zero), hbmp = bmp.GetHbitmap(Color.FromArgb(0)), old = SelectObject(dc, hbmp);
        UpdateLayeredWindow(Handle, IntPtr.Zero, ref pos, ref sz, dc, ref zero, 0, ref blend, 2);
        SelectObject(dc, old); DeleteObject(hbmp); DeleteDC(dc);
    }

    public ContextMenuStrip BuildMenu()
    {
        var menu = new ContextMenuStrip();
        void Group(string name, string[] items, Action<int> pick)
        {
            var group = new ToolStripMenuItem(name);
            for (int i = 0; i < items.Length; i++)
            {
                int n = i;
                group.DropDownItems.Add(items[i], null, delegate { pick(n); bits.Clear(); frame.Start(); });
            }
            menu.Items.Add(group);
        }
        string[] faces = { "Segoe UI", "Georgia", "Comic Sans MS", "Consolas", "Segoe Script" };
        Group("Тема", Array.ConvertAll(themes, t => t.Name), i => theme = i);
        Group("Шрифт", faces, i => face = faces[i]);
        Group("Размер", new[] { "Маленький", "Средний", "Большой" }, i => size = new[] { 14, 18, 26 }[i]);
        Group("Эффект", new[] { "Кристаллы", "Снежинки", "Искры", "Без эффекта" }, i => effect = i);
        Group("Где", new[] { "Сверху", "Снизу" }, i => bottom = i == 1);
        menu.Items.Add("Вставить текст из буфера для этого трека", null, delegate { Paste(); });
        menu.Items.Add("Выход", null, delegate { Application.Exit(); });
        return menu;
    }

    async System.Threading.Tasks.Task Update2()
    {
        manager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        var session = manager.GetCurrentSession();
        if (session == null) { Say("Тишина"); return; }
        var media = await session.TryGetMediaPropertiesAsync();
        var time = session.GetTimelineProperties();
        string key = media.Artist + "|" + media.Title;
        if (key != track)
        {
            track = key;
            own = 0;
            title = string.IsNullOrWhiteSpace(media.Title) ? "Неизвестный трек" : media.Title;
            lines = new();
            Say("♪ " + title);
            await Load(media.Artist, media.Title, time.EndTime.TotalSeconds);
        }
        double pos = time.Position.TotalSeconds;
        if (session.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing
            && time.LastUpdatedTime.Year > 2000)
            pos += (DateTimeOffset.Now - time.LastUpdatedTime).TotalSeconds;
        bool playing = session.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
        if (playing) own += (DateTime.Now - last).TotalSeconds;
        last = DateTime.Now;
        if (time.EndTime.TotalSeconds <= 0) pos = own;
        string line = null;
        foreach (var l in lines) if (l.At <= pos) line = l.Text;
        Say(string.IsNullOrEmpty(line) ? "♪ " + title + (lines.Count == 0 ? " · текст не найден" : "") : (estimated ? "≈ " : "") + line);
    }

    async System.Threading.Tasks.Task Load(string artist, string name, double length)
    {
        raw = name ?? "";
        string file = LyricsFile(raw);
        if (raw.Length > 0 && File.Exists(file)) { Parse(await File.ReadAllTextAsync(file), length); return; }
        // убираем из названия (Official Video), [HD], .mp3
        string clean = Regex.Replace(name ?? "", @"\(.*?\)|\[.*?\]|\.(mp3|flac|wav|m4a)$|\bprod\.?\s.*$", "", RegexOptions.IgnoreCase).Trim();
        if (clean.Length == 0) return;
        // сначала «исполнитель + название», потом только название:
        // в браузере вместо исполнителя часто приходит имя канала
        string synced = null, plain = null;
        double best = double.MaxValue;
        foreach (var q in new[] { (artist + " " + clean).Trim(), clean })
        {
            using var doc = JsonDocument.Parse(await http.GetStringAsync("https://lrclib.net/api/search?q=" + Uri.EscapeDataString(q)));
            foreach (var item in doc.RootElement.EnumerateArray())
            {
                var d = item.GetProperty("duration");
                double diff = length <= 0 ? 0 : d.ValueKind == JsonValueKind.Number ? Math.Abs(d.GetDouble() - length) : 100000;
                string found = item.GetProperty("syncedLyrics").GetString();
                plain ??= item.GetProperty("plainLyrics").GetString();
                if (!string.IsNullOrEmpty(found) && diff < best) { best = diff; synced = found; }
            }
            if (synced != null || plain != null) break;
        }
        Parse(synced ?? plain, length);
    }

    string raw = "";

    static string LyricsFile(string name) =>
        Path.Combine(AppContext.BaseDirectory, "lyrics", string.Join("_", name.Split(Path.GetInvalidFileNameChars())).Trim() + ".lrc");

    void Parse(string source, double length)
    {
        lines = new();
        estimated = false;
        if (source == null) return;
        foreach (Match m in Regex.Matches(source, @"\[(\d+):(\d+(?:\.\d+)?)\](.*)"))
            lines.Add((int.Parse(m.Groups[1].Value) * 60 + double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), m.Groups[3].Value.Trim()));
        if (lines.Count > 0) return;
        // текст без таймингов: делим по длине песни (или по 3,5 с на строку)
        estimated = true;
        var parts = source.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        double step = length > 0 ? length / Math.Max(1, parts.Length) : 3.5;
        for (int i = 0; i < parts.Length; i++) lines.Add((step * i, parts[i]));
    }

    void Paste()
    {
        if (raw.Length == 0 || !Clipboard.ContainsText()) return;
        try
        {
            string file = LyricsFile(raw);
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllText(file, Clipboard.GetText());
            track = "";   // перечитать
        }
        catch { Say("Не удалось сохранить текст"); }
    }
}
