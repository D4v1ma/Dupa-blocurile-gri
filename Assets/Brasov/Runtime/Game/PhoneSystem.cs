using System;
using System.Collections.Generic;
using Brasov.Content;
using Brasov.Jobs;
using Brasov.Sim;
using Brasov.World;
using UnityEngine;

namespace Brasov.Game
{
    /// <summary>
    /// The phone in the player's pocket: messages that arrive during the day, calls (scripted, ambient, service
    /// numbers, other players online), the battery, the camera and the services behind the apps
    /// (taxi, food delivery, tow truck, emergency numbers).
    /// </summary>
    public sealed class PhoneSystem
    {
        public enum CallState { None, Ringing, Dialing, Active }

        readonly GameSession _s;
        public PhoneState State => _s.Save.phone;
        public CallState Call { get; private set; }
        public string CallWith { get; private set; }
        public string CallName { get; private set; }
        public bool CallIncoming { get; private set; }
        /// <summary>A voice call with another player (online).</summary>
        public bool VoiceCall { get; private set; }
        public float CallSeconds { get; private set; }
        public bool ScreenOn;

        DialogueTree _callTree;
        Action _onAnswered, _onDeclined;
        float _ringLeft, _ambientTimer = 600f;
        List<ScheduledMessage> _today = new List<ScheduledMessage>();
        int _todayDay = int.MinValue, _todayNext;
        float _foodLeft = -1f;
        int _foodCost;
        Rng _rng;

        /// <summary>Online: dials another player by name. Set by the online session.</summary>
        public Func<string, bool> DialPlayer;
        public Action AnswerPlayer, HangUpPlayer;

        public PhoneSystem(GameSession s)
        {
            _s = s;
            _rng = new Rng(s.Save.seed * 7 + s.Time.day);
        }

        public void Begin()
        {
            State.Notified += OnNotified;
            State.MessageReceived += OnMessage;
            State.BatteryDied += OnBatteryDied;
            PrepareDay(_s.Time.day, true);
        }

        public void End()
        {
            State.Notified -= OnNotified;
            State.MessageReceived -= OnMessage;
            State.BatteryDied -= OnBatteryDied;
            GameRoot.I.Audio.Ringing(false);
        }

        void OnNotified(PhoneNotification n)
        {
            if (!State.silent) GameRoot.I.Audio.Notify();
            _s.Toast(LocText.Concat(n.title, new LocText(": ", ": ")).Value + n.text.Value);
        }

        void OnMessage(PhoneMessage m)
        {
            if (!State.silent) GameRoot.I.Audio.Message();
            _s.Toast(new LocText("SMS · ", "SMS · ").Value + ContactName(m.from) + ": " + Shorten(m.text.Value, 70), Ui.Blue);
        }

        void OnBatteryDied() => _s.Toast(new LocText("Your phone died. Charge it at home or in a car.", "Ți s-a descărcat telefonul. Încarcă-l acasă sau în mașină."), Ui.Bad);

        static string Shorten(string s, int n) => s == null || s.Length <= n ? s : s.Substring(0, n - 1) + "…";

        public bool Dead => State.battery <= 0.001f;

        public string ContactName(string id)
        {
            if (string.IsNullOrEmpty(id)) return "?";
            var c = ContactBook.Get(id);
            if (c != null) return c.name;
            if (id.StartsWith("boss_", StringComparison.Ordinal))
            {
                var job = JobCatalog.Get(id.Substring(5));
                if (job != null) return ContactBook.Boss(job).name;
            }
            if (id.StartsWith("player:", StringComparison.Ordinal)) return id.Substring(7);
            return id;
        }

        // ------------------------------------------------------------------ update

