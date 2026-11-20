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
        private readonly BlockingCollection<bool?> jobs = new BlockingCollection<bool?>();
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

        private void OnSplit(object sender, EventArgs e) => Queue(state.CurrentPhase == TimerPhase.Ended);

        private void OnReset(object sender, TimerPhase value) => Queue(true);

        private void Queue(bool ended)
        {
            Add(ended);
        }

        private void Add(bool? job)
        {
            try
            {
                jobs.Add(job);
            }
            catch (InvalidOperationException)
            {
                // Disposed: the component is gone, nothing more to send.
            }
        }

        // A null job only catches up on the log: queued when the layout's settings arrive, so the log is
        // read once in the background before the first split, and that split sends only what's new.
        private void Work()
        {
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
                if (deny == null || (DateTime.UtcNow - denyFetched).TotalHours >= 1)
                {
                    // Until the site's extra rules have arrived once, nothing is read or sent: lines read
                    // without them would stay in the session's text. Later, a failed refresh keeps the last ones.
                    var fetched = Site.DenyRules();
                    if (fetched != null)
                    {
                        deny = fetched;
                        denyFetched = DateTime.UtcNow;
                    }
                    if (deny == null)
                    {
                        status = "Waiting to reach quicksilver.";
                        return;
                    }
                }
                if (log == null || path != logPath)
                {
                    log = new LiveLog(path, message => deny(message));
                    logPath = path;
                    sender = new Sender(new Site(() => key), -(int)TimeZoneInfo.Local.GetUtcOffset(DateTime.Now).TotalMinutes)
                    {
                        StateFile = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LiveSplit.Quicksilver", "sent.txt")
                    };
                    log.CatchUp();
                    // Read at load: what's in the log now was played before LiveSplit opened. Read at a
                    // split (Client.txt was only just chosen): the current session is this run, so send it.
                    if (ended == null) sender.Start(log);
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
                    key = k.Trim();
                    try
                    {
                        KeyStore.Save(k);
                    }
                    catch (Exception e)
                    {
                        status = "Couldn't save the key for next time: " + e.Message;
                    }
                });
            }
            return control;
        }

        public override XmlNode GetSettings(XmlDocument document) => settings.ToXml(document);

        public override void SetSettings(XmlNode node)
        {
            settings.FromXml(node);
            Add(null);
        }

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
