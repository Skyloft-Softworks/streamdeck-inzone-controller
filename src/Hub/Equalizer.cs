using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace InzoneDeck.Hub
{
    public sealed class EqPreset
    {
        public string Id;       // as in SoundProfile.json
        public string Name;     // as INZONE Hub shows it
        public string Short;    // fits on a key
        public int[] Gains;     // null for Custom, whose gains are in the profile
    }

    public static class Equalizer
    {
        public const string Flat = "FLAT", Adventure = "IMMERSION_FLAT", Custom = "CUSTOM";

        static readonly int[] Zero = new int[10];
        static readonly double[] Bands = { 31.5, 63, 125, 250, 500, 1000, 2000, 4000, 8000, 16000 };
        const double SampleRate = 48000;

        // Sharpness of a band by how many dB it is moved, 0 to 12.
        static readonly double[] Sharpness = { 1.00, 1.35, 1.56, 1.80, 1.98, 2.19, 2.40, 2.55, 2.70, 2.85, 3.00, 3.10, 3.20 };

        public static readonly EqPreset[] Presets =
        {
            new EqPreset { Id = Flat, Name = "Flat", Short = "FLAT", Gains = Zero },
            new EqPreset { Id = "FPS1", Name = "FPS-1", Short = "FPS-1", Gains = new[] { -6, -2, 2, 3, 2, 0, 2, 3, 1, -2 } },
            new EqPreset { Id = "FPS2", Name = "FPS-2", Short = "FPS-2", Gains = new[] { -6, -3, -1, 0, 1, 2, 3, 1, -1, -3 } },
            new EqPreset { Id = "FPS3", Name = "FPS-3", Short = "FPS-3", Gains = new[] { -6, -1, 1, 2, 1, 0, -1, -5, -9, -9 } },
            new EqPreset { Id = Adventure, Name = "RPG/Adventure", Short = "RPG/ADV", Gains = Zero },
            new EqPreset { Id = "BASS_BOOST", Name = "Bass Boost", Short = "BASS", Gains = new[] { 12, 12, 8, 0, 0, 0, 0, 0, 0, 0 } },
            new EqPreset { Id = "MUSIC_VIDEO", Name = "Music/Video", Short = "MUSIC", Gains = new[] { 3, 2, 2, 1, 0, -1, -2, -2, -9, -9 } },
            new EqPreset { Id = Custom, Name = "Custom", Short = "CUSTOM" },
        };

        public static EqPreset Find(string id) => Presets.FirstOrDefault(p => p.Id == id);

        /// <summary>Writes a preset the way INZONE Hub does.</summary>
        /// <param name="immersiveAxis">Custom only: built on top of the RPG/Adventure sound instead of the standard one.</param>
        public static void Apply(ApoConfig file, string presetId, int[] customGains, bool immersiveAxis)
        {
            bool custom = presetId == Custom;
            var gains = custom ? customGains : Find(presetId).Gains;
            bool equalizer = custom || gains.Any(g => g != 0);
            bool mode = presetId == Adventure || custom && immersiveAxis;

            file.Set("mode_equalizer/enable", mode);
            file.Set("mode_equalizer/coeffs/enables", Switches(mode));
            file.Set("mode_equalizer/params/enables", Switches(mode));

            file.Set("equalizer/enable", equalizer);
            file.Set("equalizer/coeffs/enables", Switches(equalizer));
            file.Set("equalizer/params/enables", Switches(equalizer));
            var bands = gains.Select((g, i) => Peaking(Bands[i], g)).ToArray();
            file.Set("equalizer/coeffs/a1", Column(bands, 3));
            file.Set("equalizer/coeffs/a2", Column(bands, 4));
            file.Set("equalizer/coeffs/b0", Column(bands, 0));
            file.Set("equalizer/coeffs/b1", Column(bands, 1));
            file.Set("equalizer/coeffs/b2", Column(bands, 2));
            file.Set("equalizer/params/q", Padded(gains.Select(g => Q(g).ToString("F2", CultureInfo.InvariantCulture))));
            file.Set("equalizer/params/gain", Padded(gains.Select(g => g.ToString(CultureInfo.InvariantCulture))));

            // Headroom for the boosted bands: down before, up after, and a limiter to catch the peaks.
            bool headroom = equalizer || mode;
            file.Set("amp1/enable", headroom);
            file.Set("amp2/enable", headroom);
            file.Set("alc/enable", headroom);
            if (!headroom) return;
            file.Set("amp1/gain", "-18");
            file.Set("amp2/gain", "18");
            file.Set("alc/threshold", "-18");
            file.Set("alc/ratio", "1000");
            file.Set("alc/attackTime", "0.001");
            file.Set("alc/releaseTime", "1.000");
        }

        /// <summary>Which preset a file holds.</summary>
        public static string Detect(ApoConfig file)
        {
            bool equalizer = file.IsOn("equalizer/enable"), mode = file.IsOn("mode_equalizer/enable");
            if (!equalizer) return mode ? Adventure : Flat;
            if (mode) return Custom;
            var gains = file.Numbers("equalizer/params/gain").Take(10).ToArray();
            var match = Presets.FirstOrDefault(p => p.Gains != null && p.Id != Flat && p.Id != Adventure
                                                    && p.Gains.Select(g => (double)g).SequenceEqual(gains));
            return match?.Id ?? Custom;
        }

        static double Q(int gain) => Sharpness[Math.Min(12, Math.Abs(gain))];

        /// <summary>The standard peaking filter from the Audio EQ Cookbook, as b0 b1 b2 a1 a2.</summary>
        public static double[] Peaking(double frequency, int gain)
        {
            double a = Math.Pow(10, gain / 40.0);
            double w = 2 * Math.PI * frequency / SampleRate;
            double alpha = Math.Sin(w) / (2 * Q(gain));
            double a0 = 1 + alpha / a, middle = -2 * Math.Cos(w) / a0;
            return new[] { (1 + alpha * a) / a0, middle, (1 - alpha * a) / a0, middle, (1 - alpha / a) / a0 };
        }

        // The files have room for twelve bands and use ten.
        static IEnumerable<string> Padded(IEnumerable<string> ten) => ten.Concat(new[] { "0", "0" });
        static IEnumerable<string> Switches(bool on) => Padded(Enumerable.Repeat(on ? "1" : "0", 10));
        static IEnumerable<string> Column(double[][] bands, int i) =>
            Padded(bands.Select(b => b[i].ToString("F8", CultureInfo.InvariantCulture)));
    }
}
