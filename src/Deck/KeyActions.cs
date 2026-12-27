using System;
using System.Collections.Generic;
using System.Linq;
using InzoneDeck.Devices;
using InzoneDeck.Hub;
using InzoneDeck.Protocol;
using Newtonsoft.Json.Linq;

namespace InzoneDeck.Deck
{
    /// <summary>A key press that cannot do anything now. The reason goes to the log.</summary>
    public sealed class UnavailableException : Exception
    {
        public UnavailableException(string message) : base(message) { }
    }

    /// <summary>What a key needs to draw itself or act.</summary>
    public sealed class KeyRequest
    {
        public DeviceView View;
        public DeviceManager Devices;
        public JObject Settings;
        /// <summary>Called with false if the headset does not take the change.</summary>
        public Action<bool> Done;

        /// <summary>The choice in the "What this key does" list.</summary>
        public string Mode(string otherwise) => Text("mode", otherwise);
        public string Text(string name, string otherwise)
        {
            var v = Settings[name]?.ToString();
            return string.IsNullOrEmpty(v) ? otherwise : v;
        }
        public int Number(string name, int otherwise) => int.TryParse(Text(name, ""), out int n) ? n : otherwise;
        public bool Flag(string name, bool otherwise) => bool.TryParse(Text(name, ""), out bool b) ? b : otherwise;

        public HeadsetLink Link => Devices.Link(View.Model);
    }

    /// <summary>One entry of the Stream Deck action list.</summary>
    public sealed class KeyAction
    {
        public Func<KeyRequest, KeyFace> Draw;
        public Action<KeyRequest> Press;
        /// <summary>Whether holding the key repeats it.</summary>
        public Func<KeyRequest, bool> Repeats = r => false;
    }

    public static class KeyActions
    {
        const string Prefix = "com.skyloftsoftworks.inzone-controller.";

        static readonly Dictionary<string, KeyAction> All = new Dictionary<string, KeyAction>
        {
            ["profile"] = Profile(),
            ["equalizer"] = Eq(),
            ["drc"] = Drc(),
            ["volume"] = Volume(),
            ["balance"] = Balance(),
            ["spatial"] = Spatial(),
            ["micvolume"] = MicVolume(),
            ["autogain"] = AutoGain(),
            ["noise"] = Noise(),
            ["ambientlevel"] = AmbientLevel(),
            ["focus"] = Focus(),
            ["poweroff"] = PowerOff(),
            ["guide"] = Switch(Feature.VoiceGuide, "VOICE GUIDE", "guide", h => h.VoiceGuide, (l, on, done) => l.SetVoiceGuide(on, done)),
            ["calls"] = Switch(Feature.CallSwitching, "CALL SWITCH", "calls", h => h.CallSwitching, (l, on, done) => l.SetCallSwitching(on, done)),
            ["battery"] = Battery(),
        };

        public static IEnumerable<string> Names => All.Keys;

        public static KeyAction Find(string uuid)
        {
            if (uuid == null || !uuid.StartsWith(Prefix)) return null;
            return All.TryGetValue(uuid.Substring(Prefix.Length), out var a) ? a : null;
        }

        // ---- Sound Profile section -------------------------------------------------------------

        static KeyAction Profile() => new KeyAction
        {
            Draw = r =>
            {
                bool cycle = r.Mode("cycle") == "cycle";
                string icon = cycle ? "profile-cycle" : "profile";
                if (NoSoundFile(r, r.View.Sound.Preset, icon, "PROFILE", out var face)) return face;
                if (cycle) return Shown(icon, "PROFILE", r.View.ProfileName);
                var id = r.Text("profile", null);
                var profile = r.Devices.Profiles().FirstOrDefault(p => p.Id == id);
                if (profile == null) return Unavailable(icon, "PROFILE", id == null ? "Choose one" : "Deleted");
                return Choice(icon, "PROFILE", profile.Name, r.View.ProfileId == id);
            },
            Press = r =>
            {
                NeedSoundFile(r, r.View.Sound.Preset);
                var profiles = r.Devices.Profiles();
                var id = r.Text("profile", null);
                if (r.Mode("cycle") == "cycle")
                {
                    if (profiles.Count == 0) throw new UnavailableException("INZONE Hub has no Sound Profiles.");
                    int now = profiles.ToList().FindIndex(p => p.Id == r.View.ProfileId);
                    id = profiles[(now + 1) % profiles.Count].Id;
                }
                if (id == null) throw new UnavailableException("No Sound Profile is chosen for this key.");
                r.Devices.SelectProfile(r.View, id);
            },
        };

