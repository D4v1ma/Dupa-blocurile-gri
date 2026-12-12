using System.Collections.Generic;
using Brasov.Content;
using Brasov.Gfx;
using Brasov.Jobs;
using Brasov.Sim;
using Brasov.World;
using UnityEngine;

namespace Brasov.Game
{
    /// <summary>
    /// Brings the story to life: markers for objectives, characters waiting at their places, calls that ring at
    /// the right moment, the chase in the last chapter, chapter cards, rewards and headlines.
    /// The rules themselves live in <see cref="StoryState"/> (Core).
    /// </summary>
    public sealed class StoryDirector : IStoryWorld
    {
        readonly GameSession _s;
        StoryState St => _s.Save.story;
        static Dictionary<string, DialogueTree> _dialogues;
        public static Dictionary<string, DialogueTree> Dialogues => _dialogues ?? (_dialogues = StoryDialogues.Build());

        ObjectiveDef _shown;
        NpcActor _npc;
        InteractionSystem.Interactable _talk, _minigame;
        float _callDelay = -1f, _update, _npcCheck;
        VehicleController _target;    // chase car or the car to steal
        List<V2> _chaseRoute;
        int _chaseIndex;
        float _blocked, _chaseStart;
        bool _begun;

        public StoryDirector(GameSession s) { _s = s; }

        // IStoryWorld
        public bool DarkContent => _s.Dark;
        public bool TryGetPlace(string id, out V2 pos) => _s.ResolvePlace(id, out pos);
        public bool HasItem(string id) => _s.Items.Has(id);
        public bool HasUnpaidBill(BillType type)
        {
            foreach (var b in _s.Save.wallet.bills) if (!b.paid && b.type == type) return true;
            return false;
        }
        public V2 PlayerPosition => _s.Player.MapPos;
        public GameTime Now => _s.Time;

        public void Begin()
        {
            St.ChapterStarted += OnChapterStarted;
            St.ChapterCompleted += OnChapterCompleted;
            St.ObjectiveCompleted += OnObjectiveCompleted;
            St.ObjectiveFailed += OnObjectiveFailed;
            St.StoryFinished += OnFinished;
            _begun = true;
            if (!St.started) St.Start(_s.Dark, _s.Time);
            else if (St.Chapter != null && !St.finished) GameRoot.I.Ui.Banner(ChapterTitle(St.Chapter), St.ObjectiveText.Value, 5f);
            _shown = null;
        }

        public void End()
        {
            if (_begun)
            {
                St.ChapterStarted -= OnChapterStarted;
                St.ChapterCompleted -= OnChapterCompleted;
                St.ObjectiveCompleted -= OnObjectiveCompleted;
                St.ObjectiveFailed -= OnObjectiveFailed;
                St.StoryFinished -= OnFinished;
            }
            Cleanup();
        }

        static string ChapterTitle(ChapterDef ch) => Loc.T("Chapter ", "Capitolul ") + ch.number + " · " + ch.title.Value;

        public void Report(StoryEvent e)
        {
            if (St.finished || !St.started) return;
            St.Notify(e, _s.Dark, _s.Time);
        }

        /// <summary>The conversation for dialling a contact when the story asks for that call.</summary>
        public DialogueTree CallFor(string contactId)
        {
            var o = St.Current;
            if (o == null || o.kind != ObjectiveKind.Call || o.target != contactId) return null;
            return Dialogues.TryGetValue(o.dialogue, out var t) ? t : null;
        }

        // ------------------------------------------------------------------ events

