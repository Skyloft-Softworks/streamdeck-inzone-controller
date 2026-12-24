using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using InzoneDeck.Hub;
using InzoneDeck.Protocol;

namespace InzoneDeck.Devices
{
    public enum Connection { None, Usb, Bluetooth }

    /// <summary>Everything known about one headset at one moment.</summary>
    public sealed class DeviceView
    {
        public Model Model;
        public Connection Connection;
        /// <summary>The dongle answers for a headset that is switched on. Always true for wired models.</summary>
        public bool HeadsetOn;
        /// <summary>The dongle can only be used by one program, and INZONE Hub has it.</summary>
        public bool HeldByHub;
        public HeadsetState Headset = new HeadsetState();
        public SoundState Sound = new SoundState();
        public AudioEndpoint Game, Mic;
        public int? WindowsVolume;
        public int? MicVolume;
        public int? BluetoothBattery;
        public string ProfileId, ProfileName;
        /// <summary>A key was pressed to read the battery and the answer is on its way.</summary>
        public bool ReadingBattery;
    }

    /// <summary>Finds the headsets, keeps their state fresh and passes changes on to the right place.</summary>
    public sealed class DeviceManager : IDisposable
    {
        /// <summary>Long enough to see that the key did something, even when the level turns out the same.</summary>
        const int ShowReadingMs = 600;
        const int PollMs = 1000, ScanEveryPolls = 3, BluetoothEveryPolls = 60;

        readonly IPlatform platform;
        readonly HubSound sound;
        readonly BatteryMemory batteries;
        readonly object gate = new object();
        /// <summary>Held while files and volumes are read or changed, so a poll cannot bring back an older value.</summary>
        readonly object pcGate = new object();
        readonly Dictionary<string, Tuple<Dongle, HeadsetLink>> links = new Dictionary<string, Tuple<Dongle, HeadsetLink>>();
        readonly Dictionary<string, DateTime> retryAfter = new Dictionary<string, DateTime>();
        readonly Dictionary<string, DeviceView> pcSide = new Dictionary<string, DeviceView>();
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly ConcurrentDictionary<string, bool> readingBattery = new ConcurrentDictionary<string, bool>();
        IList<Dongle> dongles = new List<Dongle>();
        IList<AudioEndpoint> endpoints = new List<AudioEndpoint>();
        volatile bool disposed;
        bool scanRequested = true, hubRunning;
        /// <summary>The trouble each part last had. The same trouble repeats every second and is logged once.</summary>
        readonly ConcurrentDictionary<string, string> troubles = new ConcurrentDictionary<string, string>();

        public event Action Changed;

        public DeviceManager(IPlatform platform)
        {
            this.platform = platform;
            sound = new HubSound(platform);
            batteries = new BatteryMemory(Path.Combine(platform.DataFolder, "battery.json"));
        }

        public bool HubRunning => hubRunning;

        public void Start() => new Thread(Run) { IsBackground = true, Name = "Devices" }.Start();

        /// <summary>Looks for new devices now, for example because the settings panel was opened.</summary>
        public void Rescan()
        {
            scanRequested = true;
            wake.Set();
        }

        public IList<SoundProfile> Profiles() => sound.Profiles();

        void Run()
        {
            for (int poll = 0; !disposed; poll++)
            {
                if (scanRequested || poll % ScanEveryPolls == 0)
                {
                    scanRequested = false;
                    Try("Scan", () => { Scan(); return true; }, false);
                }
                bool batteryDue = poll % BluetoothEveryPolls == 0;
                Try("PC settings", () => { ReadPcSide(batteryDue); return true; }, false);
                RememberBatteries();
                Changed?.Invoke();
                wake.WaitOne(PollMs);
            }
        }

        /// <summary>Keeps trouble in one part, such as the sound devices, from taking the others down with it.</summary>
        T Try<T>(string part, Func<T> work, T otherwise)
        {
            try
            {
                var result = work();
                troubles.TryRemove(part, out _);
                return result;
            }
            catch (Exception ex)
            {
                if (!troubles.TryGetValue(part, out var before) || before != ex.Message) Log.Error(part, ex);
                troubles[part] = ex.Message;
                return otherwise;
            }
        }

        void RememberBatteries()
        {
            Tuple<Dongle, HeadsetLink>[] open;
            lock (gate) open = links.Values.ToArray();
            foreach (var link in open)
            {
                var state = link.Item2.State;
                // H9 and H7 share a dongle, so the level waits until the headset has said which one it is.
                if (state.Linked && state.ModelId != null) batteries.Remember(Models.ByProduct(link.Item1.ProductId, state.ModelId), state, DateTime.UtcNow);
            }
        }

        public BatteryReading LastBattery(Model model, string part) => batteries.Last(model, part);

