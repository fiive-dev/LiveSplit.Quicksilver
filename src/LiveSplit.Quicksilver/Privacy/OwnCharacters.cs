using System.Collections.Generic;
using System.Linq;

namespace LiveSplit.Quicksilver.Privacy
{
    /// <summary>
    /// The runner's own characters, whose names stay as they are: quicksilver's ownCharacters in
    /// src/lib/core/slim.ts, fed one line at a time. A name that starts a fresh character (campaign
    /// start, then a level-up to 2 before the next load) is own from the game session that created it.
    /// A renamed character (quicksilver #482) is own too, unless the old name shows up again later,
    /// which means the new name was a party member's after all.
    /// </summary>
    internal sealed class OwnCharacters
    {
        private sealed class Rename
        {
            public string Name;
            public string From;
            public int At;
        }

        private sealed class Last
        {
            public string Name;
            public int Level;
            public string ClassName;
        }

        private readonly Dictionary<string, int> own = new Dictionary<string, int>();
        private readonly List<Rename> renames = new List<Rename>();
        private readonly Dictionary<string, int> lastSign = new Dictionary<string, int>();
        private SessionGame game = new SessionGame();
        private int session = -1;
        private bool awaiting;
        private Last last;
        private int index;
        private bool afterLogin;
        private HashSet<string> died = new HashSet<string>();
        private HashSet<string> joined = new HashSet<string>();

        /// <summary>
        /// Remove a renamed name as soon as its old name signs again, rather than at the end of the
        /// log as quicksilver does. Used when lines arrive live, where there is no end to wait for.
        /// </summary>
        public bool Live { get; set; }

        /// <summary>The game session (counted from 0) a name became own in, or null when it isn't own.</summary>
        public int? CreatedIn(string name)
        {
            int created;
            return own.TryGetValue(name, out created) ? created : (int?)null;
        }

        public IEnumerable<string> Names => own.Keys;

        /// <summary>Takes one cleaned raw line.</summary>
        public void Feed(string raw)
        {
            index++;
            if (ClientTxt.SessionOpening(raw) != null)
            {
                session++;
                game = new SessionGame();
                awaiting = false;
                afterLogin = true;
                died = new HashSet<string>();
                joined = new HashSet<string>();
                return;
            }
            var line = ClientTxt.ParseLine(raw);
            if (line == null) return;
            if (session < 0) session = 0;
            var message = line.Message;
            game.Read(message);

            string areaId;
            int areaLevel;
            if (ClientTxt.TryZoneLoad(message, out areaId, out areaLevel))
            {
                awaiting = ClientTxt.IsCampaignStart(areaId, areaLevel, game.Game);
                return;
            }
            if (ClientTxt.Login.IsMatch(message))
            {
                afterLogin = true;
                died = new HashSet<string>();
                return;
            }
            var joinedOrLeft = ClientTxt.JoinedLeft.Match(message);
            if (joinedOrLeft.Success)
            {
                if (joinedOrLeft.Groups[2].Value.StartsWith("has joined", System.StringComparison.Ordinal)) joined.Add(joinedOrLeft.Groups[1].Value);
                return;
            }
            var up = ClientTxt.LevelUp.Match(message);
            if (awaiting && up.Success && ClientTxt.IsFreshLevel(up.Groups[3].Value))
            {
                var name = up.Groups[1].Value;
                if (!own.ContainsKey(name)) own[name] = session;
                awaiting = false;
                last = new Last { Name = name, Level = ClientTxt.ParseNumber(up.Groups[3].Value), ClassName = up.Groups[2].Value };
                Sign(name);
                afterLogin = false;
                return;
            }
            if (up.Success)
            {
                var name = up.Groups[1].Value;
                int level = ClientTxt.ParseNumber(up.Groups[3].Value);
                bool renamed =
                    afterLogin &&
                    died.All(n => n == name) &&
                    !own.ContainsKey(name) &&
                    !joined.Contains(name) &&
                    last != null &&
                    level == last.Level + 1 &&
                    Knowledge.SameClass(up.Groups[2].Value, last.ClassName, game.Game);
                if (renamed)
                {
                    own[name] = session;
                    renames.Add(new Rename { Name = name, From = last.Name, At = index });
                }
                if (own.ContainsKey(name)) last = new Last { Name = name, Level = level, ClassName = up.Groups[2].Value };
                Sign(name);
                afterLogin = false;
            }
            else
            {
                var slain = ClientTxt.Slain.Match(message);
                if (slain.Success)
                {
                    died.Add(slain.Groups[1].Value);
                    Sign(slain.Groups[1].Value);
                }
            }
        }

        private void Sign(string name)
        {
            lastSign[name] = index;
            if (Live) Finish();
        }

        /// <summary>
        /// A renamed character never shows its old name again: when the old name levels up or dies after
        /// the rename, the name taken for it was someone else's and stays hidden.
        /// </summary>
        public void Finish()
        {
            foreach (var r in renames)
            {
                int at;
                if (lastSign.TryGetValue(r.From, out at) && at > r.At) own.Remove(r.Name);
            }
        }
    }
}
