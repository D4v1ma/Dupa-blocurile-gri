using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using Brasov.Net;
using Brasov.World;

namespace Brasov.Server
{
    /// <summary>Dedicated server for the online mode: <c>dotnet BrasovServer.dll --name "My server" --port 7777</c>.</summary>
    static class Program
    {
        static readonly object ConsoleLock = new object();
        static GameServer _server;
        static readonly ManualResetEventSlim Exit = new ManualResetEventSlim(false);

        static int Main(string[] args)
        {
            var cfg = new ServerConfig();
            int? seed = null;
            try
            {
                for (int i = 0; i < args.Length; i++)
                {
                    string a = args[i];
                    string Next()
                    {
                        if (i + 1 >= args.Length) throw new ArgumentException(a + " needs a value.");
                        return args[++i];
                    }
                    switch (a)
                    {
                        case "--port": cfg.port = ParseInt(Next(), 1, 65535); break;
                        case "--name": cfg.name = Next().Trim(); break;
                        case "--max": cfg.maxPlayers = ParseInt(Next(), 1, 128); break;
                        case "--dark": cfg.darkContent = true; break;
                        case "--data": cfg.dataDir = Next(); break;
                        case "--motd": cfg.motd = Next(); break;
                        case "--seed": seed = ParseInt(Next(), int.MinValue, int.MaxValue); break;
                        case "--no-lan": cfg.lanBeacon = false; break;
                        case "--time-scale":
                            cfg.timeScale = float.Parse(Next(), CultureInfo.InvariantCulture);
                            if (!(cfg.timeScale > 0f && cfg.timeScale <= 60f)) throw new ArgumentException("--time-scale must be between 0 and 60 game minutes per second.");
                            break;
                        case "-h":
                        case "--help":
                            PrintHelp();
                            return 0;
                        default:
                            throw new ArgumentException("Unknown option: " + a);
                    }
                }
                if (cfg.name.Length == 0) throw new ArgumentException("--name can't be empty.");
            }
            catch (Exception e) when (e is ArgumentException || e is FormatException || e is OverflowException)
            {
                Console.Error.WriteLine(e.Message);
                Console.Error.WriteLine("Run with --help to see the options.");
                return 2;
            }

            Log($"După Blocurile Gri - dedicated server, protocol {Protocol.Version}");
            ServerStore store;
            try { store = new ServerStore(Path.GetFullPath(cfg.dataDir)); }
            catch (Exception e)
            {
                Console.Error.WriteLine("Can't use the data folder: " + e.Message);
                return 1;
            }
            // The saved world decides the seed; --seed only applies to a new world.
            var world = store.LoadWorld(seed ?? cfg.seed, DateTime.Now);
            if (seed.HasValue && world.seed != seed.Value) Log($"The saved world uses seed {world.seed}; --seed {seed.Value} is ignored. Use a new --data folder for a new world.");
            cfg.seed = world.seed;
            Log($"Data folder: {store.RootDirectory}");
            Log($"Generating Brașov (seed {cfg.seed})...");
            var sw = Stopwatch.StartNew();
            CityLayout city;
            try { city = new CityGenerator(new CityGenerator.Options { seed = cfg.seed }).Generate(); }
            catch (Exception e)
            {
                Console.Error.WriteLine("City generation failed: " + e);
                return 1;
            }
            Log($"City ready in {sw.Elapsed.TotalSeconds:0.0}s: {city.plots.Count} building plots.");

            _server = new GameServer(cfg, city, store);
            _server.Log += Log;
            try { _server.Start(); }
            catch (Exception e)
            {
                Console.Error.WriteLine($"Can't start the server on port {cfg.port}: {e.Message}");
                return 1;
            }

            Console.CancelKeyPress += (s, e) =>
            {
                e.Cancel = true;
                Exit.Set();
            };
            AppDomain.CurrentDomain.ProcessExit += (s, e) => _server.Stop();

            Log("Type 'help' for commands.");
            var input = new Thread(ReadCommands) { IsBackground = true, Name = "Console" };
            input.Start();
            Exit.Wait();
            Log("Stopping...");
            _server.Stop();
            return 0;
        }

        static int ParseInt(string s, int min, int max)
        {
            int v = int.Parse(s, NumberStyles.Integer, CultureInfo.InvariantCulture);
            if (v < min || v > max) throw new ArgumentException($"{s} is out of range ({min}-{max}).");
            return v;
        }

