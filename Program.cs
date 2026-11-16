using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}

static class Theme
{
    public static readonly Color Page = ColorTranslator.FromHtml("#0d0d0d");
    public static readonly Color Surface = ColorTranslator.FromHtml("#1a1a19");
    public static readonly Color Raised = ColorTranslator.FromHtml("#2c2c2a");
    public static readonly Color Axis = ColorTranslator.FromHtml("#383835");
    public static readonly Color Ink = ColorTranslator.FromHtml("#f0efec");
    public static readonly Color Ink2 = ColorTranslator.FromHtml("#c3c2b7");
    public static readonly Color Muted = ColorTranslator.FromHtml("#898781");
    public static readonly Color Blue = ColorTranslator.FromHtml("#3987e5");
    public static readonly Color Orange = ColorTranslator.FromHtml("#d95926");
    public static readonly Color Aqua = ColorTranslator.FromHtml("#199e70");

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    static extern int SetWindowTheme(IntPtr hwnd, string? app, string? idList);

    public static void DarkTitleBar(IntPtr hwnd) { int on = 1; DwmSetWindowAttribute(hwnd, 20, ref on, sizeof(int)); }
    public static void DarkScrollBars(IntPtr hwnd) => SetWindowTheme(hwnd, "DarkMode_Explorer", null);
}

/// <summary>Single-series line chart of a value over time, with a hover readout.</summary>
sealed class Graph : Control
{
    readonly List<(double T, double V)> points = new();
    readonly string title, unit;
    readonly Color color;
    int hover = -1;
    int plotLeft, plotRight; double t0, t1;   // set by the last paint, used for hover hit-testing

    public Graph(string title, string unit, Color color)
    {
        this.title = title; this.unit = unit; this.color = color;
        DoubleBuffered = true; ResizeRedraw = true;
        Dock = DockStyle.Fill; Margin = new Padding(0, 0, 0, 8);
    }

    public void Clear() { points.Clear(); hover = -1; Invalidate(); }

    public void Add(double seconds, double value)
    {
        points.Add((seconds, value));
        if (points.Count > 1200) points.RemoveAt(0);   // keep the last 10 minutes at 2 samples/s
        Invalidate();
    }

    static string Fmt(double v) => v >= 100 ? v.ToString("N0") : v >= 10 ? v.ToString("N1") : v.ToString("N2");

    static double NiceMax(double max)
    {
        if (max <= 0) return 1;
        double pow = Math.Pow(10, Math.Floor(Math.Log10(max))), f = max / pow;
        return (f <= 1 ? 1 : f <= 2 ? 2 : f <= 5 ? 5 : 10) * pow;
    }

    int S(int px) => LogicalToDeviceUnits(px);

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Surface);
        int pad = S(10);

        // Header: title on the left, latest (or hovered) value on the right.
        int shown = hover >= 0 && hover < points.Count ? hover : points.Count - 1;
        string value = shown < 0 ? "–" : $"{Fmt(points[shown].V)} {unit}" + (shown == hover ? $"  at {points[shown].T:N1} s" : "");
        TextRenderer.DrawText(g, title, Font, new Point(pad, pad), Theme.Ink2);
        int valueWidth = TextRenderer.MeasureText(g, value, Font).Width;
        TextRenderer.DrawText(g, value, Font, new Point(Width - pad - valueWidth, pad), Theme.Ink);

        int top = pad + Font.Height + S(10), bottom = Height - pad - Font.Height - S(2);
        int left = pad + S(46), right = Width - pad;
        if (right - left < 20 || bottom - top < 20) return;
        plotLeft = left; plotRight = right;

        // Y axis: baseline plus two hairline gridlines, labelled.
        double yMax = NiceMax(points.Count > 0 ? points.Max(p => p.V) : 0);
        using var grid = new Pen(Theme.Raised);
        using var axis = new Pen(Theme.Axis);
        for (int i = 0; i <= 2; i++)
        {
            int y = bottom - (bottom - top) * i / 2;
            g.DrawLine(i == 0 ? axis : grid, left, y, right, y);
            string label = (yMax * i / 2).ToString("#,0.##");
            var size = TextRenderer.MeasureText(g, label, Font);
            TextRenderer.DrawText(g, label, Font, new Point(left - S(6) - size.Width, y - size.Height / 2), Theme.Muted);
        }
        if (points.Count == 0) return;

        // X axis: elapsed seconds, at least a 10 s span so the first samples don't stretch.
        t0 = points[0].T; t1 = Math.Max(points[^1].T, t0 + 10);
        string end = $"{t1:N0} s";
        TextRenderer.DrawText(g, $"{t0:N0} s", Font, new Point(left, bottom + S(2)), Theme.Muted);
        TextRenderer.DrawText(g, end, Font, new Point(right - TextRenderer.MeasureText(g, end, Font).Width, bottom + S(2)), Theme.Muted);

        PointF At((double T, double V) p) =>
            new((float)(left + (p.T - t0) / (t1 - t0) * (right - left)), (float)(bottom - p.V / yMax * (bottom - top)));
        var line = points.Select(At).ToArray();

        using var stroke = new Pen(color, S(2)) { LineJoin = LineJoin.Round };
        using var fill = new SolidBrush(Color.FromArgb(40, color));
        using var solid = new SolidBrush(color);
        if (line.Length >= 2)
        {
            g.FillPolygon(fill, line.Append(new PointF(line[^1].X, bottom)).Append(new PointF(line[0].X, bottom)).ToArray());
            g.DrawLines(stroke, line);
        }
        else g.FillEllipse(solid, line[0].X - S(3), line[0].Y - S(3), S(6), S(6));

        if (shown == hover)
        {
            var p = line[hover];
            g.DrawLine(axis, p.X, top, p.X, bottom);
            using var ring = new SolidBrush(Theme.Surface);
            g.FillEllipse(ring, p.X - S(6), p.Y - S(6), S(12), S(12));
            g.FillEllipse(solid, p.X - S(4), p.Y - S(4), S(8), S(8));
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int nearest = -1;
        if (points.Count > 0 && plotRight > plotLeft && t1 > t0)
        {
            double t = t0 + (double)(e.X - plotLeft) / (plotRight - plotLeft) * (t1 - t0);
            nearest = Enumerable.Range(0, points.Count).MinBy(i => Math.Abs(points[i].T - t));
        }
        if (nearest != hover) { hover = nearest; Invalidate(); }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (hover != -1) { hover = -1; Invalidate(); }
    }
}

