using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace LiveSplit.Quicksilver
{
    /// <summary>Whether a Client.txt can be read now, and when the game last wrote to it.</summary>
    internal struct FileCheck
    {
        public bool Ok;
        public DateTime Written;
        public string Problem;

        /// <summary>"Written 12 min ago", or why it can't be read.</summary>
        public string Text(DateTime now) => Ok ? "Written " + ClientTxtFiles.Ago(Written, now) : Problem;
    }

    /// <summary>
    /// The runner's Client.txt files: one per Path of Exile install they play (PoE1 and PoE2, Steam and
    /// standalone). Kept for their Windows user in %APPDATA%, not in the layout file, so the list is the
    /// same whichever layout or splits they open, and sharing a layout never shares their folders.
    /// </summary>
    internal static class ClientTxtFiles
    {
        public static readonly string Folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LiveSplit.Quicksilver");

        public static readonly string ListFile = Path.Combine(Folder, "client-txt.txt");

        /// <summary>The saved list, or null when it was never saved (so an old layout's path can move in once).</summary>
        public static List<string> Load(string file = null)
        {
            file = file ?? ListFile;
            try
            {
                if (!File.Exists(file)) return null;
                return Clean(File.ReadAllLines(file, Encoding.UTF8));
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return new List<string>();
            }
        }

        public static void Save(IEnumerable<string> paths, string file = null)
        {
            file = file ?? ListFile;
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllLines(file, Clean(paths), new UTF8Encoding(false));
        }

        /// <summary>Trimmed, no blanks, each file once (Windows paths ignore case).</summary>
        public static List<string> Clean(IEnumerable<string> paths)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var list = new List<string>();
            foreach (var p in paths ?? Enumerable.Empty<string>())
            {
                var t = (p ?? "").Trim();
                if (t.Length > 0 && seen.Add(t)) list.Add(t);
            }
            return list;
        }

        /// <summary>A plain name from the folders in the path, such as "PoE2 · Steam", or "Client.txt" when it can't tell.</summary>
        public static string Name(string path)
        {
            var p = (path ?? "").ToLowerInvariant().Replace('/', '\\');
            string game = null;
            if (p.Contains("path of exile 2") || p.Contains("pathofexile2")) game = "PoE2";
            else if (p.Contains("path of exile") || p.Contains("pathofexile")) game = "PoE1";
            string store = null;
            if (p.Contains("\\steamapps\\")) store = "Steam";
            else if (p.Contains("\\grinding gear games\\")) store = "Standalone";
            else if (p.Contains("\\epic games\\")) store = "Epic";
            if (game == null) return "Client.txt";
            return store == null ? game : game + " · " + store;
        }

        public static FileCheck Check(string path)
        {
            try
            {
                if (!File.Exists(path)) return new FileCheck { Problem = "Not found" };
                using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                }
                return new FileCheck { Ok = true, Written = File.GetLastWriteTime(path) };
            }
            catch (UnauthorizedAccessException)
            {
                return new FileCheck { Problem = "No permission to read it" };
            }
            catch (Exception e) when (e is IOException || e is ArgumentException || e is NotSupportedException || e is System.Security.SecurityException)
            {
                return new FileCheck { Problem = "Can't read it: " + e.Message };
            }
        }

        /// <summary>"just now", "12 min ago", "3 h ago", "2 days ago", then a date.</summary>
        public static string Ago(DateTime then, DateTime now)
        {
            var gap = now - then;
            if (gap.TotalMinutes < 1) return "just now";
            if (gap.TotalHours < 1) return (int)gap.TotalMinutes + " min ago";
            if (gap.TotalDays < 1) return (int)gap.TotalHours + " h ago";
            if (gap.TotalDays < 7) return (int)gap.TotalDays == 1 ? "1 day ago" : (int)gap.TotalDays + " days ago";
            var culture = System.Globalization.CultureInfo.InvariantCulture;
            return then.Year == now.Year ? then.ToString("MMM d", culture) : then.ToString("MMM d, yyyy", culture);
        }

        /// <summary>Where what was sent from this file is remembered between LiveSplit restarts.</summary>
        public static string SentStateFile(string path)
        {
            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(Encoding.UTF8.GetBytes((path ?? "").Trim().ToLowerInvariant()));
                return Path.Combine(Folder, "sent-" + BitConverter.ToString(hash, 0, 8).Replace("-", "").ToLowerInvariant() + ".txt");
            }
        }
    }
}
