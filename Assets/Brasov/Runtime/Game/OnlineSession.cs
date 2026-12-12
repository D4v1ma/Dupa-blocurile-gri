using System;
using System.Collections;
using System.Collections.Generic;
using Brasov.Content;
using Brasov.Jobs;
using Brasov.Net;
using Brasov.Sim;
using Brasov.World;
using UnityEngine;

namespace Brasov.Game
{
    /// <summary>
    /// Online mode: the server owns time, money, jobs, items and the city's new buildings; this session mirrors
    /// the profile into a local save so every system works the same. Other players are drawn from their
    /// snapshots; chat, SMS and phone calls (with voice) go through the server.
    /// </summary>
    public sealed class OnlineSession : GameSession
    {
        public sealed class ChatLine
        {
            public string from, text;
            public bool system;
            public float time;
        }

        sealed class Avatar
        {
            public RemotePlayer player;
            public GameObject go;
            public CharacterPuppet puppet;
            public VehicleController car;
            public string carModel = "";
        }

        readonly string _host;
        readonly int _port;
        public GameClient Client { get; private set; }
        public readonly List<ChatLine> Chat = new List<ChatLine>();
        readonly Dictionary<int, Avatar> _avatars = new Dictionary<int, Avatar>();
        ushort _seq;
        float _sendTimer, _boardNotice;
        bool _ended;

        // Voice.
        AudioClip _mic;
        string _micDevice;
        int _micRead;
        VoiceEncoder _encoder;
        VoicePlayback _playback;
        AudioSource _voiceSource;
        float[] _micBuffer = new float[0];

        public override GameMode Mode => GameMode.Online;
        public override bool CanSave => false;
        public override bool Paused => false;
        public override bool Dark => Client != null && Client.Dark && Settings.darkContent;
        public override float MinutesPerSecond => Client != null ? Client.TimeScale : GameTime.DefaultMinutesPerSecond;
        public string ServerName => Client?.Welcome?.serverName ?? _host;

        public OnlineSession(string host, int port)
        {
            _host = host;
            _port = port;
        }