sealed class MainForm : Form
{
    readonly TextBox url = new() { Text = "https://", Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle };
    readonly NumericUpDown requests = Num(1, 10_000_000, 100);
    readonly NumericUpDown duration = Num(0, 86_400, 0);
    readonly NumericUpDown concurrency = Num(1, 1000, 10);
    readonly NumericUpDown timeout = Num(1, 600, 30);
    readonly Button start = FlatButton("Start", Theme.Blue, Color.White);
    readonly Button stop = FlatButton("Stop", Theme.Raised, Theme.Ink);
    readonly ListView view = new()
    {
        Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, OwnerDraw = true,
        BorderStyle = BorderStyle.None, HeaderStyle = ColumnHeaderStyle.Nonclickable,
        BackColor = Theme.Surface, ForeColor = Theme.Ink,
    };
    readonly Graph throughputGraph = new("Throughput", "Mbit/s", Theme.Blue);
    readonly Graph rateGraph = new("Requests per second", "req/s", Theme.Orange);
    readonly Graph latencyGraph = new("Response time (average)", "ms", Theme.Aqua);
    readonly Label status = new() { Text = "Ready", AutoSize = true, Dock = DockStyle.Left, ForeColor = Theme.Ink2 };
    readonly System.Windows.Forms.Timer timer = new() { Interval = 500 };

    readonly HttpClient client = new() { Timeout = Timeout.InfiniteTimeSpan };
    readonly Stopwatch clock = new();
    CancellationTokenSource? cts;

    // Shared results. 'bytes' and 'remaining' use Interlocked; the rest is guarded by 'gate'.
    readonly object gate = new();
    readonly List<double> latencies = new();
    readonly SortedDictionary<int, int> codes = new();
    double ttfbSum; int ttfbCount;
    double intervalSum; int intervalCount;   // response times since the last graph sample
    long bytes, remaining;
    long lastBytes; double lastSecs; int lastCount;

