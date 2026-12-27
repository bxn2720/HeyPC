using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace HeyPC
{
    enum WaveState { Off, Listening, Thinking, Speaking }

    /// <summary>
    /// The glowing waves at the top edge of the screen. They come out while HeyPC listens, works or speaks,
    /// also when its window is in the tray. Short answers open up below them. The window never takes clicks or the keyboard focus.
    /// </summary>
    class Waves : Form
    {
        // Everything in pixels at 100 percent scaling.
        const int AreaWidth = 560, AreaHeight = 400, WavesOnly = 110;
        const float PillWidth = 330, PillHeight = 58, Shoulder = 14, Corner = 40;
        const float CardWidth = 460, CardText = 380, MaxAnswer = 230;
        const float PictureWidth = 96, PictureHeight = 120, PictureGap = 18;
        // Even a command that is done at once stays visible for a moment.
        const double MinSeconds = 0.9;

        static readonly Color[] Colors =
        {
            Color.FromArgb(64, 224, 170), Color.FromArgb(60, 170, 255), Color.FromArgb(150, 100, 255), Color.FromArgb(255, 95, 170)
        };

        readonly Func<WaveState> current;
        readonly Timer timer = new Timer { Interval = 15 };
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly float scale;
        readonly int width, height;
        IntPtr screenDc, memoryDc, dib, oldObject;
        Bitmap canvas;

        WaveState state;
        double last, lookUntil, openUntil, phase, open, loudness, micLevel;

        // The card with question and answer
        string question = "", answer = "", detail = "";
        Bitmap picture;
        float questionHeight, answerHeight, answerSize, detailHeight;
        double cardUntil, cardOpen;

        public Waves(Func<WaveState> current)
        {
            this.current = current;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Text = "HeyPC waves";
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) scale = g.DpiX / 96f;
            width = (int)(AreaWidth * scale);
            height = (int)(AreaHeight * scale);
            timer.Tick += (s, e) => Tick();
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams p = base.CreateParams;
                p.ExStyle |= 0x80000 | 0x20 | 0x08000000 | 0x80 | 0x8; // layered, click-through, no focus, not in Alt+Tab, on top
                return p;
            }
        }

        /// <summary>Microphone level, 0 to 100.</summary>
        public int Level { set { micLevel = value; } }

        /// <summary>Creates the window ahead of time, so that it appears without delay later.</summary>
        public void Prepare()
        {
            if (canvas == null && Handle != IntPtr.Zero) CreateCanvas();
        }

        /// <summary>Something changed: look at the state and show or hide.</summary>
        public void Look()
        {
            double now = clock.Elapsed.TotalSeconds;
            // Speech starts a little after it was requested, so keep looking for a moment.
            lookUntil = now + 1;
            if (current() != WaveState.Off) openUntil = now + MinSeconds;
            if (timer.Enabled) return;
            last = now;
            timer.Start();
        }

        /// <summary>Opens below the waves. Stays until it was read and spoken.</summary>
        public void ShowCard(string question, string answer, string detail = "", Bitmap picture = null)
        {
            this.question = question ?? "";
            this.answer = answer ?? "";
            this.detail = detail ?? "";
            this.picture = picture;
            answerSize = this.answer.Length <= 22 ? 34 : this.answer.Length <= 70 ? 23 : 17;
            using (var bmp = new Bitmap(1, 1))
            using (Graphics g = Graphics.FromImage(bmp))
            using (Font small = QuestionFont(), big = AnswerFont())
            using (StringFormat format = Centered())
            {
                g.TextRenderingHint = TextRenderingHint.AntiAlias;
                questionHeight = this.question.Length == 0 ? 0 : Math.Min(small.GetHeight(96) * 2 + 2, g.MeasureString(this.question, small, new SizeF(TextWidth, 1000), format).Height);
                detailHeight = this.detail.Length == 0 ? 0 : Math.Min(small.GetHeight(96) * 2 + 2, g.MeasureString(this.detail, small, new SizeF(TextWidth, 1000), format).Height) + 4;
                answerHeight = Math.Min(MaxAnswer, g.MeasureString(this.answer, big, new SizeF(TextWidth, 1000), format).Height + 2);
                // A date next to a picture should stay in one line.
                if (picture != null && answerSize == 34 && answerHeight > 60)
                {
                    answerSize = 26;
                    using (Font smaller = AnswerFont()) answerHeight = g.MeasureString(this.answer, smaller, new SizeF(TextWidth, 1000), format).Height + 2;
                }
            }
            cardUntil = clock.Elapsed.TotalSeconds + (picture == null ? 4 : 6) + 0.06 * (this.question.Length + this.answer.Length + this.detail.Length);
            Look();
        }

        public void HideCard()
        {
            cardUntil = 0;
        }

        static Font QuestionFont() { return new Font("Segoe UI", 16, GraphicsUnit.Pixel); }
        Font AnswerFont() { return new Font("Segoe UI Semibold", answerSize, GraphicsUnit.Pixel); }

        float TextWidth
        {
            get { return picture == null ? CardText : CardText - PictureWidth - PictureGap; }
        }

        StringFormat Centered()
        {
            return new StringFormat(StringFormat.GenericTypographic) { Alignment = picture == null ? StringAlignment.Center : StringAlignment.Near, Trimming = StringTrimming.EllipsisWord, FormatFlags = StringFormatFlags.LineLimit };
        }

        float CardHeight
        {
            get { return Math.Max(TextHeight, picture == null ? 0 : PictureHeight) + 22; }
        }

        float TextHeight
        {
            get { return questionHeight + answerHeight + detailHeight + 2; }
        }

        /// <summary>Gone at once, for screenshots.</summary>
        public void HideNow()
        {
            open = 0;
            cardOpen = 0;
            cardUntil = 0;
            openUntil = 0;
            timer.Stop();
            Hide();
        }

        void Tick()
        {
            double now = clock.Elapsed.TotalSeconds, step = Math.Min(0.1, now - last);
            last = now;
            WaveState wanted = current();
            if (wanted != WaveState.Off) state = wanted;
            if (wanted == WaveState.Speaking && cardUntil > now) cardUntil = Math.Max(cardUntil, now + 2.5);
            bool card = now < cardUntil, show = wanted != WaveState.Off || now < openUntil || card;
            Advance(step, show, card, wanted == WaveState.Off);

            if (open < 0.01)
            {
                if (Visible) Hide();
                if (!show && now > lookUntil) timer.Stop();
                return;
            }
            if (!Visible)
            {
                Show();
                SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x1 | 0x2 | 0x10); // topmost again, keep size, position and focus
            }
            Present();
        }

        void Advance(double step, bool show, bool card, bool calm)
        {
            open += ((show ? 1 : 0) - open) * (1 - Math.Exp(-step * (show ? 11 : 9)));
            cardOpen += ((card ? 1 : 0) - cardOpen) * (1 - Math.Exp(-step * 10));
            if (!card && cardOpen < 0.005) cardOpen = 0;
            double target = calm ? 0.16 : state == WaveState.Listening ? 0.3 + 0.7 * Math.Sqrt(Math.Min(100, micLevel) / 100)
                : state == WaveState.Speaking ? 0.6 + 0.35 * Math.Sin(phase * 1.7) * Math.Sin(phase * 0.63)
                : 0.45;
            loudness += (target - loudness) * (1 - Math.Exp(-step * 12));
            phase += step * (state == WaveState.Thinking ? 7 : 4);
        }

        void Present()
        {
            if (canvas == null) CreateCanvas();
            // Only as much as there is to see: this runs next to games.
            int used = cardOpen > 0 ? Math.Min(height, (int)((WavesOnly + CardHeight) * scale)) : (int)(WavesOnly * scale);
            using (Graphics g = Graphics.FromImage(canvas))
            {
                g.SetClip(new Rectangle(0, 0, width, used));
                g.Clear(Color.Transparent);
                Draw(g);
            }
            Rectangle screen = Screen.PrimaryScreen.Bounds;
            var position = new Point(screen.Left + (screen.Width - width) / 2, screen.Top);
            var size = new Size(width, used);
            var source = new Point(0, 0);
            var blend = new BlendFunction { SourceConstantAlpha = 255, AlphaFormat = 1 };
            UpdateLayeredWindow(Handle, screenDc, ref position, ref size, memoryDc, ref source, 0, ref blend, 2);
        }

        /// <summary>One frame for the self test, as if the state had lasted for a while.</summary>
        public Bitmap Frame(WaveState shown, int level, double seconds)
        {
            state = shown;
            micLevel = level;
            for (double t = 0; t < seconds; t += 0.015) Advance(0.015, shown != WaveState.Off || cardUntil > 0, cardUntil > 0, shown == WaveState.Off);
            var bmp = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
            if (open >= 0.01) using (Graphics g = Graphics.FromImage(bmp)) Draw(g);
            return bmp;
        }

        void Draw(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.ScaleTransform(scale, scale);
            float w = (float)((PillWidth + (CardWidth - PillWidth) * cardOpen) * (0.35 + 0.65 * open)), top = (float)(PillHeight * open);
            float h = top + (float)(CardHeight * cardOpen * open), left = (AreaWidth - w) / 2;
            using (GraphicsPath pill = Pill(left, w, h))
            {
                var area = new RectangleF(0, -20, AreaWidth, AreaHeight + 20);
                double strength = open * (0.55 + 0.45 * loudness);
                foreach (var ring in new[] { new { Width = 34f, Alpha = 14 }, new { Width = 24f, Alpha = 20 }, new { Width = 15f, Alpha = 34 }, new { Width = 8f, Alpha = 60 }, new { Width = 2.5f, Alpha = 230 } })
                    using (Brush glow = Shimmer(area, (int)(ring.Alpha * strength)))
                    using (var pen = new Pen(glow, ring.Width) { LineJoin = LineJoin.Round }) g.DrawPath(pen, pill);
                using (var dark = new SolidBrush(Color.FromArgb(244, 9, 10, 16))) g.FillPath(dark, pill);
                if (h < 8) return;
                g.SetClip(pill, CombineMode.Intersect);
                for (int i = 0; i < Colors.Length; i++) DrawWave(g, i, left + Shoulder, w - 2 * Shoulder, top);
                if (cardOpen > 0.3) DrawCard(g, top, (cardOpen - 0.3) / 0.7 * open);
                g.ResetClip();
            }
        }

        void DrawCard(Graphics g, float top, double strength)
        {
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            float x = (AreaWidth - CardText) / 2;
            if (picture != null)
            {
                DrawPicture(g, new RectangleF(x, top + 2, PictureWidth, PictureHeight), (float)strength);
                x += PictureWidth + PictureGap;
                top += Math.Max(0, (PictureHeight - TextHeight) / 2);
            }
            using (Font small = QuestionFont(), big = AnswerFont())
            using (StringFormat format = Centered())
            using (var muted = new SolidBrush(Color.FromArgb((int)(190 * strength), 200, 205, 220)))
            using (var bright = new SolidBrush(Color.FromArgb((int)(255 * strength), 255, 255, 255)))
            {
                if (question.Length > 0) g.DrawString(question, small, muted, new RectangleF(x, top, TextWidth, questionHeight + 2), format);
                g.DrawString(answer, big, bright, new RectangleF(x, top + questionHeight + 2, TextWidth, answerHeight + 2), format);
                if (detail.Length > 0) g.DrawString(detail, small, muted, new RectangleF(x, top + questionHeight + answerHeight + 6, TextWidth, detailHeight + 2), format);
            }
        }

        /// <summary>Fills the frame. What is too much is cut off, less of it at the top, where the face is.</summary>
        void DrawPicture(Graphics g, RectangleF frame, float strength)
        {
            float zoom = Math.Max(frame.Width / picture.Width, frame.Height / picture.Height), w = frame.Width / zoom, h = frame.Height / zoom;
            var part = new RectangleF((picture.Width - w) / 2, (picture.Height - h) * 0.2f, w, h);
            const float d = 24;
            using (var shape = new GraphicsPath())
            using (var brush = new TextureBrush(picture, WrapMode.Clamp))
            {
                shape.AddArc(frame.Left, frame.Top, d, d, 180, 90);
                shape.AddArc(frame.Right - d, frame.Top, d, d, 270, 90);
                shape.AddArc(frame.Right - d, frame.Bottom - d, d, d, 0, 90);
                shape.AddArc(frame.Left, frame.Bottom - d, d, d, 90, 90);
                shape.CloseFigure();
                brush.TranslateTransform(frame.Left - part.Left * zoom, frame.Top - part.Top * zoom);
                brush.ScaleTransform(zoom, zoom);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.FillPath(brush, shape);
                // Comes in together with the text.
                if (strength < 0.99f) using (var dark = new SolidBrush(Color.FromArgb((int)(255 * (1 - Math.Max(0, strength))), 9, 10, 16))) g.FillPath(dark, shape);
            }
        }

        /// <summary>Hangs from the top edge like a drop: rounded below, flowing into the edge above.</summary>
        static GraphicsPath Pill(float left, float w, float h)
        {
            float s = Math.Min(Shoulder, h / 2), r = Math.Max(0.5f, Math.Min(h - s, Corner + (PillHeight - Shoulder - Corner) * Math.Max(0, 1 - (h - PillHeight) / 60))), right = left + w;
            float il = left + s, ir = right - s;
            const float k = 0.55f; // a Bézier curve that looks like a quarter circle
            var p = new GraphicsPath();
            p.StartFigure();
            p.AddLine(left, -20, left, 0);
            p.AddBezier(left, 0, left + s * k, 0, il, s * (1 - k), il, s);
            float side = h - r; // straight down to here
            p.AddLine(il, s, il, side);
            p.AddBezier(il, side, il, side + r * k, il + r * (1 - k), h, il + r, h);
            p.AddLine(il + r, h, ir - r, h);
            p.AddBezier(ir - r, h, ir - r * (1 - k), h, ir, side + r * k, ir, side);
            p.AddLine(ir, side, ir, s);
            p.AddBezier(ir, s, ir, s * (1 - k), right - s * k, 0, right, 0);
            p.AddLine(right, 0, right, -20);
            p.CloseFigure();
            return p;
        }

        /// <summary>The four colors side by side, slowly wandering along the edge.</summary>
        Brush Shimmer(RectangleF area, int alpha)
        {
            var brush = new LinearGradientBrush(area, Color.Black, Color.Black, 0f);
            const int stops = 9;
            var blend = new ColorBlend(stops);
            for (int i = 0; i < stops; i++)
            {
                double at = (double)i / (stops - 1);
                blend.Positions[i] = (float)at;
                blend.Colors[i] = Color.FromArgb(Math.Max(0, Math.Min(255, alpha)), Mix(at * 4 - phase * 0.35));
            }
            brush.InterpolationColors = blend;
            return brush;
        }

        static Color Mix(double position)
        {
            int n = Colors.Length;
            position = (position % n + n) % n;
            Color a = Colors[(int)position % n], b = Colors[((int)position + 1) % n];
            double t = position - Math.Floor(position);
            return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        void DrawWave(Graphics g, int index, float left, float w, float h)
        {
            const int points = 48;
            var upper = new PointF[points + 1];
            var both = new PointF[2 * points + 2];
            float middle = h * 0.5f;
            double height = h * 0.44 * loudness * (1 - index * 0.1);
            for (int i = 0; i <= points; i++)
            {
                double at = (double)i / points, x = at * 2 - 1;
                double calmEnds = Math.Pow(1 - x * x, 2);
                double y = height * calmEnds * Math.Sin(x * (4.2 + index * 0.9) - phase * (1 + index * 0.17) + index * 1.9);
                upper[i] = new PointF(left + (float)(at * w), middle + (float)y);
                both[i] = upper[i];
                both[2 * points + 1 - i] = new PointF(upper[i].X, middle - (float)(y * 0.45));
            }
            Color c = Colors[index];
            using (var fill = new SolidBrush(Color.FromArgb((int)(75 * open), c))) g.FillPolygon(fill, both, FillMode.Winding);
            // Fades out at both ends.
            using (var line = new LinearGradientBrush(new RectangleF(left - 1, 0, w + 2, h), c, c, 0f))
            {
                Color clear = Color.FromArgb(0, c), full = Color.FromArgb((int)(235 * open), c);
                line.InterpolationColors = new ColorBlend { Positions = new[] { 0f, 0.25f, 0.75f, 1f }, Colors = new[] { clear, full, full, clear } };
                using (var pen = new Pen(line, 2.2f) { LineJoin = LineJoin.Round }) g.DrawLines(pen, upper);
            }
        }

        // ---------- a window with real transparency ----------

        void CreateCanvas()
        {
            var info = new BitmapInfo { Size = 40, Width = width, Height = -height, Planes = 1, BitCount = 32 };
            IntPtr bits;
            screenDc = GetDC(IntPtr.Zero);
            memoryDc = CreateCompatibleDC(screenDc);
            dib = CreateDIBSection(memoryDc, ref info, 0, out bits, IntPtr.Zero, 0);
            oldObject = SelectObject(memoryDc, dib);
            canvas = new Bitmap(width, height, width * 4, PixelFormat.Format32bppPArgb, bits);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) timer.Dispose();
            if (canvas != null)
            {
                canvas.Dispose();
                canvas = null;
                SelectObject(memoryDc, oldObject);
                DeleteObject(dib);
                DeleteDC(memoryDc);
                ReleaseDC(IntPtr.Zero, screenDc);
            }
            base.Dispose(disposing);
        }

        [StructLayout(LayoutKind.Sequential)]
        struct BitmapInfo
        {
            public int Size, Width, Height;
            public short Planes, BitCount;
            public int Compression, SizeImage, XPelsPerMeter, YPelsPerMeter, ClrUsed, ClrImportant, Color;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        struct BlendFunction { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }

        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr window);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr window, IntPtr dc);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int w, int h, uint flags);
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr window, IntPtr screenDc, ref Point position, ref Size size, IntPtr sourceDc, ref Point source, int key, ref BlendFunction blend, int flags);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfo info, uint usage, out IntPtr bits, IntPtr section, uint offset);
    }
}
