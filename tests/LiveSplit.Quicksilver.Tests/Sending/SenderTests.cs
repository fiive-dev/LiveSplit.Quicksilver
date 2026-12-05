using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using LiveSplit.Quicksilver.Sending;
using NUnit.Framework;

namespace LiveSplit.Quicksilver.Tests.Sending
{
    public class SenderTests
    {
        private sealed class FakeSite : ILinesClient
        {
            public readonly List<string> Sent = new List<string>();
            public readonly Queue<int> Statuses = new Queue<int>();

            public Answer Post(string json)
            {
                Sent.Add(json);
                return new Answer { Status = Statuses.Count > 0 ? Statuses.Dequeue() : 200, Body = "{}" };
            }
        }

        private string path;
        private int tick;

        [SetUp]
        public void SetUp()
        {
            path = Path.GetTempFileName();
            tick = 0;
        }

        [TearDown]
        public void TearDown() => File.Delete(path);

        private void Write(params string[] messages)
        {
            var text = new StringBuilder();
            foreach (var m in messages)
            {
                tick++;
                text.Append(m == "OPEN"
                    ? $"2026/11/20 10:00:{tick:00} ***** LOG FILE OPENING *****\r\n"
                    : $"2026/11/20 10:00:{tick:00} {1000 + tick} 1a [INFO Client 1] {m}\r\n");
            }
            File.AppendAllText(path, text.ToString(), new UTF8Encoding(false));
        }

        private const string Agent = "[HTTP2] User agent: PoE release/tags/3.26.0 SteamWindows x64";
        private static string Load(string area) => $"Generating level 1 area \"{area}\" with seed 1";

        [Test]
        public void A_session_already_in_the_log_at_start_is_sent_only_once_it_grows()
        {
            Write("OPEN", Agent, Load("1_1_1"), ": Ruby_Runner (Witch) is now level 2");
            var log = new LiveLog(path);
            var site = new FakeSite();
            var sender = new Sender(site, 360);
            log.CatchUp();
            sender.Start(log);

            sender.Send(log, false);
            Assert.That(site.Sent, Is.Empty);

            Write(Load("1_1_2"));
            log.CatchUp();
            sender.Send(log, false);
            Assert.That(site.Sent, Has.Count.EqualTo(1));
            Assert.That(site.Sent[0], Does.Contain("\"text\":\"2026/11/20 10:00:01 ***** LOG FILE OPENING *****\\n"));
            Assert.That(site.Sent[0], Does.Contain("\"utcOffsetMinutes\":360"));
        }

        [Test]
        public void After_the_first_send_only_new_lines_go_from_five_before_the_last_zone_load()
        {
            var log = new LiveLog(path);
            var site = new FakeSite();
            var sender = new Sender(site, 0);
            log.CatchUp();
            sender.Start(log);
            Write("OPEN", Agent, Load("1_1_1"), ": Ruby_Runner (Witch) is now level 2", "a", "b", "c", "d", "e", "f");
            log.CatchUp();
            sender.Send(log, false);
            var firstPrint = Sender.Fingerprint(log.Current.Text);

            Write(Load("1_1_2"), "g");
            log.CatchUp();
            sender.Send(log, false);

            Assert.That(site.Sent, Has.Count.EqualTo(2));
            Assert.That(site.Sent[1], Does.StartWith("{\"extends\":\"" + firstPrint + "\",\"lines\":\"2026/11/20 10:00:01 ***** LOG FILE OPENING"));
            Assert.That(site.Sent[1], Does.Contain("[INFO Client 1] g\\n\""));
            Assert.That(site.Sent[1], Does.Contain("\"fingerprint\":\"" + Sender.Fingerprint(log.Current.Text) + "\""));
        }

        [Test]
        public void When_the_site_doesnt_hold_the_session_it_goes_whole()
        {
            var log = new LiveLog(path);
            var site = new FakeSite();
            var sender = new Sender(site, 0);
            log.CatchUp();
            sender.Start(log);
            Write("OPEN", Agent, Load("1_1_1"));
            log.CatchUp();
            sender.Send(log, false);
            Write(Load("1_1_2"));
            log.CatchUp();
            site.Statuses.Enqueue(409);
            sender.Send(log, false);

            Assert.That(site.Sent, Has.Count.EqualTo(3));
            Assert.That(site.Sent[1], Does.StartWith("{\"extends\""));
            Assert.That(site.Sent[2], Does.StartWith("{\"text\""));
        }

        [Test]
        public void A_reset_with_nothing_new_still_says_the_run_ended()
        {
            var log = new LiveLog(path);
            var site = new FakeSite();
            var sender = new Sender(site, 0);
            log.CatchUp();
            sender.Start(log);
            Write("OPEN", Agent, Load("1_1_1"));
            log.CatchUp();
            sender.Send(log, false);
            sender.Send(log, true);

            Assert.That(site.Sent[1], Is.EqualTo("{\"extends\":\"" + Sender.Fingerprint(log.Current.Text) + "\",\"fingerprint\":\"" +
                                               Sender.Fingerprint(log.Current.Text) + "\",\"ended\":true}"));
        }