        void Scan()
        {
            var found = Try("Finding dongles", platform.FindDongles, dongles);
            hubRunning = Try("Finding INZONE Hub", platform.IsHubRunning, hubRunning);
            var foundEndpoints = Try("Finding sound devices", platform.FindEndpoints, endpoints);
            var closing = new List<HeadsetLink>();
            lock (gate)
            {
                foreach (var path in links.Keys.ToArray())
                {
                    var dongle = found.FirstOrDefault(d => d.Path == path);
                    if (dongle != null && !(dongle.Serial && hubRunning)) continue;
                    closing.Add(links[path].Item2);
                    links.Remove(path);
                }
                dongles = found;
                endpoints = foundEndpoints;
            }
            foreach (var link in closing) link.Dispose();

            foreach (var dongle in found)
            {
                lock (gate)
                {
                    if (links.ContainsKey(dongle.Path) || dongle.Serial && hubRunning) continue;
                    if (retryAfter.TryGetValue(dongle.Path, out var time) && DateTime.UtcNow < time) continue;
                    retryAfter[dongle.Path] = DateTime.UtcNow.AddSeconds(10);
                }
                Connect(dongle);
            }
        }

        void Connect(Dongle dongle)
        {
            HeadsetLink link;
            try
            {
                link = new HeadsetLink(platform.Open(dongle), id => Models.ByProduct(dongle.ProductId, id).Settings());
            }
            catch (Exception ex)
            {
                Log.Error($"Opening dongle {dongle.ProductId:X4}", ex);
                return;
            }
            link.Changed += () => Changed?.Invoke();
            link.Closed += () =>
            {
                lock (gate)
                {
                    if (!links.TryGetValue(dongle.Path, out var known) || known.Item2 != link) return;
                    links.Remove(dongle.Path);
                }
                link.Dispose();
                Changed?.Invoke();
            };
            lock (gate) links[dongle.Path] = Tuple.Create(dongle, link);
            Log.Info($"Dongle {dongle.ProductId:X4} opened");
            link.Start();
        }

        /// <summary>Reads what Windows and INZONE Hub's files know, which does not come from the headset.</summary>
        void ReadPcSide(bool bluetoothBattery)
        {
            lock (pcGate) ReadPcSideLocked(bluetoothBattery);
        }

        void ReadPcSideLocked(bool bluetoothBattery)
        {
            IList<AudioEndpoint> all;
            lock (gate) all = endpoints;
            var profiles = sound.Profiles();
            var selected = sound.Selected(profiles);
            foreach (var model in Models.All)
            {
                var usb = all.Where(e => e.VendorId == Models.SonyVendorId && BelongsTo(e.ProductId, model)).ToArray();
                bool bluetooth = usb.Length == 0;
                var mine = bluetooth ? all.Where(e => e.VendorId != Models.SonyVendorId && Models.ByName(e.Name) == model).ToArray() : usb;
                var view = new DeviceView
                {
                    Model = model,
                    Connection = mine.Length == 0 ? Connection.None : bluetooth ? Connection.Bluetooth : Connection.Usb,
                    Mic = mine.FirstOrDefault(e => e.Capture),
                    Game = mine.FirstOrDefault(e => !e.Capture && e.Name.IndexOf("Chat", StringComparison.OrdinalIgnoreCase) < 0),
                    ProfileId = selected?.Id,
                    ProfileName = selected?.Name,
                };
                if (view.Mic != null) view.MicVolume = Try("Microphone volume", () => platform.GetVolume(view.Mic.Id), null);
                if (!bluetooth) view.Sound = Try("Sound files", () => sound.Read(view.Game, view.Mic), view.Sound);
                else if (mine.Length > 0)
                {
                    if (view.Game != null) view.WindowsVolume = Try("Windows volume", () => platform.GetVolume(view.Game.Id), null);
                    DeviceView before;
                    lock (gate) pcSide.TryGetValue(model.Key, out before);
                    // Looking through every Bluetooth device is slow, so only now and then.
                    bool ask = bluetoothBattery || before?.Connection != Connection.Bluetooth;
                    view.BluetoothBattery = ask ? Try("Bluetooth battery", () => platform.BluetoothBattery(model), null) : before.BluetoothBattery;
                }
                lock (gate) pcSide[model.Key] = view;
            }
        }

        /// <summary>Whether a USB device is this model, asking the headset where two models share a dongle.</summary>
        bool BelongsTo(int productId, Model model)
        {
            if (!model.ProductIds.Contains(productId)) return false;
            int? id;
            lock (gate) id = links.Values.FirstOrDefault(l => l.Item1.ProductId == productId)?.Item2.State.ModelId;
            return id == null || Models.ByProduct(productId, id) == model;
        }

        HeadsetLink LinkOf(Model model)
        {
            lock (gate)
                return links.Values.FirstOrDefault(l => Models.ByProduct(l.Item1.ProductId, l.Item2.State.ModelId ?? model.Id) == model)?.Item2;
        }