    public MainForm()
    {
        string version = Application.ProductVersion.Split('+')[0];
        Text = $"Load Tester {version}";
        BackColor = Theme.Page;
        ForeColor = Theme.Ink;
        ClientSize = new Size(LogicalToDeviceUnits(1060), LogicalToDeviceUnits(660));
        MinimumSize = new Size(LogicalToDeviceUnits(760), LogicalToDeviceUnits(520));
        Padding = new Padding(LogicalToDeviceUnits(10));

        url.BackColor = Theme.Surface; url.ForeColor = Theme.Ink;
        stop.Enabled = false;

        var grid = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2 };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        AddRow(grid, "URL", url);
        AddRow(grid, "Requests", requests);
        AddRow(grid, "Duration in s (0 = use Requests)", duration);
        AddRow(grid, "Concurrency", concurrency);
        AddRow(grid, "Timeout in s", timeout);

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 6, 0, 10) };
        buttons.Controls.AddRange(new Control[] { start, stop });

        view.Columns.Add("Metric", LogicalToDeviceUnits(200));
        view.Columns.Add("Value", LogicalToDeviceUnits(200));
        view.DrawColumnHeader += (_, e) =>
        {
            using var back = new SolidBrush(Theme.Raised);
            e.Graphics.FillRectangle(back, e.Bounds);
            TextRenderer.DrawText(e.Graphics, e.Header!.Text, view.Font, Rectangle.Inflate(e.Bounds, -6, 0), Theme.Ink2,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        };
        view.DrawItem += (_, e) => e.DrawDefault = true;
        view.DrawSubItem += (_, e) => e.DrawDefault = true;
        view.HandleCreated += (_, _) => Theme.DarkScrollBars(view.Handle);
        view.Resize += (_, _) => view.Columns[1].Width = Math.Max(50, view.ClientSize.Width - view.Columns[0].Width);

        // Docking is applied last-added first, so the fill control goes in first.
        var left = new Panel { Dock = DockStyle.Left, Width = LogicalToDeviceUnits(420), Padding = new Padding(0, 0, LogicalToDeviceUnits(10), 0) };
        left.Controls.Add(view);
        left.Controls.Add(buttons);
        left.Controls.Add(grid);

        // One chart per measure (they have different units, so no shared axis).
        var graphs = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        graphs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (var graph in new[] { throughputGraph, rateGraph, latencyGraph })
        {
            graphs.RowStyles.Add(new RowStyle(SizeType.Percent, 100f / 3));
            graphs.Controls.Add(graph);
        }

        var footer = new Panel { Dock = DockStyle.Bottom, Height = Font.Height + LogicalToDeviceUnits(4) };
        footer.Controls.Add(status);
        footer.Controls.Add(new Label
        {
            Text = $"Version {version}  ·  Author: {Application.CompanyName}",
            AutoSize = true, Dock = DockStyle.Right, ForeColor = Theme.Muted,
        });

        Controls.Add(graphs);
        Controls.Add(left);
        Controls.Add(footer);

        AcceptButton = start;
        start.Click += async (_, _) => await RunAsync();
        stop.Click += (_, _) => cts?.Cancel();
        timer.Tick += (_, _) => ShowResults(sample: true);
        FormClosing += (_, _) => cts?.Cancel();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.DarkTitleBar(Handle);
    }

    static NumericUpDown Num(int min, int max, int value) => new()
    {
        Minimum = min, Maximum = max, Value = value, Width = 100, ThousandsSeparator = true,
        BackColor = Theme.Surface, ForeColor = Theme.Ink, BorderStyle = BorderStyle.FixedSingle,
    };

    static Button FlatButton(string text, Color back, Color fore)
    {
        var button = new Button
        {
            Text = text, AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = back, ForeColor = fore,
            Padding = new Padding(12, 2, 12, 2), Margin = new Padding(0, 0, 8, 0), UseVisualStyleBackColor = false,
        };
        button.FlatAppearance.BorderColor = Theme.Axis;
        return button;
    }

    static void AddRow(TableLayoutPanel grid, string label, Control control)
    {
        grid.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = Theme.Ink2, Margin = new Padding(0, 6, 12, 6) });
        grid.Controls.Add(control);
    }

    async Task RunAsync()
    {
        if (!Uri.TryCreate(url.Text.Trim(), UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https"))
        {
            MessageBox.Show(this, "Enter a full http:// or https:// URL.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        lock (gate) { latencies.Clear(); codes.Clear(); ttfbSum = 0; ttfbCount = 0; intervalSum = 0; intervalCount = 0; }
        bytes = 0; lastBytes = 0; lastSecs = 0; lastCount = 0;
        throughputGraph.Clear(); rateGraph.Clear(); latencyGraph.Clear();
        remaining = (long)requests.Value;
        int dur = (int)duration.Value, workers = (int)concurrency.Value, timeoutSec = (int)timeout.Value;

        cts = new CancellationTokenSource();
        var ct = cts.Token;
        SetRunning(true);
        clock.Restart();
        timer.Start();

        await Task.WhenAll(Enumerable.Range(0, workers).Select(_ => Task.Run(() => WorkerAsync(uri, dur, timeoutSec, ct))));

        clock.Stop();
        timer.Stop();
        ShowResults(sample: false);
        status.Text = ct.IsCancellationRequested ? "Stopped" : "Finished";
        SetRunning(false);
        cts.Dispose();
        cts = null;
    }

    void SetRunning(bool running)
    {
        start.Enabled = !running;
        start.BackColor = running ? Theme.Raised : Theme.Blue;
        stop.Enabled = running;
        // Read-only rather than disabled: disabled inputs fall back to the light system colours.
        url.ReadOnly = running;
        foreach (var input in new[] { requests, duration, concurrency, timeout })
        {
            input.ReadOnly = running;
            input.Increment = running ? 0 : 1;
            input.BackColor = Theme.Surface;
        }
        url.BackColor = Theme.Surface;
    }

    async Task WorkerAsync(Uri uri, int dur, int timeoutSec, CancellationToken ct)
    {
        var buffer = new byte[81920];
        while (!ct.IsCancellationRequested &&
               (dur > 0 ? clock.Elapsed.TotalSeconds < dur : Interlocked.Decrement(ref remaining) >= 0))
        {
            var sw = Stopwatch.StartNew();
            int code;               // 0 = no/incomplete response (timeout, DNS, connection refused)
            double? ttfb = null;
            using var request = CancellationTokenSource.CreateLinkedTokenSource(ct);
            request.CancelAfter(TimeSpan.FromSeconds(timeoutSec));
            try
            {
                using var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, request.Token);
                ttfb = sw.Elapsed.TotalMilliseconds;
                await using var body = await response.Content.ReadAsStreamAsync(request.Token);
                int n;
                while ((n = await body.ReadAsync(buffer, request.Token)) > 0) Interlocked.Add(ref bytes, n);
                code = (int)response.StatusCode;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }   // Stop pressed: don't count it
            catch { code = 0; }

            double elapsed = sw.Elapsed.TotalMilliseconds;
            lock (gate)
            {
                latencies.Add(elapsed);
                intervalSum += elapsed; intervalCount++;
                codes[code] = codes.GetValueOrDefault(code) + 1;
                if (ttfb is double t) { ttfbSum += t; ttfbCount++; }
            }
        }
    }

    /// <param name="sample">True on a timer tick: also append one point to each graph.</param>
    void ShowResults(bool sample)
    {
        double[] ms; KeyValuePair<int, int>[] byCode; double avgTtfb; double intervalAvg = double.NaN;
        lock (gate)
        {
            ms = latencies.ToArray();
            byCode = codes.ToArray();
            avgTtfb = ttfbCount > 0 ? ttfbSum / ttfbCount : 0;
            if (sample)
            {
                if (intervalCount > 0) intervalAvg = intervalSum / intervalCount;
                intervalSum = 0; intervalCount = 0;
            }
        }
        Array.Sort(ms);
        double secs = Math.Max(clock.Elapsed.TotalSeconds, 0.001);
        long total = Interlocked.Read(ref bytes);
        int failed = byCode.Where(c => c.Key == 0 || c.Key >= 400).Sum(c => c.Value);
        double Pct(double p) => ms.Length == 0 ? 0 : ms[Math.Max(0, (int)Math.Ceiling(p / 100 * ms.Length) - 1)];
        double dt = secs - lastSecs;
        double current = dt > 0 ? (total - lastBytes) * 8 / dt / 1e6 : 0;

        view.BeginUpdate();
        Set("Requests completed", ms.Length.ToString("N0"));
        Set("Failed", failed.ToString("N0"));
        Set("Elapsed", $"{secs:N1} s");
        Set("Requests per second", (ms.Length / secs).ToString("N1"));
        Set("Data received", $"{total / 1048576.0:N2} MB");
        Set("Throughput (average)", $"{total * 8 / secs / 1e6:N2} Mbit/s");
        Set("Throughput (current)", sample && dt > 0 ? $"{current:N2} Mbit/s" : "-");
        Set("Time to first byte (avg)", $"{avgTtfb:N0} ms");
        Set("Response time avg", $"{(ms.Length > 0 ? ms.Average() : 0):N0} ms");
        Set("Response time p50", $"{Pct(50):N0} ms");
        Set("Response time p95", $"{Pct(95):N0} ms");
        Set("Response time max", $"{(ms.Length > 0 ? ms[^1] : 0):N0} ms");
        foreach (var c in byCode)
            Set(c.Key == 0 ? "No response" : $"HTTP {c.Key}", c.Value.ToString("N0"));
        // Drop status rows left over from a previous run.
        foreach (ListViewItem item in view.Items)
            if ((item.Name == "No response" || item.Name.StartsWith("HTTP ")) &&
                !byCode.Any(c => (c.Key == 0 ? "No response" : $"HTTP {c.Key}") == item.Name))
                item.Remove();
        view.EndUpdate();

        if (!sample || dt <= 0) return;
        throughputGraph.Add(secs, current);
        rateGraph.Add(secs, (ms.Length - lastCount) / dt);
        if (!double.IsNaN(intervalAvg)) latencyGraph.Add(secs, intervalAvg);   // no completed request, no point
        lastBytes = total; lastSecs = secs; lastCount = ms.Length;
        status.Text = $"Running… {secs:N0} s";
    }

    void Set(string metric, string value)
    {
        var item = view.Items[metric];
        if (item == null)
        {
            item = view.Items.Add(metric, metric, -1);
            item.SubItems.Add(value);
        }
        else if (item.SubItems[1].Text != value) item.SubItems[1].Text = value;
    }
}
