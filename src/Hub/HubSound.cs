using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using InzoneDeck.Devices;

namespace InzoneDeck.Hub
{
    /// <summary>The sound settings in force for one headset. Null means there is no file to tell.</summary>
    public sealed class SoundState
    {
        public string Preset;
        public string Drc;
        public bool? Spatial;
        public bool? AutoGain;
    }

    public sealed class SoundFileMissingException : Exception
    {
        public SoundFileMissingException() : base("INZONE Hub has not made a sound file for this headset yet. Open INZONE Hub once with the headset connected.") { }
    }

    /// <summary>
    /// The settings that live on the PC instead of in the headset: Sound Profile, Equalizer, Dynamic
    /// Range Control, Spatial Sound and Auto Gain Control. INZONE Hub keeps them in SoundProfile.json and
    /// hands them to Sony's audio driver in one file for each audio device. Both are updated here.
    /// </summary>
    public sealed class HubSound
    {
        static readonly string[] Dynamics =
        {
            "uthreshold", "uratio", "uattackTime", "ureleaseTime", "lthreshold", "lratio", "lattackTime", "lreleaseTime",
            "sthreshold", "sratio", "sattackTime", "sreleaseTime",
        };
        static readonly string[] High = { "-15", "5.0", "0.015", "0.050", "-35", "5.0", "0.005", "0.100", "-50", "2.2", "0.030", "0.050" };
        static readonly string[] Low = { "-15", "2.5", "0.015", "0.050", "-35", "2.5", "0.005", "0.100", "-50", "1.9", "0.030", "0.050" };
        static readonly string[] AutoGain = { "-12", "2.0", "0.010", "0.200", "-44", "2.0", "0.010", "0.200", "-64", "3.0", "0.010", "0.200" };

        readonly IPlatform platform;
        readonly HashSet<string> backedUp = new HashSet<string>();
        readonly Dictionary<string, Tuple<DateTime, string>> cache = new Dictionary<string, Tuple<DateTime, string>>();

        public HubSound(IPlatform platform) => this.platform = platform;

        string ProfilesPath => Path.Combine(platform.AppDataFolder, "SoundProfile.json");
        string DeviceFile(AudioEndpoint e) => Path.Combine(platform.AppDataFolder, "APO", e.Guid + ".yaml");
        string PersonalFolder => Path.Combine(platform.AppDataFolder, "VirtualizeUser");
        string StandardFolder => Path.Combine(platform.ProgramDataFolder, "VirtualizeStandard");

        public IList<SoundProfile> Profiles() => LoadProfiles()?.Profiles ?? new List<SoundProfile>();

        /// <summary>The selected profile, or the first one if INZONE Hub never saved a choice.</summary>
        public SoundProfile Selected(IList<SoundProfile> profiles)
        {
            var id = platform.SelectedProfileId;
            return profiles.FirstOrDefault(p => p.Id == id) ?? profiles.FirstOrDefault();
        }

        public SoundState Read(AudioEndpoint game, AudioEndpoint mic)
        {
            var state = new SoundState();
            var sound = Load(game);
            if (sound != null)
            {
                state.Preset = Equalizer.Detect(sound);
                state.Drc = !sound.IsOn("drc/enable") ? "OFF" : sound.Number("drc/uratio") >= 3.75 ? "HIGH" : "LOW";
                state.Spatial = sound.IsOn("virtualizer/enable") && (sound.Get("virtualizer/cef_name_hki") ?? "").Contains("hrtf");
            }
            var voice = Load(mic);
            if (voice != null) state.AutoGain = voice.IsOn("drc/enable");
            return state;
        }

        public void SetPreset(Model model, AudioEndpoint game, string preset) =>
            Change(game, p => p.Preset = preset, (f, p) => ApplyPreset(f, preset, p));

        public void SetDrc(Model model, AudioEndpoint game, string level) =>
            Change(game, p => p.Drc = level, (f, p) => ApplyDrc(f, level));

        public void SetSpatial(Model model, AudioEndpoint game, bool on) =>
            Change(game, p => p.Spatial = on, (f, p) => ApplySpatial(f, model, on));

        /// <summary>Selects a profile and applies everything in it, as clicking it in INZONE Hub does.</summary>
        public void SelectProfile(Model model, AudioEndpoint game, string id)
        {
            var profile = LoadProfiles()?.Find(id) ?? throw new InvalidOperationException("That Sound Profile no longer exists.");
            var file = Load(game) ?? throw new SoundFileMissingException();
            ApplyPreset(file, Equalizer.Find(profile.Preset) == null ? Equalizer.Flat : profile.Preset, profile);
            ApplyDrc(file, profile.Drc ?? "OFF");
            ApplySpatial(file, model, profile.Spatial);
            Save(DeviceFile(game), file.ToString(), false);
            platform.SelectedProfileId = id;
        }

        public void SetAutoGain(AudioEndpoint mic, bool on)
        {
            var file = Load(mic) ?? throw new SoundFileMissingException();
            ApplyDynamics(file, on ? AutoGain : null);
            Save(DeviceFile(mic), file.ToString(), false);
        }

