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

        [Test]
        public void Lines_fed_one_at_a_time_come_out_the_same_as_the_whole_log()
        {
            var owners = new OwnCharacters { Live = true };
            var slimmer = new Slimmer(owners);
            foreach (var raw in ClientTxt.EachLine(Fixture("cases.txt")))
            {
                owners.Feed(raw);
                slimmer.Feed(raw);
            }
            Assert.That(Render(slimmer.Sessions.Where(s => s.Kept.Count > 0)), Is.EqualTo(Fixture("expected.txt")));
        }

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
