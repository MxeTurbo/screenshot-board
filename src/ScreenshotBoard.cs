using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

static class Program
{
    [STAThread]
    static void Main()
    {
        Application.EnableVisualStyles();
        Application.Run(new MainForm());
    }
}

class Item
{
    public Image Img;
    public float X, Y;      // world position
    public string Name = ""; // file name once saved/loaded
    public float W { get { return Img.Width; } }
    public float H { get { return Img.Height; } }
}

class Stroke
{
    public List<PointF> Points = new List<PointF>(); // world positions
    public Color Color;
    public float Width;                              // world units
}

class Row
{
    public Rectangle Rect;
    public string Text;
    public Color Color;
    public Action Action;   // null = header
    public bool Segment;    // part of the Move/Draw switch
    public int Dot = -1;    // pen colour index
}

class Canvas : Panel
{
    public Canvas()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = Color.FromArgb(30, 30, 30);
        AllowDrop = true;
    }
}

class MainForm : Form
{
    static readonly string[] Exts = { ".png", ".jpg", ".jpeg", ".bmp", ".gif" };
    const string BoardFile = "board.txt";

    readonly Canvas canvas = new Canvas();

    // look: near-black window, Mac-style dots, rounded sidebar on the right
    static readonly Color Back = Color.FromArgb(30, 30, 30), Line = Color.FromArgb(54, 54, 54),
        Hover = Color.FromArgb(54, 54, 54), Track = Color.FromArgb(42, 42, 42),
        Muted = Color.FromArgb(154, 154, 154), Accent = Color.FromArgb(10, 132, 255);
    static readonly Color[] Lights = { Color.FromArgb(255, 95, 87), Color.FromArgb(254, 188, 46), Color.FromArgb(40, 200, 64) };
    readonly Font textFont = new Font("Segoe UI", 9.75f), smallFont = new Font("Segoe UI", 8.25f);
    readonly List<Row> rows = new List<Row>();
    Rectangle side, track;
    Row hover;
    readonly List<Item> items = new List<Item>(); // back to front
    Item sel;
    float scale = 0.5f, ox = 40, oy = 40;
    Point? mouse;          // last mouse position over canvas
    Point last;            // for dragging
    bool panning, moving;

    // drawing: strokes sit on top of all images
    const string StrokeTag = "*stroke"; // '*' can't occur in a file name
    static readonly Color[] PenColors = { Color.FromArgb(255, 69, 58), Color.FromArgb(255, 214, 10), Color.FromArgb(48, 209, 88), Color.FromArgb(10, 132, 255), Color.White, Color.Black };
    readonly List<Stroke> strokes = new List<Stroke>();
    Stroke current;
    bool penMode;
    int colorIndex;

