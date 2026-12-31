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

class Island : Form
{
    readonly HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 300 };
    List<(double At, string Text)> lines = new();
    GlobalSystemMediaTransportControlsSessionManager manager;
    string track = "", title = "", text = "";
    bool busy, estimated;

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
            catch { Say("❄"); }
            busy = false;
        };
        timer.Start();
    }

    static string Countdown()
    {
        var now = DateTime.Now;
        if (now.Month == 1 && now.Day <= 7) return "🎉 С Новым годом!";
        var left = new DateTime(now.Year + 1, 1, 1) - now;
        return $"🎄 До Нового года {left.Days} д {left:hh\\:mm\\:ss}";
    }

    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get { var p = base.CreateParams; p.ExStyle |= 0x80 | 0x8 | 0x08000000; return p; }
    }

    new void Resize(int width)
    {
        var s = Screen.PrimaryScreen.Bounds;
        Bounds = new Rectangle(s.Left + (s.Width - width) / 2, s.Top + 38, width, 40);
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
        if (session == null) { Say(Countdown()); return; }
        var media = await session.TryGetMediaPropertiesAsync();
        var time = session.GetTimelineProperties();
        string key = media.Artist + "|" + media.Title;
        if (key != track)
        {
            track = key;
            title = string.IsNullOrWhiteSpace(media.Title) ? "Неизвестный трек" : media.Title;
            lines = new();
            Say("♪ " + title);
            await Load(media.Artist, media.Title, time.EndTime.TotalSeconds);
        }
        double pos = time.Position.TotalSeconds;
        if (session.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing
            && time.LastUpdatedTime.Year > 2000)
            pos += (DateTimeOffset.Now - time.LastUpdatedTime).TotalSeconds;
        string line = null;
        foreach (var l in lines) if (l.At <= pos) line = l.Text;
        Say(string.IsNullOrEmpty(line) ? "♪ " + title : (estimated ? "≈ " : "") + line);
    }

    async System.Threading.Tasks.Task Load(string artist, string name, double length)
    {
        // убираем из названия (Official Video), [HD], .mp3
        string clean = Regex.Replace(name ?? "", @"\(.*?\)|\[.*?\]|\.(mp3|flac|wav|m4a)$", "").Trim();
        if (clean.Length == 0) return;
        string query = Uri.EscapeDataString((artist + " " + clean).Trim());
        using var doc = JsonDocument.Parse(await http.GetStringAsync("https://lrclib.net/api/search?q=" + query));
        string synced = null, plain = null;
        double best = double.MaxValue;
        foreach (var item in doc.RootElement.EnumerateArray())
        {
            double diff = Math.Abs(item.GetProperty("duration").GetDouble() - length);
            string s = item.GetProperty("syncedLyrics").GetString();
            plain ??= item.GetProperty("plainLyrics").GetString();
            if (!string.IsNullOrEmpty(s) && diff < best) { best = diff; synced = s; }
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
