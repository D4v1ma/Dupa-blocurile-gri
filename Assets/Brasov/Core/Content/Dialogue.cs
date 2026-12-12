using System;
using System.Collections.Generic;
using System.Globalization;

namespace Brasov.Content
{
    public sealed class DialogueChoice
    {
        public LocText text;
        /// <summary>Node to go to; null ends the conversation.</summary>
        public string next;
        public string[] actions = new string[0];
        /// <summary>Shown only when this condition holds (see <see cref="DialogueRunner.Check"/>).</summary>
        public string condition;
    }

    public sealed class DialogueNode
    {
        public string id;
        /// <summary>NPC id, "player" or "narrator".</summary>
        public string speaker;
        public LocText text;
        public string next;
        public List<DialogueChoice> choices = new List<DialogueChoice>();
        /// <summary>Run when the node is shown.</summary>
        public string[] actions = new string[0];
        /// <summary>If set and false, the node is skipped and the conversation continues at <see cref="elseNext"/> (or <see cref="next"/>).</summary>
        public string condition;
        public string elseNext;
        internal bool closed;
    }

    public sealed class DialogueTree
    {
        public string id;
        public string start;
        /// <summary>Played as a phone call instead of face to face.</summary>
        public bool isCall;
        public Dictionary<string, DialogueNode> nodes = new Dictionary<string, DialogueNode>();

        public DialogueNode Node(string id) => id != null && nodes.TryGetValue(id, out var n) ? n : null;

        /// <summary>Every speaker in the tree (for loading portraits and voices).</summary>
        public HashSet<string> Speakers()
        {
            var s = new HashSet<string>();
            foreach (var n in nodes.Values) if (n.speaker != null) s.Add(n.speaker);
            return s;
        }

        /// <summary>Returns the ids of nodes and choices that point to missing nodes (for tests).</summary>
        public List<string> BrokenLinks()
        {
            var res = new List<string>();
            if (Node(start) == null) res.Add(id + ":start->" + start);
            foreach (var n in nodes.Values)
            {
                if (n.next != null && Node(n.next) == null) res.Add(id + ":" + n.id + "->" + n.next);
                if (n.elseNext != null && Node(n.elseNext) == null) res.Add(id + ":" + n.id + "/else->" + n.elseNext);
                foreach (var c in n.choices)
                    if (c.next != null && Node(c.next) == null) res.Add(id + ":" + n.id + "/choice->" + c.next);
            }
            return res;
        }
    }

    /// <summary>What a conversation can read and change in the game.</summary>
    public interface IDialogueHost
    {
        bool DarkContent { get; }
        bool HasFlag(string flag);
        void SetFlag(string flag, bool value);
        long Money { get; }
        bool HasItem(string id, int count);
        int Relationship(string npc);
        /// <summary>Game-specific actions such as "money:+200", "give:item", "path:legit", "unlock:contact", "rel:gica:+5".</summary>
        void Execute(string action);
    }

    /// <summary>Steps through a <see cref="DialogueTree"/>.</summary>
    public sealed class DialogueRunner
    {
        public readonly DialogueTree Tree;
        readonly IDialogueHost _host;
        public DialogueNode Current { get; private set; }
        public bool Finished { get; private set; }
        public readonly List<DialogueChoice> Choices = new List<DialogueChoice>();
        /// <summary>Every action executed, in order (useful for logs and tests).</summary>
        public readonly List<string> Executed = new List<string>();

        public event Action<DialogueNode> NodeShown;
        public event Action Ended;

        public DialogueRunner(DialogueTree tree, IDialogueHost host)
        {
            Tree = tree;
            _host = host;
        }

        public void Start() => Enter(Tree.start);

        /// <summary>Advances a node without choices.</summary>
        public void Continue()
        {
            if (Finished || Current == null) return;
            if (Choices.Count > 0) return;
            Enter(Current.next);
        }

        public void Choose(int index)
        {
            if (Finished || index < 0 || index >= Choices.Count) return;
            var c = Choices[index];
            foreach (var a in c.actions) Run(a);
            Enter(c.next);
        }

        void Enter(string id)
        {
            int guard = 0;
            while (true)
            {
                var n = Tree.Node(id);
                if (n == null || ++guard > 64) { Finish(); return; }
                if (!Check(n.condition)) { id = n.elseNext ?? n.next; continue; }
                Current = n;
                foreach (var a in n.actions) Run(a);
                Choices.Clear();
                foreach (var c in n.choices)
                    if (Check(c.condition)) Choices.Add(c);
                NodeShown?.Invoke(n);
                return;
            }
        }

        void Finish()
        {
            if (Finished) return;
            Finished = true;
            Current = null;
            Choices.Clear();
            Ended?.Invoke();
        }

