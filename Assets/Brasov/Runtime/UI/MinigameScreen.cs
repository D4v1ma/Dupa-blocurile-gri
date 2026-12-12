using System;
using System.Collections.Generic;
using Brasov.Content;
using Brasov.Jobs;
using Brasov.Sim;
using UnityEngine;

namespace Brasov.Game
{
    /// <summary>
    /// The small skill games behind jobs and crimes: stop the needle, repeat a recipe, type an address, answer a
    /// customer, count change, connect wires, find the faulty part, keep a load steady, sort recycling, keep the
    /// beat. Each returns a score from 0 to 1 that sets the task's quality.
    /// </summary>
    public sealed class MinigameScreen : UiScreen
    {
        readonly GameSession _s;
        readonly Minigame _kind;
        readonly JobDef _job;
        readonly int _level;
        readonly Action<float> _done;
        readonly System.Random _rng;
        float _time, _resultTimer = -1f, _score;
        int _round;
        string _message;

        public override bool PausesGame => !_s.Online;

        public MinigameScreen(GameSession s, Minigame kind, JobDef job, int level, Action<float> done)
        {
            _s = s;
            _kind = kind == Minigame.None ? Minigame.Timing : kind;
            _job = job;
            _level = Mathf.Clamp(level, 0, 5);
            _done = done;
            _rng = new System.Random(Environment.TickCount);
        }

        public override void OnOpen()
        {
            Ui.ResetFocus();
            Setup();
        }

        public override void OnBack() => Finish(0f, Loc.T("Gave up.", "Ai renunțat."));

        void Finish(float score, string message = null)
        {
            if (_resultTimer >= 0f) return;
            _score = Mathf.Clamp01(score);
            _message = message ?? (_score > 0.85f ? Loc.T("Excellent!", "Excelent!") : _score > 0.6f ? Loc.T("Good job.", "Bine lucrat.") : _score > 0.35f ? Loc.T("It'll do.", "Merge și așa.") : Loc.T("That went badly.", "N-a ieșit bine."));
            _resultTimer = 1.4f;
            if (_score > 0.6f) Root.Audio.Success(); else Root.Audio.Error();
        }

        public override void Update(float dt)
        {
            if (_resultTimer >= 0f)
            {
                _resultTimer -= dt;
                if (_resultTimer < 0f)
                {
                    Root.Ui.Remove(this);
                    _done?.Invoke(_score);
                }
                return;
            }
            _time += dt;
            switch (_kind)
            {
                case Minigame.Timing: UpdateTiming(dt); break;
                case Minigame.Hold: UpdateHold(dt); break;
                case Minigame.Rhythm: UpdateRhythm(dt); break;
                case Minigame.Typing: if (_time > TypingLimit) FinishTyping(); break;
                case Minigame.Sequence: if (_seqShow > 0f) _seqShow -= dt; break;
                case Minigame.Repair: _blink += dt; break;
            }
        }

        bool Action => !Fresh && (Root.Input.JumpPressed || Root.Input.SubmitPressed || Root.Input.InteractPressed);

        string Title
        {
            get
            {
                switch (_kind)
                {
                    case Minigame.Timing: return Loc.T("Stop in the green", "Oprește în zona verde");
                    case Minigame.Sequence: return Loc.T("Repeat the order", "Repetă ordinea");
                    case Minigame.Typing: return Loc.T("Type it out", "Scrie textul");
                    case Minigame.Quiz: return Loc.T("Customer question", "Întrebarea clientului");
                    case Minigame.Cashier: return Loc.T("Give the right change", "Dă restul corect");
                    case Minigame.Wiring: return Loc.T("Connect the wires", "Conectează firele");
                    case Minigame.Repair: return Loc.T("Find the faulty part", "Găsește piesa defectă");
                    case Minigame.Hold: return Loc.T("Keep it steady", "Ține-l stabil");
                    case Minigame.Sorting: return Loc.T("Sort it", "Sortează");
                    case Minigame.Rhythm: return Loc.T("Keep the beat", "Ține ritmul");
                }
                return "";
            }
        }

