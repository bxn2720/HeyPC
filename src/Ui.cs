using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace HeyPC
{
    static class Theme
    {
        public static readonly Color Side = Color.FromArgb(17, 18, 23);
        public static readonly Color Back = Color.FromArgb(24, 26, 31);
        public static readonly Color Panel = Color.FromArgb(37, 40, 49);
        public static readonly Color Border = Color.FromArgb(70, 75, 88);
        public static readonly Color Text = Color.FromArgb(236, 238, 242);
        public static readonly Color Muted = Color.FromArgb(150, 156, 168);
        public static readonly Color Accent = Color.FromArgb(92, 200, 160);
        public static readonly Color Mine = Color.FromArgb(30, 84, 72);
        public static readonly Color Busy = Color.FromArgb(240, 180, 80);
        public static readonly Color Error = Color.FromArgb(240, 120, 110);

        public static Button Button(string text)
        {
            var b = new Button { Text = text, FlatStyle = FlatStyle.Flat, BackColor = Panel, ForeColor = Text, AutoSize = true, Padding = new Padding(8, 3, 8, 3) };
            b.FlatAppearance.BorderColor = Border;
            return b;
        }

        /// <summary>The one button that matters most on a page.</summary>
        public static Button MainButton(string text)
        {
            Button b = Button(text);
            b.BackColor = Accent;
            b.ForeColor = Color.FromArgb(10, 30, 24);
            b.FlatAppearance.BorderColor = Accent;
            return b;
        }

        /// <summary>Dark title bar and scroll bars, where Windows can do that.</summary>
        public static void Darken(Control c)
        {
            EventHandler apply = (s, e) =>
            {
                try
                {
                    int on = 1;
                    if (c is Form) DwmSetWindowAttribute(c.Handle, 20, ref on, 4);
                    else SetWindowTheme(c.Handle, "DarkMode_Explorer", null);
                }
                catch (Exception) { /* older Windows: stays light */ }
            };
            c.HandleCreated += apply;
            if (c.IsHandleCreated) apply(null, null);
        }

        public static GraphicsPath Rounded(RectangleF r, float radius)
        {
            float d = radius * 2;
            var p = new GraphicsPath();
            p.AddArc(r.Left, r.Top, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr window, string app, string ids);
    }

    /// <summary>The round status light. It grows with the microphone level.</summary>
    class Orb : Control
    {
        int level;
        Color color = Theme.Muted;

        public Orb()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.ResizeRedraw, true);
        }

        public int Level { set { level = value; Invalidate(); } }
        public Color Color { set { color = value; Invalidate(); } }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float max = Math.Min(Width, Height) - 4, core = max * 0.5f;
            float ring = core + (max - core) * Math.Min(100, level) / 100f;
            using (var glow = new SolidBrush(Color.FromArgb(70, color))) Circle(e.Graphics, glow, ring);
            using (var solid = new SolidBrush(color)) Circle(e.Graphics, solid, core);
        }

        void Circle(Graphics g, Brush b, float d)
        {
            g.FillEllipse(b, (Width - d) / 2, (Height - d) / 2, d, d);
        }
    }

    /// <summary>One entry of the menu on the left.</summary>
    class NavButton : Button
    {
        bool selected;

        public NavButton(string text)
        {
            Text = text;
            Dock = DockStyle.Top;
            Height = 42;
            Margin = new Padding(0, 0, 0, 4);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            FlatAppearance.MouseOverBackColor = Theme.Back;
            TextAlign = ContentAlignment.MiddleLeft;
            Padding = new Padding(12, 0, 0, 0);
            Font = new Font("Segoe UI", 10.5f);
            Selected = false;
        }

        public bool Selected
        {
            get { return selected; }
            set
            {
                selected = value;
                BackColor = value ? Theme.Panel : Theme.Side;
                ForeColor = value ? Theme.Text : Theme.Muted;
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (selected) using (var b = new SolidBrush(Theme.Accent)) e.Graphics.FillRectangle(b, 0, Height * 0.25f, 3, Height * 0.5f);
        }
    }

    enum Bubble { User, Answer, Note, Error }

    /// <summary>What was said and done, as a chat: you on the right, HeyPC on the left.</summary>
    class Transcript : ScrollableControl
    {
        class Entry
        {
            public Bubble Kind;
            public string Who, Text, Time;
            public Rectangle Box; // where it is when scrolled to the top
        }

        readonly List<Entry> entries = new List<Entry>();
        readonly Font small = new Font("Segoe UI", 8.25f), body = new Font("Segoe UI", 10.5f);
        const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix;
        const int Gap = 12, PadX = 14, PadY = 9;
        int measuredWidth = -1;
        Entry clicked;

        public string EmptyText = "";

        public Transcript()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            AutoScroll = true;
            BackColor = Theme.Back;
            TabStop = true;
            AccessibleRole = AccessibleRole.Text;
            Theme.Darken(this);

            var menu = new ContextMenuStrip();
            ToolStripItem one = menu.Items.Add(L.T("Copy", "Kopieren"), null, (s, e) => { if (clicked != null) Copy(clicked.Text); });
            ToolStripItem all = menu.Items.Add(L.T("Copy everything", "Alles kopieren"), null, (s, e) => CopyAll());
            menu.Opening += (s, e) =>
            {
                Point at = PointToClient(MousePosition);
                at.Offset(0, -AutoScrollPosition.Y);
                clicked = entries.FirstOrDefault(x => x.Box.Contains(at));
                one.Enabled = clicked != null;
                all.Enabled = entries.Count > 0;
            };
            ContextMenuStrip = menu;
        }

        public int Count { get { return entries.Count; } }

        public void Add(Bubble kind, string who, string text)
        {
            entries.Add(new Entry { Kind = kind, Who = who, Text = text, Time = DateTime.Now.ToString("HH:mm") });
            if (entries.Count > 500) entries.RemoveAt(0);
            Text = string.Join("\r\n", entries.Select(e => e.Time + "  " + e.Who + ":  " + e.Text)); // for screen readers
            Arrange(true);
        }

        public void Clear()
        {
            entries.Clear();
            Text = "";
            Arrange(true);
        }

        public void CopyAll()
        {
            Copy(Text);
        }

        static void Copy(string text)
        {
            try { if (text.Length > 0) Clipboard.SetText(text); }
            catch (ExternalException) { /* another program is using the clipboard */ }
        }

        /// <summary>Works out where everything goes.</summary>
        void Arrange(bool toEnd)
        {
            int width = ClientSize.Width;
            if (width < 60) return;
            measuredWidth = width;
            int y = 4, most = Math.Max(120, Math.Min(620, (int)(width * 0.78)) - 2 * PadX);
            foreach (Entry e in entries)
            {
                bool note = e.Kind == Bubble.Note;
                Size size = TextRenderer.MeasureText(e.Text, note ? small : body, new Size(note ? width - 40 : most, int.MaxValue), Wrap);
                if (note) e.Box = new Rectangle(20, y, width - 40, size.Height);
                else
                {
                    y += small.Height + 3; // name and time above the bubble
                    int w = size.Width + 2 * PadX + 2;
                    e.Box = new Rectangle(e.Kind == Bubble.User ? width - w - 6 : 2, y, w, size.Height + 2 * PadY);
                }
                y = e.Box.Bottom + Gap;
            }
            AutoScrollMinSize = new Size(0, y);
            if (toEnd) AutoScrollPosition = new Point(0, y);
            Invalidate();
        }

        protected override void OnClientSizeChanged(EventArgs e)
        {
            base.OnClientSizeChanged(e);
            if (ClientSize.Width != measuredWidth) Arrange(true);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            base.OnMouseDown(e);
        }

        protected override bool IsInputKey(Keys key)
        {
            return key == Keys.Up || key == Keys.Down || base.IsInputKey(key);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            int move = e.KeyCode == Keys.Up ? -40 : e.KeyCode == Keys.Down ? 40 : e.KeyCode == Keys.PageUp ? -Height + 40 : e.KeyCode == Keys.PageDown ? Height - 40 : 0;
            if (move != 0) AutoScrollPosition = new Point(0, Math.Max(0, move - AutoScrollPosition.Y));
            else if (e.KeyData == (Keys.Control | Keys.C)) CopyAll();
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            if (entries.All(x => x.Kind == Bubble.Note) && EmptyText.Length > 0)
                TextRenderer.DrawText(g, EmptyText, body, new Rectangle(20, 0, Width - 40, Height), Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            foreach (Entry x in entries)
            {
                Rectangle box = x.Box;
                box.Offset(0, AutoScrollPosition.Y);
                if (box.Bottom < 0 || box.Top - 30 > Height) continue;
                if (x.Kind == Bubble.Note)
                {
                    TextRenderer.DrawText(g, x.Text, small, box, Theme.Muted, Wrap | TextFormatFlags.HorizontalCenter);
                    continue;
                }
                bool mine = x.Kind == Bubble.User;
                TextRenderer.DrawText(g, x.Who + "  " + x.Time, small, new Rectangle(4, box.Top - small.Height - 3, Width - 12 - (Width - ClientSize.Width), small.Height + 2), Theme.Muted,
                    TextFormatFlags.NoPrefix | (mine ? TextFormatFlags.Right : TextFormatFlags.Left));
                using (GraphicsPath shape = Theme.Rounded(new RectangleF(box.X + 0.5f, box.Y + 0.5f, box.Width - 1, box.Height - 1), 11))
                {
                    using (var fill = new SolidBrush(mine ? Theme.Mine : Theme.Panel)) g.FillPath(fill, shape);
                    if (x.Kind == Bubble.Error) using (var pen = new Pen(Theme.Error)) g.DrawPath(pen, shape);
                }
                TextRenderer.DrawText(g, x.Text, body, new Rectangle(box.X + PadX, box.Y + PadY, box.Width - 2 * PadX + 2, box.Height - 2 * PadY + 2), x.Kind == Bubble.Error ? Theme.Error : Theme.Text, Wrap);
            }
        }
    }
}
