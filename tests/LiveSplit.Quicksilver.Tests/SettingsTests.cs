using System.Xml;
using NUnit.Framework;

namespace LiveSplit.Quicksilver.Tests
{
    public class SettingsTests
    {
        [Test]
        public void The_layout_no_longer_holds_a_Client_txt_path()
        {
            var doc = new XmlDocument();
            var saved = new Settings().ToXml(doc);
            Assert.That(saved["ClientTxtPath"], Is.Null);
            Assert.That(saved["Version"].InnerText, Is.EqualTo("2"));
        }

        [Test]
        public void An_old_layouts_path_is_read_so_it_can_move_into_the_list()
        {
            var doc = new XmlDocument();
            doc.LoadXml(@"<Settings><Version>1</Version><ClientTxtPath>C:\Games\Path of Exile\logs\Client.txt</ClientTxtPath></Settings>");
            var loaded = new Settings();
            loaded.FromXml(doc.DocumentElement);
            Assert.That(loaded.LegacyClientTxtPath, Is.EqualTo(@"C:\Games\Path of Exile\logs\Client.txt"));
        }

        [Test]
        public void OldLayoutWithoutSettingsLoadsEmpty()
        {
            var loaded = new Settings();
            loaded.FromXml(null);
            Assert.That(loaded.LegacyClientTxtPath, Is.EqualTo(""));
        }
    }
}
