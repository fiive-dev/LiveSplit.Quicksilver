using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace LiveSplit.Quicksilver.Sending
{
    /// <summary>
    /// The little JSON the component writes and reads. .NET Framework has no JSON writer built in, and
    /// a library would be one more DLL to install next to LiveSplit.
    /// </summary>
    internal static class Json
    {
        public static string Object(params (string Name, object Value)[] fields)
        {
            var json = new StringBuilder("{");
            for (int i = 0; i < fields.Length; i++)
            {
                if (i > 0) json.Append(',');
                String(json, fields[i].Name);
                json.Append(':');
                Value(json, fields[i].Value);
            }
            return json.Append('}').ToString();
        }

        private static void Value(StringBuilder json, object value)
        {
            switch (value)
            {
                case null:
                    json.Append("null");
                    break;
                case bool b:
                    json.Append(b ? "true" : "false");
                    break;
                case int n:
                    json.Append(n.ToString(CultureInfo.InvariantCulture));
                    break;
                case string s:
                    String(json, s);
                    break;
                case IDictionary<string, string> map:
                    json.Append('{');
                    bool first = true;
                    foreach (var pair in map)
                    {
                        if (!first) json.Append(',');
                        first = false;
                        String(json, pair.Key);
                        json.Append(':');
                        String(json, pair.Value);
                    }
                    json.Append('}');
                    break;
                default:
                    throw new System.ArgumentException("Can't write " + value.GetType().Name + " as JSON");
            }
        }

        private static void String(StringBuilder json, string s)
        {
            json.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': json.Append("\\\""); break;
                    case '\\': json.Append("\\\\"); break;
                    case '\n': json.Append("\\n"); break;
                    case '\r': json.Append("\\r"); break;
                    case '\t': json.Append("\\t"); break;
                    default:
                        if (c < 0x20 || c == (char)0x2028 || c == (char)0x2029) json.Append("\\u").Append(((int)c).ToString("x4"));
                        else json.Append(c);
                        break;
                }
            }
            json.Append('"');
        }

        private static readonly Regex MessageField = new Regex("\"message\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.CultureInvariant);

        /// <summary>The site's error message from an error answer ({"message": "..."}), or the body cut short.</summary>
        public static string Message(string body)
        {
            if (string.IsNullOrEmpty(body)) return "no answer";
            var m = MessageField.Match(body);
            if (m.Success) return Unescape(m.Groups[1].Value);
            return body.Length > 200 ? body.Substring(0, 200) : body;
        }

        private static readonly Regex StringItem = new Regex("\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.CultureInvariant);

        /// <summary>The strings in the "rules" list of the site's deny-rules answer.</summary>
        public static List<string> Rules(string body)
        {
            var rules = new List<string>();
            var start = body.IndexOf("\"rules\"", System.StringComparison.Ordinal);
            if (start < 0) return null;
            var open = body.IndexOf('[', start);
            var close = body.IndexOf(']', open + 1);
            // A rule may itself hold ']': find the list's end by walking the strings.
            int at = open + 1;
            while (true)
            {
                var m = StringItem.Match(body, at);
                if (!m.Success) break;
                var nextClose = body.IndexOf(']', at);
                if (nextClose >= 0 && nextClose < m.Index) break;
                rules.Add(Unescape(m.Groups[1].Value));
                at = m.Index + m.Length;
            }
            return close < 0 ? null : rules;
        }

        private static string Unescape(string s) => Regex.Replace(s, @"\\(u[0-9a-fA-F]{4}|.)", m =>
        {
            var e = m.Groups[1].Value;
            switch (e[0])
            {
                case 'n': return "\n";
                case 'r': return "\r";
                case 't': return "\t";
                case 'b': return "\b";
                case 'f': return "\f";
                case 'u': return ((char)int.Parse(e.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToString();
                default: return e;
            }
        });
    }
}