        void OnChapterStarted(ChapterDef ch)
        {
            if (!string.IsNullOrEmpty(ch.timeSkip) && ch.timeSkip == "junii" && !_s.Online)
            {
                var target = StoryCatalog.NextJuniiMorning(_s.Time);
                float minutes = (float)(target.TotalMinutes - _s.Time.TotalMinutes);
                if (minutes > 0f) _s.SkipTime(minutes);
            }
            if (!string.IsNullOrEmpty(ch.spawn) && ch.number > 1 && TryGetPlace(ch.spawn, out var p))
                _s.Travel(p, 0f, new LocText(ch.title.en, ch.title.ro));
            GameRoot.I.Ui.Push(new MessageScreen(new LocText(Loc.T("Chapter ", "Capitolul ") + ch.number, Loc.T("Chapter ", "Capitolul ") + ch.number), LocText.Concat(ch.title, new LocText("\n\n", "\n\n"), ch.intro)));
        }

        void OnChapterCompleted(ChapterDef ch)
        {
            if (ch.reward > 0) _s.Earn(ch.reward, LocText.Concat(new LocText("Story: ", "Poveste: "), ch.title), MoneyCategory.Gift, true);
            var headline = St.path == StoryPath.Dark && !ch.headlineDark.IsEmpty ? ch.headlineDark : ch.headlineLegit;
            if (!headline.IsEmpty) _s.AddPlayerNews(PlayerEventKind.StoryChapter, headline, ch.number);
            GameRoot.I.Audio.Success();
            if (_s.CanSave) _s.SaveNow(true);
        }

        void OnObjectiveCompleted(ObjectiveDef o)
        {
            foreach (var a in o.onComplete) _s.Host.Execute(a);
            GameRoot.I.Audio.Success();
            _s.Toast(LocText.Concat(new LocText("✓ ", "✓ "), o.text), Ui.Good);
            _shown = null;
        }

        void OnObjectiveFailed(ObjectiveDef o)
        {
            _s.Toast(LocText.Concat(new LocText("Failed: ", "Eșuat: "), o.text, new LocText(" Try again.", " Mai încearcă.")), Ui.Bad);
            _shown = null;
        }

        void OnFinished()
        {
            Cleanup();
            _s.AddPlayerNews(PlayerEventKind.StoryChapter, new LocText("The Block 12 story has a happy ending", "Povestea Blocului 12 are un final fericit"), 10);
            GameRoot.I.Ui.Push(new MessageScreen(new LocText("The End", "Sfârșit"),
                new LocText("Thank you for playing the story. Brașov keeps living: jobs, new blocks every day, and your phone keeps ringing. The city is yours.",
                    "Mulțumim că ai jucat povestea. Brașovul merge mai departe: joburi, blocuri noi în fiecare zi, iar telefonul tot sună. Orașul e al tău.")));
        }

        // ------------------------------------------------------------------ update

        public void Tick(float dt)
        {
            if (St.finished || !St.started) return;
            _update -= dt;
            if (_update <= 0f)
            {
                _update = 0.25f;
                St.Update(this);
            }
            var o = St.Current;
            if (o != _shown) Show(o);
            if (o == null) return;

            if (_callDelay > 0f && _s.Phone.Call == PhoneSystem.CallState.None && !_s.InputLocked && !GameRoot.I.Ui.BlocksGame)
            {
                _callDelay -= dt;
                if (_callDelay <= 0f) RingStoryCall(o);
            }
            if (o.kind == ObjectiveKind.Talk) KeepNpc(o, dt);
            if (o.kind == ObjectiveKind.Chase) TickChase(o, dt);
            if (o.kind == ObjectiveKind.Crime) TickCarTheft(o);
        }

        void Cleanup()
        {
            _s.Markers.RemoveOwner(this);
            _s.Interactions.UnregisterOwner(this);
            _talk = _minigame = null;
            if (_npc != null) Object.Destroy(_npc.gameObject);
            _npc = null;
            if (_target != null && _target.Driver == null) { _s.Vehicles.Remove(_target); Object.Destroy(_target.gameObject); }
            _target = null;
            _chaseRoute = null;
            _callDelay = -1f;
        }

