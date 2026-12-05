using System.Collections.Generic;
using System.Linq;
using LiveSplit.Quicksilver.Privacy;

namespace LiveSplit.Quicksilver.Sending
{
    /// <summary>
    /// Client.txt as it grows, slimmed line by line. The first catch-up reads the whole file once, so
    /// the runner's own characters are known; after that only new lines are read. Only the newest
    /// game session's lines are kept in memory, plus the one before it until it has been sent.
    /// </summary>
    internal sealed class LiveLog
    {
        private readonly LogTail tail;
        private readonly OwnCharacters owners = new OwnCharacters { Live = true };
        private readonly Slimmer slimmer;

        public LiveLog(string path, System.Func<string, bool> deny = null)
        {
            tail = new LogTail(path, 0);
            slimmer = new Slimmer(owners) { Deny = deny };
        }

        /// <summary>Reads every line written since the last call, stopping <paramref name="until"/> bytes into the file.</summary>
        public void CatchUp(long until = long.MaxValue)
        {
            List<string> lines;
            while ((lines = tail.ReadNewLines(until: until)).Count > 0)
            {
                foreach (var raw in lines)
                {
                    owners.Feed(raw);
                    slimmer.Feed(raw);
                }
                Forget();
            }
        }

        /// <summary>The game sessions that still have lines, oldest first: at most the newest two.</summary>
        public IEnumerable<SlimSession> Sessions => slimmer.Sessions.Skip(System.Math.Max(0, slimmer.Sessions.Count - 2)).Where(s => s.Kept.Count > 0);

        /// <summary>The newest game session, or null before the first line.</summary>
        public SlimSession Current => slimmer.Sessions.Count > 0 ? slimmer.Sessions[slimmer.Sessions.Count - 1] : null;

        // Older sessions are never sent again: drop their lines so a years-long log doesn't sit in memory.
        private void Forget()
        {
            for (int i = 0; i < slimmer.Sessions.Count - 2; i++)
            {
                var s = slimmer.Sessions[i];
                if (s.Kept.Count > 0)
                {
                    s.Kept.Clear();
                    s.Kept.TrimExcess();
                    s.Party.Clear();
                }
            }
        }
    }
}
