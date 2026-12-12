using System;
using System.Collections.Generic;
using Brasov.Content;
using Brasov.World;

namespace Brasov.Sim
{
    public enum PhoneApp { Home, Contacts, Calls, Messages, Jobs, Map, News, Bank, Bus, Camera, Gallery, Weather, Taxi, Food, Settings, Online, Story }

    [Serializable]
    public sealed class PhoneMessage
    {
        public int id;
        /// <summary>Contact id, or a raw sender such as "RO-ALERT".</summary>
        public string from;
        public string to;
        public LocText text;
        public int day;
        public float minute;
        public bool read;
        public bool outgoing;
        public string tag;
    }

    [Serializable]
    public sealed class CallLogEntry
    {
        public string contact;
        public bool incoming;
        public bool missed;
        public int day;
        public float minute;
        public float seconds;
    }

    [Serializable]
    public sealed class PhoneNotification
    {
        public int id;
        public PhoneApp app;
        public LocText title;
        public LocText text;
        public int day;
        public float minute;
        public bool read;
    }

    [Serializable]
    public sealed class PhotoRecord
    {
        public int id;
        public int day;
        public float minute;
        public V2 pos;
        public float yaw;
        public List<string> tags = new List<string>();
    }

    /// <summary>Everything on the player's phone. The UI draws it; the game fills it.</summary>
    public sealed class PhoneState : IJsonWritable
    {
        public const int MaxMessages = 200, MaxCalls = 60, MaxNotifications = 40, MaxPhotos = 60;

        public List<string> contacts = new List<string>();
        public List<PhoneMessage> messages = new List<PhoneMessage>();
        public List<CallLogEntry> calls = new List<CallLogEntry>();
        public List<PhoneNotification> notifications = new List<PhoneNotification>();
        public List<PhotoRecord> photos = new List<PhotoRecord>();
        /// <summary>0..1</summary>
        public float battery = 0.8f;
        public bool silent;
        public int wallpaper;
        public int nextId = 1;

        public event Action<PhoneNotification> Notified;
        public event Action<PhoneMessage> MessageReceived;
        public event Action BatteryDied;

        public static PhoneState NewGame()
        {
            var p = new PhoneState { battery = 0.62f };
            foreach (var c in ContactBook.StartingContacts()) p.contacts.Add(c.id);
            return p;
        }

        public bool Dead => battery <= 0f;

        public bool Knows(string contactId) => contacts.Contains(contactId);

        public bool AddContact(string contactId)
        {
            if (string.IsNullOrEmpty(contactId) || contacts.Contains(contactId)) return false;
            contacts.Add(contactId);
            return true;
        }

        public PhoneNotification Notify(PhoneApp app, LocText title, LocText text, GameTime t)
        {
            var n = new PhoneNotification { id = nextId++, app = app, title = title, text = text, day = t.day, minute = t.minute };
            notifications.Add(n);
            if (notifications.Count > MaxNotifications) notifications.RemoveRange(0, notifications.Count - MaxNotifications);
            Notified?.Invoke(n);
            return n;
        }

        public PhoneMessage Receive(string from, LocText text, GameTime t, string tag = null)
        {
            var m = new PhoneMessage { id = nextId++, from = from, to = "me", text = text, day = t.day, minute = t.minute, tag = tag };
            messages.Add(m);
            Trim();
            var c = ContactBook.Get(from);
            Notify(PhoneApp.Messages, new LocText(c != null ? c.name : from, c != null ? c.name : from), text, t);
            MessageReceived?.Invoke(m);
            return m;
        }

        public PhoneMessage Send(string to, LocText text, GameTime t)
        {
            var m = new PhoneMessage { id = nextId++, from = "me", to = to, text = text, day = t.day, minute = t.minute, read = true, outgoing = true };
            messages.Add(m);
            Trim();
            return m;
        }

        void Trim()
        {
            if (messages.Count > MaxMessages) messages.RemoveRange(0, messages.Count - MaxMessages);
        }