        static void Log(string line)
        {
            lock (ConsoleLock) Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] {line}");
        }

        static void PrintHelp()
        {
            Console.WriteLine(@"După Blocurile Gri - dedicated server

Options:
  --port <n>          TCP port (default 7777)
  --name <text>       Server name shown in the server list
  --motd <text>       Message shown to players when they join
  --max <n>           Maximum players (default 32)
  --dark              Allow the optional dark content (crime, gangs, police chases)
                      for players who also enabled it in their settings
  --data <folder>     Where the world and player files are kept (default brasov-server-data)
  --seed <n>          City seed for a new world (default 1907)
  --time-scale <n>    Game minutes per real second (default 0.5: a game day lasts 48 minutes)
  --no-lan            Don't announce the server on the local network
  --help              Show this text

Console commands: help, list, say <text>, news <headline> | <text>, kick <name> [reason],
                  ban <name>, unban <name>, save, stop");
        }

        static void ReadCommands()
        {
            while (!Exit.IsSet)
            {
                string line;
                try { line = Console.ReadLine(); }
                catch (Exception) { return; }
                if (line == null) return; // no console (service): run until stopped
                line = line.Trim();
                if (line.Length == 0) continue;
                int sp = line.IndexOf(' ');
                string cmd = (sp < 0 ? line : line.Substring(0, sp)).ToLowerInvariant();
                string rest = sp < 0 ? "" : line.Substring(sp + 1).Trim();
                switch (cmd)
                {
                    case "help":
                    case "?":
                        Log("Commands: list | say <text> | news <headline> | <text> | kick <name> [reason] | ban <name> | unban <name> | save | stop");
                        break;
                    case "list":
                    case "status":
                    {
                        var names = _server.OnlinePlayers;
                        var t = _server.WorldTime;
                        Log($"{names.Length}/{_server.config.maxPlayers} online{(names.Length > 0 ? ": " + string.Join(", ", names) : "")}");
                        Log($"World: {t.Date:yyyy-MM-dd} {t.HourInt:00}:{(int)t.minute % 60:00}, login #{_server.WorldLogin}, {_server.OfferCount} jobs on the board.");
                        break;
                    }
                    case "say":
                        if (rest.Length > 0) _server.Say(rest);
                        break;
                    case "news":
                    {
                        if (rest.Length == 0) { Log("Usage: news <headline> | <text>"); break; }
                        int bar = rest.IndexOf('|');
                        if (bar < 0) _server.PostNews(rest);
                        else _server.PostNews(rest.Substring(0, bar).Trim(), rest.Substring(bar + 1).Trim());
                        break;
                    }
                    case "kick":
                    {
                        if (rest.Length == 0) { Log("Usage: kick <name> [reason]"); break; }
                        SplitName(rest, out var name, out var reason);
                        _server.KickPlayer(name, reason);
                        break;
                    }
                    case "ban":
                        if (rest.Length == 0) { Log("Usage: ban <name>"); break; }
                        _server.BanPlayer(rest);
                        break;
                    case "unban":
                        if (rest.Length == 0) { Log("Usage: unban <name>"); break; }
                        _server.Unban(rest);
                        break;
                    case "save":
                        _server.SaveNow();
                        break;
                    case "stop":
                    case "quit":
                    case "exit":
                        Exit.Set();
                        return;
                    default:
                        Log("Unknown command. Type 'help'.");
                        break;
                }
            }
        }

        /// <summary>Names may contain spaces: a quoted name, or the longest prefix that matches an online player.</summary>
        static void SplitName(string text, out string name, out string rest)
        {
            if (text.StartsWith("\""))
            {
                int end = text.IndexOf('"', 1);
                if (end > 0)
                {
                    name = text.Substring(1, end - 1);
                    rest = text.Substring(end + 1).Trim();
                    return;
                }
            }
            foreach (var online in _server.OnlinePlayers)
            {
                if (text.StartsWith(online, StringComparison.OrdinalIgnoreCase) && (text.Length == online.Length || text[online.Length] == ' '))
                {
                    name = online;
                    rest = text.Substring(online.Length).Trim();
                    return;
                }
            }
            int sp = text.IndexOf(' ');
            name = sp < 0 ? text : text.Substring(0, sp);
            rest = sp < 0 ? "" : text.Substring(sp + 1).Trim();
        }
    }
}
