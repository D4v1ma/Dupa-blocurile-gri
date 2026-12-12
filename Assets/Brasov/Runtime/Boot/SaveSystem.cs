using System;
using System.Collections.Generic;
using System.IO;
using Brasov.Sim;
using UnityEngine;

namespace Brasov.Game
{
    /// <summary>Save slots on disk (JSON, written atomically, with one backup per slot).</summary>
    public static class SaveSystem
    {
        public const int StorySlots = 3;
        public const int SandboxSlots = 3;

        public sealed class SlotInfo
        {
            public string slot;
            public bool exists;
            public bool broken;
            public string summary;
            public DateTime saved;
            public SaveGame save;
        }

        public static string Folder
        {
            get
            {
                string dir = Path.Combine(GameSettings.Folder, "saves");
                try { Directory.CreateDirectory(dir); } catch (Exception) { }
                return dir;
            }
        }

        static string PathOf(string slot) => System.IO.Path.Combine(Folder, slot + ".json");

        public static string SlotName(GameMode mode, int index) => (mode == GameMode.Sandbox ? "sandbox" : "story") + (index + 1);

        public static SlotInfo Info(string slot)
        {
            var info = new SlotInfo { slot = slot };
            string p = PathOf(slot);
            if (!File.Exists(p)) return info;
            info.exists = true;
            info.saved = File.GetLastWriteTime(p);
            var save = Load(slot, out string error);
            if (save == null) { info.broken = true; info.summary = error; return info; }
            info.save = save;
            info.summary = save.Summary;
            return info;
        }

        public static List<SlotInfo> List(GameMode mode)
        {
            var list = new List<SlotInfo>();
            int n = mode == GameMode.Sandbox ? SandboxSlots : StorySlots;
            for (int i = 0; i < n; i++) list.Add(Info(SlotName(mode, i)));
            return list;
        }

        public static SaveGame Load(string slot, out string error)
        {
            error = null;
            string p = PathOf(slot);
            try
            {
                if (!File.Exists(p)) { error = "missing"; return null; }
                var save = SaveGame.Deserialize(File.ReadAllText(p), out error);
                if (save != null) { save.slot = slot; return save; }
            }
            catch (Exception e) { error = e.Message; }
            // Fall back to the backup if the main file is damaged.
            try
            {
                string bak = p + ".bak";
                if (File.Exists(bak))
                {
                    var save = SaveGame.Deserialize(File.ReadAllText(bak), out string e2);
                    if (save != null) { save.slot = slot; Debug.LogWarning($"[Brasov] Save {slot} was damaged ({error}); loaded the backup."); return save; }
                }
            }
            catch (Exception) { }
            return null;
        }

        public static bool Save(SaveGame save, out string error)
        {
            error = null;
            try
            {
                save.savedUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                string p = PathOf(save.slot);
                string tmp = p + ".tmp";
                File.WriteAllText(tmp, save.Serialize(true));
                if (File.Exists(p))
                {
                    File.Copy(p, p + ".bak", true);
                    File.Delete(p);
                }
                File.Move(tmp, p);
                return true;
            }
            catch (Exception e)
            {
                error = e.Message;
                Debug.LogError("[Brasov] Saving failed: " + e.Message);
                return false;
            }
        }

        public static void Delete(string slot)
        {
            try
            {
                string p = PathOf(slot);
                if (File.Exists(p)) File.Delete(p);
                if (File.Exists(p + ".bak")) File.Delete(p + ".bak");
            }
            catch (Exception e) { Debug.LogWarning("[Brasov] Could not delete save: " + e.Message); }
        }
    }
}