        static string PresetIcon(string id)
        {
            switch (id)
            {
                case Equalizer.Flat: return "eq-flat";
                case "FPS1": return "eq-fps1";
                case "FPS2": return "eq-fps2";
                case "FPS3": return "eq-fps3";
                case Equalizer.Adventure: return "eq-adventure";
                case "BASS_BOOST": return "eq-bass";
                case "MUSIC_VIDEO": return "eq-music";
                case Equalizer.Custom: return "eq-custom";
                default: return "eq";
            }
        }

        static KeyAction Eq() => new KeyAction
        {
            Draw = r =>
            {
                var mode = r.Mode("cycle");
                var now = r.View.Sound.Preset;
                if (NoSoundFile(r, now, mode == "cycle" ? "eq" : PresetIcon(mode), "EQUALIZER", out var face)) return face;
                if (mode == "cycle") return Shown(PresetIcon(now), "EQUALIZER", Equalizer.Find(now).Short);
                return Choice(PresetIcon(mode), "EQUALIZER", Equalizer.Find(mode)?.Short ?? mode, now == mode);
            },
            Press = r =>
            {
                NeedSoundFile(r, r.View.Sound.Preset);
                var mode = r.Mode("cycle");
                if (mode == "cycle") mode = Next(Equalizer.Presets.Select(p => p.Id).ToArray(), r.View.Sound.Preset);
                if (Equalizer.Find(mode) == null) throw new UnavailableException("Unknown equalizer preset " + mode);
                r.Devices.SetPreset(r.View, mode);
            },
        };

        static KeyAction Drc() => new KeyAction
        {
            Draw = r =>
            {
                var mode = r.Mode("cycle");
                var now = r.View.Sound.Drc;
                if (NoSoundFile(r, now, mode == "cycle" ? "drc-high" : "drc-" + mode.ToLowerInvariant(), "DRC", out var face)) return face;
                if (mode == "cycle") return Choice("drc-" + now.ToLowerInvariant(), "DRC", now, now != "OFF");
                return Choice("drc-" + mode.ToLowerInvariant(), "DRC", mode, now == mode);
            },
            Press = r =>
            {
                NeedSoundFile(r, r.View.Sound.Drc);
                var mode = r.Mode("cycle");
                r.Devices.SetDrc(r.View, mode == "cycle" ? Next(new[] { "HIGH", "LOW", "OFF" }, r.View.Sound.Drc) : mode);
            },
        };

        // ---- Volume and Spatial Sound ----------------------------------------------------------

        static KeyAction Volume() => new KeyAction
        {
            Repeats = IsStep,
            Draw = r =>
            {
                string icon = StepIcon(r, "volume");
                if (r.View.Connection == Connection.Bluetooth)
                    return r.View.WindowsVolume == null ? Unavailable(icon, "VOLUME", "No signal") : Shown(icon, "VOLUME", r.View.WindowsVolume + "%");
                if (NoHeadset(r, Feature.Volume, r.View.Headset.Volume, icon, "VOLUME", out var face)) return face;
                return Shown(icon, "VOLUME", Percent(r.View.Headset.Volume.Value, 30));
            },
            Press = r =>
            {
                if (!IsStep(r)) return;
                int step = Direction(r) * r.Number("step", 2);
                if (r.View.Connection == Connection.Bluetooth && r.View.WindowsVolume != null)
                {
                    // Over Bluetooth, Windows' own volume takes the place of the headset's.
                    int percent = (int)Math.Round(r.View.WindowsVolume.Value + step * 100 / 30.0);
                    r.Devices.SetWindowsVolume(r.View.Game, Clamp(percent, 0, 100));
                    return;
                }
                NeedHeadset(r, Feature.Volume, r.View.Headset.Volume);
                Sent(r.Link.SetVolume(r.View.Headset.Volume.Value + step, r.Done));
            },
        };

        static KeyAction Balance() => new KeyAction
        {
            Repeats = r => r.Mode("game") == "game" || r.Mode("game") == "chat",
            Draw = r =>
            {
                var mode = r.Mode("game");
                string icon = mode == "game" || mode == "chat" ? "balance-" + mode : "balance";
                string label = mode == "game" ? "GAME +" : mode == "chat" ? "CHAT +" : "BALANCE";
                if (NoHeadset(r, Feature.Balance, r.View.Headset.Balance, icon, label, out var face)) return face;
                return Shown(icon, label, BalanceText(r.View.Headset.Balance.Value));
            },
            Press = r =>
            {
                var mode = r.Mode("game");
                if (mode == "show") return;
                NeedHeadset(r, Feature.Balance, r.View.Headset.Balance);
                int step = r.Number("step", 10);
                int target = mode == "center" ? 50 : r.View.Headset.Balance.Value + (mode == "chat" ? step : -step);
                Sent(r.Link.SetBalance(target, r.Done));
            },
        };

