using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml;

namespace LiveSplit.Quicksilver
{
    /// <summary>
    /// Client.txt files to offer in the Add window, found only when it opens: paths in the settings of the
    /// runner's other LiveSplit components and autosplitter (the PoE splitters keep theirs as
    /// <c>log.location</c>), and the usual install folders. No disk search, and nothing is added without a click.
    /// </summary>
    internal static class Suggestions
    {
        private static readonly string[] Games = { "Path of Exile", "Path of Exile 2" };

        /// <summary>Where Steam and the standalone client install each game by default.</summary>
        public static IEnumerable<string> StandardPaths()
        {
            var roots = new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)
            }.Where(r => !string.IsNullOrEmpty(r)).Distinct(StringComparer.OrdinalIgnoreCase);
            foreach (var root in roots)
            {
                foreach (var game in Games)
                {
                    yield return Path.Combine(root, "Grinding Gear Games", game, "logs", "Client.txt");
                    yield return Path.Combine(root, "Steam", "steamapps", "common", game, "logs", "Client.txt");
                }
            }
        }

        /// <summary>Every value in a component's saved settings that names a Client.txt, as a Windows path.</summary>
        public static IEnumerable<string> InSettings(XmlNode settings)
        {
            if (settings == null) yield break;
            var values = settings.SelectNodes(".//text() | .//@*");
            if (values == null) yield break;
            foreach (XmlNode v in values)
            {
                var path = Native(v.Value);
                if (path != null) yield return path;
            }
        }

        /// <summary>
        /// A Windows path to a Client.txt, or null. Accepts C:\..., C:/... and the /mnt/c/... form LiveSplit's
        /// autosplitting runtime uses for file settings.
        /// </summary>
        public static string Native(string value)
        {
            var t = (value ?? "").Trim().Trim('"');
            if (!t.EndsWith("client.txt", StringComparison.OrdinalIgnoreCase)) return null;
            var mnt = Regex.Match(t, @"^/mnt/([A-Za-z])/(.+)$");
            if (mnt.Success) t = mnt.Groups[1].Value.ToUpperInvariant() + ":\\" + mnt.Groups[2].Value;
            if (!Regex.IsMatch(t, @"^[A-Za-z]:[\\/]")) return null;
            t = t.Replace('/', '\\');
            var name = t.Substring(t.LastIndexOf('\\') + 1);
            return string.Equals(name, "Client.txt", StringComparison.OrdinalIgnoreCase) ? t : null;
        }

        /// <summary>Paths from settings first, then the usual folders: only ones that exist and aren't saved yet, each once.</summary>
        public static List<string> Find(IEnumerable<XmlNode> settings, IEnumerable<string> standard, IEnumerable<string> saved, Func<string, bool> exists)
        {
            var skip = new HashSet<string>(saved ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            var found = new List<string>();
            var candidates = (settings ?? Enumerable.Empty<XmlNode>()).SelectMany(InSettings).Concat(standard ?? Enumerable.Empty<string>());
            foreach (var path in candidates)
            {
                if (!skip.Add(path)) continue;
                bool there;
                try
                {
                    there = exists(path);
                }
                catch (Exception)
                {
                    there = false;
                }
                if (there) found.Add(path);
            }
            return found;
        }
    }
}
