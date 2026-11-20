using System.Xml;

namespace LiveSplit.Quicksilver
{
    /// <summary>What the runner chose, saved in the LiveSplit layout file.</summary>
    public class Settings
    {
        /// <summary>Full path to the game's Client.txt, or empty when not chosen yet.</summary>
        public string ClientTxtPath { get; set; } = "";

        public XmlNode ToXml(XmlDocument document)
        {
            var root = document.CreateElement("Settings");
            var version = document.CreateElement("Version");
            version.InnerText = "1";
            root.AppendChild(version);
            var path = document.CreateElement("ClientTxtPath");
            path.InnerText = ClientTxtPath ?? "";
            root.AppendChild(path);
            return root;
        }

        public void FromXml(XmlNode node)
        {
            ClientTxtPath = node?["ClientTxtPath"]?.InnerText ?? "";
        }
    }
}
