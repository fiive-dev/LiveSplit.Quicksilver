using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using LiveSplit.Quicksilver.Privacy;

namespace LiveSplit.Quicksilver.Sending
{
    /// <summary>What the site answered: the HTTP status and the body text.</summary>
    internal sealed class Answer
    {
        public int Status;
        public string Body;

        public bool Ok => Status >= 200 && Status < 300;
    }

    /// <summary>The one call the component makes: quicksilver's POST /api/livesplit/lines, as JSON.</summary>
    internal interface ILinesClient
    {
        Answer Post(string json);
    }

    /// <summary>
    /// Decides what to send at a split, reset or finish (quicksilver #669), so that the site holds each
    /// game session exactly as slimmed here. The first time a session is sent it goes whole; after that
    /// only its new lines go, from five lines before the last zone load the site already has, which is
    /// how the site checks they continue what it holds. When the site doesn't hold it (409), the session
    /// goes whole again. A session from before LiveSplit started is sent only once it grows.
    /// </summary>
    internal sealed class Sender
    {
        private const int OverlapLines = 5;

        private readonly ILinesClient client;
        private readonly int utcOffsetMinutes;
        private SlimSession startCurrent;
        private int startCount;
        private bool started;

        private SlimSession sent;
        private int sentCount;
        private string sentPrint;

        // A session the site refused for good (too big, malformed): not sent again, so a refusal never
        // turns into resending the whole session at every split.
        private SlimSession blocked;
        private int blockedCount;

        /// <summary>
        /// Where the last send is remembered between LiveSplit restarts (game session's first clock, lines,
        /// fingerprint), so reopening LiveSplit or the layout doesn't send a held session whole again. Null in tests.
        /// </summary>
        public string StateFile { get; set; }

        public Sender(ILinesClient client, int utcOffsetMinutes)
        {
            this.client = client;
            this.utcOffsetMinutes = utcOffsetMinutes;
        }

        /// <summary>True when the last send was turned down or got no answer, so the next split tries again.</summary>
        public bool Failed { get; private set; }

        /// <summary>The last thing the site said, for the settings tab.</summary>
        public string LastResult { get; private set; } = "Nothing uploaded yet.";

        /// <summary>Remember where the log stood when LiveSplit started, so older sessions aren't sent again.</summary>
        public void Start(LiveLog log)
        {
            startCurrent = log.Current;
            startCount = startCurrent?.Kept.Count ?? 0;
            started = true;
            Restore(log.Current);
        }

        /// <summary>Send what's new. <paramref name="ended"/> when LiveSplit reset or finished the run.</summary>
        public void Send(LiveLog log, bool ended)
        {
            if (!started) Start(log);
            // The game closed and opened again since the last send: finish the old session first.
            if (sent != null && sent != log.Current && sent.Kept.Count > sentCount) SendSession(sent, false);

            var current = log.Current;
            if (current == null || current.Kept.Count == 0) return;
            bool grewSinceStart = current != startCurrent || current.Kept.Count > startCount;
            if (!grewSinceStart && sent != current) return;
            SendSession(current, ended);
        }

        private void SendSession(SlimSession session, bool ended)
        {
            // Refused before: try again only once the session grew a lot (a new piece of the run), never every split.
            if (session == blocked && session.Kept.Count < blockedCount + 1000) return;
            var text = session.Text;
            var print = Fingerprint(text);
            Answer answer;
            if (session == sent && print == sentPrint)
            {
                if (!ended) return;
                answer = client.Post(Json.Object(("extends", sentPrint), ("fingerprint", print), ("ended", true)));
            }
            else if (session == sent && sentPrint != null)
            {
                answer = client.Post(Json.Object(
                    ("extends", sentPrint),
                    ("lines", LinesAfter(session.Kept, sentCount)),
                    ("fingerprint", print),
                    ("party", session.Party),
                    ("ended", ended)));
                if (answer.Status == 409) answer = SendWhole(session, text, print, ended);
            }
            else
            {
                answer = SendWhole(session, text, print, ended);
            }

            if (answer.Ok)
            {
                sent = session;
                sentCount = session.Kept.Count;
                sentPrint = print;
                blocked = null;
                Failed = false;
                Remember();
                LastResult = "Last uploaded at " + DateTime.Now.ToString("HH:mm:ss") + ".";
            }
            else
            {
                // 400 and 413 won't change by asking again; 401, 429, 5xx and no answer may.
                if (answer.Status == 400 || answer.Status == 413)
                {
                    blocked = session;
                    blockedCount = session.Kept.Count;
                }
                Failed = true;
                LastResult = "Couldn't upload (" + answer.Status + "): " + Json.Message(answer.Body);
            }
        }

        private void Remember()
        {
            if (StateFile == null) return;
            try
            {
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(StateFile));
                System.IO.File.WriteAllText(StateFile, sent.FirstClock + "\n" + sentCount + "\n" + sentPrint + "\n");
            }
            catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException)
            {
                // Only costs a whole send after the next restart.
            }
        }

        private void Restore(SlimSession current)
        {
            if (StateFile == null || current == null) return;
            try
            {
                if (!System.IO.File.Exists(StateFile)) return;
                var parts = System.IO.File.ReadAllText(StateFile).Split('\n');
                int count;
                if (parts.Length < 3 || parts[0] != current.FirstClock || !int.TryParse(parts[1], out count)) return;
                if (count > current.Kept.Count) return;
                // Held only if the site's copy is exactly these first lines.
                if (Fingerprint(string.Concat(current.Kept.Take(count).Select(l => l + "\n"))) != parts[2]) return;
                sent = current;
                sentCount = count;
                sentPrint = parts[2];
            }
            catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException)
            {
            }
        }

        private Answer SendWhole(SlimSession session, string text, string print, bool ended)
        {
            return client.Post(Json.Object(
                ("text", text),
                ("fingerprint", print),
                ("utcOffsetMinutes", utcOffsetMinutes),
                ("party", session.Party),
                ("ended", ended)));
        }

        /// <summary>The lines after the first <paramref name="held"/>, starting five lines before the last zone load among those held.</summary>
        internal static string LinesAfter(List<string> kept, int held)
        {
            int load = -1;
            for (int i = held - 1; i >= 0; i--)
            {
                var line = ClientTxt.ParseLine(kept[i]);
                string areaId;
                int level;
                if (line != null && ClientTxt.TryZoneLoad(line.Message, out areaId, out level))
                {
                    load = i;
                    break;
                }
            }
            // No zone load held yet: the site can't anchor, so it answers 409 and the session goes whole.
            int from = Math.Max(0, (load < 0 ? held : load) - OverlapLines);
            return string.Concat(kept.Skip(from).Select(l => l + "\n"));
        }

        internal static string Fingerprint(string text)
        {
            using (var sha = SHA256.Create())
            {
                return string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(text)).Select(b => b.ToString("x2")));
            }
        }
    }
}
