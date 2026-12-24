using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using InzoneDeck.Devices;
using InzoneDeck.Protocol;
using Newtonsoft.Json.Linq;

namespace InzoneDeck.Sim
{
    /// <summary>
    /// A pretend PC with a pretend headset. The folder given holds AppData and ProgramData copies and
    /// world.json, which the test rewrites to plug things in and out. Everything that would reach the
    /// headset or Windows is written to wire.log.
    /// </summary>
    sealed class SimPlatform : IPlatform
    {
        const string GameId = "{0.0.0.00000000}.{45e94b2d-7517-4f00-b4a4-b94841297676}";
        const string ChatId = "{0.0.0.00000000}.{04589e0c-1d21-4f1b-b7dd-dae870879774}";
        const string MicId = "{0.0.1.00000000}.{620a900f-2acb-4bfc-b74b-c6de81ff3b79}";
        const string BluetoothId = "{0.0.0.00000000}.{11111111-7517-4f00-b4a4-b94841297676}";
        const string BluetoothMicId = "{0.0.1.00000000}.{22222222-7517-4f00-b4a4-b94841297676}";

        readonly string folder;
        readonly SimHeadset headset;
        readonly ConcurrentDictionary<string, int> volumes = new ConcurrentDictionary<string, int>();

        public SimPlatform(string folder)
        {
            this.folder = folder;
            headset = new SimHeadset(() => World(), Write);
            volumes[MicId] = 80;
            volumes[BluetoothMicId] = 60;
            volumes[BluetoothId] = 40;
        }

        JObject World()
        {
            for (int i = 0; ; i++)
            {
                try { return JObject.Parse(File.ReadAllText(Path.Combine(folder, "world.json"))); }
                catch (Exception) when (i < 20) { Thread.Sleep(5); }
            }
        }

        void Write(string line)
        {
            lock (volumes) File.AppendAllText(Path.Combine(folder, "wire.log"), line + "\n");
        }

        bool Is(string name) => (bool?)World()[name] ?? false;
        int Product => Convert.ToInt32((string)World()["product"] ?? "0EC2", 16);

        public string AppDataFolder => Path.Combine(folder, "AppData");
        public string ProgramDataFolder => Path.Combine(folder, "ProgramData");
        public string BackupFolder => Path.Combine(folder, "Backup");

        public IList<Dongle> FindDongles()
        {
            headset.CheckPlug();
            return Is("usb") ? new[] { new Dongle { Path = "sim", ProductId = Product, Serial = Product == 0x0E53 } } : new Dongle[0];
        }

        public ITransport Open(Dongle dongle)
        {
            Write("OPEN");
            return headset.Connect();
        }

        public IList<AudioEndpoint> FindEndpoints()
        {
            var name = Models.ByProduct(Product, null).Name;
            var all = new List<AudioEndpoint> { new AudioEndpoint { Id = "{0.0.0.0}.{99999999-0000-0000-0000-000000000000}", Name = "Speakers (Realtek)", VendorId = 0x0BDA, ProductId = 0x4014 } };
            if (Is("usb"))
            {
                all.Add(new AudioEndpoint { Id = ChatId, Name = $"Headphones ({name} - Chat)", VendorId = 0x054C, ProductId = Product });
                all.Add(new AudioEndpoint { Id = GameId, Name = $"Speakers ({name} - Game)", VendorId = 0x054C, ProductId = Product });
                all.Add(new AudioEndpoint { Id = MicId, Name = $"Microphone ({name} - Chat)", VendorId = 0x054C, ProductId = Product, Capture = true });
            }
            if (Is("bluetooth"))
            {
                all.Add(new AudioEndpoint { Id = BluetoothId, Name = $"Headphones ({name})" });
                all.Add(new AudioEndpoint { Id = BluetoothMicId, Name = $"Headset ({name})", Capture = true });
            }
            return all;
        }

        public int? GetVolume(string endpointId) => volumes.TryGetValue(endpointId, out int v) ? v : (int?)null;

        public void SetVolume(string endpointId, int percent)
        {
            volumes[endpointId] = percent;
            Write($"WINDOWS VOLUME {(endpointId == MicId ? "mic" : endpointId == BluetoothId ? "bluetooth" : "other")} {percent}");
        }

        public int? BluetoothBattery(Model model) => 70;
        public bool IsHubRunning() => Is("hub");

        public void RestartHub()
        {
            if (Is("hubRefuses")) throw new InvalidOperationException("INZONE Hub did not agree to close.");
            Thread.Sleep(600);
            Write("HUB RESTARTED");
        }

