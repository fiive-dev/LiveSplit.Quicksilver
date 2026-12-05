using System.Collections.Generic;
using System.IO;
using System.Text;
using LiveSplit.Quicksilver.Sending;
using NUnit.Framework;

namespace LiveSplit.Quicksilver.Tests.Sending
{
    public class LogFeedsTests
    {
        private sealed class FakeSite : ILinesClient
        {
            public readonly List<string> Sent = new List<string>();

            public Answer Post(string json)
            {
                Sent.Add(json);
                return new Answer { Status = 200, Body = "{}" };
            }
        }

        private string dir;
        private string poe1;
        private string poe2;
        private int tick;
        private FakeSite site;
        private LogFeeds feeds;

        [SetUp]
        public void SetUp()
        {
            dir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            Directory.CreateDirectory(Path.Combine(dir, "Path of Exile", "logs"));
            Directory.CreateDirectory(Path.Combine(dir, "Path of Exile 2", "logs"));
            poe1 = Path.Combine(dir, "Path of Exile", "logs", "Client.txt");
            poe2 = Path.Combine(dir, "Path of Exile 2", "logs", "Client.txt");
            tick = 0;
            site = new FakeSite();
            feeds = new LogFeeds(path => new Sender(site, 0), message => false);
        }

        [TearDown]
        public void TearDown() => Directory.Delete(dir, true);

        private void Write(string path, params string[] messages)
        {
            var text = new StringBuilder();
            foreach (var m in messages)
            {
                tick++;
                text.Append(m == "OPEN"
                    ? $"2026/12/05 10:00:{tick:00} ***** LOG FILE OPENING *****\r\n"
                    : $"2026/12/05 10:00:{tick:00} {1000 + tick} 1a [INFO Client 1] {m}\r\n");
            }
            File.AppendAllText(path, text.ToString(), new UTF8Encoding(false));
        }

        private static string Load(string area) => $"Generating level 1 area \"{area}\" with seed 1";

        [Test]
        public void Only_the_file_the_game_is_writing_is_read_and_sent()
        {
            Write(poe1, "OPEN", Load("1_1_1"));
            Write(poe2, "OPEN", Load("G1_1"));
            feeds.Track(new[] { poe1, poe2 });

            Write(poe2, Load("G1_2"));
            var status = feeds.Send(false);

            Assert.That(site.Sent, Has.Count.EqualTo(1));
            Assert.That(site.Sent[0], Does.Contain("G1_2"));
            Assert.That(feeds.IsRead(poe1), Is.False, "the other install is never read");
            Assert.That(status, Does.EndWith("(PoE2)."));
        }

        [Test]
        public void What_was_in_a_file_before_it_was_followed_waits_until_its_session_grows()
        {
            Write(poe1, "OPEN", Load("1_1_1"));
            feeds.Track(new[] { poe1 });
            feeds.ReadNewest();

            Assert.That(feeds.Send(false), Is.Null);
            Assert.That(site.Sent, Is.Empty);

            Write(poe1, Load("1_1_2"));
            feeds.Send(false);
            Assert.That(site.Sent, Has.Count.EqualTo(1));
            Assert.That(site.Sent[0], Does.Contain("1_1_1"), "the session goes whole once it grows");
        }

        [Test]
        public void At_load_only_the_newest_file_gets_its_first_read()
        {
            Write(poe1, "OPEN", Load("1_1_1"));
            File.SetLastWriteTimeUtc(poe1, System.DateTime.UtcNow.AddDays(-3));
            Write(poe2, "OPEN", Load("G1_1"));
            feeds.Track(new[] { poe1, poe2 });

            feeds.ReadNewest();

            Assert.That(feeds.IsRead(poe2), Is.True);
            Assert.That(feeds.IsRead(poe1), Is.False);
        }

        [Test]
        public void A_reset_tells_the_file_sent_last_that_the_run_ended()
        {
            feeds.Track(new[] { poe1, poe2 });
            System.Threading.Thread.Sleep(50);
            Write(poe2, "OPEN", Load("G1_1"));
            feeds.Send(false);
            Write(poe1, "OPEN", Load("1_1_1"));

            feeds.Send(true);

            // PoE1 grew, so the reset belongs to it; PoE2's session is left alone.
            Assert.That(site.Sent, Has.Count.EqualTo(2));
            Assert.That(site.Sent[1], Does.Contain("1_1_1").And.Contain("\"ended\":true"));

            feeds.Send(true);
            Assert.That(site.Sent, Has.Count.EqualTo(3), "a reset with nothing new still says ended, to the file sent last");
            Assert.That(site.Sent[2], Does.StartWith("{\"extends\"").And.Contain("\"ended\":true"));
        }

        [Test]
        public void A_removed_file_is_no_longer_sent()
        {
            feeds.Track(new[] { poe1, poe2 });
            feeds.Track(new[] { poe2 });
            Write(poe1, "OPEN", Load("1_1_1"));

            Assert.That(feeds.Send(false), Is.Null);
            Assert.That(site.Sent, Is.Empty);
            Assert.That(feeds.Count, Is.EqualTo(1));
        }
    

        [Test]
        public void A_file_the_game_creates_after_it_was_listed_is_new_from_its_first_line()
        {
            feeds.Track(new[] { poe2 });
            System.Threading.Thread.Sleep(50);
            Write(poe2, "OPEN", Load("G1_1"));

            feeds.Send(false);

            Assert.That(site.Sent, Has.Count.EqualTo(1));
            Assert.That(site.Sent[0], Does.Contain("G1_1"));
        }

        [Test]
        public void A_file_that_was_only_unreachable_when_listed_keeps_its_history()
        {
            var away = poe2 + ".away";
            Write(poe2, "OPEN", Load("G1_1"));
            File.SetCreationTimeUtc(poe2, System.DateTime.UtcNow.AddDays(-30));
            File.Move(poe2, away);
            feeds.Track(new[] { poe2 });
            File.Move(away, poe2);

            Assert.That(feeds.Send(false), Is.Null, "what it held is history");
            Write(poe2, Load("G1_2"));
            feeds.Send(false);
            Assert.That(site.Sent, Has.Count.EqualTo(1), "its session goes once it grows");
        }

        [Test]
        public void A_send_the_site_turned_down_is_tried_again_at_the_next_split()
        {
            var failing = new FailingOnceSite();
            feeds = new LogFeeds(path => new Sender(failing, 0), message => false);
            feeds.Track(new[] { poe2 });
            System.Threading.Thread.Sleep(50);
            Write(poe2, "OPEN", Load("G1_1"));

            Assert.That(feeds.Send(false), Does.StartWith("Couldn't upload (503)"));
            Assert.That(feeds.Send(false), Does.StartWith("Last uploaded at"));
            Assert.That(failing.Calls, Is.EqualTo(2));
        }

        private sealed class FailingOnceSite : ILinesClient
        {
            public int Calls;

            public Answer Post(string json)
            {
                Calls++;
                return Calls == 1 ? new Answer { Status = 503, Body = "{\"message\":\"busy\"}" } : new Answer { Status = 200, Body = "{}" };
            }
        }
    }
}