        /// <summary>Changes one setting of the selected profile, in the driver's file first because that is what is heard.</summary>
        void Change(AudioEndpoint game, Action<SoundProfile> save, Action<ApoConfig, SoundProfile> apply)
        {
            var file = Load(game) ?? throw new SoundFileMissingException();
            var profiles = LoadProfiles();
            var profile = profiles == null ? null : Selected(profiles.Profiles);
            apply(file, profile);
            Save(DeviceFile(game), file.ToString(), false);
            if (profile == null) return;
            save(profile);
            Save(ProfilesPath, profiles.ToString(), true);
        }

        static void ApplyPreset(ApoConfig file, string preset, SoundProfile profile) =>
            Equalizer.Apply(file, preset, profile?.CustomGains ?? new int[10], profile?.Immersive ?? false);

        static void ApplyDrc(ApoConfig file, string level) =>
            ApplyDynamics(file, level == "HIGH" ? High : level == "LOW" ? Low : null);

        static void ApplyDynamics(ApoConfig file, string[] values)
        {
            file.Set("drc/enable", values != null);
            if (values == null) return;
            for (int i = 0; i < Dynamics.Length; i++) file.Set("drc/" + Dynamics[i], values[i]);
        }

        void ApplySpatial(ApoConfig file, Model model, bool on)
        {
            file.Set("virtualizer/enable", true);
            if (!on)
            {
                file.Set("virtualizer/rootpath", StandardFolder);
                file.Set("virtualizer/cef_name_hki", "downmix.hki");
                file.Set("virtualizer/coef_name_ba", "");
                file.Set("virtualizer/alc_cfg_name", model.Key == "h6air" ? "alc_for_downmix.cfg" : "alc.cfg");
                return;
            }

            // Spatial Sound personalised with Sony's phone app wins over the standard one, and the
            // variant for the chosen ear tips wins over the plain one.
            var tips = model.Has(Feature.Earbuds) && platform.IsEarTipSoundConfigured() ? new[] { "_A", "" } : new[] { "" };
            var choices = tips.Select(t => Tuple.Create("personalized_hrtf.hki", model.PersonalSpatialFile + t + ".ba"))
                .Concat(tips.Select(t => Tuple.Create("standard_hrtf.hki", model.SpatialFile + "_standard" + t + ".ba")));
            var choice = choices.FirstOrDefault(c => File.Exists(Path.Combine(PersonalFolder, c.Item1)) && File.Exists(Path.Combine(PersonalFolder, c.Item2)))
                ?? throw new InvalidOperationException("INZONE Hub has not prepared Spatial Sound for this headset yet. Turn it on in INZONE Hub once.");
            file.Set("virtualizer/rootpath", PersonalFolder);
            file.Set("virtualizer/cef_name_hki", choice.Item1);
            file.Set("virtualizer/coef_name_ba", choice.Item2);
            file.Set("virtualizer/alc_cfg_name", "alc.cfg");
        }

        ApoConfig Load(AudioEndpoint endpoint)
        {
            if (endpoint == null) return null;
            var text = ReadShared(DeviceFile(endpoint));
            return text == null ? null : new ApoConfig(text);
        }

        SoundProfileFile LoadProfiles()
        {
            var text = ReadShared(ProfilesPath);
            if (string.IsNullOrWhiteSpace(text)) return null;
            try { return new SoundProfileFile(text); }
            catch (Newtonsoft.Json.JsonException ex)
            {
                Log.Error("SoundProfile.json", ex);
                return null;
            }
        }

        string ReadShared(string path)
        {
            lock (cache)
            {
                if (!File.Exists(path)) return null;
                var stamp = File.GetLastWriteTimeUtc(path);
                if (cache.TryGetValue(path, out var known) && known.Item1 == stamp) return known.Item2;
                var text = Retry(() =>
                {
                    using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var reader = new StreamReader(stream, Encoding.UTF8)) return reader.ReadToEnd();
                });
                cache[path] = Tuple.Create(stamp, text);
                return text;
            }
        }

        void Save(string path, string text, bool byteOrderMark)
        {
            lock (cache)
            {
                BackUp(path);
                Retry(() =>
                {
                    // Written in place rather than replaced, so the file keeps the permissions the driver relies on.
                    using (var stream = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.Read))
                    {
                        var bytes = new UTF8Encoding(byteOrderMark);
                        var body = bytes.GetPreamble().Concat(bytes.GetBytes(text)).ToArray();
                        stream.Write(body, 0, body.Length);
                        stream.SetLength(body.Length);
                    }
                    return true;
                });
                cache.Remove(path);
            }
        }

        /// <summary>Keeps the file as it was before this plugin first changed it.</summary>
        void BackUp(string path)
        {
            if (!backedUp.Add(path)) return;
            var folder = Path.Combine(platform.DataFolder, "Backup");
            Directory.CreateDirectory(folder);
            var copy = Path.Combine(folder, Path.GetFileName(path));
            if (!File.Exists(copy)) File.Copy(path, copy);
        }

        /// <summary>INZONE Hub or the driver may have a file open for a moment.</summary>
        static T Retry<T>(Func<T> work)
        {
            for (int attempt = 1; ; attempt++)
            {
                try { return work(); }
                catch (IOException) when (attempt < 6) { Thread.Sleep(40 * attempt); }
            }
        }
    }
}
