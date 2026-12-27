# HeyPC

Voice control for Windows with a wake word of your choice. Say "Claude" (or your own word), then what your PC should do.

> **Version 0.1.1.** Speak English or German. Wake word and commands are recognized on your PC.

![HeyPC](docs/main.png)

## Get started

You need Windows 10 or 11, a microphone, and the English (US) or German language pack with speech recognition. There is nothing else to install.

1. Download `HeyPC.exe` and `HeyPC.mcpb` from the [releases](https://github.com/bxn2720/HeyPC/releases) into one folder of their own.
2. Start `HeyPC.exe` and say "**Claude, open the calculator**".

`HeyPC.exe` is not signed, so Windows may warn you the first time. If you would rather build it yourself, download the repo (**Code → Download ZIP**), unpack it and double-click `build.cmd`. It uses the compiler that ships with Windows.

You can also say just "Claude", wait for the sound, and speak your command within 5 seconds. Glowing waves appear at the top of your main screen about half a second after the wake word, and stay while HeyPC is listening, working or speaking. The window shows a transcript of everything you said and what happened, plus all commands and the settings. Minimized, HeyPC keeps listening. Closing the window ends it.

The app follows your Windows language. You can switch between English and German in the settings.

## Commands

These work offline and without an account:

| English | German | What happens |
|---|---|---|
| open / close *app* | öffne / schließe *App* | Any app in your Start menu |
| open *app* and *app*, open Spotify and play … | öffne *App* und *App*, öffne Spotify und spiel … | Several commands in one sentence |
| start *game* on Steam, play *game* | starte *Spiel* über Steam, spiel *Spiel* | Any installed Steam game |
| play *song* by *artist* on Spotify | spiel *Lied* von *Artist* auf Spotify | Searches it in the Spotify app and plays it |
| play my *name* playlist (on shuffle) on Spotify / Apple Music | spiel meine *Name*-Playlist (auf Shuffle) auf Spotify / Apple Music ab | One of your playlists |
| open Downloads, Documents, Pictures … | öffne Downloads, Dokumente, Bilder … | Opens the folder |
| open YouTube, GitHub, Netflix … | öffne YouTube, GitHub, Netflix … | Opens the website |
| search for … / search YouTube for … | suche nach … / suche auf YouTube nach … | Searches in the browser |
| louder, quieter, mute, volume to 50 percent | lauter, leiser, stumm, Lautstärke auf 50 Prozent | Volume |
| pause, continue | Pause, weiter | What you probably mean, see below |
| pause the video / the music / Spotify | pausiere das Video / halte die Musik an / pausiere Spotify | Exactly that |
| next song, previous song, shuffle on / off | nächstes Lied, vorheriges Lied, Shuffle an / aus | Music |
| write *name* on Discord: … | schreib *Name* auf Discord: … | Fills in the message. Send it with Enter or "Claude, send it" |
| type … | schreibe … | Types into the active window |
| take a screenshot | mach einen Screenshot | Saves it in Pictures\HeyPC |
| show the desktop, lock the PC | zeige den Desktop, sperre den PC | |
| what time is it, what day is it | wie spät ist es, welcher Tag ist heute | |
| shut down the PC, restart the PC | PC herunterfahren, PC neu starten | Asks first |

**What "pause" means:** if the window in front is playing something, such as a YouTube video in your browser, that is paused. Otherwise, for example during a game, HeyPC pauses the music app, and if none is playing, whatever is. "Continue" starts what you paused last. If you name no app for a playlist, HeyPC takes the one that is playing or open.

**Voices:** Settings → Voice offers all Windows voices for your language and four speeds. You can add more in Windows under Time & language → Speech → Manage voices.

### Better recognition with Whisper (recommended)

Run `setup-whisper.cmd` once, then restart HeyPC. If you downloaded only the release, first put `setup-whisper.cmd` and `setup-whisper.ps1` from this repo next to `HeyPC.exe`. The script downloads [whisper.cpp](https://github.com/ggml-org/whisper.cpp) and a language model (about 200 MB) and verifies both by checksum.

Whisper then handles everything you say freely: search terms, dictation and free-form commands. It also runs only on your PC and takes about one second per sentence (measured on a processor with 16 threads). Fixed commands still run at once.

| Said (German) | Windows only | With Whisper |
|---|---|---|
| öffne Discord und danach Spotify | Öffne die Scott und danach Swardt die frei | öffne Discord und danach Spotify |
| suche auf YouTube nach Minecraft Tutorial | suche auf YouTube nach mein Kräfte Toto Rehe | suche auf YouTube nach Minecraft Tutorial |

To remove it, delete the folder `whisper`.

## Free-form commands with the Claude app

Anything that is not in the table goes to your normal [Claude desktop app](https://claude.com/download). You need no API key.

1. You say "Claude, which five files in my downloads are the largest?"
2. HeyPC opens a new chat in the Claude app with your sentence filled in.
3. You press Enter or say "**Claude, send it**". The Claude app does not send it by itself.
4. Claude uses the HeyPC extension to do it on your PC, answers in the chat, and HeyPC reads you the result aloud.

**Set up the extension once:** in HeyPC, open **Settings → Connect to the Claude app**. It shows you `HeyPC.mcpb`. In the Claude app, go to **Settings → Desktop app → Extensions** (not "Plugins", which only takes ZIP files) and drag the file in, or choose **Advanced settings → Install Extension**. In older versions, the page is under **Settings → Extensions**. The Claude app may ask before it uses a tool for the first time.

The extension also works without your voice: just type to Claude what your PC should do. Add "read it aloud" if you want to hear the answer.

HeyPC does not listen while it reads. To end it early, click **Stop reading** in the window or in the menu next to the clock. To turn it off, clear **Settings → Read answers aloud**. After updating HeyPC, install the new `HeyPC.mcpb` too, because reading aloud needs both.

### Or with the Claude API

If you prefer spoken answers without the Claude app, choose the Claude API in the settings and enter an [API key](https://platform.claude.com/). The API is billed separately from a Claude plan. The default model is `claude-opus-5-6`; you can change `Model` in `config.json`.

## Change the wake word

**Settings → Wake word.** Words with two or more syllables that you rarely say work best, for example "Computer".

The recognizer reads words the way your language is spelled. For foreign words, enter spellings by ear under "Also sounds like", for example `Dscharwis` for "Jarvis" in German. For Claude this is already set up.

If HeyPC reacts too rarely, lower the minimum confidence. If it reacts by accident, raise it.

## Security and privacy

- **Wake word and commands are recognized on your PC.** No audio is sent anywhere. For Whisper, a single sentence is stored as a temporary file for about a second and then deleted.
- **Free-form commands** send the recognized text to the Claude app or the Claude API. The API also gets the last requests of the session, the names of your installed apps, and the output of scripts you approve. In the Claude app, Claude gets what the extension's tools return. Answers that HeyPC reads aloud stay on your PC on their way from the extension to the window.
- **PowerShell scripts from Claude never run on their own.** HeyPC shows you the whole script, and you have to click "Run". The same goes for shutting down and restarting, and it also holds in the Claude app. You cannot confirm by voice, because a video could say "yes" too.
- **"Send it" only works** within 60 seconds after HeyPC filled in a chat, and only while the Claude app is in front. For Discord, the same chat still has to be open.
- **Discord messages are never sent on their own,** not even when Claude writes them. HeyPC types into the normal Discord app and needs neither your password nor a token.
- **All other actions run at once**, even if someone else in the room says them.
- An API key is stored encrypted (Windows DPAPI) in `config.json` next to the app and is never committed.

![Confirmation before a PowerShell script](docs/confirm.png)

## Known limits

- Without Whisper, free speech is often misunderstood.
- Tested mostly with synthetic voices. Feedback with real voices and microphones is welcome.
- Whisper has only been tested with German sentences.
- Unusual game names are not always understood. Whisper helps a lot here.
- Playlists work with the Spotify and Apple Music apps for Windows, single songs with Spotify only. HeyPC presses the buttons in these apps, so an update of them can break this.
- Discord finds people by the way the name is spelled. HeyPC writes nothing when the chat that opens has a different name.
- Loud music or videos interfere with recognition.

## Development

```
build.cmd
HeyPC.exe --selftest selftest.log
```

The self test lets the Windows voices speak commands into audio files and sends them through the real recognizer. It uses neither microphone nor speakers and controls nothing on the PC. To run one part, add its name: `logic`, `whisper`, `claude`, `computer`, `jarvis` or `english`. The speech tests need both language packs. They use your Windows speech profile, so they can fail if Windows has adapted it to a voice.

| File | Purpose |
|---|---|
| `src/Voice.cs` | Wake word and speech recognition |
| `src/Whisper.cs` | Better recognition of free speech |
| `src/Commands.cs` | Built-in commands in both languages |
| `src/AppIndex.cs`, `src/Steam.cs` | Finds installed apps and Steam games |
| `src/Names.cs` | Finds the name that was meant |
| `src/AppleMusic.cs`, `src/Spotify.cs` | Plays playlists and songs in these apps |
| `src/Media.cs` | Finds out what is playing, pauses and continues it |
| `src/Discord.cs` | Fills in Discord messages |
| `src/Speaker.cs` | Speaks with the Windows voices |
| `src/Desktop.cs` | Windows of other programs |
| `src/ClaudeApp.cs` | Hands sentences to the Claude app |
| `src/McpServer.cs`, `extension/` | Extension for the Claude app (`HeyPC.exe --mcp`) |
| `src/ReadAloud.cs` | Brings answers from the chat to the window that reads them |
| `src/Brain.cs` | Requests to the Claude API |
| `src/Executor.cs` | Carries out actions |
| `src/Waves.cs`, `src/Chime.cs` | Waves at the top of the screen and the sound after the wake word |
| `src/MainForm.cs`, `src/Ui.cs`, `src/Dialogs.cs`, `src/L.cs` | User interface and languages |

Ideas and pull requests are welcome.

## License

[MIT](LICENSE). HeyPC is an independent project and not affiliated with Anthropic.