        public override IEnumerator Load(Action<float, LocText> progress)
        {
            progress?.Invoke(0.05f, new LocText("Connecting to " + _host + "…", "Conectare la " + _host + "…"));
            if (string.IsNullOrEmpty(Settings.onlineToken))
            {
                Settings.onlineToken = GameClient.NewToken();
                Settings.Save();
            }
            string name = string.IsNullOrWhiteSpace(Settings.playerName) ? "Brasovean" + UnityEngine.Random.Range(100, 999) : Settings.playerName.Trim();
            Client = new GameClient();
            var hello = new HelloMsg
            {
                name = name, token = Settings.onlineToken, gameVersion = GameRoot.Version, dark = Settings.darkContent,
                romanian = Loc.Current == Language.Romanian,
            };
            var connect = Client.ConnectAsync(_host, _port, hello);
            float t = 0f;
            while (!connect.IsCompleted)
            {
                t += UnityEngine.Time.unscaledDeltaTime;
                progress?.Invoke(0.05f + Mathf.Min(0.15f, t * 0.03f), new LocText("Connecting to " + _host + "…", "Conectare la " + _host + "…"));
                yield return null;
            }
            var result = connect.IsFaulted ? new ConnectResult { ok = false, message = new LocText(connect.Exception?.GetBaseException().Message ?? "?", connect.Exception?.GetBaseException().Message ?? "?") } : connect.Result;
            if (!result.ok)
            {
                LoadError = result.message;
                Client.Disconnect();
                yield break;
            }

            progress?.Invoke(0.25f, new LocText("Downloading your profile…", "Se descarcă profilul…"));
            t = 0f;
            while (Client.Profile == null && t < 8f && Client.IsConnected)
            {
                Client.Poll();
                t += UnityEngine.Time.unscaledDeltaTime;
                yield return null;
            }
            if (!Client.IsConnected)
            {
                LoadError = Client.DisconnectReason.IsEmpty ? new LocText("The server closed the connection.", "Serverul a închis conexiunea.") : Client.DisconnectReason;
                yield break;
            }

            var w = Client.Welcome;
            Time = Client.WorldTime;
            Save = SaveGame.NewGame(GameMode.Online, Client.MyName, Settings.appearance.Clone(), w.worldSeed, Client.Dark && Settings.darkContent, Time, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            Save.phone = PhoneState.NewGame();
            Save.construction = new List<NewBuildingRecord>(Client.Construction);
            Save.loginNumber = Client.WorldLogin;
            Save.news.Add(Client.News);
            if (Client.Profile != null) Mirror(Client.Profile);
            Host = new GameHost(Save, () => Time);
            Host.GameAction += HandleGameAction;
            Host.Toast += m => Toast(m);
            Hook(true);

            var spawn = w.position;
            if (w.newPlayer || spawn.x == 0f && spawn.z == 0f)
            {
                var station = BrasovMap.Landmark("train_station");
                if (station != null) spawn = new V3(station.position.x, 0f, station.position.y);
            }
            yield return LoadWorld(Save.construction, new Vector3(spawn.x, 0f, spawn.z), w.yaw, progress);

            Phone.DialPlayer = n => Client.Call(n);
            Phone.AnswerPlayer = () => Client.AnswerCall(true);
            Phone.HangUpPlayer = () => { if (Client.IncomingCall != null && !Client.InCall) Client.AnswerCall(false); else Client.HangUp(); };
            AddChat(null, Loc.T("Connected to ", "Conectat la ") + w.serverName + (string.IsNullOrEmpty(w.motd) ? "" : " · " + w.motd), true);
        }

        void Hook(bool on)
        {
            if (Client == null) return;
            if (on)
            {
                Client.Disconnected += OnDisconnected;
                Client.PlayerJoined += OnJoined;
                Client.PlayerLeft += OnLeft;
                Client.ChatReceived += OnChat;
                Client.CallIncoming += OnCallIncoming;
                Client.CallStatusChanged += OnCallStatus;
                Client.VoiceReceived += OnVoice;
                Client.SmsReceived += OnSms;
                Client.JobBoardChanged += OnBoard;
                Client.JobResult += OnJobResult;
                Client.ProfileChanged += Mirror;
                Client.NoticeReceived += OnNotice;
                Client.CrimeAlert += OnCrimeAlert;
                Client.EmoteReceived += OnEmote;
                Client.NewsReceived += OnNews;
                Client.ConstructionChanged += OnConstruction;
            }
            else
            {
                Client.Disconnected -= OnDisconnected;
                Client.PlayerJoined -= OnJoined;
                Client.PlayerLeft -= OnLeft;
                Client.ChatReceived -= OnChat;
                Client.CallIncoming -= OnCallIncoming;
                Client.CallStatusChanged -= OnCallStatus;
                Client.VoiceReceived -= OnVoice;
                Client.SmsReceived -= OnSms;
                Client.JobBoardChanged -= OnBoard;
                Client.JobResult -= OnJobResult;
                Client.ProfileChanged -= Mirror;
                Client.NoticeReceived -= OnNotice;
                Client.CrimeAlert -= OnCrimeAlert;
                Client.EmoteReceived -= OnEmote;
                Client.NewsReceived -= OnNews;
                Client.ConstructionChanged -= OnConstruction;
            }
        }

        /// <summary>Copies the server profile into the local save (keeping the shift in progress).</summary>
        void Mirror(ProfileMsg p)
        {
            if (Save == null || p == null) return;
            Save.wallet.cash = p.cash;
            Save.wallet.bank = p.bank;
            var shift = Save.jobs.shift;
            Save.jobs = p.Jobs();
            Save.jobs.shift = shift;
            Save.inventory = p.Items();
            Save.qualifications = new List<string>(p.qualifications);
            Save.crime.wanted = Mathf.Max(Save.crime.wanted, p.wanted);
        }

        public override void End()
        {
            if (_ended) return;
            _ended = true;
            StopVoice();
            Hook(false);
            if (Host != null) Host.GameAction -= HandleGameAction;
            foreach (var a in _avatars.Values) DestroyAvatar(a);
            _avatars.Clear();
            base.End();
            Client?.Disconnect();
        }

        // ------------------------------------------------------------------ time and frame

        protected override float AdvanceClock(float realDt)
        {
            var before = Time;
            Time = Client.WorldTime;
            float minutes = (float)(Time.TotalMinutes - before.TotalMinutes);
            Save.time = Time;
            return Mathf.Clamp(minutes, 0f, 60f);
        }

        public override void Tick(float dt)
        {
            if (_ended) return;
            Client.Poll();
            if (_ended) return;
            base.Tick(dt);
            UpdateAvatars(dt);
            _sendTimer -= dt;
            if (_sendTimer <= 0f)
            {
                _sendTimer = 0.1f;
                SendState();
            }
            UpdateVoice();
            _boardNotice -= dt;
            if (Chat.Count > 60) Chat.RemoveRange(0, Chat.Count - 60);
        }

        protected override void HandleKeys(InputService input)
        {
            base.HandleKeys(input);
            if (input.ChatPressed && !Root.Ui.Contains<ChatScreen>()) Root.Ui.Push(new ChatScreen(this));
        }

        void SendState()
        {
            var p = Player;
            var pos = p.Position;
            PlayerAnim anim = p.InVehicle ? PlayerAnim.Drive : p.Swimming ? PlayerAnim.Swim : p.Speed > 3.5f ? PlayerAnim.Run : p.Speed > 0.3f ? PlayerAnim.Walk : PlayerAnim.Idle;
            if (Root.Ui.Contains<PhoneScreen>()) anim = PlayerAnim.Phone;
            var flags = PlayerFlags.None;
            if (p.InVehicle)
            {
                flags |= PlayerFlags.InVehicle;
                if (p.Vehicle.LightsOn) flags |= PlayerFlags.Lights;
                if (p.Vehicle.HornOn) flags |= PlayerFlags.Horn;
                if (p.Vehicle.SirenOn) flags |= PlayerFlags.Siren;
                if (p.Vehicle.Braking) flags |= PlayerFlags.Braking;
            }
            if (Jobs.Active) flags |= PlayerFlags.Working;
            Client.SendState(new PlayerStateMsg
            {
                id = Client.MyId, seq = ++_seq, pos = new V3(pos.x, pos.y, pos.z), yaw = p.YawDegrees,
                speed = p.InVehicle ? p.Vehicle.ForwardSpeed : p.Speed, vehicle = p.InVehicle ? p.Vehicle.Model.id : "",
                anim = anim, flags = flags, wanted = (byte)Mathf.Clamp(Save.crime.wanted, 0, 5),
            });
        }

        // ------------------------------------------------------------------ other players

        void OnJoined(RemotePlayer rp) => AddChat(null, rp.Name + Loc.T(" joined the city.", " a intrat în oraș."), true);

        void OnLeft(RemotePlayer rp)
        {
            AddChat(null, rp.Name + Loc.T(" left.", " a ieșit."), true);
            if (_avatars.TryGetValue(rp.id, out var a)) { DestroyAvatar(a); _avatars.Remove(rp.id); }
        }

        void DestroyAvatar(Avatar a)
        {
            if (a.car != null) UnityEngine.Object.Destroy(a.car.gameObject);
            if (a.go != null) UnityEngine.Object.Destroy(a.go);
        }

        void UpdateAvatars(float dt)
        {
            double t = Client.RenderTime;
            foreach (var rp in Client.Players.Values)
            {
                if (rp.id == Client.MyId || !rp.hasState) continue;
                if (!_avatars.TryGetValue(rp.id, out var a))
                {
                    a = new Avatar { player = rp };
                    a.go = new GameObject("Player_" + rp.Name);
                    a.go.transform.SetParent(ActorRoot, false);
                    var look = Appearance.Random(new Rng(Rng.StableHash(rp.Name)));
                    a.puppet = CharacterPuppet.Create(look, a.go.transform, Layers.Npc, 1);
                    _avatars[rp.id] = a;
                }
                if (!rp.Sample(t, out var pos, out float yaw, out float speed)) continue;
                var s = rp.latest;
                string model = s.vehicle ?? "";
                if (model != a.carModel)
                {
                    if (a.car != null) UnityEngine.Object.Destroy(a.car.gameObject);
                    a.car = null;
                    a.carModel = model;
                    var vm = model.Length > 0 ? VehicleCatalog.Get(model) : null;
                    if (vm != null)
                    {
                        a.car = VehicleController.Create(vm, vm.paint ?? VehicleCatalog.RandomPaint(new System.Random(Rng.StableHash(rp.Name))), pos.ToUnity(), Quaternion.Euler(0f, yaw, 0f), ActorRoot);
                        a.car.SetKinematic(true);
                        a.car.Traffic = true;
                    }
                }
                var rot = Quaternion.Euler(0f, yaw, 0f);
                if (a.car != null)
                {
                    a.car.MoveKinematic(pos.ToUnity(), rot, dt);
                    a.car.LightsOn = (s.flags & PlayerFlags.Lights) != 0;
                    a.car.SirenOn = (s.flags & PlayerFlags.Siren) != 0;
                    a.car.HornOn = (s.flags & PlayerFlags.Horn) != 0;
                    a.go.transform.SetPositionAndRotation(a.car.transform.TransformPoint(a.car.SeatPoint), a.car.transform.rotation);
                    a.puppet.CurrentPose = CharacterPuppet.Pose.Drive;
                    a.puppet.Animate(0f, dt);
                }
                else
                {
                    a.go.transform.SetPositionAndRotation(pos.ToUnity(), rot);
                    a.puppet.CurrentPose = s.anim == PlayerAnim.Sit ? CharacterPuppet.Pose.Sit : CharacterPuppet.Pose.Stand;
                    a.puppet.OnPhone = s.anim == PlayerAnim.Phone;
                    a.puppet.Working = s.anim == PlayerAnim.Work;
                    a.puppet.Animate(Mathf.Abs(speed), dt);
                }
            }
        }

        void OnEmote(RemotePlayer rp, Emote e)
        {
            if (_avatars.TryGetValue(rp.id, out var a)) a.puppet.PlayEmote(e, 3f);
        }

        public void Emote(Emote e)
        {
            Player.Puppet.PlayEmote(e, 3f);
            Client.SendEmote(e);
        }

        /// <summary>Name tags above nearby players.</summary>
        public override void DrawHud()
        {
            base.DrawHud();
            var cam = Root.Rig.Cam;
            if (cam == null) return;
            foreach (var a in _avatars.Values)
            {
                if (a.go == null) continue;
                var head = a.go.transform.position + Vector3.up * 2.1f;
                float d = Vector3.Distance(cam.transform.position, head);
                if (d > 70f) continue;
                var sp = cam.WorldToScreenPoint(head);
                if (sp.z <= 0f) continue;
                float x = sp.x / Ui.Scale, y = (Screen.height - sp.y) / Ui.Scale;
                string label = a.player.Name + (string.IsNullOrEmpty(a.player.info.job) ? "" : " · " + a.player.info.job);
                if (a.player.latest.wanted > 0) label += " " + new string('★', a.player.latest.wanted);
                Ui.Shadowed(new Rect(x - 150f, y - 14f, 300f, 26f), label, 17, TextAnchor.MiddleCenter, a.player.latest.wanted > 0 ? Ui.Bad : Ui.Text);
            }
        }

        // ------------------------------------------------------------------ chat, SMS, calls

        public void AddChat(string from, string text, bool system)
        {
            Chat.Add(new ChatLine { from = from, text = text, system = system, time = UnityEngine.Time.unscaledTime });
        }

        void OnChat(ChatMsg m)
        {
            string text = m.system && Loc.Current == Language.Romanian && !string.IsNullOrEmpty(m.textRo) ? m.textRo : m.text;
            AddChat(m.system ? null : m.from, text, m.system);
            if (!m.system) Root.Audio.Message();
        }

        public void SendChat(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            Client.SendChat(text.Trim());
        }

        void OnSms(SmsMsg m)
        {
            Save.phone.AddContact("player:" + m.from);
            Save.phone.Receive("player:" + m.from, new LocText(m.text, m.text), Time);
        }

        public override void OnPlayerMessage(string to, string text)
        {
            if (to != null && to.StartsWith("player:", StringComparison.Ordinal)) Client.SendSms(to.Substring(7), text);
        }

        void OnCallIncoming(CallIncomingMsg m) => Phone.IncomingVoiceCall(m.from);

        void OnCallStatus(CallStatusMsg m)
        {
            switch (m.status)
            {
                case CallStatus.Connected:
                    Phone.VoiceConnected();
                    StartVoice();
                    break;
                case CallStatus.Ringing:
                    break;
                default:
                    StopVoice();
                    if (Phone.VoiceCall && Phone.Call != PhoneSystem.CallState.None)
                    {
                        Phone.HangUp();
                        if (m.status == CallStatus.Busy) Toast(new LocText("Busy.", "Ocupat."));
                        else if (m.status == CallStatus.Offline || m.status == CallStatus.NotFound) Toast(new LocText("The player is not online.", "Jucătorul nu e online."));
                        else if (m.status == CallStatus.Declined) Toast(new LocText("Call declined.", "Apel respins."));
                    }
                    break;
            }
        }

        void StartVoice()
        {
            if (!Settings.voiceChat) return;
            try
            {
                if (_voiceSource == null)
                {
                    int rate = AudioSettings.outputSampleRate;
                    _playback = new VoicePlayback(rate);
                    var go = new GameObject("Voice");
                    go.transform.SetParent(SessionRoot, false);
                    _voiceSource = go.AddComponent<AudioSource>();
                    _voiceSource.clip = AudioClip.Create("voice", rate, 1, rate, true, data => _playback.Read(data, 0, data.Length));
                    _voiceSource.loop = true;
                    _voiceSource.spatialBlend = 0f;
                }
                _playback.volume = Settings.voiceVolume;
                _playback.Clear();
                _voiceSource.Play();
                if (Microphone.devices.Length == 0) return;
                _micDevice = string.IsNullOrEmpty(Settings.microphone) ? null : Settings.microphone;
                _mic = Microphone.Start(_micDevice, true, 1, 16000);
                _micRead = 0;
                _encoder = new VoiceEncoder(_mic != null ? _mic.frequency : 16000) { gain = Settings.micGain, sendAll = !Settings.pushToTalk };
            }
            catch (Exception e)
            {
                Debug.LogWarning("Voice: " + e.Message);
            }
        }

        void StopVoice()
        {
            if (_mic != null) { Microphone.End(_micDevice); _mic = null; }
            if (_voiceSource != null) _voiceSource.Stop();
            _playback?.Clear();
        }

        void UpdateVoice()
        {
            if (_mic == null || _encoder == null || !Client.InCall) return;
            int pos = Microphone.GetPosition(_micDevice);
            int total = _mic.samples;
            int count = pos - _micRead;
            if (count < 0) count += total;
            if (count <= 0) return;
            if (_micBuffer.Length < count) _micBuffer = new float[count];
            // GetData wraps around the clip end by itself.
            var tmp = new float[count];
            _mic.GetData(tmp, _micRead);
            _micRead = pos;
            bool talking = !Settings.pushToTalk || Root.Input.PushToTalkHeld;
            if (!talking) return;
            _encoder.Feed(tmp, 0, count, (seq, data) => Client.SendVoice(seq, data));
        }

        void OnVoice(VoiceMsg m)
        {
            if (_playback != null && m.callId == Client.CallId) _playback.Push(m.seq, m.data);
        }

        // ------------------------------------------------------------------ server notices

        void OnDisconnected(LocText reason)
        {
            if (_ended) return;
            Root.Ui.Push(new MessageScreen(new LocText("Disconnected", "Deconectat"), reason));
            Root.EndSession(false);
        }

        void OnNotice(NoticeMsg n)
        {
            Color c = n.level == NoticeLevel.Error || n.level == NoticeLevel.Arrested ? Ui.Bad : n.level == NoticeLevel.Warning ? Ui.Accent : Ui.Text;
            Toast(n.text, c);
            if (n.level == NoticeLevel.Arrested)
            {
                Save.crime.wanted = 0;
                var hq = BrasovMap.Landmark("police_hq");
                if (hq != null) Teleport(hq.position + new V2(6f, 0f), 0f);
            }
        }

        void OnCrimeAlert(CrimeAlertMsg m)
        {
            if (m.playerId == Client.MyId) return;
            var def = CrimeCatalog.Get(m.type);
            Toast(LocText.Concat(new LocText("Crime reported: ", "Infracțiune semnalată: "), def != null ? def.name : new LocText("?", "?"), new LocText(" · " + BrasovMap.DistrictNameAt(m.pos), " · " + BrasovMap.DistrictNameAt(m.pos))), Ui.Accent);
            var mk = Markers.Add(m.pos, MarkerKind.Police, new LocText("Crime", "Infracțiune"), Ui.Bad, 20f, true, false, this);
            Root.StartCoroutine(RemoveLater(mk, 60f));
        }

        IEnumerator RemoveLater(Marker m, float seconds)
        {
            yield return new WaitForSecondsRealtime(seconds);
            if (!_ended) Markers.Remove(m);
        }

        void OnNews(NewsMsg m) => Save.news.Add(m.items);

        void OnConstruction(ConstructionMsg m)
        {
            Save.construction = new List<NewBuildingRecord>(Client.Construction);
            Save.loginNumber = Client.WorldLogin;
            World.SetConstruction(Save.construction);
        }

        void OnBoard()
        {
            if (_boardNotice > 0f) return;
            int mine = 0;
            foreach (var o in Client.Offers) if (o.claimedBy < 0 && JobState.CanWork(JobCatalog.Get(o.jobId))) mine++;
            if (mine == 0) return;
            _boardNotice = 90f;
            Save.phone.Notify(PhoneApp.Jobs, new LocText("Job board", "Locuri de muncă"), new LocText($"{mine} new orders for you", $"{mine} comenzi noi pentru tine"), Time);
        }

        // ------------------------------------------------------------------ economy through the server

        public override bool Spend(long amount, LocText what, MoneyCategory category, bool card = true)
        {
            // Services (bus, gym, museum...) are not tracked by the server: free online.
            return true;
        }

        public override void Earn(long amount, LocText what, MoneyCategory category, bool toBank = false) { }

        public override bool BuyItem(ItemDef item, int count = 1, bool card = true)
        {
            if (item == null || count <= 0) return false;
            if (!item.legal && !Dark) return false;
            if (Money < (long)item.price * count) { Root.Audio.Error(); Toast(new LocText("Not enough money.", "Nu ai destui bani."), Ui.Bad); return false; }
            Client.Buy(item.id, count);
            Items.Add(item.id, count);
            Save.wallet.cash = Math.Max(0, Save.wallet.cash - (long)item.price * count);
            Root.Audio.Cash();
            Toast(LocText.Concat(new LocText("Bought: ", "Ai cumpărat: "), item.name));
            ReportStory(new StoryEvent { kind = StoryEventKind.ItemBought, target = item.id, amount = count });
            return true;
        }

        public override bool UseItem(ItemDef item)
        {
            if (!base.UseItem(item)) return false;
            Client.Consume(item.id);
            return true;
        }

        public override bool Hire(JobDef job, out LocText reason)
        {
            if (!JobRules.CanApply(job, Qualifications, CleanRecord, Dark, out reason)) return false;
            Client.Hire(job.id);
            reason = new LocText("Application sent to " + job.employer.en + ".", "Cerere trimisă la " + job.employer.ro + ".");
            Save.phone.AddContact("boss_" + job.id);
            return true;
        }

        public override void QuitJob()
        {
            Jobs.EndShift(true);
            Client.QuitJob();
        }

        public override bool TakeCourse(Qualifications.Course course, out LocText reason)
        {
            if (Qualifications.Contains(course.id)) { reason = new LocText("You already have this qualification.", "Ai deja această calificare."); return false; }
            if (Money < course.cost) { reason = new LocText("Not enough money.", "Nu ai destui bani."); return false; }
            Client.TakeCourse(course.id);
            reason = new LocText("Enrolled. The certificate arrives shortly.", "Înscris(ă). Certificatul vine în curând.");
            return true;
        }

        public override void Deposit(long amount) => Toast(new LocText("Online accounts are managed by the bank's server. Your cash is safe.", "Conturile online sunt gestionate de server. Banii tăi sunt în siguranță."));
        public override void Withdraw(long amount) => Deposit(amount);

        public override void BuyVehicle(VehicleModel model, V2 near)
        {
            // Online: city car sharing instead of buying.
            var paint = model.paint ?? VehicleCatalog.RandomPaint(new System.Random());
            SpawnVehicle(model, paint, near, true);
            Toast(new LocText("Car sharing: " + model.name + " is waiting outside.", "Car sharing: " + model.name + " te așteaptă afară."), Ui.Good);
        }

        public override void BuyHome(NewBuildingRecord record, long price) =>
            Toast(new LocText("Online, homes can only be viewed. Buy one in story or sandbox mode.", "Online, casele pot fi doar vizionate. Cumpără una în modul poveste sau sandbox."));

        public override void PayBill(Bill bill)
        {
            if (bill == null || bill.paid) return;
            bill.paid = true;
            Root.Audio.Cash();
        }

        public override JobTask NextJobTask(JobDef job, int index, V2 from, out int offerId)
        {
            offerId = -1;
            JobOffer best = null;
            float bd = float.MaxValue;
            foreach (var o in Client.Offers)
            {
                if (o.claimedBy >= 0 || o.jobId != job.id) continue;
                float d = V2.Distance(o.from, from);
                if (d < bd) { bd = d; best = o; }
            }
            if (best == null) return null;
            Client.ClaimJob(best.id);
            best.claimedBy = Client.MyId;
            offerId = best.id;
            return best.Task(City);
        }

        /// <summary>Takes an order from the job board (phone).</summary>
        public bool TakeOffer(JobOffer offer)
        {
            var job = JobCatalog.Get(offer.jobId);
            if (job == null || offer.claimedBy >= 0) return false;
            if (!JobState.CanWork(job)) { Toast(new LocText("You don't work for this employer.", "Nu lucrezi la acest angajator."), Ui.Bad); return false; }
            Client.ClaimJob(offer.id);
            offer.claimedBy = Client.MyId;
            return Jobs.StartOffer(job, offer.id, offer.Task(City));
        }

        public override void TaskCompleted(JobDef job, JobTask task, int offerId, float quality, float km, bool late)
        {
            if (offerId < 0) { Jobs.OnTaskRejected(new LocText("This task was not on the server's board.", "Sarcina nu era pe lista serverului.")); return; }
            Client.FinishJob(offerId, job.id, quality, km, late);
        }

        void OnJobResult(JobResultMsg r)
        {
            if (!r.ok) { Jobs.OnTaskRejected(r.message); return; }
            var shift = JobState.shift;
            if (shift != null)
            {
                shift.tasksDone++;
                shift.earned += r.pay;
                shift.tips += r.tips;
                shift.xp += r.xp;
            }
            Root.Audio.Cash();
            Jobs.OnTaskResult(new TaskResult { pay = r.pay, tips = r.tips, xp = r.xp, quality = 1f, message = r.message });
        }

        public override void CrimeCommitted(CrimeDef def, CrimeOutcome outcome, V2 pos)
        {
            Client.ReportCrime(new CrimeMsg { type = def.type, pos = pos, success = outcome.success, witnessed = outcome.witnessed, payout = outcome.payout });
        }

        public override ArrestResult ArrestPlayer()
        {
            // The server applies fines online; locally the stars are cleared.
            Save.crime.wanted = 0;
            return new ArrestResult { fine = 0, jailHours = 0, message = new LocText("The officers let you go with a warning.", "Agenții te-au lăsat să pleci cu un avertisment.") };
        }

        public override void AddPlayerNews(PlayerEventKind kind, LocText detail, int amount = 0)
        {
            // Online news is written by the server for everyone.
        }

        public override void OpenPause() => Root.Ui.Push(new PauseScreen(this));
    }
}
