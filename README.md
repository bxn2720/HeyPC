# HeyPC

Voice control for Windows with a wake word of your choice. Say "Claude" (or your own word), then what your PC should do.

> **Version 0.1.6.** Speak English or German. Wake word and commands are recognized on your PC.

![HeyPC](docs/main.png)

## Get started

You need Windows 10 or 11, a microphone, and the English (US) or German language pack with speech recognition. There is nothing else to install.

1. Download `HeyPC.exe` and `HeyPC.mcpb` from the [releases](https://github.com/bxn2720/HeyPC/releases) into one folder of their own.
2. Start `HeyPC.exe` and say "**Claude, open the calculator**".

`HeyPC.exe` is not signed, so Windows may warn you the first time. If you would rather build it yourself, download the repo (**Code → Download ZIP**), unpack it and double-click `build.cmd`. It uses the compiler that ships with Windows.

You can also say just "Claude", wait for the sound, and speak your command within 5 seconds. If you say nothing, a falling sound tells you that HeyPC stopped listening. Glowing waves appear at the top of your main screen about half a second after the wake word, and stay while HeyPC is listening, working or speaking. The window shows a transcript of everything you said and what happened, plus all commands and the settings. Minimized, HeyPC keeps listening. Closing the window ends it.

The app follows your Windows language. You can switch between English and German in the settings.

## Commands

These work without an account. Websites, searching, translating, weather and questions about the world need the internet, everything else also works offline:

| English | German | What happens |
|---|---|---|
| open / close *app* | öffne / schließe *App* | Any app in your Start menu |
| open *app* and *app*, open Spotify and play … | öffne *App* und *App*, öffne Spotify und spiel … | Several commands in one sentence |
| start *game* on Steam, play *game* | starte *Spiel* über Steam, spiel *Spiel* | Any installed Steam game. "Portal" is enough for "Portal 2" |
| play *song* by *artist* on Spotify | spiel *Lied* von *Artist* auf Spotify | Searches it in the Spotify app and plays it |
| play my *name* playlist (on shuffle) on Spotify / Apple Music | spiel meine *Name*-Playlist (auf Shuffle) auf Spotify / Apple Music ab | One of your playlists |
| open Downloads, Documents, Pictures … | öffne Downloads, Dokumente, Bilder … | Opens the folder |
| open YouTube, open the Rockstar Store website, go to *name* | öffne YouTube, ruf die Rockstar-Store-Webseite auf, geh auf *Name* | Finds and opens any website by its name |
| search for … / search YouTube for … | suche nach … / suche auf YouTube nach … | Searches in the browser |
| louder, quieter, mute, volume to 50 percent | lauter, leiser, stumm, Lautstärke auf 50 Prozent | Volume |
| pause, continue | Pause, weiter | What you probably mean, see below |
| pause the video / the music / Spotify | pausiere das Video / halte die Musik an / pausiere Spotify | Exactly that |
| next song, previous song, shuffle on / off | nächstes Lied, vorheriges Lied, Shuffle an / aus | Music |
| write *name* on Discord: … | schreib *Name* auf Discord: … | Fills in the message. Send it with Enter or "Claude, send it" |
| type … | schreibe … | Types into the active window |
| take a screenshot | mach einen Screenshot | Saves it in Pictures\HeyPC |
| show the desktop, lock the PC | zeige den Desktop, sperre den PC | |
| what is the square root of 16, 20 plus 50, 15 percent of 80 | was ist die Wurzel aus 16, 20 plus 50, 15 Prozent von 80 | Works it out on your PC |
| what is *text* in Spanish, translate *text* into French | was heißt *Text* auf Englisch, übersetze *Text* ins Spanische | Translates, see below |
| when was *person* born, how old is *person*, who is *person* | wann ist *Person* geboren, wie alt ist *Person*, wer ist *Person* | Picture and answer from Wikipedia |
| how high is …, capital of …, how many people live in …, who invented …, when was … founded, what is a black hole | wie hoch ist …, Hauptstadt von …, wie viele Einwohner hat …, wer hat … erfunden, wann wurde … gegründet, was ist ein schwarzes Loch | Answer from Wikipedia and Wikidata |
| what is the weather in *place* tomorrow, do I need an umbrella | wie wird das Wetter morgen in *Ort*, brauche ich einen Regenschirm | Forecast for up to two days ahead. HeyPC remembers the first place you name |
| what are the five largest files in my downloads, newest downloads | welche fünf Dateien in meinen Downloads sind die größten, neueste Downloads | Looks into Downloads, Documents, Pictures, Music, Videos or the desktop |
| how much disk space is left, how full is the battery, how long has my PC been on | wie viel Speicherplatz ist frei, wie voll ist mein Akku, seit wann läuft mein PC | |
| what time is it, what day is it | wie spät ist es, welcher Tag ist heute | |
| shut down the PC, restart the PC | PC herunterfahren, PC neu starten | Asks first |

**What "pause" means:** if the window in front is playing something, such as a YouTube video in your browser, that is paused. Otherwise, for example during a game, HeyPC pauses the music app, and if none is playing, whatever is. "Continue" starts what you paused last. If you name no app for a playlist, HeyPC takes the one that is playing or open.

**Questions:** all of the questions above are answered right away. Question and answer open up below the waves and are read aloud, so you do not need the chat. What HeyPC cannot answer itself goes to Claude, see below.

**Translating** goes through [MyMemory](https://mymemory.translated.net/), which is free and needs no account. In the settings you can switch to DeepL or Google Cloud Translation with your own key.

**Voices:** Settings → Voice offers all voices for your language and four speeds. You can add more Windows voices under Time & language → Speech → Manage voices.

### Wake word model and natural voices (recommended)

Run `setup-voices.cmd` once, then restart HeyPC. If you downloaded only the release, first put `setup-voices.cmd` and `setup-voices.ps1` from this repo next to `HeyPC.exe`. The script downloads [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx), a small [wake word model](https://k2-fsa.github.io/sherpa/onnx/kws/index.html) (Apache 2.0) and the [Supertonic 3](https://huggingface.co/Supertone/supertonic-3) voices, about 180 MB together, and verifies all three by checksum. If you already have the voices, it only gets the model (18 MB).

**The wake word model** listens for nothing but your wake word, next to the recognizer of Windows. It also hears it in the middle of a sentence, over noise, and while HeyPC is speaking, which then stops. In tests with 95 recordings of synthetic voices it missed "Claude" once at most. In an earlier test, the recognizer of Windows found it in 9 of 30. It works best together with Whisper (see below), which then understands the rest of the sentence. The model has learned English, so a wake word that sounds very different from its spelling may still depend on Windows.

**The voices:** you get ten, five women and five men, for 31 languages. Translations are read in the voice of their own language. The voices are generated by an AI on your PC, nothing is sent anywhere. They need about 200 MB of memory and start speaking after about half a second (measured on a processor with 16 threads). They are under the [OpenRAIL-M license](https://huggingface.co/Supertone/supertonic-3/blob/main/LICENSE), which has rules for their use, such as telling others that recordings are machine-made.

To remove them, delete the folder `voices`.

### Better recognition with Whisper (recommended)

Run `setup-whisper.cmd` once, then restart HeyPC. If you downloaded only the release, first put `setup-whisper.cmd` and `setup-whisper.ps1` from this repo next to `HeyPC.exe`. The script downloads [whisper.cpp](https://github.com/ggml-org/whisper.cpp) and a language model (about 200 MB) and verifies both by checksum.

Whisper then handles everything you say freely: search terms, dictation and free-form commands. It also runs only on your PC and takes about one second per sentence (measured on a processor with 16 threads). Fixed commands still run at once.

| Said (German) | Windows only | With Whisper |
|---|---|---|
| öffne Discord und danach Spotify | Öffne die Scott und danach Swardt die frei | öffne Discord und danach Spotify |
| suche auf YouTube nach Minecraft Tutorial | suche auf YouTube nach mein Kräfte Toto Rehe | suche auf YouTube nach Minecraft Tutorial |

**With an NVIDIA graphics card:** run `setup-whisper.cmd gpu` as well, or use the button in the settings. It downloads a much larger model (1.3 GB, also verified by checksum), which stays loaded on the card and takes about 1 GB of its memory. In a test with 125 difficult recordings of synthetic voices, it got 87 sentences exactly right, the small model 67. It took about 0.1 seconds per sentence instead of 1.3 (measured on an RTX 5080). The very first start can take a minute. Until then, the small model does the work. The large model also checks every wake word before the waves appear. In 69 recordings of talk without the wake word, but with words like "cloud" and "clothes", the waves appeared twice and nothing was carried out.

To remove it, delete the folder `whisper`, or only `whisper\gpu` for the large model.

## Free-form commands with the Claude app

Anything that is not in the table goes to your normal [Claude desktop app](https://claude.com/download). You need no API key.

1. You say "Claude, create a shopping list on my desktop".
2. HeyPC opens a new chat in the Claude app with your sentence filled in, sends it and brings your window back to the front.
3. Claude uses the HeyPC extension to do it on your PC. HeyPC asks you first when something could be changed.
4. HeyPC shows the answer below the waves and reads it aloud. The chat has it, too.

Only clear questions and requests go to Claude, such as "why is the sky blue" or "create a list". When HeyPC hears only the beginning of a sentence, such as "who has …", it asks "What did you say?" and listens again. You need no wake word for that. It asks only once. Scraps of other talk stay on your PC, and the transcript shows them. To send something in any case, say "Claude, ask Claude …" and then your sentence.

HeyPC presses Enter only when it sees that the text field of the Claude app has the focus and holds your sentence. Otherwise the chat stays open, and you press Enter or say "**Claude, send it**". If you always want to do that yourself, clear **Settings → Send to the Claude app without asking**.

**When HeyPC asks:** scripts that only look something up run at once. For everything else you see the script and have to click "Run". Under **Settings → When Claude wants to run a script on this PC** you can also choose to be asked always or never. Never is risky: a misheard sentence is then enough to change or delete files.

**Set up the extension once:** in HeyPC, open **Settings → Connect to the Claude app**. It shows you `HeyPC.mcpb`. In the Claude app, go to **Settings → Desktop app → Extensions** (not "Plugins", which only takes ZIP files) and drag the file in, or choose **Advanced settings → Install Extension**. In older versions, the page is under **Settings → Extensions**. The Claude app has its own questions before it uses a tool. HeyPC cannot change them, but you can choose there to always allow a tool.

The extension also works without your voice: just type to Claude what your PC should do. Add "read it aloud" if you want to hear the answer.

While it reads, HeyPC only listens for the wake word, and only if you have the wake word model. To end it early, say your wake word or click **Stop reading** in the window or in the menu next to the clock. To turn it off, clear **Settings → Read answers aloud**. After updating HeyPC, install the new `HeyPC.mcpb` too, because reading aloud needs both.

### Or with the Claude API

If you prefer spoken answers without the Claude app, choose the Claude API in the settings and enter an [API key](https://platform.claude.com/). The API is billed separately from a Claude plan. The default model is `claude-opus-5-6`; you can change `Model` in `config.json`.

## Change the wake word

**Settings → Wake word.** Words with two or more syllables that you rarely say work best, for example "Computer".

The recognizer reads words the way your language is spelled. For foreign words, enter spellings by ear under "Also sounds like", for example `Dscharwis` for "Jarvis" in German. For Claude this is already set up.

If HeyPC reacts too rarely, lower the minimum confidence. If it reacts by accident, raise it.

## Security and privacy

- **Wake word and commands are recognized on your PC.** No audio is sent anywhere. For Whisper, a single sentence is stored as a temporary file for about a second and then deleted.
- **Free-form commands** send the recognized text to the Claude app or the Claude API. The API also gets the last requests of the session, the names of your installed apps, and the output of scripts you approve. In the Claude app, Claude gets what the extension's tools return. Answers that HeyPC reads aloud stay on your PC on their way from the extension to the window.
- **Translations** send only the words to translate to the service you chose. MyMemory stores them for a long time, so translate nothing private with it.
- **Questions about people and things** send only the name to Wikipedia and Wikidata. The pictures come from Wikimedia.
- **Websites** are found with DuckDuckGo, which gets only the name. This also happens when you open something that is not installed.
- **The weather** comes from Open-Meteo, which gets only the place.
- **Questions about your files and this PC** that HeyPC answers itself stay on your PC.
- **PowerShell scripts from Claude that could change something** are shown to you in full, and you have to click "Run". HeyPC decides that with a list of commands that only read. Everything that is not on it counts as a change, and so do places that usually hold passwords or keys. What a script finds goes to Claude, so choose "Always ask" if you want to see every script first. You cannot confirm by voice, because a video could say "yes" too.
- **Shutting down and restarting** always need a click.
- **Free-form commands are sent on their own,** unless you turn that off in the settings.
- **"Send it" only works** within 60 seconds after HeyPC filled in a chat, and only while the Claude app is in front. For Discord, the same chat still has to be open.
- **Discord messages are never sent on their own,** not even when Claude writes them. HeyPC types into the normal Discord app and needs neither your password nor a token.
- **All other actions run at once**, even if someone else in the room says them.
- API keys are stored encrypted (Windows DPAPI) in `config.json` next to the app and are never committed.

![Confirmation before a PowerShell script](docs/confirm.png)

## Known limits

- Without Whisper, free speech is often misunderstood.
- Tested mostly with synthetic voices. Feedback with real voices and microphones is welcome.
- Whisper has only been tested with German sentences.
- Unusual game names are not always understood. Whisper helps a lot here.
- Playlists work with the Spotify and Apple Music apps for Windows, single songs with Spotify only. HeyPC presses the buttons in these apps, so an update of them can break this.
- Discord finds people by the way the name is spelled. HeyPC writes nothing when the chat that opens has a different name.
- MyMemory sometimes guesses the wrong meaning of single words. DeepL and Google have only been tested with a simulated server, not with a real key.
- Loud music or other people talking just as loudly as you interfere with recognition, also with the wake word model.
- Words that sound like the wake word, such as "cloud" or "clothes", can make the waves appear for a moment, mostly without the large speech model. HeyPC then listens more closely and usually does nothing.
- Questions about people only find those with an article and a date of birth in Wikipedia. Others go to the Claude app.
- Facts are only as good and as recent as in Wikidata.
- For a website, HeyPC takes the first result. With a rare or misheard name, that can be the wrong one.

## Development

```
build.cmd
HeyPC.exe --selftest selftest.log
```

The self test lets the Windows voices speak commands into audio files and sends them through the real recognizer. It uses neither microphone nor speakers and controls nothing on the PC. To run one part, add its name: `logic`, `wake`, `whisper`, `claude`, `computer`, `jarvis` or `english`. The speech tests need both language packs. They use your Windows speech profile, so they can fail if Windows has adapted it to a voice.

| File | Purpose |
|---|---|
| `src/Voice.cs` | Wake word and speech recognition by Windows |
| `src/WakeSpotter.cs`, `src/WakeListener.cs`, `src/Microphone.cs` | The wake word model, and recording what comes after it |
| `src/Whisper.cs`, `src/WhisperServer.cs` | Better recognition of free speech, on the processor or the graphics card |
| `src/Commands.cs` | Built-in commands in both languages |
| `src/AppIndex.cs`, `src/Steam.cs` | Finds installed apps and Steam games |
| `src/Names.cs` | Finds the name that was meant |
| `src/AppleMusic.cs`, `src/Spotify.cs` | Plays playlists and songs in these apps |
| `src/Media.cs` | Finds out what is playing, pauses and continues it |
| `src/Discord.cs` | Fills in Discord messages |
| `src/Calculator.cs` | Works out spoken sums |
| `src/Translator.cs` | Translates with MyMemory, DeepL or Google |
| `src/People.cs` | Looks people up in Wikipedia |
| `src/Facts.cs`, `src/Weather.cs`, `src/Website.cs` | Facts, the weather and websites by name |
| `src/PcInfo.cs` | Largest files, disk space and other questions about this PC |
| `src/Request.cs` | Tells requests for Claude from other talk |
| `src/ReadOnlyScript.cs` | Tells whether a script changes anything |
| `src/Speaker.cs` | Speaks with the natural or the Windows voices |
| `src/NaturalVoice.cs`, `src/NumberWords.cs` | The natural voices |
| `src/Desktop.cs` | Windows of other programs |
| `src/ClaudeApp.cs` | Hands sentences to the Claude app |
| `src/McpServer.cs`, `extension/` | Extension for the Claude app (`HeyPC.exe --mcp`) |
| `src/ReadAloud.cs` | Brings answers from the chat to the window that reads them |
| `src/Brain.cs` | Requests to the Claude API |
| `src/Executor.cs` | Carries out actions |
| `src/Waves.cs`, `src/Chime.cs` | Waves and answers at the top of the screen, and the sound after the wake word |
| `src/MainForm.cs`, `src/Ui.cs`, `src/Dialogs.cs`, `src/L.cs` | User interface and languages |

Ideas and pull requests are welcome.

## License

[MIT](LICENSE). HeyPC is an independent project and not affiliated with Anthropic.
