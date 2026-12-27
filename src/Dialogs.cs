using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace HeyPC
{
    /// <summary>
    /// Shows exactly what will run. Only a click starts it: a voice answer could come
    /// from a video or from someone else in the room.
    /// </summary>
    class ConfirmForm : Form
    {
        ConfirmForm(Command c)
        {
            Text = L.T("HeyPC – Run this?", "HeyPC – Ausführen?");
            Font = new Font("Segoe UI", 9.75f);
            BackColor = Theme.Back;
            ForeColor = Theme.Text;
            ClientSize = new Size(560, 320);
            MinimumSize = new Size(420, 260);
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = true;
            TopMost = true;
            MinimizeBox = MaximizeBox = false;

            string title = c.Type == "shutdown" ? L.T("Shut down the PC?", "PC herunterfahren?")
                : c.Type == "restart" ? L.T("Restart the PC?", "PC neu starten?")
                : L.T("Run this command?", "Diesen Befehl ausführen?");
            string body = c.Type == "powershell" ? c.Value.Replace("\r\n", "\n").Replace("\n", "\r\n")
                : L.T("Save your work first. It starts after 20 seconds.", "Speichere vorher deine Arbeit. Es geht nach 20 Sekunden los.");

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(16), RowCount = 3, ColumnCount = 1 };
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(new Label { Text = title, AutoSize = true, Font = new Font("Segoe UI Semibold", 13f), Margin = new Padding(0, 0, 0, 10) });
            layout.Controls.Add(new TextBox
            {
                Text = body, Multiline = true, ReadOnly = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Vertical, TabStop = false,
                BackColor = Theme.Panel, ForeColor = Theme.Text, BorderStyle = BorderStyle.None,
                Font = c.Type == "powershell" ? new Font("Consolas", 10f) : Font
            });

            if (c.Type == "powershell")
            {
                layout.RowCount = 4;
                layout.RowStyles.Insert(2, new RowStyle(SizeType.AutoSize));
                layout.Controls.Add(new Label { Text = L.T("The output goes to Claude, so you get an answer.", "Die Ausgabe geht an Claude, damit du eine Antwort bekommst."), AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(0, 10, 0, 0) });
            }

            var run = Theme.Button(L.T("Run", "Ausführen"));
            var cancel = Theme.Button(L.T("Cancel", "Abbrechen"));
            run.DialogResult = DialogResult.Yes;
            cancel.DialogResult = DialogResult.Cancel;
            var buttons = new FlowLayoutPanel { AutoSize = true, Anchor = AnchorStyles.Right, Margin = new Padding(0, 12, 0, 0) };
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(run);
            layout.Controls.Add(buttons);
            Controls.Add(layout);

            // Enter cancels, in case the window pops up while someone is typing.
            AcceptButton = cancel;
            CancelButton = cancel;
            Shown += (s, e) => cancel.Focus();
        }

        public static bool Ask(Form owner, Command c)
        {
            using (var f = new ConfirmForm(c))
                return (owner != null && owner.Visible ? f.ShowDialog(owner) : f.ShowDialog()) == DialogResult.Yes;
        }
    }

    /// <summary>The settings, as a page in the main window.</summary>
    class SettingsPage : Panel
    {
        const int FieldWidth = 460;

        public event EventHandler Saved;

        /// <param name="listen">Plays a sample with this voice and speed.</param>
        public SettingsPage(Config config, Action<string, double> listen)
        {
            Dock = DockStyle.Fill;
            AutoScroll = true;
            BackColor = Theme.Back;
            Theme.Darken(this);

            var t = new TableLayoutPanel { AutoSize = true, Padding = new Padding(24, 0, 24, 20), ColumnCount = 1, Location = new Point(0, 0) };

            Title(t, L.T("Wake word", "Aktivierungswort"));
            var wake = Field(t, L.T("HeyPC listens to", "HeyPC hört auf"), L.T("Two or more syllables work best.", "Zwei oder mehr Silben werden am besten erkannt."), config.WakeWord);
            var variants = Field(t, L.T("Also sounds like (optional)", "Klingt auch wie (optional)"), L.T("Spellings by ear, separated by commas. Helps with foreign words.", "Schreibweisen nach Gehör, mit Komma getrennt. Hilft bei fremdsprachigen Wörtern."), config.WakeVariants);
            var sensitivityLabel = new Label { AutoSize = true, Margin = new Padding(0, 14, 0, 0) };
            var sensitivity = new TrackBar { Minimum = 20, Maximum = 90, TickFrequency = 10, Width = FieldWidth, Height = 34, Value = Math.Max(20, Math.Min(90, (int)(config.MinConfidence * 100))), AccessibleName = L.T("Minimum confidence", "Mindest-Sicherheit") };
            EventHandler show = (s, e) => sensitivityLabel.Text = L.T("Minimum confidence: ", "Mindest-Sicherheit: ") + sensitivity.Value + " %";
            sensitivity.ValueChanged += show;
            show(null, null);
            t.Controls.Add(sensitivityLabel);
            t.Controls.Add(sensitivity);
            t.Controls.Add(Help(L.T("Lower: reacts more easily, but also by accident.", "Niedriger: reagiert schneller, aber öfter aus Versehen.")));
            string speech = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "setup-whisper.cmd");
            if (!WhisperServer.Installed && System.IO.File.Exists(speech) && System.IO.File.Exists(System.IO.Path.Combine(Environment.SystemDirectory, "nvcuda.dll")))
            {
                var large = Theme.Button(L.T("Get the large speech model (1.3 GB) …", "Großes Sprachmodell laden (1,3 GB) …"));
                large.Margin = new Padding(0, 14, 0, 0);
                large.Click += (s, e) => System.Diagnostics.Process.Start(speech, "gpu");
                t.Controls.Add(large);
                t.Controls.Add(Help(L.T("Understands noticeably better and answers faster. Runs on your NVIDIA graphics card and takes about 1 GB of its memory.", "Versteht deutlich besser und antwortet schneller. Läuft auf deiner NVIDIA-Grafikkarte und belegt etwa 1 GB von ihrem Speicher.")));
            }

            Title(t, L.T("Voice and language", "Stimme und Sprache"));
            var speak = new CheckBox { Text = L.T("Read answers aloud", "Antworten vorlesen"), Checked = config.SpeakReplies, AutoSize = true };
            t.Controls.Add(speak);
            var voices = new List<string> { "" };
            if (NaturalVoice.Installed) voices.AddRange(NaturalVoice.Names);
            voices.AddRange(Speaker.Voices(config.Culture));
            Func<string, ComboBox> list = label =>
            {
                t.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(0, 10, 0, 2) });
                var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, BackColor = Theme.Panel, ForeColor = Theme.Text, Width = 260, AccessibleName = label };
                t.Controls.Add(box);
                return box;
            };
            var voice = list(L.T("Voice", "Stimme"));
            voice.Items.Add(L.T("Automatic", "Automatisch"));
            foreach (string name in voices.Skip(1)) voice.Items.Add(NaturalVoice.Is(name) ? NaturalVoice.Label(name) : name.Replace("Microsoft ", "") + " (Windows)");
            voice.SelectedIndex = Math.Max(0, voices.IndexOf(config.Voice ?? ""));
            var speeds = new[] { 0.8, 1, 1.25, 1.5 };
            var speed = list(L.T("Speed", "Tempo"));
            speed.Items.AddRange(L.T("Slow|Normal|Fast|Very fast", "Langsam|Normal|Schnell|Sehr schnell").Split('|'));
            speed.SelectedIndex = Math.Max(0, Array.FindLastIndex(speeds, s => s <= config.VoiceSpeed + 0.01));
            var tryIt = Theme.Button(L.T("Listen", "Anhören"));
            tryIt.Click += (s, e) => listen(voices[voice.SelectedIndex], speeds[speed.SelectedIndex]);
            var more = Theme.Button(L.T("More Windows voices …", "Weitere Windows-Stimmen …"));
            more.Click += (s, e) => System.Diagnostics.Process.Start("ms-settings:speech");
            string setup = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "setup-voices.cmd");
            var natural = Theme.Button(NaturalVoice.Installed ? L.T("Get the wake word model (18 MB) …", "Modell fürs Aktivierungswort laden (18 MB) …") : L.T("Get natural voices (180 MB) …", "Natürliche Stimmen laden (180 MB) …"));
            natural.Click += (s, e) => System.Diagnostics.Process.Start(setup);
            var voiceButtons = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 8, 0, 0) };
            voiceButtons.Controls.Add(tryIt);
            if (!(NaturalVoice.Installed && WakeSpotter.Installed) && System.IO.File.Exists(setup)) voiceButtons.Controls.Add(natural);
            voiceButtons.Controls.Add(more);
            t.Controls.Add(voiceButtons);
            t.Controls.Add(Help(NaturalVoice.Installed
                ? L.T("The natural voices are made by an AI on this PC, nothing is sent anywhere.", "Die natürlichen Stimmen erzeugt eine KI auf diesem PC, nichts wird verschickt.")
                : L.T("Run setup-voices.cmd once for voices that sound natural. Restart HeyPC after adding voices.", "Für Stimmen, die natürlich klingen, starte einmal setup-voices.cmd. Starte HeyPC neu, wenn du Stimmen hinzugefügt hast.")));
            t.Controls.Add(new Label { Text = L.T("Language", "Sprache"), AutoSize = true, Margin = new Padding(0, 10, 0, 2) });
            var language = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, BackColor = Theme.Panel, ForeColor = Theme.Text, Width = 200, AccessibleName = L.T("Language", "Sprache") };
            language.Items.AddRange(new object[] { "English", "Deutsch" });
            language.SelectedIndex = config.Culture.StartsWith("de") ? 1 : 0;
            t.Controls.Add(language);

            Title(t, L.T("Translating", "Übersetzen"));
            var services = new[] { Translator.MyMemory, Translator.DeepL, Translator.Google };
            var service = list(L.T("Service", "Dienst"));
            service.Items.AddRange(new object[] { L.T("MyMemory (free, no account)", "MyMemory (kostenlos, ohne Konto)"), L.T("DeepL (own key)", "DeepL (eigener Schlüssel)"), L.T("Google (own key)", "Google (eigener Schlüssel)") });
            var serviceKey = Field(t, L.T("Key for DeepL or Google", "Schlüssel für DeepL oder Google"), "", "");
            serviceKey.UseSystemPasswordChar = true;
            var serviceHelp = (Label)t.Controls[t.Controls.Count - 1];
            var removeServiceKey = new CheckBox { Text = L.T("Delete the stored key", "Gespeicherten Schlüssel löschen"), AutoSize = true };
            t.Controls.Add(removeServiceKey);
            Action showService = () =>
            {
                string chosen = services[service.SelectedIndex];
                bool stored = config.GetKey(chosen).Length > 0;
                serviceKey.Enabled = chosen != Translator.MyMemory;
                serviceKey.Clear();
                removeServiceKey.Checked = false;
                removeServiceKey.Visible = stored;
                serviceHelp.Text = chosen == Translator.MyMemory ? L.T("Only the words to translate go to MyMemory, which keeps them. So translate nothing private. Up to 5000 characters a day.", "Nur der Text zum Übersetzen geht an MyMemory. Der Dienst speichert ihn, also übersetze nichts Privates. Bis zu 5000 Zeichen am Tag.")
                    : stored ? L.T("A key is stored. Leave this empty to keep it.", "Ein Schlüssel ist gespeichert. Lass das Feld leer, um ihn zu behalten.")
                    : chosen == Translator.DeepL ? L.T("You find it in your DeepL API account. Stored encrypted on this PC. Without a key, MyMemory translates.", "Du findest ihn in deinem Konto für die DeepL-API. Er wird verschlüsselt auf diesem PC gespeichert. Ohne Schlüssel übersetzt MyMemory.")
                    : L.T("From Google Cloud, with the Cloud Translation API turned on. Stored encrypted on this PC. Without a key, MyMemory translates.", "Aus Google Cloud, mit eingeschalteter Cloud Translation API. Er wird verschlüsselt auf diesem PC gespeichert. Ohne Schlüssel übersetzt MyMemory.");
            };
            service.SelectedIndexChanged += (s, e) => showService();
            service.SelectedIndex = Math.Max(0, Array.IndexOf(services, config.TranslateWith));
            // Scrolling the page must not change the language or the slider.
            foreach (Control c in new Control[] { language, sensitivity, voice, speed, service })
                c.MouseWheel += (s, e) => ((HandledMouseEventArgs)e).Handled = true;

            Title(t, L.T("Weather", "Wetter"));
            var place = Field(t, L.T("Place", "Ort"), L.T("Used when you ask about the weather without naming a place. Only the place goes to Open-Meteo.", "Gilt, wenn du ohne Ort nach dem Wetter fragst. Nur der Ort geht an Open-Meteo."), config.Place);

            Title(t, L.T("Free-form commands", "Freie Befehle"));
            var useApp = new RadioButton { Text = L.T("Through the Claude app (no API key)", "Über die Claude-App (ohne API-Key)"), AutoSize = true, Checked = !config.UseApi };
            var useApi = new RadioButton { Text = L.T("Through the Claude API (needs a key, costs extra)", "Über die Claude-API (braucht einen Key, kostet extra)"), AutoSize = true, Checked = config.UseApi };
            var connect = Theme.Button(L.T("Connect to the Claude app …", "Mit der Claude-App verbinden …"));
            connect.Click += (s, e) => ShowExtension();
            var autoSend = new CheckBox { Text = L.T("Send to the Claude app without asking", "Ohne Nachfrage an die Claude-App abschicken"), AutoSize = true, Checked = config.AutoSend };
            t.Controls.Add(useApp);
            t.Controls.Add(autoSend);
            t.Controls.Add(connect);
            t.Controls.Add(useApi);
            var asks = new[] { Config.Changes, Config.Always, Config.Never };
            var ask = list(L.T("When Claude wants to run a script on this PC", "Wenn Claude auf diesem PC ein Skript ausführen will"));
            ask.Width = FieldWidth;
            ask.Items.AddRange(new object[] { L.T("Ask when it could change something, such as files", "Fragen, wenn es etwas ändern könnte, etwa Dateien"), L.T("Always ask", "Immer fragen"), L.T("Never ask (risky)", "Nie fragen (riskant)") });
            var askHelp = Help("");
            t.Controls.Add(askHelp);
            ask.SelectedIndexChanged += (s, e) =>
            {
                askHelp.ForeColor = ask.SelectedIndex == 2 ? Theme.Error : Theme.Muted;
                askHelp.Text = ask.SelectedIndex == 2 ? L.T("Claude can then change and delete files without you seeing it first. A misheard sentence is enough. Shutting down still asks.", "Claude kann dann Dateien ändern und löschen, ohne dass du es vorher siehst. Dafür reicht ein falsch verstandener Satz. Herunterfahren fragt weiterhin.")
                    : ask.SelectedIndex == 1 ? L.T("You see every script before it runs.", "Du siehst jedes Skript, bevor es läuft.")
                    : L.T("Scripts that only look something up run at once. HeyPC asks about everything else, also when it is not sure.", "Skripte, die nur etwas nachsehen, laufen sofort. Bei allem anderen fragt HeyPC, auch im Zweifel.");
            };
            ask.SelectedIndex = Math.Max(0, Array.IndexOf(asks, config.AskBefore));
            ask.MouseWheel += (s, e) => ((HandledMouseEventArgs)e).Handled = true;
            var key = Field(t, L.T("Claude API key (optional)", "Claude-API-Key (optional)"), L.T("Only for the Claude API. Stored encrypted on this PC.", "Nur für die Claude-API. Wird verschlüsselt auf diesem PC gespeichert."), "");
            key.UseSystemPasswordChar = true;
            var removeKey = new CheckBox { Text = L.T("Delete the stored key", "Gespeicherten Key löschen"), AutoSize = true, Visible = !string.IsNullOrEmpty(config.ApiKeyProtected) };
            t.Controls.Add(removeKey);

            var save = Theme.MainButton(L.T("Save", "Speichern"));
            var result = new Label { AutoSize = true, ForeColor = Theme.Accent, Margin = new Padding(12, 9, 0, 0) };
            var bottom = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 18, 0, 0) };
            bottom.Controls.Add(save);
            bottom.Controls.Add(result);
            t.Controls.Add(bottom);
            Controls.Add(t);

            save.Click += (s, e) =>
            {
                string word = wake.Text.Trim();
                result.ForeColor = word.Length < 2 ? Theme.Error : Theme.Accent;
                if (word.Length < 2)
                {
                    result.Text = L.T("The wake word needs at least two letters.", "Das Aktivierungswort braucht mindestens zwei Buchstaben.");
                    return;
                }
                // Variants belong to the old word, so replace them if only the word was changed.
                bool sameLanguage = language.SelectedIndex == (config.Culture.StartsWith("de") ? 1 : 0);
                string culture = sameLanguage ? config.Culture : language.SelectedIndex == 1 ? "de-DE" : "en-US";
                bool newWord = !sameLanguage || !string.Equals(word, config.WakeWord, StringComparison.CurrentCultureIgnoreCase);
                config.WakeVariants = newWord && variants.Text == config.WakeVariants ? Config.SuggestVariants(word, culture) : variants.Text.Trim();
                variants.Text = config.WakeVariants;
                config.WakeWord = word;
                config.Culture = culture;
                config.UseApi = useApi.Checked;
                config.AutoSend = autoSend.Checked;
                config.AskBefore = asks[ask.SelectedIndex];
                config.Place = place.Text.Trim();
                config.MinConfidence = sensitivity.Value / 100.0;
                config.SpeakReplies = speak.Checked;
                config.Voice = voices[voice.SelectedIndex];
                config.VoiceSpeed = speeds[speed.SelectedIndex];
                config.TranslateWith = services[service.SelectedIndex];
                if (removeServiceKey.Checked) config.SetKey(config.TranslateWith, "");
                if (serviceKey.Text.Trim().Length > 0) config.SetKey(config.TranslateWith, serviceKey.Text);
                showService();
                if (removeKey.Checked) config.SetApiKey("");
                if (key.Text.Trim().Length > 0) config.SetApiKey(key.Text);
                key.Clear();
                removeKey.Checked = false;
                removeKey.Visible = !string.IsNullOrEmpty(config.ApiKeyProtected);
                result.Text = sameLanguage ? L.T("Saved.", "Gespeichert.") : L.T("Saved. Restart HeyPC to change the language.", "Gespeichert. Starte HeyPC neu, um die Sprache zu wechseln.");
                if (Saved != null) Saved(this, EventArgs.Empty);
            };
        }

        static void Title(TableLayoutPanel t, string text)
        {
            t.Controls.Add(new Label { Text = text, AutoSize = true, Font = new Font("Segoe UI Semibold", 12.5f), ForeColor = Theme.Accent, Margin = new Padding(0, t.Controls.Count == 0 ? 4 : 26, 0, 2) });
        }

        static Label Help(string text)
        {
            return new Label { Text = text, AutoSize = true, ForeColor = Theme.Muted, MaximumSize = new Size(FieldWidth, 0), Margin = new Padding(0, 2, 0, 0) };
        }
        /// <summary>The user installs the extension in the Claude app, which shows what it may do.</summary>
        void ShowExtension()
        {
            string file = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "HeyPC.mcpb");
            if (!System.IO.File.Exists(file))
            {
                MessageBox.Show(FindForm(), L.T("HeyPC.mcpb is missing. Run build.cmd again.", "HeyPC.mcpb fehlt. Starte build.cmd noch einmal."), "HeyPC");
                return;
            }
            System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + file + "\"");
            MessageBox.Show(FindForm(), L.T(
                "Once, so that Claude can control this PC:\n\n1. Open the Claude app, then Settings > Desktop app > Extensions (not Plugins). In older versions: Settings > Extensions.\n2. Drag HeyPC.mcpb from the Explorer window into it, or choose Advanced settings > Install Extension.\n3. Check the details and confirm.",
                "Einmalig, damit Claude diesen PC steuern kann:\n\n1. Öffne die Claude-App und dort Einstellungen > Desktop-App > Erweiterungen (nicht Plugins). In älteren Versionen: Einstellungen > Erweiterungen.\n2. Zieh HeyPC.mcpb aus dem Explorer-Fenster hinein oder wähle Erweiterte Einstellungen > Erweiterung installieren.\n3. Prüf die Angaben und bestätige."), "HeyPC");
        }

        static TextBox Field(TableLayoutPanel t, string label, string help, string value)
        {
            t.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(0, 10, 0, 2) });
            var box = new TextBox { Text = value ?? "", Width = FieldWidth, BackColor = Theme.Panel, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(0), AccessibleName = label };
            t.Controls.Add(box);
            t.Controls.Add(Help(help));
            return box;
        }
    }
}
