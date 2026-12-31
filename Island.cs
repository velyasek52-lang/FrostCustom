using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Net.Http;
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
        var menu = new ContextMenuStrip();
        menu.Items.Add("Выход", null, delegate { Application.Exit(); });
        using var tray = new NotifyIcon { Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath), Text = "FrostCustom", ContextMenuStrip = menu, Visible = true };
        new Island().Show();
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
        BackColor = Color.Black;
        DoubleBuffered = true;
        Opacity = 0.95;
        http.DefaultRequestHeaders.UserAgent.ParseAdd("FrostCustom/1.0");
        Resize(240);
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
        MouseClick += delegate { own = 0; };
    }

    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get { var p = base.CreateParams; p.ExStyle |= 0x80 | 0x8 | 0x08000000; return p; }
    }

    new void Resize(int width)
    {
        var s = Screen.PrimaryScreen.Bounds;
        Bounds = new Rectangle(s.Left + (s.Width - width) / 2, s.Top + 8, width, 40);
        var path = new GraphicsPath();
        path.AddArc(0, 0, 40, 40, 90, 180);
        path.AddArc(width - 40, 0, 40, 40, 270, 180);
        path.CloseFigure();
        Region = new Region(path);
    }

    void Say(string value)
    {
        if (value == text) return;
        text = value;
        int w = TextRenderer.MeasureText(value, Font).Width + 60;
        Resize(Math.Clamp(w, 240, 800));
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        TextRenderer.DrawText(e.Graphics, text, Font, ClientRectangle, Color.White,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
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
        // убираем из названия (Official Video), [HD], .mp3
        string clean = Regex.Replace(name ?? "", @"\(.*?\)|\[.*?\]|\.(mp3|flac|wav|m4a)$", "").Trim();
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
        estimated = synced == null;
        if (synced != null)
            foreach (Match m in Regex.Matches(synced, @"\[(\d+):(\d+(?:\.\d+)?)\](.*)"))
                lines.Add((int.Parse(m.Groups[1].Value) * 60 + double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), m.Groups[3].Value.Trim()));
        else if (plain != null && length > 0)
        {
            var parts = plain.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++) lines.Add((length * i / parts.Length, parts[i].Trim()));
        }
    }
}