        public string SelectedProfileId { get; set; }
        public bool IsEarTipSoundConfigured() => true;
    }

    /// <summary>Answers the way the public protocol notes say a headset does. Parses packets on its own, not with the plugin's code.</summary>
    sealed class SimHeadset
    {
        readonly Func<JObject> world;
        readonly Action<string> log;
        readonly List<Port> ports = new List<Port>();
        readonly Dictionary<byte, byte[]> settings = new Dictionary<byte, byte[]>
        {
            [0x04] = new byte[] { 0, 62, 0, 80, 0, 0 },
            [0x21] = new byte[] { 0, 19, 0xFF },
            [0x22] = new byte[] { 50 },
            [0x41] = new byte[] { 1, 10, 0xFF, 0 },
            [0x81] = new byte[] { 15 },
            [0x84] = new byte[] { 1 },
            [0x8E] = new byte[] { 0 },
        };

        public SimHeadset(Func<JObject> world, Action<string> log) { this.world = world; this.log = log; }

        public ITransport Connect()
        {
            var port = new Port(this);
            lock (ports) ports.Add(port);
            return port;
        }

        public void CheckPlug()
        {
            if ((bool?)world()["usb"] == true) return;
            Port[] open;
            lock (ports) { open = ports.ToArray(); ports.Clear(); }
            foreach (var p in open) p.Pull();
        }

        void Answer(byte[] c)
        {
            log("TX " + BitConverter.ToString(c).Replace("-", " "));
            var w = world();
            int sum = 0;
            for (int i = 4; i < c.Length - 1; i++) sum += c[i];
            if (c[0] != 1 || c[1] != 0 || c[2] != 0xFC || c[3] != c.Length - 4 || c[4] != 0x96 || c[5] != 0xC3 || (byte)sum != c[c.Length - 1])
            {
                log("BAD PACKET");
                return;
            }
            byte target = (byte)(c[6] >> 4), id = c[7], kind = c[8];
            bool on = (bool?)w["headset"] ?? false;
            if (target == 2)
            {
                if (id == 1) Reply(target, id, 0x10, c, new byte[] { (byte)(on ? 1 : 0), (byte)(on ? 1 : 0) });
                return;
            }
            var ignored = w["silent"]?.Select(x => Convert.ToByte((string)x, 16)).ToArray() ?? new byte[0];
            if (!on || ignored.Contains(id)) return;
            if (id == 2)
            {
                var info = new byte[30];
                info[0] = (byte)((int?)w["model"] ?? 4);
                Reply(target, id, 0x10, c, info);
                return;
            }
            if (!settings.ContainsKey(id)) return;
            if (kind == 2)
            {
                var value = c.Skip(11).Take(c.Length - 12).ToArray();
                if (value.Length != settings[id].Length) { log("BAD LENGTH"); return; }
                settings[id] = value;
                Reply(target, id, 0x20, c, value);
            }
            else Reply(target, id, 0x10, c, settings[id]);
        }

        void Reply(byte source, byte id, byte kind, byte[] c, byte[] param)
        {
            var e = new byte[12 + param.Length];
            new byte[] { 4, 0xFF, (byte)(9 + param.Length), 0, 0x96, 0xC3, (byte)(0x10 | source), id, kind, c[9], c[10] }.CopyTo(e, 0);
            param.CopyTo(e, 11);
            int sum = 0;
            for (int i = 3; i < e.Length - 1; i++) sum += e[i];
            e[e.Length - 1] = (byte)sum;
            Port[] open;
            lock (ports) open = ports.ToArray();
            // Every program that has the device open sees every answer.
            foreach (var p in open) p.Deliver(e);
        }

        sealed class Port : ITransport
        {
            readonly SimHeadset headset;
            readonly BlockingCollection<Action> work = new BlockingCollection<Action>();
            public event Action<byte[], int, int> Received;
            public event Action Closed;

            public Port(SimHeadset headset) => this.headset = headset;
            public void Start() => new Thread(() => { foreach (var w in work.GetConsumingEnumerable()) w(); }) { IsBackground = true }.Start();
            public void Send(byte[] packet) => work.Add(() => { Thread.Sleep(15); headset.Answer(packet); });
            public void Pull() => work.Add(() => Closed?.Invoke());

            public void Deliver(byte[] e)
            {
                // Longer packets come in several 62-byte pieces.
                for (int at = 0; at < e.Length; at += 62) Received?.Invoke(e, at, Math.Min(62, e.Length - at));
            }

            public void Dispose()
            {
                lock (headset.ports) headset.ports.Remove(this);
            }
        }
    }
}