        public void LogCall(string contact, bool incoming, bool missed, float seconds, GameTime t)
        {
            calls.Add(new CallLogEntry { contact = contact, incoming = incoming, missed = missed, seconds = seconds, day = t.day, minute = t.minute });
            if (calls.Count > MaxCalls) calls.RemoveRange(0, calls.Count - MaxCalls);
            if (missed)
            {
                var c = ContactBook.Get(contact);
                Notify(PhoneApp.Calls, new LocText("Missed call", "Apel pierdut"), new LocText(c != null ? c.name : contact, c != null ? c.name : contact), t);
            }
        }

        /// <summary>Messages with one contact, oldest first.</summary>
        public List<PhoneMessage> Conversation(string contact)
        {
            var l = new List<PhoneMessage>();
            foreach (var m in messages) if (m.from == contact || m.to == contact) l.Add(m);
            return l;
        }

        /// <summary>Contacts ordered by their latest message, newest first.</summary>
        public List<string> Threads()
        {
            var last = new Dictionary<string, int>();
            foreach (var m in messages)
            {
                string other = m.outgoing ? m.to : m.from;
                if (other != null) last[other] = m.id;
            }
            var l = new List<string>(last.Keys);
            l.Sort((a, b) => last[b].CompareTo(last[a]));
            return l;
        }

        public int UnreadMessages
        {
            get { int n = 0; foreach (var m in messages) if (!m.read && !m.outgoing) n++; return n; }
        }

        public int Unread(PhoneApp app)
        {
            int n = 0;
            foreach (var x in notifications) if (!x.read && x.app == app) n++;
            return n;
        }

        public void MarkRead(PhoneApp app)
        {
            foreach (var x in notifications) if (x.app == app) x.read = true;
            if (app == PhoneApp.Messages) foreach (var m in messages) m.read = true;
        }

        public PhotoRecord TakePhoto(V2 pos, float yaw, List<string> tags, GameTime t)
        {
            var p = new PhotoRecord { id = nextId++, day = t.day, minute = t.minute, pos = pos, yaw = yaw, tags = tags ?? new List<string>() };
            photos.Add(p);
            if (photos.Count > MaxPhotos) photos.RemoveAt(0);
            return p;
        }

        /// <summary>
        /// Battery: about a day of normal use, faster with the screen on or a call going, charges at home in ~2 game hours.
        /// </summary>
        public void TickBattery(float gameMinutes, bool screenOn, bool inCall, bool charging)
        {
            bool wasDead = Dead;
            if (charging) battery = Math.Min(1f, battery + gameMinutes / 120f);
            else
            {
                float perHour = 0.035f + (screenOn ? 0.12f : 0f) + (inCall ? 0.15f : 0f);
                battery = Math.Max(0f, battery - perHour * gameMinutes / 60f);
            }
            if (!wasDead && Dead) BatteryDied?.Invoke();
        }

        public Dictionary<string, object> ToJson()
        {
            var cs = new List<object>();
            foreach (var c in contacts) cs.Add(c);
            var ms = new List<object>();
            foreach (var m in messages)
                ms.Add(new Dictionary<string, object>
                {
                    { "id", m.id }, { "f", m.from ?? "" }, { "to", m.to ?? "" }, { "t", m.text.ToJsonValue() }, { "d", m.day }, { "m", m.minute },
                    { "r", m.read }, { "o", m.outgoing }, { "tag", m.tag ?? "" },
                });
            var cl = new List<object>();
            foreach (var c in calls)
                cl.Add(new Dictionary<string, object> { { "c", c.contact ?? "" }, { "in", c.incoming }, { "miss", c.missed }, { "d", c.day }, { "m", c.minute }, { "s", c.seconds } });
            var ns = new List<object>();
            foreach (var n in notifications)
                ns.Add(new Dictionary<string, object>
                {
                    { "id", n.id }, { "app", (int)n.app }, { "ti", n.title.ToJsonValue() }, { "tx", n.text.ToJsonValue() }, { "d", n.day }, { "m", n.minute }, { "r", n.read },
                });
            var ps = new List<object>();
            foreach (var p in photos)
            {
                var tags = new List<object>();
                foreach (var t in p.tags) tags.Add(t);
                ps.Add(new Dictionary<string, object> { { "id", p.id }, { "d", p.day }, { "m", p.minute }, { "p", JsonObj.FromV2(p.pos) }, { "y", p.yaw }, { "tags", tags } });
            }
            return new Dictionary<string, object>
            {
                { "contacts", cs }, { "messages", ms }, { "calls", cl }, { "notifications", ns }, { "photos", ps },
                { "battery", battery }, { "silent", silent }, { "wallpaper", wallpaper }, { "nextId", nextId },
            };
        }