        public void Tick(float dt, float minutes)
        {
            if (_s.Time.day != _todayDay) PrepareDay(_s.Time.day, false);
            float now = _s.Time.minute;
            while (_todayNext < _today.Count && _today[_todayNext].minute <= now)
            {
                var m = _today[_todayNext++];
                if (m.darkOnly && !_s.Dark) continue;
                if (m.from != null && ContactBook.Get(m.from) != null) State.AddContact(m.from);
                State.Receive(m.from, m.text, _s.Time, m.tag);
            }

            bool charging = _s.Player.InVehicle;
            State.TickBattery(minutes, ScreenOn, Call == CallState.Active, charging);

            if (Call == CallState.Ringing && CallIncoming)
            {
                _ringLeft -= dt;
                if (_ringLeft <= 0f) Decline(true);
            }
            if (Call == CallState.Active) CallSeconds += dt;

            // Friends and family call now and then.
            _ambientTimer -= minutes;
            if (_ambientTimer <= 0f)
            {
                _ambientTimer = _rng.Range(150f, 400f);
                float h = _s.Time.Hour;
                if (h > 9f && h < 21.5f && Call == CallState.None && !Dead && !_s.InputLocked && _rng.Chance(0.45f)) AmbientCall();
            }

            if (_foodLeft > 0f)
            {
                _foodLeft -= minutes;
                if (_foodLeft <= 0f) FoodArrives();
            }
        }

        void PrepareDay(int day, bool loading)
        {
            _todayDay = day;
            long unpaid = 0;
            foreach (var b in _s.Save.wallet.bills) if (!b.paid) unpaid += b.amount;
            var ctx = new PhoneEventContext
            {
                seed = _s.Save.seed, day = day, darkContent = _s.Dark, employed = _s.JobState.Employed, unpaidBills = unpaid,
                storyChapter = _s.Mode == GameMode.Story ? _s.Save.story.chapter : -1, snowCover = _s.Weather.snowCover,
                bearAlertToday = (Rng.Hash(_s.Save.seed, day, 77) % 9) == 0,
            };
            _today = PhoneEvents.ForDay(ctx);
            _today.Sort((a, b) => a.minute.CompareTo(b.minute));
            _todayNext = 0;
            // When loading mid-day, skip what was already delivered before the save.
            if (loading) while (_todayNext < _today.Count && _today[_todayNext].minute <= _s.Time.minute) _todayNext++;
        }

        void AmbientCall()
        {
            var candidates = new List<string>();
            foreach (var id in State.contacts)
            {
                var c = ContactBook.Get(id);
                if (c == null || c.darkOnly && !_s.Dark) continue;
                if (c.kind == ContactKind.Family || c.kind == ContactKind.Friend || c.kind == ContactKind.Neighbour) candidates.Add(id);
            }
            if (candidates.Count == 0) return;
            string who = candidates[_rng.Range(0, candidates.Count)];
            var tree = CallScripts.Ambient(who, _s.Save.seed + _s.Time.day, _s.Time, _s.Host);
            if (tree != null) IncomingCall(who, tree);
        }

        // ------------------------------------------------------------------ calls

        /// <summary>Someone calls the player (story, friends, the boss).</summary>
        public void IncomingCall(string from, DialogueTree tree, Action onAnswered = null, Action onDeclined = null)
        {
            if (Call != CallState.None || Dead)
            {
                State.LogCall(from, true, true, 0f, _s.Time);
                onDeclined?.Invoke();
                return;
            }
            Call = CallState.Ringing;
            CallIncoming = true;
            CallWith = from;
            CallName = ContactName(from);
            VoiceCall = false;
            _callTree = tree;
            _onAnswered = onAnswered;
            _onDeclined = onDeclined;
            _ringLeft = 22f;
            if (!State.silent) GameRoot.I.Audio.Ringing(true);
            GameRoot.I.Input.Rumble(_s.Settings, 0.2f, 0.4f, 0.4f);
        }

        /// <summary>Online: another player is calling.</summary>
        public void IncomingVoiceCall(string playerName)
        {
            if (Call != CallState.None) return;
            Call = CallState.Ringing;
            CallIncoming = true;
            CallWith = "player:" + playerName;
            CallName = playerName;
            VoiceCall = true;
            _callTree = null;
            _ringLeft = 25f;
            if (!State.silent) GameRoot.I.Audio.Ringing(true);
        }