        public DeviceView View(Model model)
        {
            var link = LinkOf(model);
            lock (gate)
            {
                pcSide.TryGetValue(model.Key, out var known);
                var view = new DeviceView { Model = model, ReadingBattery = readingBattery.ContainsKey(model.Key) };
                if (known != null)
                {
                    view.Connection = known.Connection;
                    view.Game = known.Game;
                    view.Mic = known.Mic;
                    view.Sound = known.Sound;
                    view.MicVolume = known.MicVolume;
                    view.WindowsVolume = known.WindowsVolume;
                    view.BluetoothBattery = known.BluetoothBattery;
                    view.ProfileId = known.ProfileId;
                    view.ProfileName = known.ProfileName;
                }
                bool wired = model.Features == Feature.None;
                view.HeldByHub = hubRunning && model.Serial && dongles.Any(d => model.ProductIds.Contains(d.ProductId));
                if (link != null)
                {
                    view.Headset = link.State;
                    // The dongle can stay plugged in while the headset itself is on Bluetooth.
                    if (view.Headset.Linked || view.Connection != Connection.Bluetooth) view.Connection = Connection.Usb;
                }
                view.HeadsetOn = view.Connection == Connection.Bluetooth || view.Headset.Linked
                                 || view.Connection == Connection.Usb && (wired || view.HeldByHub);
                return view;
            }
        }

        /// <summary>The model a new key should start with: one that is switched on, else one that is plugged in.</summary>
        public Model Preferred()
        {
            var views = Models.All.Select(View).ToArray();
            return (views.FirstOrDefault(v => v.HeadsetOn) ?? views.FirstOrDefault(v => v.Connection != Connection.None))?.Model ?? Models.All[0];
        }

        public HeadsetLink Link(Model model) => LinkOf(model);

        /// <summary>Fetches the battery level now, from the headset or, over Bluetooth, from Windows.</summary>
        public void ReadBattery(DeviceView v, Action<bool> done)
        {
            var key = v.Model.Key;
            if (!readingBattery.TryAdd(key, true)) return;
            Changed?.Invoke();
            var shown = Task.Delay(ShowReadingMs);
            Action<bool> finish = ok => shown.ContinueWith(_ =>
            {
                readingBattery.TryRemove(key, out bool _);
                Changed?.Invoke();
                done(ok);
            });

            var link = LinkOf(v.Model);
            if (v.Connection != Connection.Bluetooth && link != null) link.ReadBattery(finish);
            else Task.Run(() =>
            {
                bool ok = false;
                try
                {
                    lock (pcGate) ReadPcSideLocked(true);
                    ok = View(v.Model).BluetoothBattery != null;
                }
                catch (Exception ex) { Log.Error("Reading the battery", ex); }
                finish(ok);
            });
        }

        public void SetPreset(DeviceView v, string preset) => Sound(v, v.Game, () => sound.SetPreset(v.Model, v.Game, preset));
        public void SetDrc(DeviceView v, string level) => Sound(v, v.Game, () => sound.SetDrc(v.Model, v.Game, level));
        public void SetSpatial(DeviceView v, bool on) => Sound(v, v.Game, () => sound.SetSpatial(v.Model, v.Game, on));
        public void SelectProfile(DeviceView v, string id) => Sound(v, v.Game, () => sound.SelectProfile(v.Model, v.Game, id));
        public void SetAutoGain(DeviceView v, bool on) => Sound(v, v.Mic, () => sound.SetAutoGain(v.Mic, on));

        void Sound(DeviceView v, AudioEndpoint endpoint, Action change)
        {
            if (endpoint == null) throw new InvalidOperationException($"Windows does not list {v.Model.Name} as a sound device.");
            Apply(change);
        }

        public void SetWindowsVolume(AudioEndpoint endpoint, int percent)
        {
            Apply(() => platform.SetVolume(endpoint.Id, percent));
        }

        void Apply(Action change)
        {
            lock (pcGate)
            {
                change();
                // Shows the change at once instead of at the next poll.
                ReadPcSideLocked(false);
            }
            Changed?.Invoke();
        }

        public IEnumerable<string> Describe()
        {
            IList<Dongle> d;
            IList<AudioEndpoint> e;
            lock (gate) { d = dongles; e = endpoints; }
            yield return $"INZONE Hub running: {(hubRunning ? "yes" : "no")}";
            foreach (var x in d) yield return $"USB dongle {x.ProductId:X4} ({(x.Serial ? "serial" : "HID")})";
            foreach (var x in e.Where(x => x.VendorId == Models.SonyVendorId || Models.ByName(x.Name) != null))
                yield return $"{(x.Capture ? "Recording" : "Playback")} device: {x.Name} (USB {x.VendorId:X4}:{x.ProductId:X4}) {x.Guid}";
        }

        public void Dispose()
        {
            disposed = true;
            wake.Set();
            lock (gate) foreach (var l in links.Values) l.Item2.Dispose();
        }
    }
}