        void Show(ObjectiveDef o)
        {
            Cleanup();
            _shown = o;
            if (o == null) return;
            GameRoot.I.Ui.Banner(Loc.T("New objective", "Obiectiv nou"), St.ObjectiveText.Value, 4f);
            switch (o.kind)
            {
                case ObjectiveKind.Reach:
                    Mark(o.target, o.text);
                    break;
                case ObjectiveKind.Talk:
                    Mark(o.place, LocText.Concat(new LocText("Talk: ", "Vorbește: "), new LocText(Cast.NameOf(o.target, _s.PlayerName), Cast.NameOf(o.target, _s.PlayerName))));
                    break;
                case ObjectiveKind.ReceiveCall:
                    _callDelay = 6f;
                    break;
                case ObjectiveKind.TakeJob:
                case ObjectiveKind.Shifts:
                {
                    var job = o.target != null ? JobCatalog.Get(o.target) : null;
                    if (job != null) MarkPos(JobTaskGenerator.Workplace(job, _s.City), job.title);
                    break;
                }
                case ObjectiveKind.PayBill: MarkNearest(o.text, PoiType.Bank, PoiType.PostOffice); break;
                case ObjectiveKind.BuyItem:
                    if (o.target == "paracetamol") MarkNearest(o.text, PoiType.Pharmacy);
                    else MarkNearest(o.text, PoiType.Supermarket, PoiType.Cafe, PoiType.Shop);
                    break;
                case ObjectiveKind.Sleep: Mark(_s.Save.home, new LocText("Home", "Acasă")); break;
                case ObjectiveKind.Photograph:
                    if (o.target == "site")
                    {
                        foreach (var r in _s.Save.construction)
                        {
                            if (r.Finished) continue;
                            var plot = ConstructionPlanner.FindPlot(_s.City.plots, r.plotId);
                            if (plot != null) _s.Markers.Add(plot.box.center, MarkerKind.Story, new LocText("Construction site", "Șantier"), Ui.Accent, 30f, true, false, this);
                        }
                    }
                    else if (o.target.StartsWith("place:")) Mark("cablecar_top", o.text);
                    break;
                case ObjectiveKind.Minigame:
                    if (TryGetPlace(o.place, out var mp))
                    {
                        MarkPos(mp, o.text);
                        var pos = _s.World.Snap(mp, 0f);
                        string target = o.target;
                        _minigame = _s.Interactions.Register(pos, 8f, o.text, () => StartMinigame(target), this);
                    }
                    break;
                case ObjectiveKind.Chase: StartChase(o); break;
                case ObjectiveKind.Crime: StartCarTheft(o); break;
            }
        }

        void Mark(string place, LocText label)
        {
            if (place != null && TryGetPlace(place, out var p)) MarkPos(p, label);
        }

        void MarkPos(V2 p, LocText label) => _s.Markers.Add(p, MarkerKind.Story, label, Ui.Accent, 6f, true, true, this, 80);

        void MarkNearest(LocText label, params PoiType[] types)
        {
            PoiSpec best = null;
            float bd = float.MaxValue;
            foreach (var poi in _s.City.pois)
            {
                if (System.Array.IndexOf(types, poi.type) < 0) continue;
                float d = V2.SqrDistance(poi.pos, _s.Player.MapPos);
                if (d < bd) { bd = d; best = poi; }
            }
            if (best != null) MarkPos(best.pos, label);
        }

        void RingStoryCall(ObjectiveDef o)
        {
            if (!Dialogues.TryGetValue(o.dialogue, out var tree)) { Report(StoryEvent.Of(StoryEventKind.DialogueEnded, o.dialogue)); return; }
            _s.Save.phone.AddContact(o.target);
            _s.Phone.IncomingCall(o.target, tree, null, () => _callDelay = 25f);
        }

        void StartMinigame(string target)
        {
            if (!System.Enum.TryParse(target, out Minigame kind)) kind = Minigame.Timing;
            GameRoot.I.Ui.Push(new MinigameScreen(_s, kind, null, 1, score =>
            {
                if (score >= 0.5f) Report(StoryEvent.Of(StoryEventKind.MinigameWon, target));
                else _s.Toast(new LocText("Not quite. Try again.", "Nu chiar. Mai încearcă."), Ui.Bad);
            }));
        }

