using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace LiveSplit.Quicksilver.Privacy
{
    internal sealed class Npc
    {
        public readonly string Game;
        public readonly string Name;
        public readonly string ValidFrom;

        public Npc(string game, string name, string validFrom)
        {
            Game = game;
            Name = name;
            ValidFrom = validFrom;
        }
    }

    internal sealed class Area
    {
        public readonly string Game;
        public readonly string AreaId;
        public readonly bool Prefix;
        public readonly string Kind;
        public readonly string ValidFrom;

        public Area(string game, string areaId, bool prefix, string kind, string validFrom)
        {
            Game = game;
            AreaId = areaId;
            Prefix = prefix;
            Kind = kind;
            ValidFrom = validFrom;
        }
    }

    /// <summary>
    /// Game knowledge the privacy step needs, copied from quicksilver's src/lib/core/knowledge:
    /// which one-word speakers are NPCs, which areas are towns and hideouts, and which
    /// ascendancies belong to which class. The tables are in Knowledge.g.cs.
    /// </summary>
    internal static partial class Knowledge
    {
        // Built on first use: static fields in different parts of a partial class have no set order.
        private static class NpcSets
        {
            public static readonly HashSet<string> Poe1 = new HashSet<string>(Npcs.Where(n => n.Game == "poe1").Select(n => n.Name), StringComparer.Ordinal);
            public static readonly HashSet<string> Poe2 = new HashSet<string>(Npcs.Where(n => n.Game == "poe2").Select(n => n.Name), StringComparer.Ordinal);
            public static readonly HashSet<string> Any = new HashSet<string>(Npcs.Select(n => n.Name), StringComparer.Ordinal);
        }

        /// <summary>The NPCs of a game, or of both when the game isn't known yet.</summary>
        public static HashSet<string> NpcsFor(string game)
        {
            if (game == "poe1") return NpcSets.Poe1;
            if (game == "poe2") return NpcSets.Poe2;
            return NpcSets.Any;
        }

        /// <summary>
        /// The kind of an area as of a patch (quicksilver's lookupArea): of the entries that match and
        /// apply, an exact id beats a prefix, then the latest validFrom wins, ties to the first in table order.
        /// </summary>
        public static string AreaKind(string game, string patch, string areaId)
        {
            Area best = null;
            foreach (var pass in new[] { false, true })
            {
                foreach (var entry in Areas)
                {
                    if (entry.Game != game || entry.Prefix != pass) continue;
                    if (pass ? !areaId.StartsWith(entry.AreaId, StringComparison.Ordinal) : entry.AreaId != areaId) continue;
                    if (!AppliesAt(entry.ValidFrom, patch)) continue;
                    if (best == null || Beats(entry, best)) best = entry;
                }
            }
            return best?.Kind;
        }

        private static bool Beats(Area a, Area b)
        {
            if (a.Prefix != b.Prefix) return !a.Prefix;
            if (b.ValidFrom == null) return a.ValidFrom != null;
            return a.ValidFrom != null && ComparePatch(a.ValidFrom, b.ValidFrom) > 0;
        }

        public static bool AppliesAt(string validFrom, string patch)
        {
            return validFrom == null || (patch != null && ComparePatch(validFrom, patch) <= 0);
        }

        private static readonly Regex PatchPart = new Regex("[0-9]+|[a-zA-Z]+", RegexOptions.CultureInvariant);

        /// <summary>Orders patch tags: 3.25.3 &lt; 3.25.3f &lt; 3.26.0. Numbers as numbers, letters as text.</summary>
        public static int ComparePatch(string a, string b)
        {
            var pa = PatchPart.Matches(a).Cast<Match>().Select(m => m.Value).ToList();
            var pb = PatchPart.Matches(b).Cast<Match>().Select(m => m.Value).ToList();
            for (int i = 0; i < Math.Max(pa.Count, pb.Count); i++)
            {
                if (i >= pa.Count) return -1;
                if (i >= pb.Count) return 1;
                bool nx = pa[i][0] >= '0' && pa[i][0] <= '9';
                bool ny = pb[i][0] >= '0' && pb[i][0] <= '9';
                int c;
                if (nx && ny) c = CompareDigits(pa[i], pb[i]);
                else if (nx) c = -1;
                else if (ny) c = 1;
                else c = string.Compare(pa[i], pb[i], StringComparison.InvariantCulture);
                if (c != 0) return Math.Sign(c);
            }
            return 0;
        }

        /// <summary>Two runs of digits as numbers, of any length.</summary>
        private static int CompareDigits(string a, string b)
        {
            a = a.TrimStart('0');
            b = b.TrimStart('0');
            return a.Length != b.Length ? a.Length.CompareTo(b.Length) : string.CompareOrdinal(a, b);
        }

        private static readonly Dictionary<string, Dictionary<string, string[]>> Ascendancies = new Dictionary<string, Dictionary<string, string[]>>
        {
            ["poe1"] = new Dictionary<string, string[]>
            {
                ["Marauder"] = new[] { "Juggernaut", "Berserker", "Chieftain" },
                ["Duelist"] = new[] { "Slayer", "Gladiator", "Champion" },
                ["Ranger"] = new[] { "Deadeye", "Raider", "Pathfinder", "Warden" },
                ["Shadow"] = new[] { "Assassin", "Saboteur", "Trickster" },
                ["Witch"] = new[] { "Necromancer", "Occultist", "Elementalist" },
                ["Templar"] = new[] { "Inquisitor", "Hierophant", "Guardian" },
                ["Scion"] = new[] { "Ascendant", "Reliquarian" },
            },
            ["poe2"] = new Dictionary<string, string[]>
            {
                ["Warrior"] = new[] { "Titan", "Warbringer", "Smith of Kitava" },
                ["Sorceress"] = new[] { "Stormweaver", "Chronomancer", "Disciple of Varashta" },
                ["Ranger"] = new[] { "Deadeye", "Pathfinder" },
                ["Huntress"] = new[] { "Amazon", "Ritualist" },
                ["Monk"] = new[] { "Invoker", "Acolyte of Chayula" },
                ["Mercenary"] = new[] { "Witchhunter", "Gemling Legionnaire", "Tactician" },
                ["Witch"] = new[] { "Infernalist", "Blood Mage", "Lich" },
                ["Druid"] = new[] { "Oracle", "Shaman" },
            },
        };

        private static string BaseClass(string name, string game)
        {
            foreach (var g in game != null ? new[] { game } : new[] { "poe1", "poe2" })
            {
                foreach (var pair in Ascendancies[g])
                {
                    if (pair.Value.Contains(name)) return pair.Key;
                }
            }
            return name;
        }

        /// <summary>Two level-up lines could be the same character: the same class, or ascendancies of it.</summary>
        public static bool SameClass(string a, string b, string game) => a == b || BaseClass(a, game) == BaseClass(b, game);
    }
}
