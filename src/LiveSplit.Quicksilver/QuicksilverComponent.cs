using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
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
        private LogFeeds feeds;
        private bool readAhead;
        private Func<string, bool> deny;
        private DateTime denyFetched;
        private volatile string key;

        // The runner's Client.txt files: changed on the UI thread, read by the worker.
        private readonly object pathsLock = new object();
        private List<string> paths;

        private volatile string status = Status.Ready;
        // The last upload's result, shown again when files are added back after the list was emptied.
        private volatile string lastUpload;

        public QuicksilverComponent(LiveSplitState state)
        {
            this.state = state;
            key = KeyStore.Load();
            paths = ClientTxtFiles.Load() ?? new List<string>();
            state.OnSplit += OnSplit;
            state.OnReset += OnReset;
            worker = new Thread(Work) { IsBackground = true, Name = "Quicksilver" };
            worker.Start();
            // Measure the files now: a component added to a running layout gets no SetSettings call first.
            Add(null);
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

        /// <summary>
        /// Follow the runner's Client.txt files, then send what's new when <paramref name="ended"/> isn't null.
        /// Never throws.
        /// </summary>
        private void Run(bool? ended)
        {
            try
            {
                var list = Paths();
                status = Status.ForFiles(status, list.Count > 0, lastUpload);
                if (list.Count == 0) return;
                if (feeds == null)
                {
                    int offset = -(int)TimeZoneInfo.Local.GetUtcOffset(DateTime.Now).TotalMinutes;
                    feeds = new LogFeeds(
                        path => new Sender(new Site(() => key), offset) { StateFile = ClientTxtFiles.SentStateFile(path) },
                        message => deny(message));
                }
                // Measuring a file reads none of its lines, so new files are taken in before the deny rules arrive.
                feeds.Track(list);
                if (!DenyRulesReady()) return;
                if (ended == null)
                {
                    // Once, at load: what's in the logs now was played before LiveSplit opened. Read the newest
                    // one in the background now, so the first split doesn't wait on a years-long log.
                    if (!readAhead) feeds.ReadNewest();
                    readAhead = true;
                    return;
                }
                var result = feeds.Send(ended.Value);
                if (result != null) status = lastUpload = result;
            }
            catch (Exception e)
            {
                // The timer must never notice: report it in the settings tab and carry on.
                status = "Something went wrong: " + e.Message;
            }
        }

        /// <summary>
        /// Until the site's extra rules have arrived once, nothing is read or sent: lines read without them
        /// would stay in the session's text. Later, a failed hourly refresh keeps the last ones.
        /// </summary>
        private bool DenyRulesReady()
        {
            if (deny != null && (DateTime.UtcNow - denyFetched).TotalHours < 1) return true;
            var fetched = Site.DenyRules();
            if (fetched != null)
            {
                deny = fetched;
                denyFetched = DateTime.UtcNow;
            }
            if (deny == null)
            {
                status = "Waiting to reach quicksilver.";
                return false;
            }
            return true;
        }

        private List<string> Paths()
        {
            lock (pathsLock) return paths.ToList();
        }

        private void SavePaths(List<string> list)
        {
            list = ClientTxtFiles.Clean(list);
            lock (pathsLock) paths = list;
            try
            {
                ClientTxtFiles.Save(list);
            }
            catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException)
            {
                status = "Couldn't save the Client.txt list for next time: " + e.Message;
            }
            // Measure new files now, so lines written before the next split count as new.
            Add(null);
        }

        /// <summary>Client.txt files named in other components' and the autosplitter's settings, and the usual folders.</summary>
        private List<string> Suggest()
        {
            var doc = new XmlDocument();
            var settings = new List<XmlNode>();
            void Collect(Func<XmlNode> read)
            {
                try
                {
                    var node = read();
                    if (node != null) settings.Add(node);
                }
                catch (Exception)
                {
                    // Another component's settings failed to save: it just suggests nothing.
                }
            }
            foreach (var c in state.Layout?.Components ?? Enumerable.Empty<IComponent>())
            {
                if (ReferenceEquals(c, this)) continue;
                var component = c;
                Collect(() => component.GetSettings(doc));
            }
            Collect(() => state.Run?.AutoSplitterSettings);
            var splitter = state.Run?.AutoSplitter;
            if (splitter != null && splitter.IsActivated && splitter.Component != null && !ReferenceEquals(splitter.Component, this))
            {
                Collect(() => splitter.Component.GetSettings(doc));
            }
            return Suggestions.Find(settings, Suggestions.StandardPaths(), Paths(), System.IO.File.Exists);
        }

        public override Control GetSettingsControl(LayoutMode mode)
        {
            if (control == null || control.IsDisposed)
            {
                control = new SettingsControl(new SettingsActions
                {
                    ReadPaths = Paths,
                    SavePaths = SavePaths,
                    Suggest = Suggest,
                    ReadStatus = () => status,
                    SaveKey = k =>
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
                    }
                });
            }
            return control;
        }

        public override XmlNode GetSettings(XmlDocument document) => settings.ToXml(document);

        public override void SetSettings(XmlNode node)
        {
            settings.FromXml(node);
            MoveLegacyPath(settings.LegacyClientTxtPath);
            Add(null);
        }

        /// <summary>
        /// A 0.1 layout held one Client.txt path. Move it into the list once: only while the list was never
        /// saved, so a path the runner later removes doesn't come back from an old layout.
        /// </summary>
        private void MoveLegacyPath(string legacy)
        {
            if (string.IsNullOrWhiteSpace(legacy)) return;
            lock (pathsLock)
            {
                if (System.IO.File.Exists(ClientTxtFiles.ListFile)) return;
                paths = ClientTxtFiles.Clean(paths.Concat(new[] { legacy }));
            }
            try
            {
                ClientTxtFiles.Save(Paths());
                // 0.1 remembered its one file's last send in sent.txt: carry it over so it isn't sent whole again.
                var old = System.IO.Path.Combine(ClientTxtFiles.Folder, "sent.txt");
                var now = ClientTxtFiles.SentStateFile(legacy);
                if (System.IO.File.Exists(old) && !System.IO.File.Exists(now)) System.IO.File.Move(old, now);
            }
            catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException)
            {
                status = "Couldn't save the Client.txt list for next time: " + e.Message;
            }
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
