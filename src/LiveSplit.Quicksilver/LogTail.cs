using System.Collections.Generic;
using System.IO;
using System.Text;

namespace LiveSplit.Quicksilver
{
    /// <summary>
    /// Reads the lines added to a growing log since the last read. Only whole lines are returned;
    /// a line the game is still writing waits for the next read. Opens the file so the game can
    /// keep writing (and rotate it) while we read.
    /// </summary>
    internal sealed class LogTail
    {
        private readonly string path;
        private long offset;

        public LogTail(string path, long startAt)
        {
            this.path = path;
            offset = startAt;
        }

        /// <summary>Starts at the current end of the file, so only lines written from now on are read.</summary>
        public static LogTail FromEnd(string path)
        {
            return new LogTail(path, File.Exists(path) ? new FileInfo(path).Length : 0);
        }

        public long Offset => offset;

        /// <summary>
        /// The whole lines written since the last read, at most about <paramref name="maxBytes"/> of them at a time, so
        /// a first read of a years-long log is taken in pieces. Call again until it returns nothing. Reads no
        /// further than <paramref name="until"/> bytes into the file.
        /// </summary>
        public List<string> ReadNewLines(int maxBytes = 16 * 1024 * 1024, long until = long.MaxValue)
        {
            var lines = new List<string>();
            if (!File.Exists(path)) return lines;

            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                // The file got shorter: it was replaced or cleared, so start again from the top.
                if (stream.Length < offset) offset = 0;
                if (stream.Length == offset) return lines;

                stream.Seek(offset, SeekOrigin.Begin);
                long end = System.Math.Min(stream.Length, until);
                if (end <= offset) return lines;
                var bytes = new byte[System.Math.Min(end - offset, maxBytes)];
                int read = 0;
                while (read < bytes.Length)
                {
                    int n = stream.Read(bytes, read, bytes.Length - read);
                    if (n == 0) break;
                    read += n;
                }

                if (read == 0) return lines;
                int lastNewline = System.Array.LastIndexOf(bytes, (byte)'\n', read - 1);
                if (lastNewline < 0)
                {
                    // One line longer than a whole piece is no Client.txt line: skip it rather than stall here.
                    if (read == maxBytes) offset += read;
                    return lines;
                }

                var text = Encoding.UTF8.GetString(bytes, 0, lastNewline + 1);
                offset += lastNewline + 1;
                foreach (var line in text.Split('\n'))
                {
                    if (line.Length == 0) continue;
                    lines.Add(Privacy.ClientTxt.Clean(line));
                }
            }
            return lines;
        }
    }
}
