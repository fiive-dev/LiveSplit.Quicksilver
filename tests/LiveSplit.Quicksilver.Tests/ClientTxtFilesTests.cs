using System;
using System.IO;
using NUnit.Framework;

namespace LiveSplit.Quicksilver.Tests
{
    public class ClientTxtFilesTests
    {
        [TestCase(@"C:\Program Files (x86)\Steam\steamapps\common\Path of Exile 2\logs\Client.txt", "PoE2 · Steam")]
        [TestCase(@"D:\SteamLibrary\steamapps\common\Path of Exile\logs\Client.txt", "PoE1 · Steam")]
        [TestCase(@"C:\Program Files (x86)\Grinding Gear Games\Path of Exile\logs\Client.txt", "PoE1 · Standalone")]
        [TestCase(@"C:\Program Files (x86)\Grinding Gear Games\Path of Exile 2\logs\Client.txt", "PoE2 · Standalone")]
        [TestCase(@"E:\Games\Path of Exile 2\logs\Client.txt", "PoE2")]
        [TestCase(@"E:\backup\Client.txt", "Client.txt")]
        public void Each_install_gets_a_plain_name(string path, string name)
        {
            Assert.That(ClientTxtFiles.Name(path), Is.EqualTo(name));
        }

        [Test]
        public void Times_read_as_how_long_ago()
        {
            var now = new DateTime(2026, 12, 5, 12, 0, 0);
            Assert.That(ClientTxtFiles.Ago(now.AddSeconds(-20), now), Is.EqualTo("just now"));
            Assert.That(ClientTxtFiles.Ago(now.AddMinutes(-12), now), Is.EqualTo("12 min ago"));
            Assert.That(ClientTxtFiles.Ago(now.AddHours(-3), now), Is.EqualTo("3 h ago"));
            Assert.That(ClientTxtFiles.Ago(now.AddDays(-1), now), Is.EqualTo("1 day ago"));
            Assert.That(ClientTxtFiles.Ago(now.AddDays(-3), now), Is.EqualTo("3 days ago"));
            Assert.That(ClientTxtFiles.Ago(new DateTime(2026, 3, 2), now), Is.EqualTo("Mar 2"));
            Assert.That(ClientTxtFiles.Ago(new DateTime(2025, 3, 2), now), Is.EqualTo("Mar 2, 2025"));
        }

        [Test]
        public void The_list_survives_save_and_load_once_per_file()
        {
            var file = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".txt");
            try
            {
                Assert.That(ClientTxtFiles.Load(file), Is.Null, "never saved");
                ClientTxtFiles.Save(new[] { @"C:\A\Client.txt", " ", @"c:\a\client.txt", @"D:\B\Client.txt" }, file);
                Assert.That(ClientTxtFiles.Load(file), Is.EqualTo(new[] { @"C:\A\Client.txt", @"D:\B\Client.txt" }));
                ClientTxtFiles.Save(new string[0], file);
                Assert.That(ClientTxtFiles.Load(file), Is.Empty, "saved empty is not never saved");
            }
            finally
            {
                File.Delete(file);
            }
        }

        [Test]
        public void A_missing_file_says_so_and_a_present_one_says_when_it_was_written()
        {
            Assert.That(ClientTxtFiles.Check(@"C:\nowhere\" + Guid.NewGuid() + @"\Client.txt").Problem, Is.EqualTo("Not found"));
            var file = Path.GetTempFileName();
            try
            {
                var check = ClientTxtFiles.Check(file);
                Assert.That(check.Ok, Is.True);
                Assert.That(check.Text(DateTime.Now), Is.EqualTo("Written just now"));
            }
            finally
            {
                File.Delete(file);
            }
        }

        [Test]
        public void Each_file_remembers_its_sends_apart()
        {
            var a = ClientTxtFiles.SentStateFile(@"C:\A\Client.txt");
            Assert.That(ClientTxtFiles.SentStateFile(@"c:\a\client.txt"), Is.EqualTo(a));
            Assert.That(ClientTxtFiles.SentStateFile(@"C:\B\Client.txt"), Is.Not.EqualTo(a));
            Assert.That(Path.GetFileName(a), Does.Match("^sent-[0-9a-f]{16}\\.txt$"));
        }
    }
}