        static LocText LT(JsonObj j, string k) => LocText.FromJsonValue(j.Raw.TryGetValue(k, out var v) ? v : null);

        public static PhoneState FromJson(object o)
        {
            var j = new JsonObj(o);
            var p = new PhoneState { battery = j.Float("battery", 0.8f), silent = j.Bool("silent"), wallpaper = j.Int("wallpaper"), nextId = j.Int("nextId", 1) };
            p.contacts.AddRange(j.StrList("contacts"));
            foreach (var e in j.Arr("messages"))
            {
                var m = new JsonObj(e);
                p.messages.Add(new PhoneMessage
                {
                    id = m.Int("id"), from = m.Str("f"), to = m.Str("to"), text = LT(m, "t"), day = m.Int("d"), minute = m.Float("m"),
                    read = m.Bool("r"), outgoing = m.Bool("o"), tag = m.Str("tag") == "" ? null : m.Str("tag"),
                });
            }
            foreach (var e in j.Arr("calls"))
            {
                var c = new JsonObj(e);
                p.calls.Add(new CallLogEntry { contact = c.Str("c"), incoming = c.Bool("in"), missed = c.Bool("miss"), day = c.Int("d"), minute = c.Float("m"), seconds = c.Float("s") });
            }
            foreach (var e in j.Arr("notifications"))
            {
                var n = new JsonObj(e);
                p.notifications.Add(new PhoneNotification { id = n.Int("id"), app = (PhoneApp)n.Int("app"), title = LT(n, "ti"), text = LT(n, "tx"), day = n.Int("d"), minute = n.Float("m"), read = n.Bool("r") });
            }
            foreach (var e in j.Arr("photos"))
            {
                var ph = new JsonObj(e);
                var rec = new PhotoRecord { id = ph.Int("id"), day = ph.Int("d"), minute = ph.Float("m"), pos = ph.Vec2("p"), yaw = ph.Float("y") };
                rec.tags.AddRange(ph.StrList("tags"));
                p.photos.Add(rec);
            }
            return p;
        }
    }

    /// <summary>Works out what a phone photo shows: construction sites, landmarks and story places in the frame.</summary>
    public static class PhotoSubjects
    {
        public const float SiteRange = 260f, LandmarkRange = 700f, PlaceRange = 2600f;

        /// <param name="yaw">Camera heading (radians, clockwise from north).</param>
        /// <param name="fovDeg">Horizontal field of view; zooming in narrows it.</param>
        public static List<string> Compute(V2 pos, float yaw, float fovDeg, IList<NewBuildingRecord> records, IList<ConstructionPlot> plots)
        {
            var tags = new List<string>();
            float half = fovDeg * 0.5f * Mathx.Deg2Rad;
            var fwd = V2.FromHeading(yaw);

            bool InView(V2 p, float range, float size)
            {
                var d = p - pos;
                float dist = d.Length;
                if (dist > range) return false;
                if (dist < size) return true;
                float ang = (float)Math.Acos(Mathx.Clamp(V2.Dot(d / dist, fwd), -1f, 1f));
                // Bigger objects stay in frame a little beyond the edge of the view.
                return ang <= half + (float)Math.Atan2(size, dist);
            }

            if (records != null && plots != null)
            {
                foreach (var r in records)
                {
                    if (r.Finished) continue;
                    var plot = ConstructionPlanner.FindPlot(plots, r.plotId);
                    if (plot == null) continue;
                    if (InView(plot.box.center, SiteRange, Math.Max(plot.box.hw, plot.box.hd))) tags.Add("site:" + r.plotId);
                }
            }
            foreach (var l in BrasovMap.Landmarks)
                if (InView(l.position, LandmarkRange, Math.Max(10f, l.clearRadius * 0.5f))) tags.Add("landmark:" + l.id);
            foreach (var kv in StoryCatalog.Places)
                if (InView(kv.Value.pos, PlaceRange, 25f)) tags.Add("place:" + kv.Key);
            return tags;
        }
    }
}
