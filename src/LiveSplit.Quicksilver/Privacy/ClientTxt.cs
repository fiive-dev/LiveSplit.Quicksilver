using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace LiveSplit.Quicksilver.Privacy
{
    /// <summary>One timestamped Client.txt line, split into its columns.</summary>
    internal sealed class LogLine
    {
        public string Clock;
        public string Level;
        public string Message;
    }

    /// <summary>
    /// Reading Client.txt lines, copied from quicksilver's src/lib/core/clientTxt.ts. Patterns use
    /// [0-9] and ASCII classes where JavaScript's \d, \w and \b are ASCII-only and .NET's are not.
    /// </summary>
    internal static class ClientTxt
    {
        /// <summary>JavaScript's \S: .NET's \S differs on U+0085 and U+FEFF.</summary>
        public const string NotSpace = "[^\t\n\v\f\r \u00a0\u1680\u2000-\u200a\u2028\u2029\u202f\u205f\u3000\ufeff]";

        /// <summary>A pattern written with \S, read as JavaScript reads it.</summary>
        public static Regex Js(string pattern, RegexOptions options = RegexOptions.None)
        {
            return new Regex(pattern.Replace(@"\S", NotSpace), options | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        }

        private static readonly Regex Line = Js(@"^([0-9]{4}/[0-9][0-9]/[0-9][0-9] [0-9][0-9]:[0-9][0-9]:[0-9][0-9]) ([0-9]+) [0-9a-f]+ \[([A-Za-z0-9_]+) Client [0-9]+\] ([^\r\n\u2028\u2029]*)$");

        private static readonly Regex Opening = Js(@"^([0-9]{4}/[0-9][0-9]/[0-9][0-9] [0-9][0-9]:[0-9][0-9]:[0-9][0-9]) \*{5} LOG FILE OPENING \*{5}$");

        private static readonly Regex UserAgentLine = Js(@"^\[HTTP2\] User agent: PoE (release|poe2_production)/tags/(\S+)");

        private static readonly Regex ZoneLoadLine = Js("^Generating level ([0-9]+) area \"([^\"]+)\"");

        public static readonly Regex LevelUp = Js(@"^: (\S+) \(([^)]+)\) is now level ([0-9]+)$");

        public static readonly Regex Slain = Js(@"^: (\S+) (has been slain\.|has committed suicide\.)$");

        public static readonly Regex JoinedLeft = Js(@"^: (\S+) (has joined the area\.|has left the area\.)$");

        public static readonly Regex Login = Js(@"^Async connecting to ([a-z]+)[0-9]*\.login\.pathofexile2?\.com");

        public static LogLine ParseLine(string line)
        {
            var m = Line.Match(line);
            if (!m.Success) return null;
            return new LogLine { Clock = m.Groups[1].Value, Level = m.Groups[3].Value, Message = m.Groups[4].Value };
        }

        /// <summary>The clock time of a LOG FILE OPENING line, or null.</summary>
        public static string SessionOpening(string line)
        {
            var m = Opening.Match(line);
            return m.Success ? m.Groups[1].Value : null;
        }

        /// <summary>A raw line as quicksilver reads it: no CR at the end, no stray NUL bytes (seen after crashes).</summary>
        public static string Clean(string raw)
        {
            if (raw.EndsWith("\r", StringComparison.Ordinal)) raw = raw.Substring(0, raw.Length - 1);
            if (raw.IndexOf('\0') >= 0) raw = raw.Replace("\0", "");
            return raw;
        }

        /// <summary>Each line of the text, cleaned, the way quicksilver's eachLine splits it.</summary>
        public static IEnumerable<string> EachLine(string text)
        {
            int start = 0;
            while (start < text.Length)
            {
                int end = text.IndexOf('\n', start);
                if (end == -1) end = text.Length;
                yield return Clean(text.Substring(start, end - start));
                start = end + 1;
            }
        }

        public static bool TryUserAgent(string message, out string game, out string patch)
        {
            game = null;
            patch = null;
            var m = UserAgentLine.Match(message);
            if (!m.Success) return false;
            game = m.Groups[1].Value == "release" ? "poe1" : "poe2";
            patch = CanonicalPatch(game, m.Groups[2].Value);
            return true;
        }

        /// <summary>PoE2 tagged early access builds 4.n (4.3.0 is 0.3), so 4. reads as 0.</summary>
        public static string CanonicalPatch(string game, string patch)
        {
            if (game == "poe2" && patch != null && patch.StartsWith("4.", StringComparison.Ordinal)) return "0." + patch.Substring(2);
            return patch;
        }

        public static bool TryZoneLoad(string message, out string areaId, out int areaLevel)
        {
            areaId = null;
            areaLevel = 0;
            var m = ZoneLoadLine.Match(message);
            if (!m.Success) return false;
            areaId = m.Groups[2].Value;
            areaLevel = ParseNumber(m.Groups[1].Value);
            return true;
        }

        /// <summary>Like JavaScript's Number() on a run of digits; huge values only need to compare unequal to small ones.</summary>
        public static int ParseNumber(string digits)
        {
            int value;
            return int.TryParse(digits, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out value) ? value : int.MaxValue;
        }

        private static readonly Regex Poe2Area = Js(@"^(C_)?G[0-9]|^G_");
        private static readonly Regex Poe1Area = Js(@"^[0-9]_[0-9]+_");

        /// <summary>Fallback game detection from an area id, for sessions without a user-agent line.</summary>
        public static string GameFromAreaId(string areaId)
        {
            if (Poe2Area.IsMatch(areaId)) return "poe2";
            if (Poe1Area.IsMatch(areaId)) return "poe1";
            return null;
        }

        /// <summary>A zone load that may be a fresh character's first: the campaign start at area level 1.</summary>
        public static bool IsCampaignStart(string areaId, int areaLevel, string game)
        {
            if (areaLevel != 1) return false;
            if (game == "poe1") return areaId == "1_1_1";
            if (game == "poe2") return areaId == "G1_1";
            return areaId == "1_1_1" || areaId == "G1_1";
        }

        public static bool IsFreshLevel(string level) => ParseNumber(level) == 2;
    }

    /// <summary>The game and patch of one game session, read line by line (quicksilver's SessionGame).</summary>
    internal sealed class SessionGame
    {
        private string agentGame;
        private string agentPatch;
        private string areaGame;

        public void Read(string message)
        {
            if (agentGame == null)
            {
                string game, patch;
                if (ClientTxt.TryUserAgent(message, out game, out patch))
                {
                    agentGame = game;
                    agentPatch = patch;
                }
            }
            if (areaGame == null)
            {
                string areaId;
                int level;
                if (ClientTxt.TryZoneLoad(message, out areaId, out level)) areaGame = ClientTxt.GameFromAreaId(areaId);
            }
        }

        public string Game => agentGame ?? areaGame;

        public string Patch => agentPatch;
    }
}
