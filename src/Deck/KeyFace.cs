using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Security;
using System.Text;

namespace InzoneDeck.Deck
{
    public enum Look
    {
        /// <summary>Shows a value or changes it by steps.</summary>
        Plain,
        /// <summary>Something that is on or selected.</summary>
        On,
        Off,
        /// <summary>Nothing can be read or changed now.</summary>
        Unavailable,
    }

    /// <summary>What one key shows: an icon in the middle, a name above it and a value below it.</summary>
    public sealed class KeyFace
    {
        public string Icon;
        public string Label;
        public string Value;
        /// <summary>Smaller text behind the value, on the same line.</summary>
        public string Note;
        public Look Look;
        /// <summary>Draws a battery ring around a smaller icon, 0 to 100.</summary>
        public int? Gauge;
        public bool HideLabel, HideValue;

        const string White = "#F4F5F7", Blue = "#7AA2FF", Grey = "#80838D", Dark = "#4C4F58", Soft = "#A9ACB6";
        const string Green = "#5BD38A", Amber = "#FFB547", Red = "#FF5F57", Track = "#2A2D34";

        static readonly ConcurrentDictionary<string, string> Glyphs = new ConcurrentDictionary<string, string>();

        static string Glyph(string name) => Glyphs.GetOrAdd(name, n =>
        {
            using (var stream = typeof(KeyFace).Assembly.GetManifestResourceStream($"Icons.{n}.svg"))
            using (var reader = new StreamReader(stream ?? throw new InvalidOperationException("No icon named " + n))) return reader.ReadToEnd();
        });

        public string ToSvg()
        {
            string main = Look == Look.Unavailable ? Dark : Look == Look.Off ? Grey : White;
            string accent = Look == Look.Unavailable ? Dark : Look == Look.Off ? Grey : Blue;
            var svg = new StringBuilder();
            svg.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"144\" height=\"144\" viewBox=\"0 0 144 144\">");
            svg.Append("<rect width=\"144\" height=\"144\" fill=\"#000000\"/>");
            string placed = "translate(40 40)";
            if (Gauge.HasValue)
            {
                placed = "translate(54 54) scale(0.5625)";
                AppendRing(svg, Gauge.Value, Look == Look.Off);
            }
            svg.Append($"<g transform=\"{placed}\">").Append(Glyph(Icon).Replace("{main}", main).Replace("{accent}", accent)).Append("</g>");
            if (!HideLabel) AppendText(svg, Label, 27, 19, Look == Look.Unavailable ? Grey : Soft);
            if (!HideValue) AppendText(svg, Value, 133, Look == Look.Unavailable ? 19 : 25, Look == Look.Unavailable ? Grey : Note != null ? Soft : Look == Look.Off ? Grey : White, Note);
            return svg.Append("</svg>").ToString();
        }

        static void AppendRing(StringBuilder svg, int percent, bool dimmed)
        {
            const double radius = 31;
            svg.Append(F($"<circle cx=\"72\" cy=\"72\" r=\"{radius}\" fill=\"none\" stroke=\"{Track}\" stroke-width=\"6\"/>"));
            string colour = percent <= 15 ? (dimmed ? "#7A3532" : Red) : percent <= 35 ? (dimmed ? "#7A5A2A" : Amber) : dimmed ? "#326B48" : Green;
            if (percent >= 100)
                svg.Append(F($"<circle cx=\"72\" cy=\"72\" r=\"{radius}\" fill=\"none\" stroke=\"{colour}\" stroke-width=\"6\"/>"));
            else if (percent > 0)
            {
                double turn = 2 * Math.PI * percent / 100;
                double x = 72 + radius * Math.Sin(turn), y = 72 - radius * Math.Cos(turn);
                svg.Append(F($"<path d=\"M72 {72 - radius}A{radius} {radius} 0 {(percent > 50 ? 1 : 0)} 1 {x:F2} {y:F2}\" fill=\"none\" stroke=\"{colour}\" stroke-width=\"6\" stroke-linecap=\"round\"/>"));
            }
        }

        static void AppendText(StringBuilder svg, string text, int baseline, int size, string colour, string note = null)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (text.Length > 16) text = text.Substring(0, 15).TrimEnd() + "\u2026";
            // Bold capitals are about two thirds as wide as they are tall.
            double width = 0.66 * text.Length * size, noteSize = 0.8 * size;
            if (note != null) width += 0.58 * (note.Length + 1) * noteSize;
            double fit = Math.Min(1, 134 / width), fitted = size * fit;
            svg.Append(F($"<text xml:space=\"preserve\" x=\"72\" y=\"{baseline}\" text-anchor=\"middle\" font-family=\"Segoe UI, Arial, sans-serif\" font-weight=\"bold\" font-size=\"{fitted:F1}\" fill=\"{colour}\">"))
               .Append(SecurityElement.Escape(text));
            if (note != null) svg.Append(F($"<tspan font-size=\"{noteSize * fit:F1}\"> ")).Append(SecurityElement.Escape(note)).Append("</tspan>");
            svg.Append("</text>");
        }

        static string F(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);
    }
}