        public override void Draw()
        {
            Ui.Shade(0.6f);
            var r = Ui.Centered(900, 620);
            Ui.Panel(r, 0.97f);
            Ui.Title(new Rect(r.x + 36, r.y + 24, r.width - 72, 60), Title, _job != null ? _job.title.Value : null);
            var area = new Rect(r.x + 36, r.y + 130, r.width - 72, r.height - 200);
            if (_resultTimer >= 0f)
            {
                Ui.Label(new Rect(area.x, area.y + 120, area.width, 60), _message, 36, TextAnchor.MiddleCenter, _score > 0.6f ? Ui.Good : _score > 0.35f ? Ui.Accent : Ui.Bad, true);
                Ui.Label(new Rect(area.x, area.y + 190, area.width, 40), Mathf.RoundToInt(_score * 100f) + "%", 26, TextAnchor.MiddleCenter, Ui.Text, true);
                return;
            }
            switch (_kind)
            {
                case Minigame.Timing: DrawTiming(area); break;
                case Minigame.Sequence: DrawSequence(area); break;
                case Minigame.Typing: DrawTyping(area); break;
                case Minigame.Quiz: DrawQuiz(area); break;
                case Minigame.Cashier: DrawCashier(area); break;
                case Minigame.Wiring: DrawWiring(area); break;
                case Minigame.Repair: DrawRepair(area); break;
                case Minigame.Hold: DrawHold(area); break;
                case Minigame.Sorting: DrawSorting(area); break;
                case Minigame.Rhythm: DrawRhythm(area); break;
            }
            Ui.Label(new Rect(r.x + 36, r.yMax - 56, r.width - 72, 30), Loc.T("Esc: give up", "Esc: renunță"), 15, TextAnchor.MiddleRight, Ui.Dim);
        }

        void Setup()
        {
            switch (_kind)
            {
                case Minigame.Timing: NextTimingRound(); break;
                case Minigame.Sequence: SetupSequence(); break;
                case Minigame.Typing: SetupTyping(); break;
                case Minigame.Quiz: SetupQuiz(); break;
                case Minigame.Cashier: SetupCashier(); break;
                case Minigame.Wiring: SetupWiring(); break;
                case Minigame.Repair: SetupRepair(); break;
                case Minigame.Hold: _holdZone = 0.5f; _holdPos = 0.5f; _holdVel = 0f; break;
                case Minigame.Sorting: SetupSorting(); break;
                case Minigame.Rhythm: SetupRhythm(); break;
            }
        }

        // ------------------------------------------------------------------ timing

        float _needle, _needleSpeed, _zoneCenter, _zoneWidth, _timingTotal;

        void NextTimingRound()
        {
            _needle = 0f;
            _needleSpeed = 0.9f + _level * 0.25f + _round * 0.15f;
            _zoneWidth = Mathf.Max(0.07f, 0.2f - _level * 0.02f);
            _zoneCenter = (float)(_rng.NextDouble() * (0.8f - _zoneWidth) + 0.1f + _zoneWidth * 0.5f);
        }

        void UpdateTiming(float dt)
        {
            _needle += _needleSpeed * dt;
            float pos = Mathf.PingPong(_needle, 1f);
            if (!Action) return;
            float off = Mathf.Abs(pos - _zoneCenter);
            float acc = off <= _zoneWidth * 0.5f ? 1f - off / (_zoneWidth * 0.5f) * 0.3f : Mathf.Clamp01(0.6f - (off - _zoneWidth * 0.5f) * 3f);
            _timingTotal += acc;
            _round++;
            if (_round >= 3) Finish(_timingTotal / 3f);
            else NextTimingRound();
        }

