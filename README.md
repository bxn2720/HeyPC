# HeyPC

Sprachsteuerung für Windows mit frei wählbarem Aktivierungswort. Du sagst „Claude“ (oder ein eigenes Wort) und dann, was dein PC tun soll.

> **Beta 0.1.** Die Oberfläche und die Befehle sind auf Deutsch.
> *English: an offline wake-word voice assistant for Windows, German only for now. No dependencies, builds with the C# compiler that ships with Windows.*

![HeyPC](docs/main.png)

## Loslegen

Du brauchst Windows 10 oder 11, ein Mikrofon und das deutsche Sprachpaket mit Spracherkennung. Sonst muss nichts installiert werden.

1. Repo herunterladen (**Code → Download ZIP**) und entpacken, oder klonen.
2. `build.cmd` doppelklicken. Das erzeugt `HeyPC.exe`.
3. `HeyPC.exe` starten und „**Claude, öffne den Rechner**“ sagen.

Du kannst auch nur „Claude“ sagen, auf den Ton warten und dann innerhalb von 8 Sekunden den Befehl sprechen. Minimiert hört HeyPC im Infobereich neben der Uhr weiter zu. Schließen beendet es.

## Befehle

Diese Befehle funktionieren offline und ohne Konto:

| Du sagst | Was passiert |
|---|---|
| öffne / schließe *App* | Jede App aus deinem Startmenü |
| öffne Downloads, Dokumente, Bilder … | Öffnet den Ordner |
| öffne YouTube, GitHub, Netflix … | Öffnet die Website |
| suche nach … / suche auf YouTube nach … | Sucht im Browser |
| lauter, leiser, stumm, Lautstärke auf 50 Prozent | Lautstärke |
| Pause, nächstes Lied, vorheriges Lied | Musik und Videos |
| schreibe … | Tippt den Text in das aktive Fenster |
| Screenshot, zeige den Desktop, sperre den PC | |
| wie spät ist es, welcher Tag ist heute | |
| PC herunterfahren, PC neu starten | Fragt vorher nach |

### Bessere Erkennung mit Whisper (empfohlen)

Starte einmal `setup-whisper.cmd` und danach HeyPC neu. Das lädt [whisper.cpp](https://github.com/ggml-org/whisper.cpp) und ein Sprachmodell herunter (rund 200 MB) und prüft beide Dateien per Prüfsumme.

Whisper übernimmt dann alles frei Gesprochene: Suchbegriffe, Diktate und freie Befehle. Es läuft ebenfalls nur auf deinem PC und braucht je Satz etwa eine Sekunde (gemessen auf einem Prozessor mit 16 Threads). Feste Befehle wie „öffne den Rechner“ laufen weiter sofort über Windows.

| Gesagt | Nur Windows | Mit Whisper |
|---|---|---|
| öffne Discord und danach Spotify | Öffne die Scott und danach Swardt die frei | öffne Discord und danach Spotify |
| suche auf YouTube nach Minecraft Tutorial | suche auf YouTube nach mein Kräfte Toto Rehe | suche auf YouTube nach Minecraft Tutorial |

Zum Entfernen löschst du den Ordner `whisper`.

### Freie Befehle mit Claude (optional)

Trag in den Einstellungen einen [Claude-API-Key](https://platform.claude.com/) ein. Dann gehen auch Sätze, die nicht in der Tabelle stehen, zum Beispiel „Claude, welche fünf Dateien in meinen Downloads sind am größten?“. Die Nutzung der API kostet Geld und wird über dein Console-Konto abgerechnet.

Standardmodell ist `claude-opus-5-6`. In `config.json` kannst du unter `Model` ein anderes eintragen.

## Aktivierungswort ändern

**Einstellungen → Aktivierungswort.** Gut sind Wörter mit zwei oder mehr Silben, die im Alltag selten fallen, etwa „Computer“.

Der Erkenner liest Wörter deutsch aus. Trag bei fremdsprachigen Wörtern deshalb unter „Klingt auch wie“ ein, wie sie sich anhören, zum Beispiel `Dscharwis` für „Jarvis“. Für Claude und Jarvis ist das schon hinterlegt.

Reagiert HeyPC zu selten, senk die Mindest-Sicherheit. Reagiert es ungewollt, erhöh sie.

## Sicherheit und Datenschutz

- **Aktivierungswort und Befehle werden auf deinem PC erkannt.** Es wird kein Ton verschickt. Für Whisper liegt der einzelne Satz etwa eine Sekunde lang als Datei im Temp-Ordner und wird danach gelöscht.
- **Mit API-Key** geht der erkannte Text eines freien Befehls an die Claude-API, dazu die letzten Anfragen der Sitzung und die Namen deiner installierten Apps. Führst du ein vorgeschlagenes Skript aus, geht auch dessen Ausgabe an Claude, damit du eine gesprochene Antwort bekommst. Ohne Key wird nichts gesendet.
- **PowerShell-Befehle von Claude laufen nie von allein.** Du siehst das ganze Skript und musst auf „Ausführen“ klicken. Dasselbe gilt für Herunterfahren und Neustarten. Per Stimme lässt sich das nicht bestätigen, weil auch ein Video „ja“ sagen könnte.
- **Alle anderen Aktionen laufen sofort**, auch wenn jemand anderes im Raum sie sagt.
- Der API-Key liegt verschlüsselt (Windows DPAPI) in `config.json` neben der App und wird nicht mit ins Repo übernommen.

![Bestätigung vor einem PowerShell-Befehl](docs/confirm.png)

## Bekannte Grenzen

- Ohne Whisper werden frei gesprochene Sätze oft falsch verstanden.
- Bisher nur mit einer Computerstimme getestet. Rückmeldungen mit echten Stimmen und Mikrofonen sind willkommen.
- Englische App-Namen werden manchmal nicht verstanden. Schreibweisen nach Gehör lassen sich in `src/AppIndex.cs` unter `Aliases` ergänzen.
- Laute Musik oder Videos stören die Erkennung.

## Entwicklung

```
build.cmd
HeyPC.exe --selftest selftest.log
```

Einzelne Teile laufen mit einem Namen dahinter: `logic`, `whisper`, `claude`, `computer` oder `jarvis`.

Der Selbsttest lässt die Windows-Stimme Befehle in Audiodateien sprechen und schickt sie durch die echte Erkennung. Er nutzt weder Mikrofon noch Lautsprecher und führt nichts aus.

| Datei | Aufgabe |
|---|---|
| `src/Voice.cs` | Aktivierungswort und Spracherkennung |
| `src/Whisper.cs` | Genauere Erkennung freier Sätze |
| `src/Commands.cs` | Eingebaute Befehle |
| `src/AppIndex.cs` | Installierte Apps finden |
| `src/Brain.cs` | Anfrage an Claude |
| `src/Executor.cs` | Aktionen ausführen |
| `src/MainForm.cs`, `src/Dialogs.cs` | Oberfläche |

Ideen und Pull Requests sind willkommen.

## Lizenz

[MIT](LICENSE). HeyPC ist ein unabhängiges Projekt und gehört nicht zu Anthropic.
