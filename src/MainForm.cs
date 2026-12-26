using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Speech.Synthesis;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace HeyPC
{
    static class Theme
    {
        public static readonly Color Back = Color.FromArgb(24, 26, 31);
        public static readonly Color Panel = Color.FromArgb(35, 38, 46);
        public static readonly Color Text = Color.FromArgb(236, 238, 242);
        public static readonly Color Muted = Color.FromArgb(150, 156, 168);
        public static readonly Color Accent = Color.FromArgb(92, 200, 160);
        public static readonly Color Busy = Color.FromArgb(240, 180, 80);
        public static readonly Color Error = Color.FromArgb(240, 120, 110);

        public static Button Button(string text)
        {
            var b = new Button { Text = text, FlatStyle = FlatStyle.Flat, BackColor = Panel, ForeColor = Text, AutoSize = true, Padding = new Padding(8, 3, 8, 3) };
            b.FlatAppearance.BorderColor = Color.FromArgb(70, 75, 88);
            return b;
        }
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

    public class MainForm : Form
    {
        const int AwakeSeconds = 8;

        readonly Config config = Config.Load();
        readonly AppIndex apps;
        readonly CommandParser parser;
        readonly Executor executor;
        readonly Brain brain;
        readonly SpeechSynthesizer synth = new SpeechSynthesizer();
        readonly Timer awakeTimer = new Timer { Interval = AwakeSeconds * 1000 };

        readonly Orb orb = new Orb { Size = new Size(72, 72), Margin = new Padding(0, 0, 14, 0) };
        readonly Label status = new Label { AutoSize = true, Font = new Font("Segoe UI Semibold", 14f), ForeColor = Theme.Text };
        readonly Label hint = new Label { AutoSize = true, ForeColor = Theme.Muted };
        readonly RichTextBox log = new RichTextBox { Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = Theme.Panel, ForeColor = Theme.Text, TabStop = false };
        readonly TextBox input = new TextBox { Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Panel, ForeColor = Theme.Text, Font = new Font("Segoe UI", 11f) };
        readonly Button micButton = Theme.Button("Mikrofon aus");
        readonly NotifyIcon tray = new NotifyIcon();

        Voice voice;
        Whisper whisper;
        bool micOn = true, busy, checking, quitting;
        DateTime ignoreUntil = DateTime.MinValue;

        public MainForm()
        {
            apps = AppIndex.FromStartMenu();
            parser = new CommandParser(apps);
            executor = new Executor(apps);
            brain = new Brain(config, apps);
            BuildUi();

            awakeTimer.Tick += (s, e) => Sleep();
            synth.SpeakCompleted += (s, e) => { ignoreUntil = DateTime.Now.AddMilliseconds(400); };
            try { synth.SelectVoiceByHints(VoiceGender.NotSet, VoiceAge.NotSet, 0, new CultureInfo(config.Culture)); }
            catch (Exception) { /* default voice */ }

            Shown += (s, e) =>
            {
                Write("HeyPC", apps.Names.Count() + " Apps gefunden. " + (brain.Available
                    ? "Freie Befehle über Claude sind an."
                    : "Für freie Befehle trag in den Einstellungen einen Claude-API-Key ein. Die eingebauten Befehle gehen auch ohne."), Theme.Muted);
                StartVoice();
                Write("HeyPC", whisper != null ? "Genaue Erkennung für freie Sätze (Whisper) ist an."
                    : "Für bessere Erkennung freier Sätze starte einmal setup-whisper.cmd.", Theme.Muted);
            };
        }

        void BuildUi()
        {
            Text = "HeyPC";
            Font = new Font("Segoe UI", 9.75f);
            BackColor = Theme.Back;
            ForeColor = Theme.Text;
            ClientSize = new Size(560, 520);
            MinimumSize = new Size(440, 380);
            StartPosition = FormStartPosition.CenterScreen;
            Icon = MakeIcon();

            var root = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(16), RowCount = 4, ColumnCount = 1 };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var head = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, 12) };
            var words = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new Padding(0, 10, 0, 0) };
            words.Controls.Add(status);
            words.Controls.Add(hint);
            head.Controls.Add(orb);
            head.Controls.Add(words);

            var logFrame = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Panel, Padding = new Padding(12), Margin = new Padding(0) };
            logFrame.Controls.Add(log);

            var inputLabel = new Label { Text = "Oder tippen:", AutoSize = true, ForeColor = Theme.Muted, Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 8, 0) };
            var inputRow = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Margin = new Padding(0, 12, 0, 8) };
            inputRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            inputRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            inputRow.Controls.Add(inputLabel, 0, 0);
            inputRow.Controls.Add(input, 1, 0);

            var settings = Theme.Button("Einstellungen");
            var help = Theme.Button("Befehle");
            var buttons = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0) };
            buttons.Controls.AddRange(new Control[] { micButton, settings, help });

            root.Controls.Add(head, 0, 0);
            root.Controls.Add(logFrame, 0, 1);
            root.Controls.Add(inputRow, 0, 2);
            root.Controls.Add(buttons, 0, 3);
            Controls.Add(root);

            micButton.Click += (s, e) => ToggleMic();
            settings.Click += (s, e) => OpenSettings();
            help.Click += (s, e) => ShowHelp();
            input.KeyDown += (s, e) =>
            {
                if (e.KeyCode != Keys.Enter) return;
                e.SuppressKeyPress = true;
                string text = input.Text.Trim();
                if (text.Length == 0 || busy) return;
                input.Clear();
                string rest;
                Voice.StripWakeWord(config.AllWakeWords(), text, out rest);
                Obey(rest, null);
            };

            var menu = new ContextMenuStrip();
            menu.Items.Add("Öffnen", null, (s, e) => ShowWindow());
            menu.Items.Add("Mikrofon an/aus", null, (s, e) => ToggleMic());
            menu.Items.Add("Beenden", null, (s, e) => { quitting = true; Close(); });
            tray.Icon = Icon;
            tray.Text = "HeyPC";
            tray.ContextMenuStrip = menu;
            tray.DoubleClick += (s, e) => ShowWindow();
            tray.Visible = true;

            // Minimizing keeps it listening in the tray; closing the window ends it.
            Resize += (s, e) => { if (WindowState == FormWindowState.Minimized) Hide(); };
            FormClosing += (s, e) =>
            {
                if (busy && !quitting) { e.Cancel = true; return; }
                tray.Visible = false;
                if (voice != null) voice.Dispose();
                synth.Dispose();
            };
        }

        static Icon MakeIcon()
        {
            using (var bmp = new Bitmap(32, 32))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (var glow = new SolidBrush(Color.FromArgb(110, Theme.Accent))) g.FillEllipse(glow, 1, 1, 30, 30);
                    using (var core = new SolidBrush(Theme.Accent)) g.FillEllipse(core, 8, 8, 16, 16);
                }
                return Icon.FromHandle(bmp.GetHicon());
            }
        }

        void ShowWindow()
        {
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
        }

        // ---------- listening ----------

        void StartVoice()
        {
            if (voice != null) { voice.Dispose(); voice = null; }
            whisper = Whisper.Find(config);
            if (micOn)
            {
                try
                {
                    voice = new Voice(config, apps) { ForWhisper = whisper != null };
                    voice.Heard += OnHeard;
                    voice.Level += (s, level) => { orb.Level = level; };
                    voice.ListenToMicrophone();
                }
                catch (Exception e)
                {
                    if (voice != null) { voice.Dispose(); voice = null; }
                    micOn = false;
                    Write("Fehler", "Das Mikrofon oder die Spracherkennung (" + config.Culture + ") ist nicht verfügbar. " + e.Message, Theme.Error);
                }
            }
            Sleep();
        }

        void ToggleMic()
        {
            micOn = !micOn;
            StartVoice();
        }

        void OnHeard(object sender, HeardEventArgs e)
        {
            // Do not listen to ourselves, and take one command at a time.
            if (busy || synth.State == SynthesizerState.Speaking || DateTime.Now < ignoreUntil) return;
            if (e.WakeOnly)
            {
                WakeUp();
                return;
            }
            if (e.CheckWakeWord || e.UnclearGuess != null) CheckFirst(e);
            else if (Whisper.ShouldHear(e, parser)) ListenAgain(e);
            else Obey(e.Text, e.Alternatives);
        }

        /// <summary>Probably not meant for us, so this runs unnoticed and blocks nothing.</summary>
        async void CheckFirst(HeardEventArgs e)
        {
            if (checking) return;
            checking = true;
            string text = null;
            try { text = await Task.Run(() => whisper.Understand(e, config.AllWakeWords())); }
            catch (Exception) { /* then it does not count */ }
            checking = false;
            if (!string.IsNullOrEmpty(text) && !busy && micOn) Obey(text, e.Alternatives);
        }

        /// <summary>Lets Whisper listen to the same recording. Falls back to what Windows understood.</summary>
        async void ListenAgain(HeardEventArgs e)
        {
            busy = true;
            awakeTimer.Stop();
            SetStatus("Einen Moment …", "Ich höre genauer hin.", Theme.Busy);
            string text = e.Text;
            var alternatives = new List<string>(e.Alternatives);
            try
            {
                string better = await Task.Run(() => whisper.Understand(e, config.AllWakeWords()));
                if (better.Length > 0)
                {
                    if (e.Text.Length > 0) alternatives.Insert(0, e.Text);
                    text = better;
                }
            }
            catch (Exception ex) { Write("Fehler", ex.Message, Theme.Error); }

            if (text.Length > 0) Obey(text, alternatives);
            else
            {
                busy = false;
                Sleep();
            }
        }

        void WakeUp()
        {
            System.Media.SystemSounds.Asterisk.Play();
            if (voice != null) voice.Awake = true;
            awakeTimer.Stop();
            awakeTimer.Start();
            SetStatus("Ja? Ich höre.", "Sag jetzt deinen Befehl.", Theme.Accent);
        }

        void Sleep()
        {
            awakeTimer.Stop();
            if (voice != null) voice.Awake = false;
            micButton.Text = micOn ? "Mikrofon aus" : "Mikrofon an";
            if (micOn) SetStatus("Sag „" + config.WakeWord + "“", "Zum Beispiel: „" + config.WakeWord + ", öffne den Rechner“", Theme.Accent);
            else
            {
                orb.Level = 0;
                SetStatus("Mikrofon ist aus", "Du kannst unten tippen.", Theme.Muted);
            }
        }

        void SetStatus(string title, string sub, Color color)
        {
            status.Text = title;
            hint.Text = sub;
            orb.Color = color;
        }

        // ---------- doing ----------

        async void Obey(string text, List<string> alternatives)
        {
            busy = true;
            awakeTimer.Stop();
            Write("Du", text, Theme.Accent);
            SetStatus("Einen Moment …", text, Theme.Busy);
            try
            {
                Command command = parser.Parse(text);
                if (command != null)
                {
                    Answer(await Execute(command));
                }
                else if (!brain.Available)
                {
                    Answer("Das habe ich nicht verstanden.");
                }
                else
                {
                    Plan plan = await Task.Run(() => brain.Ask(text, alternatives));
                    // Say what Claude plans first, then do it.
                    if (plan.Reply.Length > 0) Answer(plan.Reply);
                    string output = "";
                    foreach (Command c in plan.Commands)
                    {
                        string result = await Execute(c);
                        if (result.Length > 0) Write("PC", result, Theme.Muted);
                        if (c.Type == "powershell" && result != Executor.Done) output += result + "\n";
                    }
                    if (output.Length > 0) Answer(await Task.Run(() => brain.Explain(output)));
                }
            }
            catch (OperationCanceledException) { Answer("Okay, abgebrochen."); }
            catch (UserError e) { Fail(e.Message); }
            catch (Exception e) { Fail("Das hat nicht geklappt: " + e.Message); }
            finally
            {
                busy = false;
                Sleep();
            }
        }

        async Task<string> Execute(Command c)
        {
            if (c.NeedsConfirmation && !ConfirmForm.Ask(this, c)) throw new OperationCanceledException();
            return await executor.Run(c);
        }

        void Answer(string text)
        {
            Write("HeyPC", text, Theme.Text);
            Say(text);
        }

        void Fail(string text)
        {
            Write("Fehler", text, Theme.Error);
            Say(text);
        }

        void Say(string text)
        {
            if (!config.SpeakReplies) return;
            synth.SpeakAsync(text.Length > 300 ? text.Substring(0, 300) : text);
        }

        void Write(string who, string text, Color color)
        {
            if (log.TextLength > 0) log.AppendText("\n");
            log.SelectionStart = log.TextLength;
            log.SelectionColor = Theme.Muted;
            log.AppendText(DateTime.Now.ToString("HH:mm") + "  " + who + ":  ");
            log.SelectionColor = color;
            log.AppendText(text);
            log.ScrollToCaret();
        }

        void ShowHelp()
        {
            Write("Hilfe", "öffne / schließe [App] · öffne Downloads · öffne YouTube · suche nach … · suche auf YouTube nach … · " +
                "lauter / leiser / stumm · Lautstärke auf 50 Prozent · Pause / nächstes Lied · schreibe … · Screenshot · " +
                "zeige den Desktop · sperre den PC · wie spät ist es · welcher Tag ist heute · PC herunterfahren / neu starten", Theme.Muted);
        }

        void OpenSettings()
        {
            if (busy) return;
            using (var f = new SettingsForm(config))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
            }
            try { config.Save(); }
            catch (Exception e) { Write("Fehler", "Einstellungen nicht gespeichert: " + e.Message, Theme.Error); }
            StartVoice();
        }
    }
}
