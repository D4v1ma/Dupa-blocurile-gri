using System;
using System.Globalization;
using Brasov.Sim;

namespace Brasov.Content
{
    /// <summary>
    /// Applies dialogue actions to a save game: money, items, contacts, relationships, the story path,
    /// bills and gang respect. Actions the core cannot perform (offering a job, calling a taxi, marking
    /// the map...) are forwarded through <see cref="GameAction"/> to the Unity layer.
    /// </summary>
    public sealed class GameHost : IDialogueHost
    {
        public readonly SaveGame save;
        readonly Func<GameTime> _clock;

        /// <summary>Actions for the game layer, e.g. "offer:courier", "taxi:call", "mark:sites", "emergency:police".</summary>
        public event Action<string> GameAction;
        /// <summary>Player-facing feedback ("+200 lei", "New contact: Ioana").</summary>
        public event Action<LocText> Toast;

        public GameHost(SaveGame save, Func<GameTime> clock = null)
        {
            this.save = save;
            _clock = clock ?? (() => save.time);
        }

        GameTime Now => _clock();

        public bool DarkContent => save.darkContent;
        public bool HasFlag(string flag) => save.story.HasFlag(flag);
        public void SetFlag(string flag, bool value) => save.story.SetFlag(flag, value);
        public long Money => save.wallet.Total;
        public bool HasItem(string id, int count) => save.inventory.Has(id, count);
        public int Relationship(string npc) => save.story.Relationship(npc);

        static int Amount(string s)
        {
            int.TryParse(s.Trim().TrimStart('+'), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v);
            return v;
        }

        public void Execute(string action)
        {
            if (string.IsNullOrEmpty(action)) return;
            var parts = action.Split(':');
            string verb = parts[0];
            switch (verb)
            {
                case "money" when parts.Length >= 2:
                {
                    int n = Amount(parts[1]);
                    if (n > 0)
                    {
                        save.wallet.Earn(n, new LocText("Payment", "Plată"), MoneyCategory.Gift, Now, true);
                        Toast?.Invoke(new LocText("+" + Loc.Lei(n), "+" + Loc.Lei(n)));
                    }
                    else if (n < 0) save.wallet.Pay(-n, new LocText("Payment", "Plată"), MoneyCategory.Other, Now, true);
                    return;
                }
                case "give" when parts.Length >= 2:
                {
                    var item = ItemCatalog.Get(parts[1]);
                    if (item != null && !item.legal && !save.darkContent) return;
                    save.inventory.Add(parts[1], parts.Length >= 3 ? Math.Max(1, Amount(parts[2])) : 1);
                    if (item != null) Toast?.Invoke(LocText.Concat(new LocText("Received: ", "Ai primit: "), item.name));
                    return;
                }
                case "take" when parts.Length >= 2:
                    save.inventory.Remove(parts[1], parts.Length >= 3 ? Math.Max(1, Amount(parts[2])) : 1);
                    return;
                case "unlock" when parts.Length >= 2:
                {
                    var c = ContactBook.Get(parts[1]);
                    if (c != null && c.darkOnly && !save.darkContent) return;
                    if (save.phone.AddContact(parts[1]) && c != null)
                        Toast?.Invoke(LocText.Concat(new LocText("New contact: ", "Contact nou: "), new LocText(c.name, c.name)));
                    return;
                }
                case "rel" when parts.Length >= 3:
                    save.story.AdjustRelationship(parts[1], Amount(parts[2]));
                    return;
                case "path" when parts.Length >= 2:
                    save.story.SetPath(parts[1] == "dark" ? StoryPath.Dark : StoryPath.Legit, save.darkContent);
                    return;
                case "bill" when parts.Length >= 3:
                {
                    var now = Now;
                    var type = parts[1] == "maintenance" ? BillType.Maintenance : parts[1] == "fine" ? BillType.Fine : BillType.Utilities;
                    int amount = Amount(parts[2]);
                    save.wallet.bills.Add(new Bill
                    {
                        id = parts[1] + "_" + now.day + "_" + save.wallet.bills.Count, type = type, amount = amount, dueDay = now.day + 14,
                        description = type == BillType.Maintenance ? new LocText("Maintenance (owed by your grandmother)", "Întreținere (restanța bunicii)") : new LocText("Bill", "Factură"),
                    });
                    return;
                }
                case "respect" when parts.Length >= 3:
                {
                    if (!save.darkContent) return;
                    GangId g = parts[1] == "haita" ? GangId.Haita : parts[1] == "corbii" ? GangId.Corbii : GangId.Garaje;
                    save.crime.AddRespect(g, Amount(parts[2]));
                    return;
                }
                default:
                    GameAction?.Invoke(action);
                    return;
            }
        }
    }
}
