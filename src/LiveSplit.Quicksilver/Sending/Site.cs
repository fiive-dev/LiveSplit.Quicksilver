using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using LiveSplit.Quicksilver.Privacy;

namespace LiveSplit.Quicksilver.Sending
{
    /// <summary>
    /// The only network calls the component makes, all to quicksilver.exiile.dev: the extra deny rules
    /// (no key), the lines (with the runner's key), and the key check when the settings tab opens.
    /// </summary>
    internal sealed class Site : ILinesClient
    {
        public const string Origin = "https://quicksilver.exiile.dev";

        private readonly Func<string> key;

        public Site(Func<string> key)
        {
            this.key = key;
            // .NET Framework may default to older TLS on some Windows setups.
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        }

        public Answer Post(string json)
        {
            var k = key();
            if (string.IsNullOrEmpty(k)) return new Answer { Status = 401, Body = "{\"message\":\"Paste your quicksilver key in the settings first.\"}" };
            var request = (HttpWebRequest)WebRequest.Create(Origin + "/api/livesplit/lines");
            request.Method = "POST";
            request.ContentType = "application/json";
            request.Headers[HttpRequestHeader.Authorization] = "Bearer " + k;
            request.Timeout = 30000;
            request.AllowAutoRedirect = false;
            request.UserAgent = "LiveSplit.Quicksilver/" + typeof(Site).Assembly.GetName().Version;
            var bytes = Encoding.UTF8.GetBytes(json);
            try
            {
                using (var body = request.GetRequestStream()) body.Write(bytes, 0, bytes.Length);
                using (var response = (HttpWebResponse)request.GetResponse()) return Read(response);
            }
            catch (WebException e) when (e.Response is HttpWebResponse response)
            {
                using (response) return Read(response);
            }
            catch (WebException e)
            {
                return new Answer { Status = 0, Body = "{\"message\":\"Couldn't reach quicksilver: " + e.Status + "\"}" };
            }
        }

        /// <summary>
        /// Whether the site knows this key: GET /api/livesplit/key with only the key, no lines. 200 = it works,
        /// 401 = it doesn't (the body says why), 404 = the site can't check keys yet, 0 = no answer.
        /// </summary>
        public static Answer CheckKey(string k)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var request = (HttpWebRequest)WebRequest.Create(Origin + "/api/livesplit/key");
            request.Headers[HttpRequestHeader.Authorization] = "Bearer " + k;
            request.Timeout = 15000;
            request.AllowAutoRedirect = false;
            request.UserAgent = "LiveSplit.Quicksilver/" + typeof(Site).Assembly.GetName().Version;
            try
            {
                using (var response = (HttpWebResponse)request.GetResponse()) return Read(response);
            }
            catch (WebException e) when (e.Response is HttpWebResponse response)
            {
                using (response) return Read(response);
            }
            catch (WebException e)
            {
                return new Answer { Status = 0, Body = "{\"message\":\"Couldn't reach quicksilver: " + e.Status + "\"}" };
            }
        }

        /// <summary>The site's extra deny rules as one test, or null when they can't be fetched or read.</summary>
        public static Func<string, bool> DenyRules()
        {
            try
            {
                var request = (HttpWebRequest)WebRequest.Create(Origin + "/api/livesplit/deny-rules");
                request.Timeout = 15000;
                request.AllowAutoRedirect = false;
                using (var response = (HttpWebResponse)request.GetResponse())
                {
                    var rules = Json.Rules(Read(response).Body);
                    return rules == null ? null : Compile(rules);
                }
            }
            catch (WebException)
            {
                return null;
            }
        }

        /// <summary>
        /// One test from the rules. A rule .NET can't read denies every line, so a rule meant to stop a
        /// private line never lets it through by being misread.
        /// </summary>
        internal static Func<string, bool> Compile(IEnumerable<string> rules)
        {
            var patterns = new List<Regex>();
            foreach (var rule in rules)
            {
                try
                {
                    patterns.Add(ClientTxt.Js(rule));
                }
                catch (ArgumentException)
                {
                    return message => true;
                }
            }
            return message =>
            {
                foreach (var p in patterns)
                {
                    try
                    {
                        if (p.IsMatch(message)) return true;
                    }
                    catch (RegexMatchTimeoutException)
                    {
                        return true;
                    }
                }
                return false;
            };
        }

        private static Answer Read(HttpWebResponse response)
        {
            using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
            {
                return new Answer { Status = (int)response.StatusCode, Body = reader.ReadToEnd() };
            }
        }
    }

    /// <summary>
    /// The runner's LiveSplit key, kept encrypted for their Windows user in %APPDATA%, never in the layout
    /// file, so sharing a layout never shares the key.
    /// </summary>
    internal static class KeyStore
    {
        private static readonly string File = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LiveSplit.Quicksilver", "key.bin");

        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("LiveSplit.Quicksilver key");

        /// <summary>Shaped like a key the site makes: qsk_ and 43 letters, digits, - or _.</summary>
        public static bool LooksRight(string key) => Regex.IsMatch((key ?? "").Trim(), "^qsk_[A-Za-z0-9_-]{43}$");

        public static string Load()
        {
            try
            {
                if (!System.IO.File.Exists(File)) return "";
                return Encoding.UTF8.GetString(ProtectedData.Unprotect(System.IO.File.ReadAllBytes(File), Entropy, DataProtectionScope.CurrentUser));
            }
            catch (Exception e) when (e is IOException || e is CryptographicException || e is UnauthorizedAccessException)
            {
                return "";
            }
        }

        public static void Save(string key)
        {
            key = (key ?? "").Trim();
            Directory.CreateDirectory(Path.GetDirectoryName(File));
            if (key.Length == 0)
            {
                if (System.IO.File.Exists(File)) System.IO.File.Delete(File);
                return;
            }
            System.IO.File.WriteAllBytes(File, ProtectedData.Protect(Encoding.UTF8.GetBytes(key), Entropy, DataProtectionScope.CurrentUser));
        }
    }
}
