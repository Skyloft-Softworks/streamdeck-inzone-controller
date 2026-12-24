using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace InzoneDeck.Hub
{
    /// <summary>
    /// One of the per-device sound files INZONE Hub leaves for Sony's audio driver. Values are changed
    /// in place and every other character is kept, because the driver's reader is not ours to second-guess.
    /// Paths look like "drc/enable" and "equalizer/coeffs/a1".
    /// </summary>
    public sealed class ApoConfig
    {
        static readonly Regex Line = new Regex(@"^(?<indent>\s*(?:- )?)(?<key>\w+):(?<gap>[ \t]*)(?<value>.*?)(?<end>\s*)$");

        readonly string[] lines;
        readonly string newline;
        readonly Dictionary<string, int> index = new Dictionary<string, int>();

        public ApoConfig(string text)
        {
            newline = text.Contains("\r\n") ? "\r\n" : "\n";
            lines = text.Split(new[] { newline }, StringSplitOptions.None);
            string section = null, group = null;
            for (int i = 0; i < lines.Length; i++)
            {
                var m = Line.Match(lines[i]);
                if (!m.Success) continue;
                string key = m.Groups["key"].Value, indent = m.Groups["indent"].Value;
                if (indent.Length == 0) { section = key; group = null; }
                else if (m.Groups["value"].Length == 0 && !indent.Contains("-")) { group = key; continue; }
                var path = indent.Length == 0 ? key : group == null ? $"{section}/{key}" : $"{section}/{group}/{key}";
                if (!index.ContainsKey(path)) index[path] = i;
            }
        }

        public override string ToString() => string.Join(newline, lines);

        public bool Has(string path) => index.ContainsKey(path);

        public string Get(string path) =>
            index.TryGetValue(path, out int i) ? Line.Match(lines[i]).Groups["value"].Value : null;

        public bool IsOn(string path)
        {
            var v = Get(path);
            return v == "true" || v == "yes" || v == "on";
        }

        public double Number(string path) =>
            double.TryParse(Get(path), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : 0;

        public double[] Numbers(string path) =>
            (Get(path) ?? "").Trim('[', ']').Split(',')
                .Select(x => double.TryParse(x, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : double.NaN).ToArray();

        public void Set(string path, string value)
        {
            if (!index.TryGetValue(path, out int i)) throw new FormatException($"The sound file has no {path}.");
            var m = Line.Match(lines[i]);
            var gap = m.Groups["gap"].Length == 0 ? " " : m.Groups["gap"].Value;
            lines[i] = m.Groups["indent"].Value + m.Groups["key"].Value + ":" + gap + value;
        }

        public void Set(string path, bool on) => Set(path, on ? "true" : "false");

        public void Set(string path, IEnumerable<string> values) => Set(path, "[" + string.Join(", ", values) + "]");
    }
}
