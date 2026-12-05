using System.Collections.Generic;
using System.Linq;
using System.Xml;
using NUnit.Framework;

namespace LiveSplit.Quicksilver.Tests
{
    public class SuggestionsTests
    {
        private static XmlNode Xml(string text)
        {
            var doc = new XmlDocument();
            doc.LoadXml(text);
            return doc.DocumentElement;
        }

        [Test]
        public void The_PoE_splitters_log_location_is_found()
        {
            // As brandondong's PoE1 component and the PoE2 C# component save it.
            var node = Xml("<Settings><log.location>C:/Program Files (x86)/Grinding Gear Games/Path of Exile/logs/client.txt</log.location><load.removal>True</load.removal></Settings>");
            Assert.That(Suggestions.InSettings(node), Is.EqualTo(new[] { @"C:\Program Files (x86)\Grinding Gear Games\Path of Exile\logs\client.txt" }));
        }

        [Test]
        public void An_autosplitting_runtime_file_setting_is_found()
        {
            var node = Xml("<AutoSplitterSettings><Setting id=\"client_log\" type=\"string\" value=\"/mnt/d/SteamLibrary/steamapps/common/Path of Exile 2/logs/Client.txt\"/></AutoSplitterSettings>");
            Assert.That(Suggestions.InSettings(node), Is.EqualTo(new[] { @"D:\SteamLibrary\steamapps\common\Path of Exile 2\logs\Client.txt" }));
        }

        [TestCase("Client.txt")]
        [TestCase(@"C:\logs\NotClient.txt")]
        [TestCase(@"C:\logs\Client.txt.bak")]
        [TestCase("https://example.com/Client.txt")]
        public void Other_values_are_not_paths_to_a_Client_txt(string value)
        {
            Assert.That(Suggestions.Native(value), Is.Null);
        }

        [Test]
        public void Only_files_that_exist_and_arent_saved_are_offered_each_once()
        {
            var settings = new[] { Xml(@"<Settings><log.location>D:\Steam\steamapps\common\Path of Exile 2\logs\Client.txt</log.location></Settings>") };
            var standard = new[] { @"C:\GGG\Path of Exile\logs\Client.txt", @"C:\GGG\Path of Exile 2\logs\Client.txt", @"d:\steam\steamapps\common\Path of Exile 2\logs\Client.txt" };
            var saved = new[] { @"C:\GGG\Path of Exile\logs\Client.txt" };
            var there = new HashSet<string>(new[] { @"D:\Steam\steamapps\common\Path of Exile 2\logs\Client.txt", @"C:\GGG\Path of Exile\logs\Client.txt" });

            var found = Suggestions.Find(settings, standard, saved, there.Contains);

            Assert.That(found, Is.EqualTo(new[] { @"D:\Steam\steamapps\common\Path of Exile 2\logs\Client.txt" }));
        }

        [Test]
        public void The_usual_folders_cover_both_games_on_Steam_and_standalone()
        {
            var paths = Suggestions.StandardPaths().ToList();
            Assert.That(paths, Has.Some.EndsWith(@"Grinding Gear Games\Path of Exile\logs\Client.txt"));
            Assert.That(paths, Has.Some.EndsWith(@"Grinding Gear Games\Path of Exile 2\logs\Client.txt"));
            Assert.That(paths, Has.Some.EndsWith(@"Steam\steamapps\common\Path of Exile\logs\Client.txt"));
            Assert.That(paths, Has.Some.EndsWith(@"Steam\steamapps\common\Path of Exile 2\logs\Client.txt"));
        }
    }
}
