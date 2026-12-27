using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace HeyPC
{
    public class MainForm : Form
    {
        const int AwakeSeconds = 5;

        readonly Config config = Config.Load();
        readonly string culture; // the language the window was built in
        readonly AppIndex apps;
        readonly CommandParser parser;
        readonly Executor executor;
        readonly Brain brain;
        readonly ClaudeApp claudeApp = new ClaudeApp();
        readonly Speaker speaker;
        readonly Timer awakeTimer = new Timer { Interval = AwakeSeconds * 1000 };

        readonly Orb orb = new Orb { Size = new Size(60, 60), Margin = new Padding(0, 0, 14, 0) };
        readonly Label status = new Label { Dock = DockStyle.Top, Height = 28, AutoEllipsis = true, Font = new Font("Segoe UI Semibold", 14f), ForeColor = Theme.Text, UseMnemonic = false };
        readonly Label hint = new Label { Dock = DockStyle.Top, Height = 22, AutoEllipsis = true, ForeColor = Theme.Muted, UseMnemonic = false };
        readonly Transcript log = new Transcript { Dock = DockStyle.Fill };
        readonly TextBox input = new TextBox { Anchor = AnchorStyles.Left | AnchorStyles.Right, BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Panel, ForeColor = Theme.Text, Font = new Font("Segoe UI", 12f), AccessibleName = L.T("Type a command", "Befehl tippen") };
        readonly Panel transcriptPage = new Panel { Dock = DockStyle.Fill }, commandsPage = new Panel { Dock = DockStyle.Fill, Padding = new Padding(24, 4, 8, 12) }, settingsPage = new Panel { Dock = DockStyle.Fill };
        readonly NavButton navTranscript = new NavButton(L.T("Transcript", "Transkript")), navCommands = new NavButton(L.T("Commands", "Befehle")), navSettings = new NavButton(L.T("Settings", "Einstellungen"));
        readonly Button micButton = Theme.Button(L.T("Turn mic off", "Mikrofon aus"));
        readonly Button stopButton = Theme.Button(L.T("Stop reading", "Vorlesen stoppen"));
        readonly NotifyIcon tray = new NotifyIcon();
        readonly Waves waves;

        Voice voice;
        Whisper whisper;
        bool micOn = true, busy, checking, noticed, checkingNoticed, quitting;
        int moreTime;
        DateTime ignoreUntil = DateTime.MinValue;
        object reading;

        public MainForm()
        {
            culture = config.Culture;
            speaker = new Speaker(culture) { Voice = config.Voice ?? "", Rate = config.VoiceSpeed };
            apps = AppIndex.FromStartMenu();
            parser = new CommandParser(apps);
            executor = new Executor(apps);
            brain = new Brain(config, apps);
            waves = new Waves(() => busy || checkingNoticed ? WaveState.Thinking
                : noticed || voice != null && voice.Awake ? WaveState.Listening
                : speaker.Speaking ? WaveState.Speaking : WaveState.Off);
            BuildUi();

            awakeTimer.Tick += (s, e) => NothingSaid();
            speaker.Finished += said =>
            {
                ignoreUntil = DateTime.Now.AddMilliseconds(400);
                if (said == reading) { reading = null; stopButton.Visible = false; }
            };

            Shown += (s, e) =>
            {
                waves.Prepare();
                ReadAloud.Listen(ReadAloud.PipeName, text => (string)Invoke(new Func<string>(() => ReadFromClaude(text))));
                log.Add(Bubble.Note, "HeyPC", apps.Names.Count() + L.T(" apps and games found. ", " Apps und Spiele gefunden. ") + (
                    brain.Available ? L.T("Free-form commands go to the Claude API.", "Freie Befehle gehen an die Claude-API.")
                    : ClaudeApp.Installed ? L.T("Free-form commands go to your Claude app.", "Freie Befehle gehen an deine Claude-App.")
                    : L.T("For free-form commands, install the Claude app.", "Für freie Befehle installiere die Claude-App.")));
                StartVoice();
                log.Add(Bubble.Note, "HeyPC", whisper != null ? L.T("Accurate recognition of free speech (Whisper) is on.", "Genaue Erkennung für freie Sätze (Whisper) ist an.")
                    : L.T("For better recognition of free speech, run setup-whisper.cmd once.", "Für bessere Erkennung freier Sätze starte einmal setup-whisper.cmd."));
            };
        }

        void BuildUi()
        {
            Text = "HeyPC";
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 9.75f);
            BackColor = Theme.Back;
            ForeColor = Theme.Text;
            ClientSize = new Size(860, 600);
            MinimumSize = new Size(640, 440);
            StartPosition = FormStartPosition.CenterScreen;
            Icon = MakeIcon();
            Theme.Darken(this);

            // Left: the pages, and what one needs from everywhere.
            var side = new Panel { Dock = DockStyle.Left, Width = 190, BackColor = Theme.Side, Padding = new Padding(12, 16, 12, 14) };
            var title = new Label { Text = "HeyPC", Dock = DockStyle.Top, Height = 46, Font = new Font("Segoe UI Semibold", 15f), Padding = new Padding(8, 0, 0, 0) };
            foreach (Button b in new[] { stopButton, micButton }) { b.Dock = DockStyle.Bottom; b.Margin = new Padding(0); }
            side.Controls.Add(navSettings);
            side.Controls.Add(navCommands);
            side.Controls.Add(navTranscript);
            side.Controls.Add(title);
            side.Controls.Add(stopButton);
            side.Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = 8 });
            side.Controls.Add(micButton);

            var head = new TableLayoutPanel { Dock = DockStyle.Top, Height = 86, ColumnCount = 2, RowCount = 1, Padding = new Padding(18, 12, 18, 8) };
            head.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            head.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            head.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var words = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0, 7, 0, 0) };
            words.Controls.Add(hint);
            words.Controls.Add(status);
            head.Controls.Add(orb, 0, 0);
            head.Controls.Add(words, 1, 0);

            transcriptPage.Padding = new Padding(20, 4, 14, 16);
            var inputRow = new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 4, RowCount = 1, Padding = new Padding(0, 12, 6, 0) };
            inputRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for (int i = 0; i < 3; i++) inputRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var send = Theme.MainButton(L.T("Run", "Ausführen"));
            var copy = Theme.Button(L.T("Copy", "Kopieren"));
            var clear = Theme.Button(L.T("Clear", "Leeren"));
            inputRow.Controls.Add(input, 0, 0);
            inputRow.Controls.Add(send, 1, 0);
            inputRow.Controls.Add(copy, 2, 0);
            inputRow.Controls.Add(clear, 3, 0);
            transcriptPage.Controls.Add(log);
            transcriptPage.Controls.Add(inputRow);
            log.EmptyText = L.T("Say “", "Sag „") + config.WakeWord + L.T("” and then what your PC should do.\nEverything you say and what happens appears here.", "“ und dann, was dein PC tun soll.\nHier steht alles, was du sagst und was passiert.");
            input.HandleCreated += (s, e) => SendMessage(input.Handle, 0x1501, new IntPtr(1), L.T("Or type a command …", "Oder tippe einen Befehl …"));

            var settings = new SettingsPage(config, (name, rate) =>
            {
                speaker.StopAll();
                speaker.Voice = name;
                speaker.Rate = rate;
                speaker.Say(L.T("Hello, this is how I sound. Spotify is paused.", "Hallo, so klinge ich. Spotify ist pausiert."));
                speaker.Voice = config.Voice ?? "";
                speaker.Rate = config.VoiceSpeed;
                waves.Look();
            });
            settings.Saved += (s, e) => ApplySettings();
            commandsPage.Controls.Add(MakeCommands());
            settingsPage.Controls.Add(settings);

            Controls.Add(transcriptPage);
            Controls.Add(commandsPage);
            Controls.Add(settingsPage);
            Controls.Add(head);
            Controls.Add(side);
            navTranscript.Click += (s, e) => ShowPage(transcriptPage);
            navCommands.Click += (s, e) => ShowPage(commandsPage);
            navSettings.Click += (s, e) => ShowPage(settingsPage);
            ShowPage(transcriptPage);

            stopButton.Visible = false;
            stopButton.Click += (s, e) => speaker.StopAll();
            micButton.Click += (s, e) => ToggleMic();
            copy.Click += (s, e) => log.CopyAll();
            clear.Click += (s, e) => log.Clear();
            send.Click += (s, e) => ObeyTyped();
            input.KeyDown += (s, e) =>
            {
                if (e.KeyCode != Keys.Enter) return;
                e.SuppressKeyPress = true;
                ObeyTyped();
            };

            var menu = new ContextMenuStrip();
            menu.Items.Add(L.T("Open", "Öffnen"), null, (s, e) => ShowWindow());
            menu.Items.Add(L.T("Microphone on/off", "Mikrofon an/aus"), null, (s, e) => ToggleMic());
            menu.Items.Add(L.T("Stop reading", "Vorlesen stoppen"), null, (s, e) => speaker.StopAll());
            menu.Items.Add(L.T("Exit", "Beenden"), null, (s, e) => { quitting = true; Close(); });
            tray.Icon = Icon;
            tray.Text = "HeyPC";
            tray.ContextMenuStrip = menu;
            tray.DoubleClick += (s, e) => ShowWindow();
            tray.Visible = true;

            // Minimized, it stays in the taskbar and keeps listening. Closing the window ends it.
            FormClosing += (s, e) =>
            {
                if (busy && !quitting) { e.Cancel = true; return; }
                tray.Visible = false;
                waves.Dispose();
                if (voice != null) voice.Dispose();
                speaker.Dispose();
            };
        }

        void ShowPage(Panel page)
        {
            foreach (Panel p in new[] { transcriptPage, commandsPage, settingsPage }) p.Visible = p == page;
            navTranscript.Selected = page == transcriptPage;
            navCommands.Selected = page == commandsPage;
            navSettings.Selected = page == settingsPage;
        }

        /// <summary>What one can say, including the games found on this PC.</summary>
        Control MakeCommands()
        {
            var text = new RichTextBox { Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = Theme.Back, ForeColor = Theme.Text, Font = new Font("Segoe UI", 10.5f), DetectUrls = false };
            Theme.Darken(text);
            Action<string, string> part = (title, lines) =>
            {
                text.SelectionFont = new Font("Segoe UI Semibold", 11.5f);
                text.SelectionColor = Theme.Accent;
                text.AppendText(title + "\n");
                text.SelectionFont = text.Font;
                text.SelectionColor = Theme.Text;
                text.AppendText(lines + "\n\n");
            };
            string w = config.WakeWord;
            part(L.T("How it works", "So geht es"), L.T("Say “" + w + ", open the calculator” in one go. Or just “" + w + "”, wait for the sound and speak within 5 seconds.", "Sag „" + w + ", öffne den Rechner“ in einem Satz. Oder nur „" + w + "“, warte auf den Ton und sprich innerhalb von 5 Sekunden."));
            part(L.T("Apps, folders, websites", "Apps, Ordner, Webseiten"), L.T("open / close Spotify\nopen Spotify and Discord · open Spotify and play my Party playlist\nopen Downloads\nopen YouTube", "öffne / schließe Spotify\nöffne Spotify und Discord · öffne Spotify und spiel meine Party-Playlist\nöffne Downloads\nöffne YouTube"));
            part(L.T("Pause", "Pause"), L.T("pause · continue: the video in front, otherwise the music\npause the video · pause the music · pause Spotify", "Pause · weiter: das Video im Vordergrund, sonst die Musik\npausiere das Video · halte die Musik an · pausiere Spotify"));
            part(L.T("Music", "Musik"), L.T("play Yellow Submarine by The Beatles on Spotify\nplay my Party playlist on Spotify · on Apple Music\nplay my Party playlist on shuffle · shuffle on / off\nnext song · previous song\nlouder · quieter · mute · volume to 50 percent", "spiel Yellow Submarine von den Beatles auf Spotify\nspiel meine Party-Playlist auf Spotify · auf Apple Music\nspiel meine Party-Playlist auf Shuffle · Shuffle an / aus\nnächstes Lied · vorheriges Lied\nlauter · leiser · stumm · Lautstärke auf 50 Prozent"));
            part(L.T("Search and type", "Suchen und schreiben"), L.T("search for pizza recipes\nsearch YouTube for cats\ntype Hello world", "suche nach Pizzarezepten\nsuche auf YouTube nach Katzen\nschreibe Hallo Welt"));
            part("Discord", L.T("write Alex on Discord: I am on my way\nThen press Enter there or say “" + w + ", send it”.", "schreib Alex auf Discord: bin gleich da\nDann drück dort Enter oder sag „" + w + ", absenden“."));
            part("PC", L.T("take a screenshot · show the desktop · lock the PC\nwhat time is it · what day is it\nshut down / restart the computer (asks first)", "mach einen Screenshot · zeig den Desktop · sperre den PC\nwie spät ist es · welcher Tag ist heute\nPC herunterfahren / neu starten (fragt vorher)"));
            part("Claude", L.T("Everything else goes to your Claude app. Then press Enter there or say “" + w + ", send it”.", "Alles andere geht an deine Claude-App. Drück dort Enter oder sag „" + w + ", absenden“."));
            string[] games = apps.Games.ToArray();
            if (games.Length > 0) part(L.T("Steam games on this PC", "Steam-Spiele auf diesem PC") + " (" + games.Length + ")", L.T("start … on Steam:\n", "starte … über Steam:\n") + string.Join(" · ", games));
            text.Select(0, 0);
            return text;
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
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
        }

        void ObeyTyped()
        {
            string text = input.Text.Trim();
            if (text.Length == 0 || busy) return;
            input.Clear();
            string rest;
            Voice.StripWakeWord(config.AllWakeWords(), text, out rest);
            Obey(rest, null);
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr window, int message, IntPtr w, string l);

        // ---------- listening ----------

        void StartVoice()
        {
            if (voice != null) { voice.Dispose(); voice = null; }
            noticed = false;
            whisper = Whisper.Find(config, apps);
            if (micOn)
            {
                try
                {
                    voice = new Voice(config, apps) { ForWhisper = whisper != null };
                    voice.Heard += OnHeard;
                    voice.NoticedChanged += OnNoticed;
                    voice.Level += (s, level) => { orb.Level = level; waves.Level = level; };
                    voice.ListenToMicrophone();
                }
                catch (Exception e)
                {
                    if (voice != null) { voice.Dispose(); voice = null; }
                    micOn = false;
                    log.Add(Bubble.Error, "HeyPC", L.T("The microphone or the speech recognition (", "Das Mikrofon oder die Spracherkennung (") + config.Culture + L.T(") is not available. ", ") ist nicht verfügbar. ") + e.Message);
                }
            }
            Sleep();
        }

        void ToggleMic()
        {
            micOn = !micOn;
            StartVoice();
        }

        /// <summary>Do not listen to ourselves, and take one command at a time.</summary>
        bool Deaf
        {
            get { return busy || speaker.Speaking || DateTime.Now < ignoreUntil; }
        }

        /// <summary>Reacts to the wake word at once, while the rest of the sentence is still being spoken.</summary>
        void OnNoticed(object sender, EventArgs e)
        {
            bool before = noticed;
            noticed = voice != null && voice.Noticed && !Deaf;
            if (noticed) SetStatus(L.T("Yes? I am listening.", "Ja? Ich höre."), L.T("Just go on talking.", "Sprich einfach weiter."), Theme.Accent);
            else if (before && !busy && !checkingNoticed && (voice == null || !voice.Awake)) Sleep();
        }

        void OnHeard(object sender, HeardEventArgs e)
        {
            if (Deaf) return;
            if (e.WakeOnly)
            {
                WakeUp();
                return;
            }
            if (e.CheckWakeWord || e.UnclearGuess != null) CheckFirst(e);
            else if (Whisper.ShouldHear(e, parser)) ListenAgain(e);
            else Obey(e.Text, e.Alternatives);
        }

        /// <summary>Possibly not meant for us, so this blocks nothing and only shows when the wake word was noticed.</summary>
        async void CheckFirst(HeardEventArgs e)
        {
            if (checking) return;
            checking = true;
            checkingNoticed = noticed;
            if (checkingNoticed) SetStatus(L.T("One moment …", "Einen Moment …"), L.T("Listening more closely.", "Ich höre genauer hin."), Theme.Busy);
            string text = null;
            try { text = await Task.Run(() => whisper.Understand(e, config.AllWakeWords(), parser)); }
            catch (Exception) { /* then it does not count */ }
            checking = false;
            bool shown = checkingNoticed;
            checkingNoticed = false;
            if (!string.IsNullOrEmpty(text) && !busy && micOn) Obey(text, e.Alternatives);
            else if (shown && !busy && (voice == null || !voice.Awake)) Sleep();
        }

        /// <summary>Lets Whisper listen to the same recording. Falls back to what Windows understood.</summary>
        async void ListenAgain(HeardEventArgs e)
        {
            busy = true;
            awakeTimer.Stop();
            SetStatus(L.T("One moment …", "Einen Moment …"), L.T("Listening more closely.", "Ich höre genauer hin."), Theme.Busy);
            string text = e.Text;
            var alternatives = new List<string>(e.Alternatives);
            try
            {
                string better = await Task.Run(() => whisper.Understand(e, config.AllWakeWords(), parser));
                if (better.Length > 0)
                {
                    if (e.Text.Length > 0) alternatives.Insert(0, e.Text);
                    text = better;
                }
            }
            catch (Exception ex) { log.Add(Bubble.Error, "HeyPC", ex.Message); }

            if (text.Length > 0) Obey(text, alternatives);
            else
            {
                busy = false;
                Sleep();
            }
        }

        void WakeUp()
        {
            Chime.Play();
            if (voice != null) voice.Awake = true;
            awakeTimer.Stop();
            awakeTimer.Interval = AwakeSeconds * 1000;
            awakeTimer.Start();
            moreTime = 10;
            SetStatus(L.T("Yes? I am listening.", "Ja? Ich höre."), L.T("Say your command now.", "Sag jetzt deinen Befehl."), Theme.Accent);
        }

        /// <summary>The time is up. Only someone in the middle of a sentence gets up to 5 seconds more.</summary>
        void NothingSaid()
        {
            if (voice != null && voice.InSentence && moreTime-- > 0) awakeTimer.Interval = 500;
            else Sleep();
        }

        void Sleep()
        {
            awakeTimer.Stop();
            if (voice != null) voice.Awake = false;
            micButton.Text = micOn ? L.T("Turn mic off", "Mikrofon aus") : L.T("Turn mic on", "Mikrofon an");
            if (micOn) SetStatus(L.T("Say “", "Sag „") + config.WakeWord + L.T("”", "“"), L.T("For example: “", "Zum Beispiel: „") + config.WakeWord + L.T(", open the calculator”", ", öffne den Rechner“"), Theme.Accent);
            else
            {
                orb.Level = 0;
                SetStatus(L.T("Microphone is off", "Mikrofon ist aus"), L.T("You can type below.", "Du kannst unten tippen."), Theme.Muted);
            }
        }

        void SetStatus(string title, string sub, Color color)
        {
            status.Text = title;
            hint.Text = sub;
            orb.Color = color;
            waves.Look();
        }

        // ---------- doing ----------

        async void Obey(string text, List<string> alternatives)
        {
            busy = true;
            awakeTimer.Stop();
            string shown = CommandParser.Spell(text);
            log.Add(Bubble.User, L.T("You", "Du"), shown);
            SetStatus(L.T("One moment …", "Einen Moment …"), shown, Theme.Busy);
            try
            {
                List<Command> commands = parser.ParseAll(text);
                if (commands != null)
                {
                    await ExecuteAll(commands);
                }
                else if (!brain.Available && ClaudeApp.Installed)
                {
                    claudeApp.Open(text, config.SpeakReplies);
                    log.Add(Bubble.Answer, "HeyPC", L.T("It is in the Claude app now. Press Enter there or say “", "Steht jetzt in der Claude-App. Drück dort Enter oder sag „") + config.WakeWord + L.T(", send it”.", ", absenden“."));
                    Say(L.T("It is in the Claude app.", "Steht in der Claude-App."));
                }
                else if (!brain.Available)
                {
                    Answer(L.T("I did not understand that.", "Das habe ich nicht verstanden."));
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
                        if (result.Length > 0) log.Add(Bubble.Answer, "PC", result);
                        if (c.Type == "powershell" && result != Executor.Done) output += result + "\n";
                    }
                    if (output.Length > 0) Answer(await Task.Run(() => brain.Explain(output)));
                }
            }
            catch (OperationCanceledException) { Answer(L.T("Okay, cancelled.", "Okay, abgebrochen.")); }
            catch (UserError e) { Fail(e.Message); }
            catch (Exception e) { Fail(L.T("That did not work: ", "Das hat nicht geklappt: ") + e.Message); }
            finally
            {
                busy = false;
                Sleep();
            }
        }

        /// <summary>One answer for all. When one of them fails, the others still run.</summary>
        async Task ExecuteAll(List<Command> commands)
        {
            string done = "", failed = "";
            foreach (Command c in commands)
            {
                try { done += " " + await Execute(c); }
                catch (UserError e) { failed += " " + e.Message; }
            }
            if (failed.Length == 0) { Answer(done.Trim()); return; }
            if (done.Length > 0) log.Add(Bubble.Answer, "HeyPC", done.Trim());
            log.Add(Bubble.Error, "HeyPC", failed.Trim());
            Say((done + failed).Trim());
        }

        async Task<string> Execute(Command c)
        {
            if (c.Type == Command.Send) return executor.Discord.FilledAt > claudeApp.OpenedAt ? executor.Discord.Send() : claudeApp.Send();
            if (c.NeedsConfirmation && !ConfirmForm.Ask(this, c)) throw new OperationCanceledException();
            if (c.Type == "screenshot")
            {
                waves.HideNow();
                await Task.Delay(100); // until Windows has redrawn the screen
            }
            return await executor.Run(c);
        }

        void Answer(string text)
        {
            log.Add(Bubble.Answer, "HeyPC", text);
            Say(text);
        }

        /// <summary>An answer from the chat in the Claude app. Returns what Claude is told about it.</summary>
        string ReadFromClaude(string text)
        {
            log.Add(Bubble.Answer, "Claude", text);
            if (!config.SpeakReplies) return "The user turned reading aloud off. Just answer in the chat.";
            if (reading != null) speaker.Stop(reading);
            reading = speaker.Say(text);
            stopButton.Visible = true;
            waves.Look();
            return "HeyPC is reading it aloud.";
        }

        void Fail(string text)
        {
            log.Add(Bubble.Error, "HeyPC", text);
            Say(text);
        }

        void Say(string text)
        {
            if (!config.SpeakReplies) return;
            speaker.Say(text.Length > 300 ? text.Substring(0, 300) : text);
            waves.Look();
        }

        void ApplySettings()
        {
            speaker.Voice = config.Voice ?? "";
            speaker.Rate = config.VoiceSpeed;
            try { config.Save(); }
            catch (Exception e) { log.Add(Bubble.Error, "HeyPC", L.T("Settings not saved: ", "Einstellungen nicht gespeichert: ") + e.Message); }
            if (!busy && config.Culture == culture) StartVoice();
        }
    }
}