using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using LiveSplit.Quicksilver.Privacy;
using NUnit.Framework;

namespace LiveSplit.Quicksilver.Tests.Privacy
{
    /// <summary>
    /// The component must strip exactly what quicksilver's upload page strips. expected.txt is the
    /// upload page's own output (slim in quicksilver's src/lib/core/slim.ts) for cases.txt, so these
    /// tests fail when the two disagree. Regenerate expected.txt from quicksilver when its rules change.
    /// </summary>
    public class SlimmerTests
    {
        private static string Fixture(string name)
        {
            var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "Privacy", name);
            return File.ReadAllText(path, new UTF8Encoding(false)).Replace("\r\n", "\n");
        }

        private static string Render(IEnumerable<SlimSession> sessions)
        {
            var output = new StringBuilder();
            foreach (var s in sessions)
            {
                output.Append("=== session ").Append(s.FirstClock).Append(" to ").Append(s.LastClock).Append('\n');
                foreach (var key in s.Party.Keys.OrderBy(k => k, System.StringComparer.Ordinal))
                {
                    output.Append("=== party ").Append(key).Append(' ').Append(s.Party[key]).Append('\n');
                }
                output.Append(s.Text);
            }
            return output.ToString();
        }

        [Test]
        public void Matches_the_upload_page_on_the_shared_cases()
        {
            Assert.That(Render(Slimmer.Run(Fixture("cases.txt"))), Is.EqualTo(Fixture("expected.txt")));
        }

        /// <summary>
        /// Fed live there is no end of the log to check a rename against, so a renamed character
        /// stays a stand-in (its name goes only in the runner-only party list). Nothing else changes.
        /// </summary>
        [Test]
        public void Lines_fed_one_at_a_time_differ_from_the_whole_log_only_by_hiding_renames()
        {
            var owners = new OwnCharacters { Live = true };
            var slimmer = new Slimmer(owners);
            foreach (var raw in ClientTxt.EachLine(Fixture("cases.txt")))
            {
                owners.Feed(raw);
                slimmer.Feed(raw);
            }
            Assert.That(Render(slimmer.Sessions.Where(s => s.Kept.Count > 0)), Is.EqualTo(Fixture("expected-live.txt")));
        }

        [Test]
        public void Fed_live_a_rename_the_log_later_disproves_never_sends_the_name()
        {
            string Line(int n, string message) => "2026/01/02 10:00:" + n.ToString("00") + " " + n + " 1a [INFO Client 1] " + message;
            var lines = new[]
            {
                "2026/01/02 10:00:00 ***** LOG FILE OPENING *****",
                Line(1, "[HTTP2] User agent: PoE release/tags/3.26.0 SteamWindows x64"),
                Line(2, "Generating level 1 area \"1_1_1\" with seed 1"),
                Line(3, ": Alice_Runner (Witch) is now level 2"),
                Line(4, "Async connecting to tor01.login.pathofexile.com"),
                Line(5, ": Bob_Other (Witch) is now level 3"),
                Line(6, ": Alice_Runner (Witch) is now level 3"),
                Line(7, ": Bob_Other (Witch) is now level 4"),
                Line(8, "Async connecting to tor01.login.pathofexile.com"),
                Line(9, ": Carol_Other (Witch) is now level 4"),
                Line(10, ": Carol_Other has been slain."),
            };
            var owners = new OwnCharacters { Live = true };
            var slimmer = new Slimmer(owners);
            var sent = new StringBuilder();
            foreach (var raw in lines)
            {
                owners.Feed(raw);
                sent.Append(slimmer.Feed(raw)).Append('\n');
            }
            Assert.That(sent.ToString(), Does.Not.Contain("Bob_Other").And.Not.Contain("Carol_Other"));
            Assert.That(sent.ToString(), Does.Contain("Alice_Runner (Witch) is now level 3"));
        }

        [TestCase("2026/01/02 10:00:01 1 1a [INFO Client 1] Na\u0085me: chat", TestName = "Local chat with an odd space in the name is removed")]
        [TestCase("2026/01/02 10:00:01 1 1a [INFO Client 1] #Someone: hi", TestName = "Global chat is removed")]
        [TestCase("2026/01/02 10:00:01 1 1a [INFO Client 1] @From Someone: hi", TestName = "Whispers are removed")]
        [TestCase("2026/01/02 10:00:01 1 1a [INFO Client 1] Someone: hi", TestName = "Local chat by a player is removed")]
        [TestCase("2026/01/02 10:00:01 1 1a [INFO Client 1] Guild message of the day changed", TestName = "Guild lines are removed")]
        [TestCase("2026/01/02 10:00:01 1 1a [INFO Client 1] Reading C:\\Users\\Someone\\x.ini", TestName = "Windows user paths are removed")]
        public void Private_lines_are_never_sent(string raw)
        {
            var slimmer = new Slimmer(new OwnCharacters());
            Assert.That(slimmer.Feed(raw), Is.Null);
        }

        [Test]
        public void New_kinds_of_lines_are_sent_by_default()
        {
            var slimmer = new Slimmer(new OwnCharacters());
            const string raw = "2026/01/02 10:00:01 1 1a [INFO Client 1] [SOMETHING NEW] a line type nobody has seen";
            Assert.That(slimmer.Feed(raw), Is.EqualTo(raw));
        }
    }
}
