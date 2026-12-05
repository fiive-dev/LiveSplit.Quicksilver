using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace LiveSplit.Quicksilver.Sending
{
    /// <summary>
    /// Every Client.txt the runner listed, one per Path of Exile install. Between splits nothing is read:
    /// at a split each file's length is compared with the last look, and only a file that grew (the game
    /// being played) is read and sent. A file's first read goes through it once, from the top, to learn the
    /// runner's characters; that happens only when it first grows (or, at load, for the most recently
    /// written file), so installs the runner isn't playing cost nothing. Used on one thread only.
    /// </summary>
    internal sealed class LogFeeds
    {
        private sealed class Feed
        {
            public string Path;
            public string Name;
            public long Baseline;
            public long Seen;
            public LiveLog Log;
            public Sender Sender;
        }

        private readonly Func<string, Sender> newSender;
        private readonly Func<string, bool> deny;
        private readonly Dictionary<string, Feed> feeds = new Dictionary<string, Feed>(StringComparer.OrdinalIgnoreCase);
        private Feed lastSent;

        /// <param name="newSender">Makes the sender for one file's lines.</param>
        /// <param name="deny">The site's extra deny rules, asked line by line.</param>
        public LogFeeds(Func<string, Sender> newSender, Func<string, bool> deny)
        {
            this.newSender = newSender;
            this.deny = deny;
        }

        public int Count => feeds.Count;

        /// <summary>True once the file has had its first read (for tests).</summary>
        public bool IsRead(string path) => feeds.TryGetValue(path, out var f) && f.Log != null;

        /// <summary>
        /// Follow exactly these files. A new one is only measured: what it holds now was played before, so
        /// its current game session is sent only once it grows, as at LiveSplit start.
        /// </summary>
        public void Track(IEnumerable<string> paths)
        {
            var wanted = new HashSet<string>(paths, StringComparer.OrdinalIgnoreCase);
            foreach (var gone in feeds.Keys.Where(k => !wanted.Contains(k)).ToList())
            {
                if (lastSent == feeds[gone]) lastSent = null;
                feeds.Remove(gone);
            }
            foreach (var path in wanted)
            {
                if (feeds.ContainsKey(path)) continue;
                long length = Math.Max(0, Length(path));
                feeds[path] = new Feed { Path = path, Name = ClientTxtFiles.Name(path), Baseline = length, Seen = length };
            }
        }

        /// <summary>At load: give the most recently written file its first read now, so the first split is quick.</summary>
        public void ReadNewest()
        {
            Feed newest = null;
            DateTime newestTime = DateTime.MinValue;
            foreach (var f in feeds.Values.Where(f => f.Log == null))
            {
                try
                {
                    if (!File.Exists(f.Path)) continue;
                    var t = File.GetLastWriteTimeUtc(f.Path);
                    if (t > newestTime)
                    {
                        newest = f;
                        newestTime = t;
                    }
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException)
                {
                }
            }
            if (newest != null) Open(newest);
        }

        /// <summary>
        /// Send what's new in every file that grew. At a reset or finish (<paramref name="ended"/>) with nothing
        /// new anywhere, the file sent last still hears that the run ended. Returns the status line, or
        /// null when nothing was sent.
        /// </summary>
        public string Send(bool ended)
        {
            var lengths = feeds.Values.ToDictionary(f => f, f => Length(f.Path));
            var grown = feeds.Values.Where(f => lengths[f] >= 0 && lengths[f] != f.Seen).ToList();
            // A reset or finish with nothing new written still ends the run on the site: tell the file sent last.
            if (grown.Count == 0 && ended && lastSent != null) grown.Add(lastSent);

            string result = null;
            foreach (var f in grown)
            {
                long length = lengths[f];
                if (f.Log == null)
                {
                    // Shorter than at the first look: the game started a new file, all of it is new.
                    if (length < f.Baseline) f.Baseline = 0;
                    Open(f);
                }
                f.Log.CatchUp();
                if (length >= 0) f.Seen = length;
                f.Sender.Send(f.Log, ended);
                lastSent = f;
                result = f.Sender.LastResult.TrimEnd('.') + " (" + f.Name + ").";
            }
            return result;
        }

        private void Open(Feed f)
        {
            f.Log = new LiveLog(f.Path, deny);
            f.Sender = newSender(f.Path);
            // Up to where the file stood at the first look is history; the sender starts after it.
            f.Log.CatchUp(f.Baseline);
            f.Sender.Start(f.Log);
        }

        private static long Length(string path)
        {
            try
            {
                var info = new FileInfo(path);
                return info.Exists ? info.Length : -1;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException || e is System.Security.SecurityException)
            {
                return -1;
            }
        }
    }
}