        // ------------------------------------------------------------------ characters

        void KeepNpc(ObjectiveDef o, float dt)
        {
            _npcCheck -= dt;
            if (_npcCheck > 0f) return;
            _npcCheck = 0.5f;
            if (!TryGetPlace(o.place, out var p)) return;
            float d = V2.Distance(p, _s.Player.MapPos);
            if (_npc == null && d < 220f)
            {
                var def = Cast.Get(o.target);
                var look = def != null && def.look != null ? def.look : Appearance.Random(new Rng(o.target.GetHashCode()));
                string name = Cast.NameOf(o.target, _s.PlayerName);
                var pos = _s.World.Snap(p, 0f);
                pos.y = _s.World.SurfaceHeight(p.x, p.y);
                _npc = NpcActor.Create(o.target, name, look, pos, 180f, _s.ActorRoot);
                string dialogue = o.dialogue;
                var npc = _npc;
                _talk = _s.Interactions.Register(pos + Vector3.up, 2.6f, new LocText("Talk to " + name, "Vorbește cu " + name), () => Talk(npc, dialogue), this, null, false, 10);
            }
            else if (_npc != null && d > 320f)
            {
                _s.Interactions.Unregister(_talk);
                _talk = null;
                Object.Destroy(_npc.gameObject);
                _npc = null;
            }
            if (_npc != null && _talk != null) _talk.pos = _npc.transform.position + Vector3.up;
            if (_npc != null && d < 12f) _npc.Face(_s.Player.transform);
        }

        void Talk(NpcActor npc, string dialogue)
        {
            if (!Dialogues.TryGetValue(dialogue, out var tree))
            {
                Report(StoryEvent.Of(StoryEventKind.DialogueEnded, dialogue));
                return;
            }
            npc.Face(_s.Player.transform);
            _s.StartDialogue(tree, npc.HeadPosition, null);
        }

        // ------------------------------------------------------------------ chase (chapter 9)

        void StartChase(ObjectiveDef o)
        {
            if (!TryGetPlace(o.place, out var dest)) return;
            // Albu starts a few streets ahead of the player in his black car.
            var graph = GameRoot.I.CarGraph;
            var from = _s.Player.MapPos;
            var path = new List<V2>();
            graph.Route(from, dest, path);
            if (path.Count < 4) return;
            int start = Mathf.Min(path.Count - 2, 12);
            _chaseRoute = path;
            _chaseIndex = start;
            var p = path[start];
            var dir = (path[start + 1] - p).Normalized;
            var model = VehicleCatalog.Get("dacia_logan");
            _target = VehicleController.Create(model, new Color(0.03f, 0.03f, 0.035f), _s.World.Snap(p, 0.4f), Quaternion.LookRotation(new Vector3(dir.x, 0f, dir.y)), _s.ActorRoot);
            _target.SetKinematic(true);
            _target.Traffic = true;
            _s.Vehicles.Add(_target);
            _chaseStart = Time.time;
            _blocked = 0f;
            _s.Markers.Add(dest, MarkerKind.Danger, StoryCatalog.PlaceName(o.place), Ui.Bad, 40f, true, false, this);
            _s.Toast(new LocText("Albu's black Bârsa is ahead of you. Box him in or ram him!", "Bârsa neagră a lui Albu e în fața ta. Blochează-l sau lovește-l!"), Ui.Accent);
        }