    public MainForm()
    {
        Text = "Screenshot Board";
        Size = new Size(1100, 750);
        KeyPreview = true;
        AllowDrop = true;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

        BackColor = Back;
        DoubleBuffered = true;
        ResizeRedraw = true;
        MinimumSize = new Size(720, 500);
        Controls.Add(canvas);
        LayoutUi();
        canvas.Paint += OnPaint;
        canvas.MouseDown += OnMouseDown;
        canvas.MouseMove += OnMouseMove;
        canvas.MouseUp += delegate { panning = moving = false; current = null; };
        canvas.MouseWheel += OnWheel;
        canvas.MouseEnter += delegate { canvas.Focus(); };
        canvas.MouseLeave += delegate { mouse = null; };
        KeyDown += OnKeyDown;

        DragEventHandler enter = delegate(object s, DragEventArgs e) { e.Effect = DragDropEffects.Copy; };
        DragEventHandler drop = delegate(object s, DragEventArgs e)
        {
            var files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null) return;
            Point p = canvas.PointToClient(new Point(e.X, e.Y));
            PointF w = ToWorld(p);
            foreach (var f in files) { var it = LoadItem(f); if (it != null) { it.X = w.X; it.Y = w.Y; Add(it); w.X += it.W + 20; } }
        };
        canvas.DragEnter += enter; canvas.DragDrop += drop;
        DragEnter += enter; DragDrop += drop;
    }

    void SetPen(bool on)
    {
        penMode = on;
        sel = null;
        canvas.Cursor = on ? Cursors.Cross : Cursors.Default;
        canvas.Invalidate();
        Invalidate();
    }

    void Undo()
    {
        if (strokes.Count == 0) return;
        strokes.RemoveAt(strokes.Count - 1);
        current = null;
        canvas.Invalidate();
    }

    // ---- window chrome + sidebar ----
    static Rectangle LightRect(int i) { return new Rectangle(12 + i * 20, 12, 12, 12); }

    void LayoutUi()
    {
        int w = ClientSize.Width, h = ClientSize.Height;
        side = new Rectangle(w - 197, 33, 186, h - 44);
        canvas.Bounds = new Rectangle(6, 36, Math.Max(1, side.Left - 12), Math.Max(1, h - 42));

        rows.Clear();
        int y = side.Top + 12;
        AddRow(ref y, "Paste screenshot", Accent, Paste);
        AddHeader(ref y, "Board");
        AddRow(ref y, "Load…", Color.White, delegate { OnLoad(this, EventArgs.Empty); });
        AddRow(ref y, "Save…", Color.White, delegate { OnSave(this, EventArgs.Empty); });
        AddRow(ref y, "Clear", Color.White, delegate { OnClear(this, EventArgs.Empty); });
        AddHeader(ref y, "View");
        AddRow(ref y, "Fit all", Color.White, FitAll);
        AddHeader(ref y, "Pen");
        for (int i = 0; i < PenColors.Length; i++)
        {
            int index = i;
            rows.Add(new Row { Rect = new Rectangle(side.Left + 17 + i * 26, y + 4, 22, 22), Dot = i, Action = delegate { colorIndex = index; SetPen(true); } });
        }
        y += 32;
        AddRow(ref y, "Undo line", Color.White, Undo);

        track = new Rectangle(side.Left + 10, side.Bottom - 38, side.Width - 20, 26);
        int half = track.Width / 2;
        rows.Add(new Row { Rect = new Rectangle(track.Left, track.Top, half, track.Height), Text = "Move", Segment = true, Action = delegate { SetPen(false); } });
        rows.Add(new Row { Rect = new Rectangle(track.Left + half, track.Top, track.Width - half, track.Height), Text = "Draw", Segment = true, Action = delegate { SetPen(true); } });
        hover = null;
        Invalidate();
    }

    void AddHeader(ref int y, string text)
    {
        y += 10;
        rows.Add(new Row { Rect = new Rectangle(side.Left + 10, y, side.Width - 20, 20), Text = text, Color = Muted });
        y += 20;
    }

    void AddRow(ref int y, string text, Color color, Action action)
    {
        rows.Add(new Row { Rect = new Rectangle(side.Left + 10, y, side.Width - 20, 29), Text = text, Color = color, Action = action });
        y += 29;
    }

    static GraphicsPath Round(Rectangle r, int radius)
    {
        int d = radius * 2;
        var p = new GraphicsPath();
        p.AddArc(r.Left, r.Top, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    static void Fill(Graphics g, Rectangle r, int radius, Color c)
    {
        using (var path = Round(r, radius))
        using (var brush = new SolidBrush(c)) g.FillPath(brush, path);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        for (int i = 0; i < 3; i++)
            using (var brush = new SolidBrush(Lights[i])) g.FillEllipse(brush, LightRect(i));
        using (var path = Round(side, 10))
        using (var pen = new Pen(Line)) g.DrawPath(pen, path);
        Fill(g, track, 7, Track);

        foreach (Row r in rows)
        {
            if (r.Dot >= 0)
            {
                using (var brush = new SolidBrush(PenColors[r.Dot]))
                    g.FillEllipse(brush, r.Rect.Left + 4, r.Rect.Top + 4, 14, 14);
                if (r.Dot == colorIndex || r == hover)
                    using (var pen = new Pen(r.Dot == colorIndex ? Color.White : Muted, 1.5f))
                        g.DrawEllipse(pen, r.Rect.Left + 1, r.Rect.Top + 1, 20, 20);
            }
            else if (r.Segment)
            {
                bool on = (r.Text == "Draw") == penMode;
                if (on) Fill(g, r.Rect, 7, Color.FromArgb(58, 58, 58));
                TextRenderer.DrawText(g, r.Text, smallFont, r.Rect, on || r == hover ? Color.White : Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
            else
            {
                if (r == hover) Fill(g, r.Rect, 6, Hover);
                var box = new Rectangle(r.Rect.Left + 8, r.Rect.Top, r.Rect.Width - 8, r.Rect.Height);
                TextRenderer.DrawText(g, r.Text, r.Action == null ? smallFont : textFont, box, r.Color,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            }
        }
    }

    Row RowAt(Point p) { return rows.FirstOrDefault(r => r.Action != null && r.Rect.Contains(p)); }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Row r = RowAt(e.Location);
        if (r != hover) { hover = r; Invalidate(); }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (hover != null) { hover = null; Invalidate(); }
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button != MouseButtons.Left) return;
        if (LightRect(0).Contains(e.Location)) Close();
        else if (LightRect(1).Contains(e.Location)) WindowState = FormWindowState.Minimized;
        else if (LightRect(2).Contains(e.Location))
            WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
        else { Row r = RowAt(e.Location); if (r != null) r.Action(); }
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (textFont != null) LayoutUi();
    }

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool IsZoomed(IntPtr hwnd);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern int GetSystemMetrics(int index);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

    struct NativeRect { public int Left, Top, Right, Bottom; }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int dark = 1, round = 2, border = 0x00484848;
        DwmSetWindowAttribute(Handle, 20, ref dark, 4);
        DwmSetWindowAttribute(Handle, 33, ref round, 4);
        DwmSetWindowAttribute(Handle, 34, ref border, 4);
        SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, 0x37); // re-read the frame
    }

    // Remove the Windows title bar but keep resizing, snapping and the shadow.
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x83 && m.WParam != IntPtr.Zero) // WM_NCCALCSIZE: the whole window is ours
        {
            if (IsZoomed(m.HWnd))
            {
                var rc = (NativeRect)m.GetLParam(typeof(NativeRect));
                int fx = GetSystemMetrics(32) + GetSystemMetrics(92), fy = GetSystemMetrics(33) + GetSystemMetrics(92);
                rc.Left += fx; rc.Right -= fx; rc.Top += fy; rc.Bottom -= fy;
                System.Runtime.InteropServices.Marshal.StructureToPtr(rc, m.LParam, false);
            }
            m.Result = IntPtr.Zero;
            return;
        }
        if (m.Msg == 0x84) // WM_NCHITTEST: resize edges and draggable top strip
        {
            long l = m.LParam.ToInt64();
            Point p = PointToClient(new Point((short)(l & 0xFFFF), (short)((l >> 16) & 0xFFFF)));
            int hit = 1;
            if (WindowState != FormWindowState.Maximized)
            {
                bool left = p.X < 6, right = p.X >= ClientSize.Width - 6, top = p.Y < 6, bottom = p.Y >= ClientSize.Height - 6;
                if (top) hit = left ? 13 : right ? 14 : 12;
                else if (bottom) hit = left ? 16 : right ? 17 : 15;
                else if (left) hit = 10;
                else if (right) hit = 11;
            }
            if (hit == 1 && p.Y < 33 && p.X > 72) hit = 2;
            m.Result = (IntPtr)hit;
            return;
        }
        base.WndProc(ref m);
    }
    // ---- coordinates ----
    PointF ToWorld(Point p) { return new PointF((p.X - ox) / scale, (p.Y - oy) / scale); }

    Item HitTest(Point p)
    {
        PointF w = ToWorld(p);
        for (int i = items.Count - 1; i >= 0; i--)
        {
            Item it = items[i];
            if (w.X >= it.X && w.X <= it.X + it.W && w.Y >= it.Y && w.Y <= it.Y + it.H) return it;
        }
        return null;
    }

    void UpdateInfoTitle() { Text = "Screenshot Board - " + Math.Round(scale * 100) + "%"; }

    // ---- painting ----
    void OnPaint(object s, PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.InterpolationMode = scale < 1 ? InterpolationMode.HighQualityBicubic : InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        if (items.Count == 0 && strokes.Count == 0)
            TextRenderer.DrawText(g, "Nothing here yet", textFont, canvas.ClientRectangle, Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        g.TranslateTransform(ox, oy);
        g.ScaleTransform(scale, scale);
        foreach (Item it in items)
        {
            g.DrawImage(it.Img, it.X, it.Y, it.W, it.H);
            using (var pen = new Pen(it == sel ? SystemColors.Highlight : Color.FromArgb(70, 70, 76), (it == sel ? 3f : 1f) / scale))
                g.DrawRectangle(pen, it.X, it.Y, it.W, it.H);
        }

        g.SmoothingMode = SmoothingMode.AntiAlias;
        foreach (Stroke st in strokes)
        {
            if (st.Points.Count == 1)
            {
                using (var brush = new SolidBrush(st.Color))
                    g.FillEllipse(brush, st.Points[0].X - st.Width / 2, st.Points[0].Y - st.Width / 2, st.Width, st.Width);
            }
            else
            {
                using (var pen = new Pen(st.Color, st.Width) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                    g.DrawLines(pen, st.Points.ToArray());
            }
        }
    }

    // ---- mouse ----
    void OnMouseDown(object s, MouseEventArgs e)
    {
        canvas.Focus();
        last = e.Location;
        if (penMode && e.Button == MouseButtons.Left)
        {
            current = new Stroke { Color = PenColors[colorIndex], Width = 4f / scale }; // 4 px at the current zoom
            current.Points.Add(ToWorld(e.Location));
            strokes.Add(current);
            canvas.Invalidate();
            return;
        }
        Item hit = e.Button == MouseButtons.Left ? HitTest(e.Location) : null;
        if (hit != null)
        {
            sel = hit; moving = true;
            items.Remove(hit); items.Add(hit); // bring to front
        }
        else
        {
            if (e.Button == MouseButtons.Left) sel = null;
            panning = true;
        }
        canvas.Invalidate();
    }

    void OnMouseMove(object s, MouseEventArgs e)
    {
        mouse = e.Location;
        int dx = e.X - last.X, dy = e.Y - last.Y;
        last = e.Location;
        if (current != null) { current.Points.Add(ToWorld(e.Location)); canvas.Invalidate(); return; }
        if (moving && sel != null) { sel.X += dx / scale; sel.Y += dy / scale; canvas.Invalidate(); }
        else if (panning) { ox += dx; oy += dy; canvas.Invalidate(); }
        canvas.Cursor = moving || panning ? Cursors.SizeAll : penMode ? Cursors.Cross : (HitTest(e.Location) != null ? Cursors.Hand : Cursors.Default);
    }

    void OnWheel(object s, MouseEventArgs e)
    {
        float factor = (float)Math.Pow(1.15, e.Delta / 120.0);
        float ns = Math.Max(0.02f, Math.Min(16f, scale * factor));
        PointF w = ToWorld(e.Location);
        scale = ns;
        ox = e.X - w.X * scale;
        oy = e.Y - w.Y * scale;
        UpdateInfoTitle();
        canvas.Invalidate();
    }

    // ---- adding / removing ----
    void Add(Item it)
    {
        items.Add(it); sel = it; canvas.Invalidate();
    }

    Item LoadItem(string path)
    {
        if (!Exts.Contains(Path.GetExtension(path).ToLowerInvariant())) return null;
        try
        {
            var ms = new MemoryStream(File.ReadAllBytes(path)); // stream must stay open for the image
            return new Item { Img = Image.FromStream(ms), Name = Path.GetFileName(path) };
        }
        catch { return null; }
    }

    void FitAll()
    {
        // corners of every image plus every drawn point
        var pts = new List<PointF>();
        foreach (Item i in items) { pts.Add(new PointF(i.X, i.Y)); pts.Add(new PointF(i.X + i.W, i.Y + i.H)); }
        foreach (Stroke st in strokes) pts.AddRange(st.Points);
        if (pts.Count == 0) { scale = 0.5f; ox = 40; oy = 40; UpdateInfoTitle(); canvas.Invalidate(); return; }
        float minX = pts.Min(p => p.X), minY = pts.Min(p => p.Y);
        float maxX = pts.Max(p => p.X), maxY = pts.Max(p => p.Y);
        float bw = Math.Max(1, maxX - minX), bh = Math.Max(1, maxY - minY);
        scale = Math.Max(0.02f, Math.Min(16f, Math.Min(canvas.Width / bw, canvas.Height / bh) * 0.92f));
        ox = (canvas.Width - bw * scale) / 2 - minX * scale;
        oy = (canvas.Height - bh * scale) / 2 - minY * scale;
        UpdateInfoTitle();
        canvas.Invalidate();
    }

    void Paste()
    {
        PointF at = mouse.HasValue ? ToWorld(mouse.Value) : ToWorld(new Point(canvas.Width / 3, canvas.Height / 3));
        if (Clipboard.ContainsImage())
        {
            Image img = Clipboard.GetImage();
            if (img != null) Add(new Item { Img = img, X = at.X, Y = at.Y });
        }
        else if (Clipboard.ContainsFileDropList())
        {
            foreach (string f in Clipboard.GetFileDropList())
            {
                var it = LoadItem(f);
                if (it != null) { it.X = at.X; it.Y = at.Y; Add(it); at.X += it.W + 20; }
            }
        }
    }

    void OnKeyDown(object s, KeyEventArgs e)
    {
        if (e.Control && e.KeyCode == Keys.V)
        {
            Paste();
            e.Handled = true;
        }
        else if (e.KeyCode == Keys.Delete && sel != null)
        {
            items.Remove(sel); sel.Img.Dispose(); sel = null; canvas.Invalidate();
        }
        else if (e.Control && e.KeyCode == Keys.Z) Undo();
        else if (e.KeyCode == Keys.P && !e.Control) SetPen(!penMode);
        else if (e.KeyCode == Keys.Escape && penMode) SetPen(false);
    }

    // ---- save / load / clear ----
    string PickFolder(string desc)
    {
        using (var d = new FolderBrowserDialog { Description = desc })
            return d.ShowDialog(this) == DialogResult.OK ? d.SelectedPath : null;
    }

    void OnSave(object s, EventArgs e)
    {
        var folder = PickFolder("Save board to folder");
        if (folder == null) return;
        string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        int n = 0;
        var lines = new List<string>();
        foreach (Item it in items)
        {
            n++;
            if (it.Name.Length == 0) it.Name = "screenshot-" + stamp + "-" + n + ".png";
            string path = Path.Combine(folder, it.Name);
            if (!File.Exists(path)) it.Img.Save(path, ImageFormat.Png);
            lines.Add(string.Join("\t", new string[] {
                it.Name,
                it.X.ToString(CultureInfo.InvariantCulture),
                it.Y.ToString(CultureInfo.InvariantCulture) }));
        }
        foreach (Stroke st in strokes)
        {
            lines.Add(string.Join("\t", new string[] {
                StrokeTag,
                st.Color.ToArgb().ToString(CultureInfo.InvariantCulture),
                st.Width.ToString(CultureInfo.InvariantCulture),
                string.Join(";", st.Points.Select(p => p.X.ToString(CultureInfo.InvariantCulture) + "," + p.Y.ToString(CultureInfo.InvariantCulture)).ToArray()) }));
        }
        File.WriteAllLines(Path.Combine(folder, BoardFile), lines.ToArray());
    }

    void OnLoad(object s, EventArgs e)
    {
        var folder = PickFolder("Load board from folder");
        if (folder == null) return;
        var loaded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string board = Path.Combine(folder, BoardFile);
        if (File.Exists(board))
        {
            foreach (string line in File.ReadAllLines(board))
            {
                string[] p = line.Split('\t');
                float x, y;
                if (p[0] == StrokeTag) { var st = ParseStroke(p); if (st != null) strokes.Add(st); continue; }
                if (p.Length < 3 || !float.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out x)
                    || !float.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out y)) continue;
                var it = LoadItem(Path.Combine(folder, p[0]));
                if (it == null) continue;
                it.X = x; it.Y = y; items.Add(it); loaded.Add(p[0]);
            }
        }
        // images not in board.txt: lay them out in rows to the right of / below everything
        float startX = items.Count > 0 ? items.Min(i => i.X) : 0;
        float cx = startX, cy = items.Count > 0 ? items.Max(i => i.Y + i.H) + 40 : 0, rowH = 0;
        foreach (string f in Directory.GetFiles(folder).OrderBy(File.GetLastWriteTime))
        {
            if (loaded.Contains(Path.GetFileName(f))) continue;
            var it = LoadItem(f);
            if (it == null) continue;
            if (cx > startX + 3000) { cx = startX; cy += rowH + 40; rowH = 0; }
            it.X = cx; it.Y = cy; cx += it.W + 40; rowH = Math.Max(rowH, it.H);
            items.Add(it);
        }
        sel = null;
        FitAll();
    }

    static Stroke ParseStroke(string[] p)
    {
        try
        {
            var ci = CultureInfo.InvariantCulture;
            var st = new Stroke { Color = Color.FromArgb(int.Parse(p[1], ci)), Width = float.Parse(p[2], ci) };
            foreach (string pair in p[3].Split(';'))
            {
                string[] xy = pair.Split(',');
                st.Points.Add(new PointF(float.Parse(xy[0], ci), float.Parse(xy[1], ci)));
            }
            return st;
        }
        catch { return null; } // skip a damaged line
    }

    void OnClear(object s, EventArgs e)
    {
        foreach (Item it in items) it.Img.Dispose();
        items.Clear(); strokes.Clear(); sel = null; current = null;
        canvas.Invalidate();
    }
}
