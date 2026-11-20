using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace LiveSplit.Quicksilver.Privacy
{
    /// <summary>One game session (one launch of the game), slimmed.</summary>
    internal sealed class SlimSession
    {
        public string FirstClock;
        public string LastClock;
        public readonly List<string> Kept = new List<string>();

        /// <summary>
        /// Party members' names by stand-in (player-1 → name). Never part of the text: sent beside it,
        /// and shown only to the runner.
        /// </summary>
        public readonly Dictionary<string, string> Party = new Dictionary<string, string>();

        /// <summary>The slimmed text, LF line endings, as the upload page would send it.</summary>
        public string Text => string.Concat(Kept.Select(l => l + "\n"));
    }

    /// <summary>
    /// The privacy step, the same as the upload page's (quicksilver src/lib/core/slim.ts): a deny list.
    /// Every line is kept except chat, guild lines, other lines naming other players, lines with a
    /// Windows user path, and one-word speakers that aren't known NPCs. IP addresses and AFK
    /// autoreplies are blanked, and other players' names become player-1, player-2, … numbered
    /// afresh in each game session.
    /// </summary>
    internal sealed class Slimmer
    {
        private static readonly Regex SigilChat = ClientTxt.Js("^[#$%&@]");
        private static readonly Regex TaggedSpeaker = ClientTxt.Js(@"^<.*> \S+: ");
        private static readonly Regex OneWordSpeaker = ClientTxt.Js(@"^(\S+): ");
        private static readonly Regex Guild = ClientTxt.Js("^(Joined guild named |Guild )");

        private static readonly Regex[] PlayerNames =
        {
            ClientTxt.Js(@"^: \S+ is not online\.$"),
            ClientTxt.Js("^: Failed to send whisper to "),
            ClientTxt.Js("^Core::OpenVirtualKeyboard called with "),
            ClientTxt.Js(@"^: \S+ has been (added to|removed from) your ignore list\."),
            ClientTxt.Js("^: Unable to add .* to friends list"),
            ClientTxt.Js(@"^: [0-9]+\. \S+ (\(Dead\) )?Level [0-9]+ "),
            ClientTxt.Js(@"^\* \(Dev\): "),
            ClientTxt.Js(@"^: \S+ flips (Heads|Tails)!$"),
        };

        private static readonly Regex Received = ClientTxt.Js("^: (\\S+) (has received .*)$");
        private static readonly Regex UserPath = ClientTxt.Js(@"[A-Za-z]:[\\/]Users[\\/]|/home/|/Users/");
        private static readonly Regex Ipv4 = ClientTxt.Js(@"(?<![A-Za-z0-9_])[0-9]{1,3}\.[0-9]{1,3}\.[0-9]{1,3}\.[0-9]{1,3}(?![A-Za-z0-9_])");

        // Hex groups joined by colons: either with :: or with at least four groups, so clock times
        // (00:01:53) and Core::Name never match.
        private static readonly Regex Ipv6 = ClientTxt.Js(
            "(?<![A-Za-z0-9_:])(?:[0-9a-fA-F]{0,4}(?::[0-9a-fA-F]{0,4})*::[0-9a-fA-F]{0,4}(?::[0-9a-fA-F]{0,4})*|[0-9a-fA-F]{1,4}(?::[0-9a-fA-F]{1,4}){3,7})(?![A-Za-z0-9_:])");

        private static readonly Regex Autoreply = ClientTxt.Js("^(: (?:AFK|DND) mode is now ON\\.) Autoreply \".*\"$");

        private readonly OwnCharacters own;
        private readonly List<SlimSession> sessions = new List<SlimSession>();
        private Dictionary<string, string> standIns = new Dictionary<string, string>();
        private SessionGame game = new SessionGame();
        private SlimSession current;

        // Where the session is now: outside town and hideout, an event names a party member.
        private bool field;

        public Slimmer(OwnCharacters own)
        {
            this.own = own;
        }

        /// <summary>
        /// Extra rules from the site (quicksilver /api/livesplit/deny-rules): a line whose message, as it would be
        /// sent, matches one is not sent. They can only remove lines.
        /// </summary>
        public Func<string, bool> Deny { get; set; }

        /// <summary>Every game session so far, including ones whose lines were all removed.</summary>
        public IReadOnlyList<SlimSession> Sessions => sessions;

        /// <summary>
        /// Takes one cleaned raw line and returns the line to send, or null when it is removed. The
        /// OwnCharacters must have been fed this line (or the whole log) first.
        /// </summary>
        public string Feed(string raw)
        {
            try
            {
                return FeedLine(raw);
            }
            catch (RegexMatchTimeoutException)
            {
                // A line built to make a pattern take too long is not sent.
                return null;
            }
        }

        private string FeedLine(string raw)
        {
            var opening = ClientTxt.SessionOpening(raw);
            if (opening != null)
            {
                current = new SlimSession { FirstClock = opening, LastClock = opening };
                current.Kept.Add(raw);
                sessions.Add(current);
                game = new SessionGame();
                standIns = new Dictionary<string, string>();
                field = false;
                return raw;
            }
            var line = ClientTxt.ParseLine(raw);
            if (line == null) return null;
            if (current == null)
            {
                // A log that doesn't start at a launch (trimmed by hand): the first lines open a session.
                current = new SlimSession { FirstClock = line.Clock, LastClock = line.Clock };
                sessions.Add(current);
                game = new SessionGame();
            }
            current.LastClock = line.Clock;

            var message = line.Message;
            game.Read(message);
            string areaId;
            int areaLevel;
            if (ClientTxt.TryZoneLoad(message, out areaId, out areaLevel))
            {
                var kind = game.Game != null ? Knowledge.AreaKind(game.Game, game.Patch, areaId) : null;
                // Without the game (no user-agent line yet) the table can't tell; an id that looks like a town or hideout is one.
                bool looksTownlike = areaId.IndexOf("hideout", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                     areaId.IndexOf("town", StringComparison.OrdinalIgnoreCase) >= 0;
                field = kind != "town" && kind != "hideout" && kind != "endgameTown" && !looksTownlike;
            }

            if (SigilChat.IsMatch(message)) return null;
            if (Guild.IsMatch(message)) return null;
            if (PlayerNames.Any(p => p.IsMatch(message))) return null;
            if (UserPath.IsMatch(message)) return null;
            if (line.Level == "INFO" && !message.StartsWith(":", StringComparison.Ordinal) && !message.StartsWith("[", StringComparison.Ordinal))
            {
                if (TaggedSpeaker.IsMatch(message)) return null;
                var speaker = OneWordSpeaker.Match(message);
                if (speaker.Success && !Knowledge.NpcsFor(game.Game).Contains(speaker.Groups[1].Value)) return null;
            }

            var auto = Autoreply.Match(message);
            if (auto.Success) message = auto.Groups[1].Value;
            message = Ipv4.Replace(message, "0.0.0.0");
            message = Ipv6.Replace(message, "::");

            pendingParty.Clear();
            message = Replace(ClientTxt.LevelUp, message, m => ": " + Party(m.Groups[1].Value) + " (" + m.Groups[2].Value + ") is now level " + m.Groups[3].Value);
            message = Replace(ClientTxt.Slain, message, m => ": " + Party(m.Groups[1].Value) + " " + m.Groups[2].Value);
            message = Replace(ClientTxt.JoinedLeft, message, m =>
                ": " + (m.Groups[2].Value.StartsWith("has joined", StringComparison.Ordinal) ? Party(m.Groups[1].Value) : StandIn(m.Groups[1].Value)) + " " + m.Groups[2].Value);
            message = Replace(Received, message, m => ": " + StandIn(m.Groups[1].Value) + " " + m.Groups[2].Value);

            if (Deny != null && Deny(message)) return null;
            // A party name is kept only with a line that is sent.
            foreach (var pair in pendingParty) current.Party[pair.Key] = pair.Value;

            var kept = raw.Substring(0, raw.Length - line.Message.Length) + message;
            current.Kept.Add(kept);
            return kept;
        }

        private static string Replace(Regex pattern, string message, Func<Match, string> with)
        {
            var m = pattern.Match(message);
            return m.Success ? message.Substring(0, m.Index) + with(m) + message.Substring(m.Index + m.Length) : message;
        }

        private string StandIn(string name)
        {
            var created = own.CreatedIn(name);
            if (created.HasValue && created.Value <= sessions.Count - 1) return name;
            string s;
            if (!standIns.TryGetValue(name, out s))
            {
                s = "player-" + (standIns.Count + 1);
                standIns[name] = s;
            }
            return s;
        }

        private readonly Dictionary<string, string> pendingParty = new Dictionary<string, string>();

        private string Party(string name)
        {
            var s = StandIn(name);
            if (field && s != name) pendingParty[s] = name;
            return s;
        }

        /// <summary>
        /// The whole log at once, exactly as the upload page slims it: own characters are read from the
        /// whole log first. Sessions whose lines were all removed are left out.
        /// </summary>
        public static List<SlimSession> Run(string text)
        {
            var owners = new OwnCharacters();
            foreach (var raw in ClientTxt.EachLine(text)) owners.Feed(raw);
            owners.Finish();
            var slimmer = new Slimmer(owners);
            foreach (var raw in ClientTxt.EachLine(text)) slimmer.Feed(raw);
            return slimmer.Sessions.Where(s => s.Kept.Count > 0).ToList();
        }
    }
}