        void Run(string action)
        {
            if (string.IsNullOrEmpty(action)) return;
            Executed.Add(action);
            if (action.StartsWith("set:", StringComparison.Ordinal)) _host.SetFlag(action.Substring(4), true);
            else if (action.StartsWith("clear:", StringComparison.Ordinal)) _host.SetFlag(action.Substring(6), false);
            else _host.Execute(action);
        }

        /// <summary>
        /// Conditions: "dark", "flag:x", "money>=N", "item:id", "rel:npc>=N", each optionally negated with "!",
        /// combined with "&amp;" (all must hold). Null or empty is always true.
        /// </summary>
        public bool Check(string condition)
        {
            if (string.IsNullOrEmpty(condition)) return true;
            foreach (var raw in condition.Split('&'))
            {
                var c = raw.Trim();
                bool neg = c.StartsWith("!", StringComparison.Ordinal);
                if (neg) c = c.Substring(1);
                if (Single(c) == neg) return false;
            }
            return true;
        }

        bool Single(string c)
        {
            if (c == "dark") return _host.DarkContent;
            if (c.StartsWith("flag:", StringComparison.Ordinal)) return _host.HasFlag(c.Substring(5));
            if (c.StartsWith("item:", StringComparison.Ordinal)) return _host.HasItem(c.Substring(5), 1);
            if (c.StartsWith("money>=", StringComparison.Ordinal))
                return long.TryParse(c.Substring(7), NumberStyles.Integer, CultureInfo.InvariantCulture, out long m) && _host.Money >= m;
            if (c.StartsWith("rel:", StringComparison.Ordinal))
            {
                int ge = c.IndexOf(">=", StringComparison.Ordinal);
                if (ge < 0) return false;
                string npc = c.Substring(4, ge - 4);
                return int.TryParse(c.Substring(ge + 2), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) && _host.Relationship(npc) >= v;
            }
            return _host.HasFlag(c);
        }
    }

    /// <summary>
    /// Compact authoring of dialogue trees:
    /// <c>Line</c> appends a node and links the previous open node to it; <c>Node</c> starts a named branch;
    /// <c>Opt</c> adds a choice to the last node; <c>Goto</c> and <c>End</c> close the last node.
    /// </summary>
    public sealed class DialogueBuilder
    {
        readonly DialogueTree _t;
        DialogueNode _last;
        int _auto;

        public DialogueBuilder(string id, bool isCall = false)
        {
            _t = new DialogueTree { id = id, isCall = isCall };
        }

        DialogueNode Add(string id, string speaker, string en, string ro, bool link)
        {
            var n = new DialogueNode { id = id, speaker = speaker, text = new LocText(en, ro) };
            if (_t.nodes.ContainsKey(id)) throw new InvalidOperationException($"Dialogue {_t.id}: duplicate node {id}");
            _t.nodes[id] = n;
            if (_t.start == null) _t.start = id;
            if (link && _last != null && !_last.closed && _last.next == null && _last.choices.Count == 0) _last.next = id;
            _last = n;
            return n;
        }

        public DialogueBuilder Line(string speaker, string en, string ro)
        {
            Add("n" + (_auto++), speaker, en, ro, true);
            return this;
        }

        /// <summary>A named node that continues from the previous open node.</summary>
        public DialogueBuilder Then(string id, string speaker, string en, string ro)
        {
            Add(id, speaker, en, ro, true);
            return this;
        }

        /// <summary>A named node that is only reached through a choice or Goto.</summary>
        public DialogueBuilder Node(string id, string speaker, string en, string ro)
        {
            Add(id, speaker, en, ro, false);
            return this;
        }

        public DialogueBuilder Opt(string en, string ro, string next, params string[] actions)
        {
            _last.choices.Add(new DialogueChoice { text = new LocText(en, ro), next = next, actions = actions ?? new string[0] });
            return this;
        }

        public DialogueBuilder OptIf(string condition, string en, string ro, string next, params string[] actions)
        {
            _last.choices.Add(new DialogueChoice { text = new LocText(en, ro), next = next, actions = actions ?? new string[0], condition = condition });
            return this;
        }

        public DialogueBuilder Do(params string[] actions)
        {
            var l = new List<string>(_last.actions);
            l.AddRange(actions);
            _last.actions = l.ToArray();
            return this;
        }

        /// <summary>Shows the last node only when the condition holds; otherwise jumps to <paramref name="elseNode"/> (or continues).</summary>
        public DialogueBuilder If(string condition, string elseNode = null)
        {
            _last.condition = condition;
            _last.elseNext = elseNode;
            return this;
        }

        public DialogueBuilder Goto(string id)
        {
            _last.next = id;
            _last.closed = true;
            return this;
        }

        public DialogueBuilder End()
        {
            _last.next = null;
            _last.closed = true;
            return this;
        }

        public DialogueTree Build() => _t;
    }
}
