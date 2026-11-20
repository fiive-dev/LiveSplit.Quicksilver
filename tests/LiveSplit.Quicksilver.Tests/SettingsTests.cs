using System.Xml;
using NUnit.Framework;

namespace LiveSplit.Quicksilver.Tests
{
    public class SettingsTests
    {
        [Test]
        public void ClientTxtPathSurvivesSaveAndLoad()
        {
            var doc = new XmlDocument();
            var saved = new Settings { ClientTxtPath = @"C:\Games\Path of Exile\logs\Client.txt" }.ToXml(doc);

            var loaded = new Settings();
            loaded.FromXml(saved);

            Assert.That(loaded.ClientTxtPath, Is.EqualTo(@"C:\Games\Path of Exile\logs\Client.txt"));
        }

        [Test]
        public void OldLayoutWithoutSettingsLoadsEmpty()
        {
            var loaded = new Settings();
            loaded.FromXml(null);
            Assert.That(loaded.ClientTxtPath, Is.EqualTo(""));
        }
    }
}