        /// <summary>INZONE Hub's own scale: five steps to each side.</summary>
        public static string BalanceText(int balance)
        {
            double side = Math.Abs(balance - 50) / 10.0;
            string amount = side.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
            return balance == 50 ? "CENTER" : (balance < 50 ? "GAME " : "CHAT ") + amount;
        }

        static KeyAction Spatial() => new KeyAction
        {
            Draw = r => NoSoundFile(r, r.View.Sound.Spatial, "spatial-on", "SPATIAL", out var face) ? face : OnOff("spatial", "SPATIAL", r.View.Sound.Spatial.Value),
            Press = r =>
            {
                NeedSoundFile(r, r.View.Sound.Spatial);
                r.Devices.SetSpatial(r.View, Wanted(r, r.View.Sound.Spatial.Value));
            },
        };

        // ---- Microphone ------------------------------------------------------------------------

        static KeyAction MicVolume() => new KeyAction
        {
            Repeats = IsStep,
            Draw = r =>
            {
                string icon = StepIcon(r, "mic");
                return r.View.MicVolume == null ? Unavailable(icon, "MIC", "No mic") : Shown(icon, "MIC", r.View.MicVolume + "%");
            },
            Press = r =>
            {
                if (!IsStep(r)) return;
                if (r.View.MicVolume == null) throw new UnavailableException($"Windows does not list a microphone for {r.View.Model.Name}.");
                r.Devices.SetWindowsVolume(r.View.Mic, Clamp(r.View.MicVolume.Value + Direction(r) * r.Number("step", 5), 0, 100));
            },
        };

        static KeyAction AutoGain() => new KeyAction
        {
            Draw = r => NoSoundFile(r, r.View.Sound.AutoGain, "autogain-on", "AUTO GAIN", out var face) ? face : OnOff("autogain", "AUTO GAIN", r.View.Sound.AutoGain.Value),
            Press = r =>
            {
                NeedSoundFile(r, r.View.Sound.AutoGain);
                r.Devices.SetAutoGain(r.View, Wanted(r, r.View.Sound.AutoGain.Value));
            },
        };

        // ---- Noise Cancelling ------------------------------------------------------------------

        static readonly string[] NoiseIcons = { "noise-off", "noise-cancelling", "ambient" };
        static readonly string[] NoiseNames = { "OFF", "CANCELLING", "AMBIENT" };

        static KeyAction Noise() => new KeyAction
        {
            Draw = r =>
            {
                int wanted = NoiseMode(r);
                if (NoHeadset(r, Feature.NoiseControl, r.View.Headset.NoiseMode, NoiseIcons[wanted < 0 ? 1 : wanted], "NOISE", out var face)) return face;
                int now = r.View.Headset.NoiseMode.Value;
                return wanted < 0 ? Choice(NoiseIcons[now], "NOISE", NoiseNames[now], now != 0) : Choice(NoiseIcons[wanted], "NOISE", NoiseNames[wanted], now == wanted);
            },
            Press = r =>
            {
                NeedHeadset(r, Feature.NoiseControl, r.View.Headset.NoiseMode);
                int wanted = NoiseMode(r);
                // The toggle leaves OFF out. Pressed while both are off, it starts with Noise Cancelling.
                if (wanted < 0) wanted = r.View.Headset.NoiseMode == 1 ? 2 : 1;
                Sent(r.Link.SetAmbientSound(wanted, null, null, r.Done));
            },
        };

        static int NoiseMode(KeyRequest r)
        {
            switch (r.Mode("cycle"))
            {
                case "off": return 0;
                case "nc": return 1;
                case "ambient": return 2;
                default: return -1;
            }
        }

        static KeyAction AmbientLevel() => new KeyAction
        {
            Repeats = IsStep,
            Draw = r =>
            {
                string icon = StepIcon(r, "ambient", "ambient-level");
                if (NoHeadset(r, Feature.NoiseControl, r.View.Headset.AmbientLevel, icon, "AMBIENT", out var face)) return face;
                face = Shown(icon, "AMBIENT", Percent(r.View.Headset.AmbientLevel.Value, 20));
                if (r.View.Headset.NoiseMode != 2) face.Look = Look.Off;
                return face;
            },
            Press = r =>
            {
                if (!IsStep(r)) return;
                NeedHeadset(r, Feature.NoiseControl, r.View.Headset.AmbientLevel);
                int level = Clamp(r.View.Headset.AmbientLevel.Value + Direction(r) * r.Number("step", 2), 1, 20);
                Sent(r.Link.SetAmbientSound(AmbientIfWanted(r), level, null, r.Done));
            },
        };