        void TickChase(ObjectiveDef o, float dt)
        {
            if (_target == null || _chaseRoute == null) return;
            var tr = _target.transform;
            var playerCar = _s.Player.Vehicle;
            var mk = _s.Markers;

            // Win: badly damaged, or boxed in for three seconds.
            float dPlayer = Vector3.Distance(_s.Player.Position, tr.position);
            if (_target.Health < 0.45f || _blocked > 3f)
            {
                _target.SetKinematic(false);
                _target.SetInputs(0f, 1f, 0f, true);
                Report(StoryEvent.Of(StoryEventKind.ChaseWon, o.target));
                _target = null;
                return;
            }

            if (_chaseIndex >= _chaseRoute.Count - 1)
            {
                Report(new StoryEvent { kind = StoryEventKind.ChaseLost, target = o.target });
                Object.Destroy(tr.gameObject);
                _s.Vehicles.Remove(_target);
                _target = null;
                return;
            }

            // Drive along the route; slow for bends; stop if something is right in front.
            var a = _chaseRoute[_chaseIndex];
            var b = _chaseRoute[_chaseIndex + 1];
            var pos2 = new V2(tr.position.x, tr.position.z);
            var seg = b - a;
            float speed = 15f;
            if (_chaseIndex + 2 < _chaseRoute.Count)
            {
                var next = _chaseRoute[_chaseIndex + 2] - b;
                float turn = 1f - Mathf.Clamp01(V2.Dot(seg.Normalized, next.Normalized));
                if (V2.Distance(pos2, b) < 25f) speed = Mathf.Lerp(15f, 6f, turn * 2f);
            }
            // Wait for the player a little if far behind (keeps the chase alive).
            if (dPlayer > 160f) speed *= 0.6f;
            var fwd = tr.forward;
            bool blocked = Physics.Raycast(tr.position + Vector3.up * 0.7f + fwd * (_target.Length * 0.5f), fwd, out var hit, 6f, ~(1 << Layers.IgnoreRaycast), QueryTriggerInteraction.Ignore)
                && hit.collider.GetComponentInParent<VehicleController>() == playerCar && playerCar != null;
            if (blocked) { speed = 0f; _blocked += dt; }
            else _blocked = Mathf.Max(0f, _blocked - dt * 0.5f);

            float step = speed * dt;
            var to = b - pos2;
            if (to.Length <= step + 0.5f) _chaseIndex++;
            var dir = to.Normalized;
            var np = pos2 + dir * step;
            float y = _s.World.SurfaceHeight(np.x, np.y, tr.position.y + 2f);
            var rot = Quaternion.Slerp(tr.rotation, Quaternion.LookRotation(new Vector3(dir.x, 0f, dir.y)), dt * 4f);
            _target.MoveKinematic(new Vector3(np.x, y, np.y), rot, dt);
        }

        // ------------------------------------------------------------------ the car job (chapter 6, dark)

        void StartCarTheft(ObjectiveDef o)
        {
            if (o.target != nameof(CrimeType.CarTheft)) return;
            var coresi = BrasovMap.Landmark("coresi");
            V2 at = coresi != null ? coresi.position : _s.Player.MapPos + new V2(300f, 200f);
            var model = VehicleCatalog.Get("dacia_logan");
            _target = _s.SpawnVehicle(model, new Color(0.02f, 0.02f, 0.025f), at);
            _target.Abandoned = true;
            _s.Markers.Add(new V2(_target.transform.position.x, _target.transform.position.z), MarkerKind.Story, new LocText("The black car", "Mașina neagră"), Ui.Accent, 4f, true, true, this, 80);
        }

        void TickCarTheft(ObjectiveDef o)
        {
            if (_target == null) return;
            if (_s.Player.Vehicle == _target && !_target.Stolen)
            {
                _target.Stolen = true;
                _s.Markers.RemoveOwner(this);
                Mark("gang_garages", new LocText("The Garages", "Garajele"));
            }
            if (_target.Stolen && TryGetPlace("gang_garages", out var g) && V2.Distance(new V2(_target.transform.position.x, _target.transform.position.z), g) < 30f && _target.SpeedKmh < 5f)
            {
                if (_s.Player.InVehicle) _s.Player.ExitVehicle(true);
                Report(StoryEvent.Of(StoryEventKind.CrimeDone, o.target));
                _s.Crime?.AddHeat(25f);
            }
        }
    }
}