        public void Answer()
        {
            if (Call != CallState.Ringing || !CallIncoming) return;
            GameRoot.I.Audio.Ringing(false);
            Call = CallState.Active;
            CallSeconds = 0f;
            if (VoiceCall) { AnswerPlayer?.Invoke(); return; }
            var tree = _callTree;
            var from = CallWith;
            var answered = _onAnswered;
            _onAnswered = _onDeclined = null;
            answered?.Invoke();
            if (tree != null)
                _s.StartDialogue(tree, null, () => FinishCall(from, true));
            else FinishCall(from, true);
        }

        public void Decline(bool missed = false)
        {
            if (Call == CallState.None) return;
            GameRoot.I.Audio.Ringing(false);
            if (VoiceCall) HangUpPlayer?.Invoke();
            State.LogCall(CallWith, CallIncoming, true, 0f, _s.Time);
            var declined = _onDeclined;
            _onAnswered = _onDeclined = null;
            Call = CallState.None;
            VoiceCall = false;
            _callTree = null;
            declined?.Invoke();
            if (missed) _s.Toast(LocText.Concat(new LocText("Missed call: ", "Apel pierdut: "), new LocText(CallName, CallName)));
        }

        void FinishCall(string with, bool incoming)
        {
            State.LogCall(with, incoming, false, CallSeconds, _s.Time);
            Call = CallState.None;
            VoiceCall = false;
            _callTree = null;
        }

        /// <summary>Online: the other side answered or hung up.</summary>
        public void VoiceConnected() { if (Call == CallState.Dialing) { Call = CallState.Active; CallSeconds = 0f; } }

        public void HangUp()
        {
            if (Call == CallState.None) return;
            if (Call == CallState.Ringing && CallIncoming) { Decline(); return; }
            if (VoiceCall) HangUpPlayer?.Invoke();
            GameRoot.I.Audio.Ringing(false);
            FinishCall(CallWith, CallIncoming);
        }

        /// <summary>The player calls a contact from the phone.</summary>
        public void Dial(string contactId)
        {
            if (Dead) { _s.Toast(new LocText("The battery is dead.", "Bateria e descărcată."), Ui.Bad); return; }
            if (Call != CallState.None) return;
            if (contactId.StartsWith("player:", StringComparison.Ordinal))
            {
                string name = contactId.Substring(7);
                if (DialPlayer != null && DialPlayer(name))
                {
                    Call = CallState.Dialing;
                    CallIncoming = false;
                    CallWith = contactId;
                    CallName = name;
                    VoiceCall = true;
                }
                else _s.Toast(new LocText("Not available.", "Indisponibil."), Ui.Bad);
                return;
            }
            DialogueTree tree = _s.Story?.CallFor(contactId);
            var c = ContactBook.Get(contactId);
            if (tree == null && c != null && c.service != ServiceAction.None && c.service != ServiceAction.Talk) tree = CallScripts.Service(c.service);
            if (tree == null) tree = CallScripts.Ambient(contactId, _s.Save.seed + _s.Time.day * 3 + State.calls.Count, _s.Time, _s.Host);
            CallWith = contactId;
            CallName = ContactName(contactId);
            CallIncoming = false;
            VoiceCall = false;
            if (tree == null)
            {
                State.LogCall(contactId, false, true, 0f, _s.Time);
                var vm = c != null && !c.voicemail.IsEmpty ? c.voicemail : new LocText("No answer.", "Nu răspunde.");
                _s.Toast(vm);
                return;
            }
            Call = CallState.Active;
            CallSeconds = 0f;
            _s.StartDialogue(tree, null, () => FinishCall(contactId, false));
        }

        public void SendMessage(string to, string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            State.Send(to, new LocText(text, text), _s.Time);
            _s.OnPlayerMessage(to, text);
        }

        // ------------------------------------------------------------------ camera

        /// <summary>Takes a photo from the camera position; returns the subjects in frame.</summary>
        public List<string> TakePhoto(Vector3 camPos, float yawDeg, float fovDeg)
        {
            if (Dead) return null;
            var pos = new V2(camPos.x, camPos.z);
            var tags = PhotoSubjects.Compute(pos, yawDeg * Mathf.Deg2Rad, fovDeg, _s.Save.construction, _s.City.plots);
            State.TakePhoto(pos, yawDeg * Mathf.Deg2Rad, tags, _s.Time);
            GameRoot.I.Audio.Shutter();
            _s.ReportStory(new StoryEvent { kind = StoryEventKind.Photo, tags = tags, amount = 1 });
            return tags;
        }

