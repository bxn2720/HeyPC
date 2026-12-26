using System;
using System.Drawing;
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
            Text = "HeyPC – Ausführen?";
            Font = new Font("Segoe UI", 9.75f);
            BackColor = Theme.Back;
            ForeColor = Theme.Text;
            ClientSize = new Size(560, 320);
            MinimumSize = new Size(420, 260);
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = true;
            TopMost = true;
            MinimizeBox = MaximizeBox = false;

            string title = c.Type == "shutdown" ? "PC herunterfahren?"
                : c.Type == "restart" ? "PC neu starten?"
                : "Diesen Befehl ausführen?";
            string body = c.Type == "powershell" ? c.Value.Replace("\r\n", "\n").Replace("\n", "\r\n")
                : "Speichere vorher deine Arbeit. Es geht nach 20 Sekunden los.";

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
                layout.Controls.Add(new Label { Text = "Die Ausgabe geht an Claude, damit du eine Antwort bekommst.", AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(0, 10, 0, 0) });
            }

            var run = Theme.Button("Ausführen");
            var cancel = Theme.Button("Abbrechen");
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
                return (owner.Visible ? f.ShowDialog(owner) : f.ShowDialog()) == DialogResult.Yes;
        }
    }

    class SettingsForm : Form
    {
        public SettingsForm(Config config)
        {
            Text = "HeyPC – Einstellungen";
            Font = new Font("Segoe UI", 9.75f);
            BackColor = Theme.Back;
            ForeColor = Theme.Text;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;

            var t = new TableLayoutPanel { AutoSize = true, Padding = new Padding(16), ColumnCount = 1 };
            var wake = Field(t, "Aktivierungswort", "Zwei oder mehr Silben werden am besten erkannt.", config.WakeWord);
            var variants = Field(t, "Klingt auch wie (optional)", "Schreibweisen nach Gehör, mit Komma getrennt. Hilft bei fremdsprachigen Wörtern.", config.WakeVariants);
            var key = Field(t, "Claude-API-Key (optional)", "Für freie Befehle. Wird verschlüsselt auf diesem PC gespeichert.", "");
            key.UseSystemPasswordChar = true;
            var removeKey = new CheckBox { Text = "Gespeicherten Key löschen", AutoSize = true, Visible = !string.IsNullOrEmpty(config.ApiKeyProtected) };
            t.Controls.Add(removeKey);

            var sensitivityLabel = new Label { AutoSize = true, Margin = new Padding(0, 10, 0, 0) };
            var sensitivity = new TrackBar { Minimum = 20, Maximum = 90, TickFrequency = 10, Width = 400, Value = Math.Max(20, Math.Min(90, (int)(config.MinConfidence * 100))) };
            EventHandler show = (s, e) => sensitivityLabel.Text = "Mindest-Sicherheit: " + sensitivity.Value + " % (niedriger = reagiert schneller, aber öfter aus Versehen)";
            sensitivity.ValueChanged += show;
            show(null, null);
            t.Controls.Add(sensitivityLabel);
            t.Controls.Add(sensitivity);

            var speak = new CheckBox { Text = "Antworten vorlesen", Checked = config.SpeakReplies, AutoSize = true };
            t.Controls.Add(speak);

            var save = Theme.Button("Speichern");
            var cancel = Theme.Button("Abbrechen");
            cancel.DialogResult = DialogResult.Cancel;
            var buttons = new FlowLayoutPanel { AutoSize = true, Anchor = AnchorStyles.Right, Margin = new Padding(0, 14, 0, 0) };
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(save);
            t.Controls.Add(buttons);
            Controls.Add(t);
            AcceptButton = save;
            CancelButton = cancel;

            save.Click += (s, e) =>
            {
                string word = wake.Text.Trim();
                if (word.Length < 2)
                {
                    MessageBox.Show(this, "Gib ein Aktivierungswort mit mindestens zwei Buchstaben ein.", "HeyPC");
                    return;
                }
                // Variants belong to the old word, so replace them if only the word was changed.
                bool newWord = !string.Equals(word, config.WakeWord, StringComparison.CurrentCultureIgnoreCase);
                config.WakeVariants = newWord && variants.Text == config.WakeVariants ? Config.SuggestVariants(word) : variants.Text.Trim();
                config.WakeWord = word;
                config.MinConfidence = sensitivity.Value / 100.0;
                config.SpeakReplies = speak.Checked;
                if (removeKey.Checked) config.SetApiKey("");
                if (key.Text.Trim().Length > 0) config.SetApiKey(key.Text);
                DialogResult = DialogResult.OK;
            };
        }

        static TextBox Field(TableLayoutPanel t, string label, string help, string value)
        {
            t.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(0, 10, 0, 2) });
            var box = new TextBox { Text = value ?? "", Width = 440, BackColor = Theme.Panel, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(0), AccessibleName = label };
            t.Controls.Add(box);
            t.Controls.Add(new Label { Text = help, AutoSize = true, ForeColor = Theme.Muted, MaximumSize = new Size(440, 0), Margin = new Padding(0, 2, 0, 0) });
            return box;
        }
    }
}
