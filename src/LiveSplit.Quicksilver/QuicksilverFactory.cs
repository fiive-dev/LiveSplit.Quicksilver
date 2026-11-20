using System;
using LiveSplit.Model;
using LiveSplit.Quicksilver;
using LiveSplit.UI.Components;

[assembly: ComponentFactory(typeof(QuicksilverFactory))]

namespace LiveSplit.Quicksilver
{
    public class QuicksilverFactory : IComponentFactory
    {
        public string ComponentName => "Quicksilver";

        public string Description => "Sends your Path of Exile Client.txt lines to quicksilver at each split, privacy-filtered on your PC. (Testing version.)";

        public ComponentCategory Category => ComponentCategory.Other;

        public IComponent Create(LiveSplitState state) => new QuicksilverComponent(state);

        // No automatic updates: an update address would let whoever controls it change the
        // code on players' PCs. Players download new versions themselves.
        public string UpdateName => ComponentName;

        public string XMLURL => "";

        public string UpdateURL => "";

        public Version Version => typeof(QuicksilverFactory).Assembly.GetName().Version;
    }
}