        static KeyAction Focus() => new KeyAction
        {
            Draw = r =>
            {
                if (NoHeadset(r, Feature.NoiseControl, r.View.Headset.FocusOnVoice, "focus-on", "VOICE FOCUS", out var face)) return face;
                return OnOff("focus", "VOICE FOCUS", r.View.Headset.FocusOnVoice.Value);
            },
            Press = r =>
            {
                NeedHeadset(r, Feature.NoiseControl, r.View.Headset.FocusOnVoice);
                bool on = Wanted(r, r.View.Headset.FocusOnVoice.Value);
                Sent(r.Link.SetAmbientSound(on ? AmbientIfWanted(r) : null, null, on, r.Done));
            },
        };

        /// <summary>The level and the voice focus are only heard in Ambient Sound, so by default the key switches to it.</summary>
        static int? AmbientIfWanted(KeyRequest r) => r.Flag("switchToAmbient", true) ? 2 : (int?)null;

        // ---- Device Settings and battery -------------------------------------------------------

        static KeyAction PowerOff() => new KeyAction
        {
            Draw = r =>
            {
                if (NoHeadset(r, Feature.AutoPowerOff, r.View.Headset.AutoPowerOff, "poweroff-on", "AUTO OFF", out var face)) return face;
                int minutes = r.View.Headset.AutoPowerOff.Value;
                face = OnOff("poweroff", "AUTO OFF", minutes > 0);
                if (minutes > 0 && r.View.Model.PowerOffMinutes.Length > 1) face.Value = minutes >= 60 ? minutes / 60 + " H" : minutes + " MIN";
                return face;
            },
            Press = r =>
            {
                NeedHeadset(r, Feature.AutoPowerOff, r.View.Headset.AutoPowerOff);
                var choices = r.View.Model.PowerOffMinutes;
                int minutes = r.Number("minutes", choices.Contains(15) ? 15 : choices[0]);
                if (!choices.Contains(minutes)) minutes = choices[0];
                Sent(r.Link.SetAutoPowerOff(Wanted(r, r.View.Headset.AutoPowerOff > 0) ? minutes : 0, r.Done));
            },
        };

        static KeyAction Switch(Feature feature, string label, string icon, Func<HeadsetState, bool?> read, Func<HeadsetLink, bool, Action<bool>, bool> write) => new KeyAction
        {
            Draw = r => NoHeadset(r, feature, read(r.View.Headset), icon + "-on", label, out var face) ? face : OnOff(icon, label, read(r.View.Headset).Value),
            Press = r =>
            {
                NeedHeadset(r, feature, read(r.View.Headset));
                Sent(write(r.Link, Wanted(r, read(r.View.Headset).Value), r.Done));
            },
        };

        static KeyAction Battery() => new KeyAction
        {
            Draw = r =>
            {
                bool buds = r.View.Model.Has(Feature.Earbuds);
                var mode = buds ? r.Mode("left") : "headset";
                // Keys made with version 0.1 can still ask for the lower of the two.
                if (mode == "lowest") mode = "left";
                string icon = "battery-" + mode;
                string label = mode == "left" ? "LEFT BUD" : mode == "right" ? "RIGHT BUD" : mode == "case" ? "CASE" : "BATTERY";
                int? level;
                KeyFace face;
                if (r.View.Connection == Connection.Bluetooth)
                {
                    // Windows only gives one level for the whole headset, so both earbud keys show the same.
                    if (mode == "case") return LastKnown(r, mode, icon, label) ?? Unavailable(icon, label, "USB only");
                    level = r.View.BluetoothBattery;
                    if (level == null) return Unavailable(icon, label, "Unknown");
                }
                else
                {
                    var h = r.View.Headset;
                    level = mode == "right" ? h.BatteryRight : mode == "case" ? h.BatteryCase : h.BatteryLeft;
                    if (NoHeadset(r, Feature.Battery, level, icon, label, out face)) return LastKnown(r, mode, icon, label) ?? face;
                }
                return new KeyFace { Icon = icon, Label = label, Value = r.View.ReadingBattery ? "READING" : level + "%", Gauge = level };
            },
            Press = r =>
            {
                var trouble = r.View.Connection == Connection.Bluetooth ? null : HeadsetTrouble(r, Feature.Battery, true);
                if (trouble != null)
                {
                    // Looks for the headset again too, in case it has only just been switched on.
                    r.Link?.Refresh();
                    throw new UnavailableException($"{r.View.Model.Name}: {trouble}");
                }
                r.Devices.ReadBattery(r.View, r.Done);
            },
        };