        // ------------------------------------------------------------------ services

        /// <summary>Game actions from conversations (service calls, job offers, map marks). Returns true when handled.</summary>
        public bool HandleAction(string action)
        {
            var parts = action.Split(':');
            string arg = parts.Length > 1 ? parts[1] : "";
            switch (parts[0])
            {
                case "taxi":
                    GameRoot.I.Ui.Push(new MapScreen(_s, MapScreen.Mode.Taxi));
                    return true;
                case "food":
                    if (_foodLeft > 0f) { _s.Toast(new LocText("Your order is already on the way.", "Comanda e deja pe drum.")); return true; }
                    _foodCost = 42;
                    _foodLeft = 30f;
                    _s.Toast(new LocText("Order placed: pizza and lemonade, about 30 minutes.", "Comandă plasată: pizza și limonadă, cam 30 de minute."));
                    return true;
                case "emergency":
                    if (arg == "police" && _s.Crime != null && _s.Crime.Wanted > 0) { _s.Toast(new LocText("…maybe not the best idea right now.", "…poate nu e cea mai bună idee acum.")); return true; }
                    _s.Toast(arg == "bear"
                        ? new LocText("The gendarmes are on their way. Stay away from the bear and keep the bins closed.", "Jandarmii sunt pe drum. Stai departe de urs și ține tomberoanele închise.")
                        : new LocText("Help is on the way.", "Ajutorul e pe drum."), Ui.Good);
                    return true;
                case "tow":
                    TowOwnCar();
                    return true;
                case "bank":
                    _s.Toast(new LocText($"Balance: {Loc.Lei(_s.Bank)} · cash: {Loc.Lei(_s.Cash)}", $"Sold: {Loc.Lei(_s.Bank)} · numerar: {Loc.Lei(_s.Cash)}"));
                    return true;
                case "doctor":
                {
                    var clinic = NearestPoi(PoiType.Clinic, PoiType.Hospital);
                    if (clinic != null) _s.Markers.SetWaypoint(clinic.pos);
                    _s.Toast(new LocText("Appointment booked: walk in any time today. Marked on the map.", "Programare făcută: poți veni oricând azi. E marcat pe hartă."), Ui.Good);
                    return true;
                }
            }
            return false;
        }

        void FoodArrives()
        {
            _foodLeft = -1f;
            if (_s.Spend(_foodCost, new LocText("Food delivery", "Livrare mâncare"), MoneyCategory.Food))
            {
                _s.Items.Add("pizza");
                _s.Items.Add("suc");
                _s.Toast(new LocText("The courier dropped off your pizza.", "Curierul ți-a adus pizza."), Ui.Good);
            }
        }

        void TowOwnCar()
        {
            var car = _s.OwnCar;
            if (car == null) { _s.Toast(new LocText("You don't have a car to tow.", "Nu ai o mașină de remorcat.")); return; }
            if (!_s.Spend(150, new LocText("Tow truck", "Tractare"), MoneyCategory.Vehicle)) return;
            car.Repair();
            var spot = _s.ParkingSpot(_s.Player.MapPos, out float yaw);
            car.Place(spot, Quaternion.Euler(0f, yaw, 0f));
            _s.Toast(new LocText("The tow truck brought your car, repaired.", "Platforma ți-a adus mașina, reparată."), Ui.Good);
        }

        PoiSpec NearestPoi(params PoiType[] types)
        {
            PoiSpec best = null;
            float bd = float.MaxValue;
            var p = _s.Player.MapPos;
            foreach (var poi in _s.City.pois)
            {
                if (Array.IndexOf(types, poi.type) < 0) continue;
                float d = V2.SqrDistance(poi.pos, p);
                if (d < bd) { bd = d; best = poi; }
            }
            return best;
        }
    }
}
