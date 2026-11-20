using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Windows.Forms;
using System.Xml;
using LiveSplit.Model;
using LiveSplit.Quicksilver.Sending;
using LiveSplit.UI;
using LiveSplit.UI.Components;

namespace LiveSplit.Quicksilver
{
    /// <summary>
    /// Invisible on the timer. At each split, reset and finish it sends the new Client.txt lines, slimmed
    /// on this PC, to quicksilver. All reading and sending happens on one background thread: a split only
    /// queues a job and returns, so the timer never waits on the disk or the network.
    /// </summary>
    public class QuicksilverComponent : LogicComponent
    {
        private readonly Settings settings = new Settings();
        private readonly LiveSplitState state;
        private readonly BlockingCollection<bool> jobs = new BlockingCollection<bool>();
        private readonly Thread worker;
        private SettingsControl control;

        // Touched only on the worker thread.
        private LiveLog log;
        private string logPath;
        private Sender sender;
        private Func<string, bool> deny;
        private DateTime denyFetched;
        private volatile string key;

        private volatile string status = "Nothing sent yet.";

        public QuicksilverComponent(LiveSplitState state)
        {
            this.state = state;
            key = KeyStore.Load();
            state.OnSplit += OnSplit;
            state.OnReset += OnReset;
            worker = new Thread(Work) { IsBackground = true, Name = "Quicksilver" };
            worker.Start();
        }

        public override string ComponentName => "Quicksilver";

        private void OnSplit(object sender, EventArgs e) => jobs.Add(state.CurrentPhase == TimerPhase.Ended);

        private void OnReset(object sender, TimerPhase value) => jobs.Add(true);

        private void Work()
        {
            // Read the log once at start, in the background, so the first split sends only what's new.
            Run(null);
            foreach (var ended in jobs.GetConsumingEnumerable()) Run(ended);
        }

        /// <summary>Catch up on the log, then send when <paramref name="ended"/> isn't null. Never throws.</summary>
        private void Run(bool? ended)
        {
            try
            {
                var path = settings.ClientTxtPath;
                if (string.IsNullOrWhiteSpace(path))
                {
                    status = "Choose your Client.txt first.";
                    return;
                }
                if ((DateTime.UtcNow - denyFetched).TotalHours >= 6 || deny == null)
                {
                    deny = Site.DenyRules();
                    denyFetched = DateTime.UtcNow;
                }
                if (log == null || path != logPath)
                {
                    log = new LiveLog(path, message => deny(message));
                    logPath = path;
                    sender = new Sender(new Site(() => key), -(int)TimeZoneInfo.Local.GetUtcOffset(DateTime.Now).TotalMinutes);
                    log.CatchUp();
                    sender.Start(log);
                }
                if (ended == null) return;
                log.CatchUp();
                sender.Send(log, ended.Value);
                status = sender.LastResult;
            }
            catch (Exception e)
            {
                // The timer must never notice: report it in the settings tab and carry on.
                status = "Something went wrong: " + e.Message;
            }
        }

        public override Control GetSettingsControl(LayoutMode mode)
        {
            if (control == null || control.IsDisposed)
            {
                control = new SettingsControl(settings, () => status, k =>
                {
                    KeyStore.Save(k);
                    key = k.Trim();
                });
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
            state.OnSplit -= OnSplit;
            state.OnReset -= OnReset;
            jobs.CompleteAdding();
            control?.Dispose();
        }
    }
}
