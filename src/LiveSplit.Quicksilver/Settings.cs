using System.Xml;

namespace LiveSplit.Quicksilver
{
    /// <summary>
    /// What the layout file holds for the component: nothing but a version since 0.2, because the Client.txt
    /// list and the key are kept for the Windows user instead (see <see cref="ClientTxtFiles"/>).
    /// </summary>
    public class Settings
    {
        /// <summary>The one Client.txt path a 0.1 layout saved, or empty. Read once, to move it into the list.</summary>
        public string LegacyClientTxtPath { get; private set; } = "";

        public XmlNode ToXml(XmlDocument document)
        {
            var root = document.CreateElement("Settings");
            var version = document.CreateElement("Version");
            version.InnerText = "2";
            root.AppendChild(version);
            return root;
        }

        public void FromXml(XmlNode node)
        {
            LegacyClientTxtPath = node?["ClientTxtPath"]?.InnerText ?? "";
        }
    }
}