        /// <summary>The last level that was read, dimmed and with its age. Null if there never was one.</summary>
        static KeyFace LastKnown(KeyRequest r, string part, string icon, string label)
        {
            var last = r.View.Model.Has(Feature.Battery) ? r.Devices.LastBattery(r.View.Model, part) : null;
            if (last == null) return null;
            return new KeyFace { Icon = icon, Label = label, Value = last.Percent + "%", Note = $"({last.Age(DateTime.UtcNow)})", Gauge = last.Percent, Look = Look.Off };
        }

        // ---- Shared ----------------------------------------------------------------------------

        static bool IsStep(KeyRequest r) => r.Mode("up") != "show";
        static int Direction(KeyRequest r) => r.Mode("up") == "down" ? -1 : 1;
        static string StepIcon(KeyRequest r, string name, string plain = null)
        {
            var mode = r.Mode("up");
            return mode == "show" ? plain ?? name : name + (mode == "down" ? "-down" : "-up");
        }

        static bool Wanted(KeyRequest r, bool now)
        {
            var mode = r.Mode("toggle");
            return mode == "on" || mode != "off" && !now;
        }

        static string Next(string[] order, string now) => order[(Array.IndexOf(order, now) + 1) % order.Length];
        static int Clamp(int v, int min, int max) => Math.Max(min, Math.Min(max, v));
        static string Percent(int value, int full) => (int)Math.Round(value * 100.0 / full, MidpointRounding.AwayFromZero) + "%";

        static KeyFace Shown(string icon, string label, string value) => new KeyFace { Icon = icon, Label = label, Value = value };
        static KeyFace Choice(string icon, string label, string value, bool active) =>
            new KeyFace { Icon = icon, Label = label, Value = value, Look = active ? Look.On : Look.Off };
        static KeyFace OnOff(string icon, string label, bool on) => Choice(icon + (on ? "-on" : "-off"), label, on ? "ON" : "OFF", on);
        static KeyFace Unavailable(string icon, string label, string why) => new KeyFace { Icon = icon, Label = label, Value = why, Look = Look.Unavailable };

        /// <summary>Why a setting stored in the headset cannot be used now, short enough for a key. Null if it can.</summary>
        static string HeadsetTrouble(KeyRequest r, Feature feature, bool known)
        {
            var v = r.View;
            if (!v.Model.Has(feature)) return "Not on " + v.Model.Name.Replace("INZONE ", "");
            if (v.Connection == Connection.None) return "Unplugged";
            if (v.Connection == Connection.Bluetooth) return "USB only";
            if (v.HeldByHub) return "Close Hub";
            if (!v.HeadsetOn) return "Headset off";
            return known ? null : "No reading";
        }

        static bool NoHeadset(KeyRequest r, Feature feature, object value, string icon, string label, out KeyFace face)
        {
            var trouble = HeadsetTrouble(r, feature, value != null);
            face = trouble == null ? null : Unavailable(icon, label, trouble);
            return trouble != null;
        }

        static void NeedHeadset(KeyRequest r, Feature feature, object value)
        {
            var trouble = HeadsetTrouble(r, feature, value != null);
            if (trouble != null) throw new UnavailableException($"{r.View.Model.Name}: {trouble}");
        }

        static void Sent(bool ok)
        {
            if (!ok) throw new UnavailableException("The headset went away.");
        }

        /// <summary>The same for a setting INZONE Hub keeps in a sound file on the PC.</summary>
        static string SoundTrouble(KeyRequest r, bool known)
        {
            if (known) return null;
            if (r.View.Connection == Connection.None) return "Unplugged";
            return r.View.Connection == Connection.Bluetooth ? "USB only" : "Open Hub once";
        }

        static bool NoSoundFile(KeyRequest r, object value, string icon, string label, out KeyFace face)
        {
            var trouble = SoundTrouble(r, value != null);
            face = trouble == null ? null : Unavailable(icon, label, trouble);
            return trouble != null;
        }

        static void NeedSoundFile(KeyRequest r, object value)
        {
            var trouble = SoundTrouble(r, value != null);
            if (trouble != null) throw new UnavailableException($"{r.View.Model.Name}: {trouble}");
        }
    }
}
