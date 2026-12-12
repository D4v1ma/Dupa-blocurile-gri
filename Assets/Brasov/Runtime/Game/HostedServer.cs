using System;
using System.IO;
using Brasov.Net;
using Brasov.World;
using UnityEngine;

namespace Brasov.Game
{
    /// <summary>
    /// A LAN server started from the main menu ("Host a game"). It runs on its own threads inside the game
    /// process, so the host plays on it like everyone else, and it keeps running between sessions until the
    /// player stops it or quits the game.
    /// </summary>
    public static class HostedServer
    {
        static GameServer _server;

        public static bool Running => _server != null && _server.Running;
        public static GameServer Server => _server;
        public static ServerConfig Config { get; private set; }
        public static int Port => _server != null ? _server.Port : 0;

        /// <summary>Where the hosted world (players, jobs, construction) is kept between runs.</summary>
        public static string DataFolder => Path.Combine(GameSettings.Folder, "server");

        public static bool Start(ServerConfig config, CityLayout city, out string error)
        {
            Stop();
            error = null;
            try
            {
                config.dataDir = DataFolder;
                var server = new GameServer(config, city);
                server.Log += line => Debug.Log("[Brasov server] " + line);
                server.Start();
                _server = server;
                Config = config;
                return true;
            }
            catch (Exception e)
            {
                // Usually the port is taken by another server.
                error = e.Message;
                Debug.LogWarning("[Brasov] Could not host: " + e);
                return false;
            }
        }

        /// <summary>Kicks the players, saves the world and stops. Safe to call when nothing runs.</summary>
        public static void Stop()
        {
            var server = _server;
            _server = null;
            if (server == null) return;
            try { server.Stop(); }
            catch (Exception e) { Debug.LogException(e); }
        }
    }
}
