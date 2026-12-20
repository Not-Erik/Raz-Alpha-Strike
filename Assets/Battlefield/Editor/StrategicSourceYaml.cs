using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    // Reader for the block YAML emitted by MekHQ 0.51.0. Literal prose is outside the atlas schema.
    internal sealed class StrategicSourceYaml
    {
        internal string Scalar;
        internal Dictionary<string, StrategicSourceYaml> Map;
        internal List<StrategicSourceYaml> List;
        internal IEnumerable<StrategicSourceYaml> Items => List ?? Enumerable.Empty<StrategicSourceYaml>();
        internal StrategicSourceYaml this[string key] => Map != null && Map.TryGetValue(key, out var value) ? value : Empty;
        internal string Value => Map != null ? this["value"].Scalar : Scalar;
        private static readonly StrategicSourceYaml Empty = new();
        private readonly struct Line
        {
            internal readonly int Indent;
            internal readonly string Text;
            internal bool Item => Text == "-" || Text.StartsWith("- ", StringComparison.Ordinal);
            internal Line(string raw) { Text = raw.Trim(); Indent = raw.Length - raw.TrimStart().Length; }
        }

        internal static StrategicSourceYaml Parse(string text)
        {
            var lines = text.Split('\n').Select(raw => new Line(raw))
                .Where(line => line.Text.Length != 0 && line.Text[0] != '#' && line.Text != "---" && line.Text != "...").ToArray();
            var index = 0;
            if (lines.Length == 0) return Empty;
            var root = Block(lines, ref index, lines[0].Indent);
            if (index != lines.Length) throw new FormatException($"Unexpected YAML indentation at {lines[index].Text}.");
            return root;
        }

        private static StrategicSourceYaml Block(Line[] lines, ref int index, int indent)
        {
            if (!lines[index].Item)
            {
                var mapping = new StrategicSourceYaml { Map = new(StringComparer.Ordinal) };
                while (index < lines.Length && lines[index].Indent == indent && !lines[index].Item)
                {
                    var line = lines[index++].Text;
                    Pair(mapping, line, lines, ref index, indent);
                }
                return mapping;
            }
            var sequence = new StrategicSourceYaml { List = new() };
            while (index < lines.Length && lines[index].Indent == indent && lines[index].Item)
            {
                var line = lines[index++].Text[1..].TrimStart();
                if (Separator(line) < 0)
                {
                    sequence.List.Add(line.Length == 0 && index < lines.Length && lines[index].Indent > indent
                        ? Block(lines, ref index, lines[index].Indent) : Atom(line));
                    continue;
                }
                var element = new StrategicSourceYaml { Map = new(StringComparer.Ordinal) };
                Pair(element, line, lines, ref index, indent + 2);
                while (index < lines.Length && lines[index].Indent == indent + 2 && !lines[index].Item)
                {
                    var next = lines[index++].Text;
                    Pair(element, next, lines, ref index, indent + 2);
                }
                sequence.List.Add(element);
            }
            return sequence;
        }

        private static void Pair(StrategicSourceYaml node, string text, Line[] lines, ref int index, int indent)
        {
            var sep = Separator(text);
            if (sep < 0) throw new FormatException($"Expected YAML mapping at {text}.");
            var key = Unquote(text[..sep]);
            var value = StripComment(text[(sep + 1)..].Trim());
            StrategicSourceYaml child;
            if (value.StartsWith("|", StringComparison.Ordinal) || value.StartsWith(">", StringComparison.Ordinal))
            {
                while (index < lines.Length && lines[index].Indent > indent) index++;
                child = Empty;
            }
            else if (value.Length == 0 && index < lines.Length &&
                (lines[index].Indent > indent || lines[index].Indent == indent && lines[index].Item))
                child = Block(lines, ref index, lines[index].Indent);
            else
            {
                child = Atom(value);
                while (value.Length != 0 && index < lines.Length && lines[index].Indent > indent)
                {
                    if (key != "desc" && child.Scalar != null) child.Scalar += " " + lines[index].Text;
                    index++;
                }
            }
            node.Map[key] = child;
        }

        private static StrategicSourceYaml Atom(string value)
        {
            value = StripComment(value);
            if (value.StartsWith("[", StringComparison.Ordinal) && value.EndsWith("]", StringComparison.Ordinal))
                return new StrategicSourceYaml { List = SplitFlow(value[1..^1]).Select(Atom).ToList() };
            if (value.StartsWith("{", StringComparison.Ordinal) && value.EndsWith("}", StringComparison.Ordinal))
            {
                var map = new StrategicSourceYaml { Map = new(StringComparer.Ordinal) };
                foreach (var pair in SplitFlow(value[1..^1]))
                {
                    var split = Separator(pair);
                    if (split >= 0) map.Map[Unquote(pair[..split].Trim())] = Atom(pair[(split + 1)..].Trim());
                }
                return map;
            }
            return new StrategicSourceYaml { Scalar = value is "" or "~" or "null" or ".na" ? null : Unquote(value) };
        }

        private static IEnumerable<string> SplitFlow(string text)
        {
            while (text.Trim().Length != 0)
            {
                var split = Find(text, ',');
                if (split < 0) { yield return text.Trim(); yield break; }
                yield return text[..split].Trim();
                text = text[(split + 1)..];
            }
        }

        private static int Separator(string text) => Find(text, ':');

        private static string StripComment(string text)
        {
            var split = Find(text, '#');
            return split < 0 ? text : text[..split].TrimEnd();
        }

        private static int Find(string text, char mark)
        {
            var quote = '\0';
            var depth = 0;
            for (var i = 0; i < text.Length; i++)
            {
                var ch = text[i];
                if (quote != '\0')
                {
                    if (quote == '"' && ch == '\\') i++;
                    else if (ch == quote) quote = '\0';
                    continue;
                }
                if ((ch == '\'' || ch == '"') && (i == 0 || char.IsWhiteSpace(text[i - 1]) &&
                    (i == 1 || text[i - 2] is ':' or ','))) quote = ch;
                else if (ch == mark && depth == 0 &&
                    (mark != ':' || i == text.Length - 1 || char.IsWhiteSpace(text[i + 1])) &&
                    (mark != '#' || i == 0 || char.IsWhiteSpace(text[i - 1]))) return i;
                else if (ch is '[' or '{') depth++;
                else if (ch is ']' or '}') depth--;
            }
            return -1;
        }

        private static string Unquote(string text)
        {
            if (text.Length > 1 && text[0] == '\'' && text[^1] == '\'') return text[1..^1].Replace("''", "'");
            if (text.Length > 1 && text[0] == '"' && text[^1] == '"')
            {
                try { return Newtonsoft.Json.JsonConvert.DeserializeObject<string>(text); }
                catch (Newtonsoft.Json.JsonException) { return text[1..^1]; }
            }
            return text;
        }
    }
}
