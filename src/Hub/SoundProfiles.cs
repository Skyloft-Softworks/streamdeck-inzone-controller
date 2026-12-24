using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace InzoneDeck.Hub
{
    /// <summary>A Sound Profile. Wraps the JSON object, so fields this plugin does not know survive a save.</summary>
    public sealed class SoundProfile
    {
        static readonly string[] GainKeys =
        {
            "EQGain_31_5Hz", "EQGain_63Hz", "EQGain_125Hz", "EQGain_250Hz", "EQGain_500Hz",
            "EQGain_1kHz", "EQGain_2kHz", "EQGain_4kHz", "EQGain_8kHz", "EQGain_16kHz",
        };

        readonly JObject json;
        public SoundProfile(JObject json) => this.json = json;

        public string Id => (string)json["ProfileID"];
        public string Name => (string)json["ProfileName"] ?? "";
        public string Preset { get => (string)json["EQPreset"]; set => json["EQPreset"] = value; }
        public bool Immersive => (string)json["EQAxis"] == "IMMERSIVE";
        public bool Spatial { get => (bool?)json["Surround"] ?? false; set => json["Surround"] = value; }
        public string Drc { get => (string)json["DynamicRangeCompression"]; set => json["DynamicRangeCompression"] = value; }
        public int[] CustomGains => GainKeys.Select(k => (int)Math.Round((double?)json[k] ?? 0)).ToArray();
    }

    public sealed class SoundProfileFile
    {
        readonly JArray json;
        public readonly IList<SoundProfile> Profiles;

        public SoundProfileFile(string text)
        {
            json = JArray.Parse(text);
            Profiles = json.OfType<JObject>().Select(o => new SoundProfile(o)).ToList();
        }

        public SoundProfile Find(string id) => Profiles.FirstOrDefault(p => p.Id == id);

        /// <summary>The text laid out as INZONE Hub lays it out.</summary>
        public override string ToString()
        {
            var text = new StringWriter(new StringBuilder(), CultureInfo.InvariantCulture) { NewLine = "\r\n" };
            using (var writer = new JsonTextWriter(text) { Formatting = Formatting.Indented }) json.WriteTo(writer);
            return text.ToString();
        }
    }
}