        void DrawTiming(Rect a)
        {
            var bar = new Rect(a.x + 40, a.center.y - 30, a.width - 80, 60);
            Ui.Rect(bar, new Color(1f, 1f, 1f, 0.1f));
            Ui.Rect(new Rect(bar.x + bar.width * (_zoneCenter - _zoneWidth * 0.5f), bar.y, bar.width * _zoneWidth, bar.height), new Color(0.3f, 0.85f, 0.4f, 0.8f));
            float pos = Mathf.PingPong(_needle, 1f);
            Ui.Rect(new Rect(bar.x + bar.width * pos - 3, bar.y - 14, 6, bar.height + 28), Ui.Accent);
            Ui.Label(new Rect(a.x, bar.yMax + 40, a.width, 30), Hud.Key(Loc.T("Space or E to stop", "Spațiu sau E pentru oprire"), Loc.T("A to stop", "A pentru oprire")) + $" · {_round + 1}/3", 19, TextAnchor.MiddleCenter, Ui.Dim);
        }

        // ------------------------------------------------------------------ sequence

        readonly List<int> _seq = new List<int>();
        int _seqInput, _seqErrors;
        float _seqShow;
        static readonly string[] Arrows = { "←", "↑", "→", "↓" };

        void SetupSequence()
        {
            _seq.Clear();
            int n = 4 + _level;
            for (int i = 0; i < n; i++) _seq.Add(_rng.Next(4));
            _seqShow = 1.2f + n * 0.45f;
            _seqInput = 0;
        }

        void DrawSequence(Rect a)
        {
            float w = 70f, gap = 12f;
            float total = _seq.Count * (w + gap) - gap;
            float x = a.center.x - total * 0.5f;
            for (int i = 0; i < _seq.Count; i++)
            {
                var cell = new Rect(x + i * (w + gap), a.y + 40, w, w);
                Ui.Rect(cell, i < _seqInput ? new Color(0.3f, 0.75f, 0.4f, 0.6f) : new Color(1f, 1f, 1f, 0.1f));
                if (_seqShow > 0f || i < _seqInput) Ui.Label(cell, Arrows[_seq[i]], 40, TextAnchor.MiddleCenter, Ui.Text, true);
            }
            if (_seqShow > 0f) { Ui.Label(new Rect(a.x, a.y + 150, a.width, 30), Loc.T("Remember the order…", "Ține minte ordinea…"), 20, TextAnchor.MiddleCenter, Ui.Accent); return; }
            int pressed = -1;
            var e = Event.current;
            if (e.type == EventType.KeyDown)
            {
                if (e.keyCode == KeyCode.LeftArrow || e.keyCode == KeyCode.A) pressed = 0;
                else if (e.keyCode == KeyCode.UpArrow || e.keyCode == KeyCode.W) pressed = 1;
                else if (e.keyCode == KeyCode.RightArrow || e.keyCode == KeyCode.D) pressed = 2;
                else if (e.keyCode == KeyCode.DownArrow || e.keyCode == KeyCode.S) pressed = 3;
                if (pressed >= 0) e.Use();
            }
            for (int i = 0; i < 4; i++)
                if (Ui.Button(new Rect(a.center.x - 2 * 110 + i * 110 + 10, a.y + 180, 90, 90), Arrows[i], false, true, 40)) pressed = i;
            if (pressed < 0) return;
            if (pressed == _seq[_seqInput]) _seqInput++;
            else { _seqErrors++; Root.Audio.Error(); }
            if (_seqInput >= _seq.Count || _seqErrors >= 3) Finish(Mathf.Clamp01(1f - _seqErrors * 0.3f) * (_seqInput / (float)_seq.Count));
        }

        // ------------------------------------------------------------------ typing

        string _target = "", _typed = "";
        float TypingLimit => 18f + _target.Length * 0.25f - _level * 1.5f;
        static readonly string[] Phrases =
        {
            "Strada Republicii 21", "Bulevardul Eroilor 8", "Piata Sfatului 14", "Strada Muresenilor 3", "Calea Bucuresti 102",
            "Strada Lunga 177", "Bulevardul 15 Noiembrie 50", "Strada Castelului 64", "Aleea Tiberiu Brediceanu", "Strada Iuliu Maniu 41",
            "covrigi calzi la gara", "telecabina spre Tampa", "doua bilete de autobuz", "factura de intretinere", "cafea mare cu lapte",
        };

