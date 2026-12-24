using System;
using System.Collections.Generic;
using System.Linq;
using InzoneDeck.Protocol;

namespace InzoneDeck.Devices
{
    [Flags]
    public enum Feature
    {
        None = 0,
        Volume = 1,
        Balance = 2,
        NoiseControl = 4,
        AutoPowerOff = 8,
        VoiceGuide = 16,
        CallSwitching = 32,
        Battery = 64,
        /// <summary>Separate batteries for left, right and the charging case.</summary>
        Earbuds = 128,
    }

    public sealed class Model
    {
        public string Key;
        public string Name;
        /// <summary>The id the headset gives for itself.</summary>
        public int Id;
        /// <summary>USB product ids, of the dongle or of the headset's own cable.</summary>
        public int[] ProductIds;
        /// <summary>The dongle takes commands over a serial port, which only one program can hold.</summary>
        public bool Serial;
        public Feature Features;
        /// <summary>The name of this model's files in INZONE Hub's spatial sound folder.</summary>
        public string SpatialFile;
        public string PersonalSpatialFile;
        /// <summary>Lengths the headset accepts for Automatic Power Off, in minutes.</summary>
        public int[] PowerOffMinutes = { 5, 15, 30, 60, 180 };

        public bool Has(Feature f) => (Features & f) == f;

        public IEnumerable<Setting> Settings()
        {
            if (Has(Feature.Battery)) yield return Setting.Battery;
            if (Has(Feature.Volume)) yield return Setting.Volume;
            if (Has(Feature.Balance)) yield return Setting.Balance;
            if (Has(Feature.NoiseControl)) yield return Setting.AmbientSound;
            if (Has(Feature.AutoPowerOff)) yield return Setting.AutoPowerOff;
            if (Has(Feature.VoiceGuide)) yield return Setting.VoiceGuide;
            if (Has(Feature.CallSwitching)) yield return Setting.CallSwitching;
        }
    }

    public static class Models
    {
        public const int SonyVendorId = 0x054C;

        const Feature Wireless = Feature.Volume | Feature.Balance | Feature.AutoPowerOff | Feature.Battery;

        // INZONE Buds are the only model this has been designed against first hand. The others follow
        // INZONE Hub's documentation and the public protocol notes.
        public static readonly Model[] All =
        {
            new Model
            {
                Key = "buds", Name = "INZONE Buds", Id = 4, ProductIds = new[] { 0x0EC2 },
                Features = Wireless | Feature.NoiseControl | Feature.VoiceGuide | Feature.CallSwitching | Feature.Earbuds,
                SpatialFile = "WF-G700N", PersonalSpatialFile = "WF-G700N", PowerOffMinutes = new[] { 15 },
            },
            new Model
            {
                Key = "h9ii", Name = "INZONE H9 II", Id = 5, ProductIds = new[] { 0x0FA8 },
                Features = Wireless | Feature.NoiseControl | Feature.VoiceGuide,
                SpatialFile = "WH-G910N", PersonalSpatialFile = "YY2987",
            },
            new Model
            {
                Key = "h9", Name = "INZONE H9", Id = 0, ProductIds = new[] { 0x0E53 }, Serial = true,
                Features = Wireless | Feature.NoiseControl,
                SpatialFile = "WH-G900N", PersonalSpatialFile = "WH-G900N",
            },
            new Model
            {
                Key = "h7", Name = "INZONE H7", Id = 1, ProductIds = new[] { 0x0E53 }, Serial = true,
                Features = Wireless,
                SpatialFile = "WH-G700", PersonalSpatialFile = "WH-G700",
            },
            new Model
            {
                Key = "h5", Name = "INZONE H5", Id = 3, ProductIds = new[] { 0x0EBF },
                Features = Wireless,
                SpatialFile = "WH-G500", PersonalSpatialFile = "WH-G500",
            },
            new Model
            {
                Key = "h3", Name = "INZONE H3", Id = 2, ProductIds = new[] { 0x0DFD, 0x0E47 },
                SpatialFile = "MDR-G300", PersonalSpatialFile = "MDR-G300",
            },
            new Model
            {
                Key = "e9", Name = "INZONE E9", Id = 6, ProductIds = new[] { 0x0F80, 0x0F81 },
                SpatialFile = "YY2989", PersonalSpatialFile = "YY2989",
            },
            new Model
            {
                Key = "h6air", Name = "INZONE H6 Air", Id = 7, ProductIds = new[] { 0x0FC0, 0x0FC1 },
                SpatialFile = "YY2990", PersonalSpatialFile = "YY2990",
            },
        };

        public static Model ByKey(string key) => All.FirstOrDefault(m => m.Key == key);

        /// <summary>The model behind a product id. H9 and H7 share one, and only the headset's own id tells them apart.</summary>
        public static Model ByProduct(int productId, int? modelId)
        {
            var candidates = All.Where(m => m.ProductIds.Contains(productId)).ToArray();
            return candidates.FirstOrDefault(m => m.Id == modelId) ?? candidates.FirstOrDefault();
        }

        /// <summary>The model in a Bluetooth device's name. The longest match wins, so "INZONE H9 II" is not taken for an H9.</summary>
        public static Model ByName(string name)
        {
            if (name == null) return null;
            return All.Where(m => name.IndexOf(m.Name, StringComparison.OrdinalIgnoreCase) >= 0)
                      .OrderByDescending(m => m.Name.Length).FirstOrDefault();
        }
    }
}
