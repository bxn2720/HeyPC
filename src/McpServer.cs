using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace HeyPC
{
    /// <summary>
    /// HeyPC.exe --mcp: lets the Claude desktop app control this PC. The app starts it as an
    /// extension (HeyPC.mcpb) and talks to it in JSON lines, the stdio transport of the
    /// Model Context Protocol.
    /// </summary>
    public class McpServer
    {
        static readonly string[] Versions = { "2025-11-25", "2025-06-18", "2025-03-26", "2024-11-05" };

        const string Instructions =
            "Controls the user's Windows PC. Messages marked \"Spoken via HeyPC\" come from speech recognition: " +
            "read them by sound and meaning, and carry them out with these tools right away, without asking whether you should. Look things up on the web yourself when needed. " +
            "Use run_powershell only when no other tool fits. Scripts that only read, made of plain cmdlets such as Get-ChildItem, Sort-Object and Select-Object, usually run at once. " +
            "The user sees all others first and has to approve them, so keep them short and readable. " +
            "Delete or overwrite only what the user explicitly asked for. Ask when it is unclear what was meant. " +
            "When a message asks for read_aloud, call it once as the last tool, also for a question back or when something failed, " +
            "and then write the answer in the chat as usual.";

        readonly AppIndex apps;
        readonly Executor executor;
        readonly Func<Command, bool> confirm;
        readonly Func<string, string> readAloud;
        readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 10000000 };
        readonly List<Tool> tools;

        class Tool
        {
            public string Name, Title, Description;
            public bool ReadOnly, Destructive;
            public Dictionary<string, object> Inputs = new Dictionary<string, object>();
            public Func<Dictionary<string, object>, Command> ToCommand;
        }

        public McpServer(AppIndex apps, Func<Command, bool> confirm, Func<string, string> readAloud)
        {
            this.readAloud = readAloud;
            this.apps = apps;
            this.confirm = confirm;
            executor = new Executor(apps);
            tools = MakeTools();
        }

        static Dictionary<string, object> Text(string description, params string[] options)
        {
            var d = new Dictionary<string, object> { { "type", "string" }, { "description", description } };
            if (options.Length > 0) d["enum"] = options;
            return d;
        }

        static string Get(Dictionary<string, object> args, string name)
        {
            object v;
            if (!args.TryGetValue(name, out v) || v == null || v.ToString().Trim().Length == 0)
                throw new UserError("Missing argument: " + name);
            return v.ToString();
        }

        static readonly string[] Apps = { "any", "Spotify", "Apple Music" };

        static string AppOf(Dictionary<string, object> args)
        {
            object app;
            return args.TryGetValue("app", out app) && Apps.Skip(1).Contains(app as string) ? (string)app : "";
        }

        static List<Tool> MakeTools()
        {
            return new List<Tool>
            {
                new Tool { Name = "list_apps", Title = "List installed apps", Description = "Names of all apps in the Start menu and all installed Steam games.", ReadOnly = true },
                new Tool { Name = "read_aloud", Title = "Read the answer aloud", Description = "HeyPC speaks a text to the user. Use it when the user asks for it or their message came from HeyPC and asks for read_aloud. " +
                    "Give the result itself in one to three short spoken sentences, in the user's language, without formatting, paths or links.",
                    Inputs = { { "text", Text("What to say") } }, ReadOnly = true },
                new Tool { Name = "open_app", Title = "Open an app", Description = "Opens an installed app or Steam game. If the name is not found, use list_apps.",
                    Inputs = { { "name", Text("Name of the app, e.g. Spotify") } }, ToCommand = a => new Command("open_app", Get(a, "name")) },
                new Tool { Name = "close_app", Title = "Close an app", Description = "Asks an open app to close. It can still offer to save.",
                    Inputs = { { "name", Text("Name of the app") } }, ToCommand = a => new Command("close_app", Get(a, "name")), Destructive = true },
                new Tool { Name = "open_folder", Title = "Open a folder", Description = "Opens one of the user's folders in Explorer.",
                    Inputs = { { "name", Text("Folder", Phrases.English.Folders.Values.ToArray()) } }, ToCommand = a => new Command("open_folder", Get(a, "name")) },
                new Tool { Name = "open_website", Title = "Open a website", Description = "Opens a web address in the default browser.",
                    Inputs = { { "url", Text("http or https address") } }, ToCommand = a => new Command("open_url", Get(a, "url")) },
                new Tool { Name = "search_in_browser", Title = "Search in the browser", Description = "Shows search results to the user in the browser. Does not return them.",
                    Inputs = { { "query", Text("Search terms") }, { "site", Text("Where to search", "google", "youtube") } },
                    ToCommand = a => new Command(Get(a, "site") == "youtube" ? "youtube_search" : "web_search", Get(a, "query")) },
                new Tool { Name = "set_volume", Title = "Set the volume", Description = "Sets the system volume.",
                    Inputs = { { "percent", new Dictionary<string, object> { { "type", "integer" }, { "minimum", 0 }, { "maximum", 100 } } } },
                    ToCommand = a => new Command("volume_set", Get(a, "percent")) },
                new Tool { Name = "press_media_key", Title = "Control music and videos", Description = "Pauses, continues or skips what is playing. pause picks music or video by the window in front.",
                    Inputs = { { "key", Text("What to do", "play_pause", "pause", "pause_music", "pause_video", "continue", "next", "previous", "shuffle_on", "shuffle_off", "mute") } },
                    ToCommand = a =>
                    {
                        switch (Get(a, "key"))
                        {
                            case "play_pause": return new Command("media_playpause");
                            case "pause": return new Command("media_pause");
                            case "pause_music": return new Command("media_pause", "music");
                            case "pause_video": return new Command("media_pause", "video");
                            case "continue": return new Command("media_play");
                            case "shuffle_on": return new Command("shuffle_on");
                            case "shuffle_off": return new Command("shuffle_off");
                            case "next": return new Command("media_next");
                            case "previous": return new Command("media_prev");
                            case "mute": return new Command("mute_toggle");
                        }
                        throw new UserError("Unknown key");
                    } },
                new Tool { Name = "play_playlist", Title = "Play a playlist", Description = "Plays one of the user's playlists in Spotify or Apple Music. Starts the app if needed.",
                    Inputs = { { "name", Text("Name of the playlist") }, { "order", Text("Order of the songs", "normal", "shuffle") }, { "app", Text("Which app. any: the one in use", Apps) } },
                    ToCommand = a => new Command(Get(a, "order") == "shuffle" ? "shuffle_playlist" : "play_playlist", Get(a, "name"), AppOf(a)) },
                new Tool { Name = "play_song", Title = "Play a song", Description = "Searches a song, an artist or an album in Spotify and plays it. Starts the app if needed.",
                    Inputs = { { "name", Text("'Title by Artist', a title or an artist") } },
                    ToCommand = a => new Command("play_song", Get(a, "name"), "Spotify") },
                new Tool { Name = "write_discord_message", Title = "Write a Discord message", Description = "Opens a chat in the Discord app and fills in a message. It is not sent: tell the user to check it and press Enter in Discord.",
                    Inputs = { { "recipient", Text("Name of the person, or 'channel NAME'") }, { "text", Text("The message") } },
                    ToCommand = a => new Command("discord_message", Get(a, "recipient").Replace("|", " ") + " | " + Get(a, "text")) },
                new Tool { Name = "save_screenshot", Title = "Save a screenshot", Description = "Saves a screenshot in Pictures\\HeyPC. The image is not returned.", ToCommand = a => new Command("screenshot") },
                new Tool { Name = "show_desktop", Title = "Show the desktop", Description = "Minimizes all windows.", ToCommand = a => new Command("show_desktop") },
                new Tool { Name = "lock_pc", Title = "Lock the PC", Description = "Locks the screen.", ToCommand = a => new Command("lock_pc") },
                new Tool { Name = "power", Title = "Shut down or restart", Description = "Shuts down or restarts the PC. HeyPC asks the user first.",
                    Inputs = { { "action", Text("What to do", "shutdown", "restart") } },
                    ToCommand = a =>
                    {
                        string action = Get(a, "action");
                        if (action != "shutdown" && action != "restart") throw new UserError("Unknown action");
                        return new Command(action);
                    }, Destructive = true },
                new Tool { Name = "run_powershell", Title = "Run a PowerShell script", Description = "Runs a Windows PowerShell 5.1 script and returns its output. HeyPC shows it to the user, who has to click Run, unless it only reads or the user has set that differently.",
                    Inputs = { { "script", Text("The script") } }, ToCommand = a => new Command("powershell", Get(a, "script")), Destructive = true }
            };
        }

        public void Run(Stream input, Stream output)
        {
            var reader = new StreamReader(input, new UTF8Encoding(false));
            var writer = new StreamWriter(output, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                if (line.Trim().Length == 0) continue;
                string answer = Answer(line);
                if (answer != null) writer.WriteLine(answer);
            }
        }

        /// <summary>Returns null for notifications, which get no answer.</summary>
        public string Answer(string line)
        {
            Dictionary<string, object> request;
            try { request = json.Deserialize<Dictionary<string, object>>(line); }
            catch (Exception) { request = null; }
            if (request == null) return Error(null, -32700, "Parse error");

            object id, method, p;
            if (!request.TryGetValue("id", out id)) return null;
            request.TryGetValue("method", out method);
            request.TryGetValue("params", out p);
            var args = p as Dictionary<string, object> ?? new Dictionary<string, object>();

            switch (method as string)
            {
                case "initialize":
                    object asked;
                    args.TryGetValue("protocolVersion", out asked);
                    return Result(id, new Dictionary<string, object>
                    {
                        { "protocolVersion", Versions.Contains(asked as string) ? asked : Versions[0] },
                        { "capabilities", new Dictionary<string, object> { { "tools", new Dictionary<string, object>() } } },
                        { "serverInfo", new Dictionary<string, object> { { "name", "heypc" }, { "title", "HeyPC" }, { "version", Program.Version } } },
                        { "instructions", Instructions }
                    });
                case "ping": return Result(id, new Dictionary<string, object>());
                case "tools/list": return Result(id, new Dictionary<string, object> { { "tools", tools.Select(Describe).ToArray() } });
                case "tools/call": return Call(id, args);
            }
            return Error(id, -32601, "Method not found");
        }

        static object Describe(Tool t)
        {
            return new Dictionary<string, object>
            {
                { "name", t.Name },
                { "title", t.Title },
                { "description", t.Description },
                { "inputSchema", new Dictionary<string, object>
                    {
                        { "type", "object" }, { "properties", t.Inputs }, { "required", t.Inputs.Keys.ToArray() }, { "additionalProperties", false }
                    }
                },
                { "annotations", new Dictionary<string, object> { { "title", t.Title }, { "readOnlyHint", t.ReadOnly }, { "destructiveHint", t.Destructive } } }
            };
        }

        string Call(object id, Dictionary<string, object> request)
        {
            object name, a;
            request.TryGetValue("name", out name);
            request.TryGetValue("arguments", out a);
            Tool tool = tools.FirstOrDefault(t => t.Name == name as string);
            if (tool == null) return Error(id, -32602, "Unknown tool");
            try
            {
                if (tool.Name == "list_apps") return Content(id, string.Join("\n", apps.Names), false);
                if (tool.Name == "read_aloud") return Content(id, readAloud(Get(a as Dictionary<string, object> ?? new Dictionary<string, object>(), "text")), false);
                Command c = tool.ToCommand(a as Dictionary<string, object> ?? new Dictionary<string, object>());
                if (c.NeedsConfirmation && !confirm(c)) return Content(id, "The user declined. Do not try again unless they ask for it.", true);
                return Content(id, executor.Run(c).GetAwaiter().GetResult(), false);
            }
            catch (Exception e) { return Content(id, e.Message, true); }
        }

        string Content(object id, string text, bool isError)
        {
            return Result(id, new Dictionary<string, object>
            {
                { "content", new object[] { new Dictionary<string, object> { { "type", "text" }, { "text", text } } } },
                { "isError", isError }
            });
        }

        string Result(object id, object result)
        {
            return json.Serialize(new Dictionary<string, object> { { "jsonrpc", "2.0" }, { "id", id }, { "result", result } });
        }

        string Error(object id, int code, string message)
        {
            return json.Serialize(new Dictionary<string, object>
            {
                { "jsonrpc", "2.0" }, { "id", id }, { "error", new Dictionary<string, object> { { "code", code }, { "message", message } } }
            });
        }
    }
}
