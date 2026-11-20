using System.Windows.Forms;
using System.Xml;
using LiveSplit.Model;
using LiveSplit.UI;
using LiveSplit.UI.Components;

namespace LiveSplit.Quicksilver
{
    /// <summary>
    /// Invisible on the timer. For now it only keeps its settings; sending comes later.
    /// </summary>
    public class QuicksilverComponent : LogicComponent
    {
        private readonly Settings settings = new Settings();
        private SettingsControl control;

        public QuicksilverComponent(LiveSplitState state)
        {
        }

        public override string ComponentName => "Quicksilver";

        public override Control GetSettingsControl(LayoutMode mode)
        {
            if (control == null || control.IsDisposed)
            {
                control = new SettingsControl(settings);
            }
            return control;
        }

        public override XmlNode GetSettings(XmlDocument document) => settings.ToXml(document);

        public override void SetSettings(XmlNode node) => settings.FromXml(node);

        public override void Update(IInvalidator invalidator, LiveSplitState state, float width, float height, LayoutMode mode)
        {
        }

        public override void Dispose()
        {
            control?.Dispose();
        }
    }
}
