using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

namespace InzoneDeck.Devices
{
    public sealed class BatteryReading
    {
        public int Percent;
        public DateTime At;     // UTC

        /// <summary>How long ago this was, short enough for a key.</summary>
        public string Age(DateTime now)
        {
            var age = now - At;
            if (age.TotalHours < 1) return Math.Max(1, (int)age.TotalMinutes) + "m ago";
            return age.TotalDays < 1 ? (int)age.TotalHours + "h ago" : (int)age.TotalDays + "d ago";
        }
    }

    /// <summary>
    /// The last level each battery reported. A headset that is off or in its case cannot be asked, so this
    /// is all there is to show then. Kept in a file, because the PC may be restarted in between.
    /// </summary>
    public sealed class BatteryMemory
    {
        static readonly TimeSpan SaveEvery = TimeSpan.FromMinutes(1);

        readonly string path;
        readonly object gate = new object();
        readonly Dictionary<string, BatteryReading> readings;
        DateTime saved;

        public BatteryMemory(string path)
        {
            this.path = path;
            try
            {
                if (File.Exists(path)) readings = JsonConvert.DeserializeObject<Dictionary<string, BatteryReading>>(File.ReadAllText(path));
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException) { Log.Error("Last battery levels", ex); }
            readings = readings ?? new Dictionary<string, BatteryReading>();
        }

        /// <param name="part">"left", "right", "case" or "headset".</param>
        public BatteryReading Last(Model model, string part)
        {
            lock (gate)
                return readings.TryGetValue(model.Key + "/" + part, out var r) && r != null ? new BatteryReading { Percent = r.Percent, At = r.At } : null;
        }

        public void Remember(Model model, Protocol.HeadsetState state, DateTime now)
        {
            lock (gate)
            {
                bool changed = false;
                if (model.Has(Feature.Earbuds))
                {
                    changed |= Set(model.Key + "/left", state.BatteryLeft, now);
                    changed |= Set(model.Key + "/right", state.BatteryRight, now);
                    changed |= Set(model.Key + "/case", state.BatteryCase, now);
                }
                else changed |= Set(model.Key + "/headset", state.BatteryLeft, now);
                if (!changed && now - saved < SaveEvery) return;
                saved = now;
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    File.WriteAllText(path, JsonConvert.SerializeObject(readings, Formatting.Indented));
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { Log.Error("Last battery levels", ex); }
            }
        }

        bool Set(string key, int? percent, DateTime now)
        {
            if (percent == null) return false;
            bool changed = !readings.TryGetValue(key, out var before) || before == null || before.Percent != percent;
            readings[key] = new BatteryReading { Percent = percent.Value, At = now };
            return changed;
        }
    }
}