        void SetupTyping()
        {
            int n = _level >= 3 ? 2 : 1;
            var parts = new List<string>();
            for (int i = 0; i < n; i++) parts.Add(Phrases[_rng.Next(Phrases.Length)]);
            _target = string.Join(", ", parts);
            _typed = "";
        }

        void FinishTyping()
        {
            int correct = 0;
            for (int i = 0; i < Mathf.Min(_typed.Length, _target.Length); i++) if (char.ToLowerInvariant(_typed[i]) == char.ToLowerInvariant(_target[i])) correct++;
            float acc = correct / (float)Mathf.Max(1, Mathf.Max(_target.Length, _typed.Length));
            float speed = Mathf.Clamp01(1.25f - _time / TypingLimit * 0.5f);
            Finish(acc * speed);
        }

        void DrawTyping(Rect a)
        {
            Ui.Label(new Rect(a.x, a.y + 20, a.width, 50), _target, 30, TextAnchor.MiddleCenter, Ui.Accent, true);
            GUI.SetNextControlName("typing");
            _typed = GUI.TextField(new Rect(a.x + 60, a.y + 120, a.width - 120, 56), _typed, 120);
            GUI.FocusControl("typing");
            Root.Input.TextFocus = true;
            Ui.Bar(new Rect(a.x + 60, a.y + 200, a.width - 120, 8), 1f - _time / TypingLimit, Ui.Accent);
            var e = Event.current;
            if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) || _typed.Length >= _target.Length && string.Equals(_typed, _target, StringComparison.OrdinalIgnoreCase))
            {
                Root.Input.TextFocus = false;
                FinishTyping();
            }
            Ui.Label(new Rect(a.x, a.y + 230, a.width, 30), Loc.T("Enter when done", "Enter când ai terminat"), 17, TextAnchor.MiddleCenter, Ui.Dim);
        }

        public override void OnClose() => Root.Input.TextFocus = false;

        // ------------------------------------------------------------------ quiz

        struct Question { public LocText q; public LocText[] answers; public int correct; }
        readonly List<Question> _questions = new List<Question>();
        int _quizRight;

        static readonly Question[] AllQuestions =
        {
            Q("How high is Tâmpa, roughly?", "Cât de înaltă e Tâmpa, aproximativ?", 0, ("960 m", "960 m"), ("1 800 m", "1 800 m"), ("450 m", "450 m")),
            Q("Which church is the largest Gothic church in the region?", "Care biserică este cea mai mare biserică gotică din regiune?", 1, ("St. Nicholas Church", "Biserica Sfântul Nicolae"), ("The Black Church", "Biserica Neagră"), ("St. Bartholomew", "Biserica Sfântul Bartolomeu")),
            Q("Where is Strada Sforii?", "Unde e Strada Sforii?", 2, ("In Poiana Brașov", "În Poiana Brașov"), ("Near the train station", "Lângă gară"), ("In the old town, near Șchei Gate", "În centrul vechi, lângă Poarta Șchei")),
            Q("A customer wants something warm and sweet from Brașov. You suggest:", "Un client vrea ceva cald și dulce, specific Brașovului. Recomanzi:", 0, ("Papanași", "Papanași"), ("Ice cubes", "Cuburi de gheață"), ("A cold salad", "O salată rece")),
            Q("Which ski resort is right above the city?", "Ce stațiune de schi e chiar deasupra orașului?", 1, ("Sinaia", "Sinaia"), ("Poiana Brașov", "Poiana Brașov"), ("Predeal", "Predeal")),
            Q("The Junii parade happens around which holiday?", "Parada Junilor are loc în jurul cărei sărbători?", 2, ("Christmas", "Crăciunul"), ("1 December", "1 Decembrie"), ("Orthodox Easter", "Paștele ortodox")),
            Q("How much is a single RATBV bus ticket in the game?", "Cât costă în joc un bilet RATBV de o călătorie?", 0, ("4 lei", "4 lei"), ("40 lei", "40 de lei"), ("Free", "Gratuit")),
            Q("A tourist asks for the Council Square. You send them to:", "Un turist întreabă de Piața Sfatului. Îl trimiți:", 1, ("The train station", "La gară"), ("The old town centre", "În centrul vechi"), ("Poiana", "În Poiană")),
            Q("What do you do when you see a bear by the bins?", "Ce faci când vezi un urs la tomberoane?", 2, ("Feed it", "Îl hrănești"), ("Take a selfie close up", "Faci un selfie de aproape"), ("Keep away and call 112", "Stai departe și suni la 112")),
        };

        static Question Q(string en, string ro, int correct, params (string en, string ro)[] answers)
        {
            var list = new LocText[answers.Length];
            for (int i = 0; i < answers.Length; i++) list[i] = new LocText(answers[i].en, answers[i].ro);
            return new Question { q = new LocText(en, ro), answers = list, correct = correct };
        }

        void SetupQuiz()
        {
            var pool = new List<Question>(AllQuestions);
            for (int i = 0; i < 3 && pool.Count > 0; i++)
            {
                int k = _rng.Next(pool.Count);
                _questions.Add(pool[k]);
                pool.RemoveAt(k);
            }
        }

        void DrawQuiz(Rect a)
        {
            if (_round >= _questions.Count) return;
            var q = _questions[_round];
            Ui.Label(new Rect(a.x, a.y, a.width, 70), q.q.Value, 24, TextAnchor.UpperLeft, Ui.Text, true);
            for (int i = 0; i < q.answers.Length; i++)
            {
                if (Ui.Button(new Rect(a.x, a.y + 90 + i * 68, a.width, 58), q.answers[i].Value))
                {
                    if (i == q.correct) { _quizRight++; Root.Audio.Success(); } else Root.Audio.Error();
                    _round++;
                    if (_round >= _questions.Count) Finish(_quizRight / (float)_questions.Count);
                    return;
                }
            }
            Ui.Label(new Rect(a.x, a.yMax - 30, a.width, 30), $"{_round + 1}/{_questions.Count}", 17, TextAnchor.MiddleRight, Ui.Dim);
        }

        // ------------------------------------------------------------------ cashier

        int _price, _paid, _cashRight;
        readonly List<int> _changeOptions = new List<int>();

        void SetupCashier()
        {
            _price = 3 + _rng.Next(15 + _level * 20);
            int[] notes = { 10, 20, 50, 100, 200 };
            _paid = 10;
            foreach (var n in notes) if (n > _price) { _paid = n; break; }
            if (_paid <= _price) _paid = _price + 50;
            int change = _paid - _price;
            _changeOptions.Clear();
            _changeOptions.Add(change);
            while (_changeOptions.Count < 4)
            {
                int wrong = Mathf.Max(0, change + (_rng.Next(2) == 0 ? -1 : 1) * (1 + _rng.Next(9)));
                if (!_changeOptions.Contains(wrong)) _changeOptions.Add(wrong);
            }
            for (int i = _changeOptions.Count - 1; i > 0; i--) { int j = _rng.Next(i + 1); int t = _changeOptions[i]; _changeOptions[i] = _changeOptions[j]; _changeOptions[j] = t; }
        }

        void DrawCashier(Rect a)
        {
            Ui.Label(new Rect(a.x, a.y, a.width, 40), Loc.T("Total: ", "Total: ") + _price + " lei", 30, TextAnchor.UpperLeft, Ui.Text, true);
            Ui.Label(new Rect(a.x, a.y + 46, a.width, 40), Loc.T("The customer gives you ", "Clientul îți dă ") + _paid + " lei", 24, TextAnchor.UpperLeft, Ui.Accent);
            for (int i = 0; i < _changeOptions.Count; i++)
            {
                var b = new Rect(a.x + (i % 2) * (a.width * 0.5f + 6), a.y + 120 + (i / 2) * 84, a.width * 0.5f - 6, 74);
                if (Ui.Button(b, Loc.T("Change: ", "Rest: ") + _changeOptions[i] + " lei"))
                {
                    if (_changeOptions[i] == _paid - _price) { _cashRight++; Root.Audio.Cash(); } else Root.Audio.Error();
                    _round++;
                    if (_round >= 3) { Finish(_cashRight / 3f); return; }
                    SetupCashier();
                    return;
                }
            }
            Ui.Label(new Rect(a.x, a.yMax - 30, a.width, 30), $"{_round + 1}/3", 17, TextAnchor.MiddleRight, Ui.Dim);
        }

        // ------------------------------------------------------------------ wiring

        static readonly Color[] WireColors = { new Color(0.9f, 0.2f, 0.2f), new Color(0.2f, 0.5f, 0.95f), new Color(0.95f, 0.85f, 0.2f), new Color(0.3f, 0.8f, 0.35f), new Color(0.95f, 0.95f, 0.95f) };
        readonly List<int> _sockets = new List<int>();
        readonly Dictionary<int, int> _links = new Dictionary<int, int>();
        int _wireSelected = -1, _wireErrors;

        void SetupWiring()
        {
            int n = _level >= 2 ? 5 : 4;
            for (int i = 0; i < n; i++) _sockets.Add(i);
            for (int i = n - 1; i > 0; i--) { int j = _rng.Next(i + 1); int t = _sockets[i]; _sockets[i] = _sockets[j]; _sockets[j] = t; }
        }

        void DrawWiring(Rect a)
        {
            int n = _sockets.Count;
            float rowH = Mathf.Min(70f, (a.height - 20f) / n);
            for (int i = 0; i < n; i++)
            {
                var left = new Rect(a.x + 40, a.y + i * rowH, 140, rowH - 10);
                var right = new Rect(a.xMax - 180, a.y + i * rowH, 140, rowH - 10);
                bool linked = _links.ContainsKey(i);
                if (Ui.Button(left, "", _wireSelected == i, !linked)) _wireSelected = i;
                Ui.Rect(new Rect(left.x + 10, left.center.y - 8, left.width - 20, 16), WireColors[i]);
                int sock = _sockets[i];
                bool used = _links.ContainsValue(i);
                if (Ui.Button(right, "", false, !used && _wireSelected >= 0))
                {
                    if (_sockets[i] == _wireSelected) { _links[_wireSelected] = i; Root.Audio.Click(); }
                    else { _wireErrors++; Root.Audio.Error(); }
                    _wireSelected = -1;
                    if (_links.Count >= n) { Finish(Mathf.Clamp01(1f - _wireErrors * 0.2f) * Mathf.Clamp01(1.3f - _time / 25f)); return; }
                }
                Ui.Dot(right.center, 12f, WireColors[sock]);
            }
            foreach (var kv in _links)
            {
                var from = new Vector2(a.x + 180, a.y + kv.Key * rowH + (rowH - 10) * 0.5f);
                var to = new Vector2(a.xMax - 180, a.y + kv.Value * rowH + (rowH - 10) * 0.5f);
                for (int k = 0; k <= 30; k++) Ui.Dot(Vector2.Lerp(from, to, k / 30f), 4f, WireColors[kv.Key]);
            }
        }

        // ------------------------------------------------------------------ repair

        int _faulty, _repairErrors, _repairFound;
        float _blink;

        void SetupRepair()
        {
            _faulty = _rng.Next(9);
            _blink = 0f;
        }

        void DrawRepair(Rect a)
        {
            float cell = Mathf.Min(a.width, a.height) / 3f - 8f;
            float x0 = a.center.x - (cell + 8f) * 1.5f;
            for (int i = 0; i < 9; i++)
            {
                var r = new Rect(x0 + (i % 3) * (cell + 8f), a.y + (i / 3) * (cell + 8f), cell, cell);
                if (Ui.Button(r, ""))
                {
                    if (i == _faulty) { _repairFound++; Root.Audio.Success(); }
                    else { _repairErrors++; Root.Audio.Error(); }
                    _round++;
                    if (_round >= 3) { Finish(Mathf.Clamp01(_repairFound / 3f - _repairErrors * 0.1f)); return; }
                    SetupRepair();
                    return;
                }
                // Gears; the faulty one flickers now and then.
                bool flicker = i == _faulty && Mathf.Sin(_blink * (6f + _level)) > 0.6f;
                var c = flicker ? new Color(0.9f, 0.4f, 0.25f) : new Color(0.6f, 0.62f, 0.66f);
                Ui.Dot(r.center, cell * 0.3f, c);
                Ui.Dot(r.center, cell * 0.12f, new Color(0.15f, 0.15f, 0.17f));
            }
        }

        // ------------------------------------------------------------------ hold

        float _holdZone, _holdPos, _holdVel, _holdInside;
        const float HoldDuration = 9f;

        void UpdateHold(float dt)
        {
            float speed = 0.35f + _level * 0.08f;
            _holdZone = 0.5f + 0.35f * Mathf.Sin(_time * speed * 2.1f) * Mathf.Cos(_time * speed * 0.7f);
            bool up = Root.Input.JumpHeld || Root.Input.Throttle > 0.3f;
            _holdVel += (up ? 1.6f : -1.3f) * dt;
            _holdVel *= 1f - dt * 1.5f;
            _holdPos = Mathf.Clamp01(_holdPos + _holdVel * dt);
            if (_holdPos <= 0f || _holdPos >= 1f) _holdVel = 0f;
            float width = Mathf.Max(0.12f, 0.24f - _level * 0.02f);
            if (Mathf.Abs(_holdPos - _holdZone) < width * 0.5f) _holdInside += dt;
            if (_time >= HoldDuration) Finish(_holdInside / HoldDuration * 1.1f);
        }

        void DrawHold(Rect a)
        {
            var bar = new Rect(a.center.x - 50, a.y, 100, a.height - 40);
            Ui.Rect(bar, new Color(1f, 1f, 1f, 0.08f));
            float width = Mathf.Max(0.12f, 0.24f - _level * 0.02f);
            float zy = bar.yMax - bar.height * (_holdZone + width * 0.5f);
            Ui.Rect(new Rect(bar.x, zy, bar.width, bar.height * width), new Color(0.3f, 0.85f, 0.4f, 0.6f));
            float py = bar.yMax - bar.height * _holdPos;
            Ui.Rect(new Rect(bar.x - 14, py - 4, bar.width + 28, 8), Ui.Accent);
            Ui.Bar(new Rect(a.x + 40, a.yMax - 20, a.width - 80, 8), _time / HoldDuration, Ui.Blue);
            Ui.Label(new Rect(a.x, a.yMax - 10, a.width, 30), Hud.Key(Loc.T("Hold Space to push up", "Ține apăsat Spațiu ca să urci"), Loc.T("Hold RT to push up", "Ține RT ca să urci")), 17, TextAnchor.MiddleCenter, Ui.Dim);
        }

        // ------------------------------------------------------------------ sorting

        struct SortItem { public LocText name; public int bin; }
        static readonly LocText[] Bins = { new LocText("Plastic & metal", "Plastic și metal"), new LocText("Paper", "Hârtie"), new LocText("Glass", "Sticlă") };
        static readonly SortItem[] SortItems =
        {
            new SortItem { name = new LocText("Water bottle", "Sticlă de apă (PET)"), bin = 0 }, new SortItem { name = new LocText("Newspaper", "Ziar"), bin = 1 },
            new SortItem { name = new LocText("Jam jar", "Borcan de dulceață"), bin = 2 }, new SortItem { name = new LocText("Beer can", "Doză de bere"), bin = 0 },
            new SortItem { name = new LocText("Cardboard box", "Cutie de carton"), bin = 1 }, new SortItem { name = new LocText("Wine bottle", "Sticlă de vin"), bin = 2 },
            new SortItem { name = new LocText("Yoghurt cup", "Pahar de iaurt"), bin = 0 }, new SortItem { name = new LocText("Old notebook", "Caiet vechi"), bin = 1 },
            new SortItem { name = new LocText("Pickle jar", "Borcan de murături"), bin = 2 }, new SortItem { name = new LocText("Food tin", "Conservă goală"), bin = 0 },
        };
        readonly List<SortItem> _sortQueue = new List<SortItem>();
        int _sortRight;

        void SetupSorting()
        {
            for (int i = 0; i < 6; i++) _sortQueue.Add(SortItems[_rng.Next(SortItems.Length)]);
        }

        void DrawSorting(Rect a)
        {
            if (_round >= _sortQueue.Count) return;
            var item = _sortQueue[_round];
            Ui.Label(new Rect(a.x, a.y + 30, a.width, 50), item.name.Value, 32, TextAnchor.MiddleCenter, Ui.Text, true);
            for (int i = 0; i < Bins.Length; i++)
            {
                var b = new Rect(a.x + i * (a.width / 3f) + 8, a.y + 150, a.width / 3f - 16, 120);
                if (Ui.Button(b, Bins[i].Value))
                {
                    if (i == item.bin) { _sortRight++; Root.Audio.Click(); } else Root.Audio.Error();
                    _round++;
                    if (_round >= _sortQueue.Count) Finish(_sortRight / (float)_sortQueue.Count * Mathf.Clamp01(1.4f - _time / 30f));
                    return;
                }
                Ui.Rect(new Rect(b.x, b.yMax - 8, b.width, 8), i == 0 ? new Color(0.95f, 0.85f, 0.2f) : i == 1 ? new Color(0.2f, 0.5f, 0.95f) : new Color(0.3f, 0.8f, 0.35f));
            }
            Ui.Label(new Rect(a.x, a.yMax - 30, a.width, 30), $"{_round + 1}/{_sortQueue.Count}", 17, TextAnchor.MiddleRight, Ui.Dim);
        }

        // ------------------------------------------------------------------ rhythm

        readonly List<float> _beats = new List<float>();
        int _beatIndex, _beatHits;
        const float BeatTravel = 1.6f;

        void SetupRhythm()
        {
            float t = 1.5f;
            float step = Mathf.Max(0.35f, 0.62f - _level * 0.05f);
            for (int i = 0; i < 14; i++) { _beats.Add(t); t += step * (_rng.Next(4) == 0 ? 2f : 1f); }
        }

        void UpdateRhythm(float dt)
        {
            if (_beatIndex < _beats.Count && _time > _beats[_beatIndex] + 0.22f) _beatIndex++; // missed
            if (Action && _beatIndex < _beats.Count)
            {
                float off = Mathf.Abs(_time - _beats[_beatIndex]);
                if (off < 0.18f) { _beatHits++; _beatIndex++; Root.Audio.Click(); }
            }
            if (_beatIndex >= _beats.Count && _beats.Count > 0 && _time > _beats[_beats.Count - 1] + 0.4f) Finish(_beatHits / (float)_beats.Count * 1.1f);
        }

        void DrawRhythm(Rect a)
        {
            float lineX = a.x + 120;
            Ui.Rect(new Rect(lineX - 3, a.y + 40, 6, 160), Ui.Accent);
            for (int i = _beatIndex; i < _beats.Count; i++)
            {
                float dtBeat = _beats[i] - _time;
                if (dtBeat > BeatTravel) break;
                float x = lineX + dtBeat / BeatTravel * (a.width - 160);
                Ui.Dot(new Vector2(x, a.y + 120), 22f, new Color(0.55f, 0.35f, 0.95f));
            }
            Ui.Label(new Rect(a.x, a.y + 230, a.width, 30), Hud.Key(Loc.T("Space when the beat hits the line", "Spațiu când bătaia atinge linia"), Loc.T("A when the beat hits the line", "A când bătaia atinge linia")) + $" · {_beatHits}", 18, TextAnchor.MiddleCenter, Ui.Dim);
        }
    }
}