        [Test]
        public void Chat_and_other_players_names_never_leave_the_PC()
        {
            var log = new LiveLog(path);
            var site = new FakeSite();
            var sender = new Sender(site, 0);
            log.CatchUp();
            sender.Start(log);
            Write("OPEN", Agent, Load("1_1_2"), "#Some_Friend: secret", "@From Some_Friend: whisper", ": Some_Friend has joined the area.",
                ": Some_Friend (Ranger) is now level 9");
            log.CatchUp();
            sender.Send(log, false);

            var sent = string.Join("\n", site.Sent);
            Assert.That(sent, Does.Not.Contain("secret").And.Not.Contain("whisper"));
            Assert.That(sent, Does.Contain(": player-1 has joined the area."));
            // The party member's real name goes beside the text, for the runner only, as on the upload page.
            Assert.That(sent, Does.Contain("\"party\":{\"player-1\":\"Some_Friend\"}"));
        }

        [Test]
        public void Site_deny_rules_only_remove_lines()
        {
            var deny = Site.Compile(new[] { "^Some new private line" });
            var log = new LiveLog(path, deny);
            var site = new FakeSite();
            var sender = new Sender(site, 0);
            log.CatchUp();
            sender.Start(log);
            Write("OPEN", Agent, Load("1_1_1"), "Some new private line about someone", "A normal line");
            log.CatchUp();
            sender.Send(log, false);

            Assert.That(site.Sent[0], Does.Not.Contain("Some new private line"));
            Assert.That(site.Sent[0], Does.Contain("A normal line"));
        }

        [Test]
        public void A_refused_session_is_not_sent_again_at_every_split()
        {
            var log = new LiveLog(path);
            var site = new FakeSite();
            var sender = new Sender(site, 0);
            log.CatchUp();
            sender.Start(log);
            Write("OPEN", Agent, Load("1_1_1"));
            log.CatchUp();
            site.Statuses.Enqueue(413);
            sender.Send(log, false);
            Write(Load("1_1_2"));
            log.CatchUp();
            sender.Send(log, false);
            sender.Send(log, true);

            Assert.That(site.Sent, Has.Count.EqualTo(1));
            Assert.That(sender.LastResult, Does.StartWith("Couldn't upload (413)"));
        }

        [Test]
        public void After_a_restart_a_held_session_goes_on_with_new_lines_only()
        {
            var state = Path.GetTempFileName();
            try
            {
                Write("OPEN", Agent, Load("1_1_1"), "a");
                var first = new LiveLog(path);
                var site = new FakeSite();
                var sender = new Sender(site, 0) { StateFile = state };
                first.CatchUp();
                sender.Start(first);
                Write(Load("1_1_2"));
                first.CatchUp();
                sender.Send(first, false);
                Assert.That(site.Sent[0], Does.StartWith("{\"text\""));

                // LiveSplit closed and opened again; the game played on.
                Write(Load("1_1_3"));
                var again = new LiveLog(path);
                var restarted = new Sender(site, 0) { StateFile = state };
                again.CatchUp();
                restarted.Start(again);
                Write(Load("1_1_4"));
                again.CatchUp();
                restarted.Send(again, false);

                Assert.That(site.Sent, Has.Count.EqualTo(2));
                Assert.That(site.Sent[1], Does.StartWith("{\"extends\":\"" + Sender.Fingerprint(first.Current.Text) + "\""));
            }
            finally
            {
                File.Delete(state);
            }
        }

        [Test]
        public void A_denied_line_takes_its_party_name_with_it()
        {
            var deny = Site.Compile(new[] { "has been slain" });
            var log = new LiveLog(path, deny);
            var site = new FakeSite();
            var sender = new Sender(site, 0);
            log.CatchUp();
            sender.Start(log);
            Write("OPEN", Agent, Load("1_1_2"), ": Some_Friend has been slain.");
            log.CatchUp();
            sender.Send(log, false);

            Assert.That(site.Sent[0], Does.Not.Contain("Some_Friend"));
        }

        [Test]
        public void A_site_rule_dotnet_cant_read_stops_every_line()
        {
            var deny = Site.Compile(new[] { "(?<unclosed" });
            Assert.That(deny("A normal line"), Is.True);
        }

        [Test]
        public void Deny_rules_are_read_from_the_sites_answer()
        {
            Assert.That(Json.Rules("{\"version\":1,\"rules\":[\"^a\\\\]b\",\"c\\\"d\"]}"), Is.EqualTo(new[] { "^a\\]b", "c\"d" }));
            Assert.That(Json.Rules("{\"version\":1,\"rules\":[]}"), Is.Empty);
        }
    }
}
