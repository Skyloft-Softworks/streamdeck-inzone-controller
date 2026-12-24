using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

namespace InzoneDeck.Protocol
{
    /// <summary>What the headset last said about itself. Null means it has not answered.</summary>
    public sealed class HeadsetState
    {
        public bool Linked;
        public int? ModelId;
        public int? Volume;         // 0-30
        public int? Balance;        // 0 = all game, 100 = all chat
        public int? NoiseMode;      // 0 off, 1 noise cancelling, 2 ambient sound
        public int? AmbientLevel;   // 1-20
        public bool? FocusOnVoice;
        public int? AutoPowerOff;   // minutes, 0 = off
        public bool? VoiceGuide;
        public bool? CallSwitching;
        public int? BatteryLeft;    // also the only battery of a headset
        public int? BatteryRight;
        public int? BatteryCase;

        public HeadsetState Clone() => (HeadsetState)MemberwiseClone();
    }

    /// <summary>
    /// A conversation with one dongle. INZONE Hub can have the same dongle open: both see every
    /// answer, so answers to its questions also keep this state fresh.
    /// </summary>
    public sealed class HeadsetLink : IDisposable
    {
        const int ReplyTimeoutMs = 1500;
        const int LinkCheckMs = 5000;
        const int FullRefreshMs = 60000;
        static readonly Stopwatch Clock = Stopwatch.StartNew();

        readonly ITransport transport;
        readonly EventAssembler assembler = new EventAssembler();
        readonly object gate = new object();
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly Thread worker;
        readonly Func<int?, IEnumerable<Setting>> settingsOf;
        /// <summary>Settings this headset did not answer for. Not asked again until it reconnects, because each costs seconds.</summary>
        readonly HashSet<Setting> silent = new HashSet<Setting>();

        readonly HeadsetState state = new HeadsetState();
        readonly Dictionary<Setting, byte[]> raw = new Dictionary<Setting, byte[]>();
        readonly Dictionary<Setting, Pending> pending = new Dictionary<Setting, Pending>();
        readonly List<Setting> order = new List<Setting>();

        Awaited awaited;
        ushort transaction;
        volatile bool disposed;
        bool refreshRequested;
        Action<bool> batteryRequested;
        long lastReceive;

        sealed class Pending
        {
            public byte[] Param;
            public Action<bool> Done;
        }

        sealed class Awaited
        {
            public Setting Id;
            public ushort Transaction;
            public MessageKind Kind;
            public HciEvent Answer;
            public readonly ManualResetEventSlim Arrived = new ManualResetEventSlim();
        }

        public event Action Changed;
        public event Action Closed;

        /// <param name="settingsOf">The settings to read for a model id. The id is null until the headset gives it.</param>
        public HeadsetLink(ITransport transport, Func<int?, IEnumerable<Setting>> settingsOf)
        {
            this.transport = transport;
            this.settingsOf = settingsOf;
            // Start away from the low numbers INZONE Hub counts from, so its answers are not taken for ours.
            transaction = (ushort)(0x4000 + new Random().Next(0x2000));
            transport.Received += OnReceived;
            transport.Closed += () => Closed?.Invoke();
            worker = new Thread(Run) { IsBackground = true, Name = "Headset link" };
        }

        public void Start()
        {
            transport.Start();
            worker.Start();
        }

        public HeadsetState State
        {
            get { lock (gate) return state.Clone(); }
        }

        public void Refresh()
        {
            lock (gate) refreshRequested = true;
            wake.Set();
        }

        /// <summary>Asks for the battery ahead of everything else. Tells whether the headset answered.</summary>
        public void ReadBattery(Action<bool> done)
        {
            bool closed;
            lock (gate)
            {
                closed = disposed;
                if (!closed) batteryRequested += done;
            }
            if (closed) done(false);
            else wake.Set();
        }

        public bool SetVolume(int value, Action<bool> done) => Set(Setting.Volume, done, p => p[1] = Clamp(value, 0, 30));

        public bool SetBalance(int value, Action<bool> done) => Set(Setting.Balance, done, p => p[0] = Clamp(value, 0, 100));

        /// <summary>Changes any part of the noise cancelling panel. Null leaves that part as it is.</summary>
        public bool SetAmbientSound(int? mode, int? level, bool? focus, Action<bool> done) =>
            Set(Setting.AmbientSound, done, p =>
            {
                if (mode.HasValue) p[0] = (byte)mode.Value;
                if (level.HasValue) p[1] = Clamp(level.Value, 1, 20);
                if (focus.HasValue) p[3] = (byte)(focus.Value ? 1 : 0);
            });

        public bool SetAutoPowerOff(int minutes, Action<bool> done) => Set(Setting.AutoPowerOff, done, p => p[0] = (byte)minutes);

        public bool SetVoiceGuide(bool on, Action<bool> done) => Set(Setting.VoiceGuide, done, p => p[0] = (byte)(on ? 1 : 0));

        public bool SetCallSwitching(bool on, Action<bool> done) => Set(Setting.CallSwitching, done, p => p[0] = (byte)(on ? 1 : 0));

        /// <summary>
        /// Shows the new value at once and sends it from the worker. Presses that come faster than the
        /// headset answers are merged, so only the latest value is sent.
        /// Returns false when the current value is unknown, because the packet carries all of it.
        /// </summary>
        bool Set(Setting id, Action<bool> done, Action<byte[]> edit)
        {
            lock (gate)
            {
                if (disposed || !state.Linked || !raw.TryGetValue(id, out var current)) return false;
                var param = (byte[])current.Clone();
                edit(param);
                raw[id] = param;
                Decode(id, param);
                if (pending.TryGetValue(id, out var waiting))
                {
                    waiting.Param = param;
                    waiting.Done += done;
                }
                else
                {
                    pending[id] = new Pending { Param = param, Done = done };
                    order.Add(id);
                }
            }
            wake.Set();
            Changed?.Invoke();
            return true;
        }

        void Run()
        {
            long nextLinkCheck = 0, nextRefresh = 0;
            while (!disposed)
            {
                try
                {
                    if (SendNextPending()) continue;

                    long now = Now;
                    bool asked;
                    lock (gate) { asked = refreshRequested; refreshRequested = false; }
                    if (asked || now >= nextRefresh || now >= nextLinkCheck)
                    {
                        bool wasLinked = State.Linked;
                        bool linked = CheckLink();
                        if (asked || linked != wasLinked) silent.Clear();
                        if (linked && (!wasLinked || asked || now >= nextRefresh))
                        {
                            ReadEverything();
                            nextRefresh = Now + FullRefreshMs;
                        }
                        nextLinkCheck = Now + LinkCheckMs;
                    }
                    wake.WaitOne((int)Math.Max(1, Math.Min(LinkCheckMs, nextLinkCheck - Now)));
                }
                catch (Exception ex)
                {
                    if (disposed) return;
                    Log.Error("Headset link", ex);
                    Closed?.Invoke();
                    return;
                }
            }
        }

        bool AnswerBatteryRequest()
        {
            Action<bool> done;
            lock (gate)
            {
                done = batteryRequested;
                batteryRequested = null;
            }
            if (done == null) return false;
            bool ok = false;
            try { ok = Ask(Setting.Battery, MessageKind.Get, null) != null || Ask(Setting.Battery, MessageKind.Get, null) != null; }
            finally { done(ok); }
            return true;
        }

        bool SendNextPending()
        {
            if (AnswerBatteryRequest()) return true;
            Setting id;
            Pending job;
            lock (gate)
            {
                if (order.Count == 0) return false;
                id = order[0];
                order.RemoveAt(0);
                job = pending[id];
                pending.Remove(id);
            }
            bool ok = Ask(id, MessageKind.Set, job.Param) != null || Ask(id, MessageKind.Set, job.Param) != null;
            if (!ok)
            {
                Log.Info($"{id}: the headset did not confirm the change");
                Ask(id, MessageKind.Get, null);
            }
            job.Done?.Invoke(ok);
            return true;
        }

        /// <summary>Asks the dongle whether a headset is on the other end, and the headset itself if the dongle stays silent.</summary>
        bool CheckLink()
        {
            var status = Ask(Setting.LinkStatus, MessageKind.Get, null);
            bool linked = status != null
                ? IsLinked(status.Param)
                : HasLevel(Ask(Setting.Battery, MessageKind.Get, null));
            SetLinked(linked);
            return linked;
        }

        /// <summary>Some dongles answer for a headset that is off, with 0xFF in place of the level.</summary>
        static bool HasLevel(HciEvent battery)
        {
            if (battery == null) return false;
            for (int i = 1; i < battery.Param.Length; i += 2)
                if (battery.Param[i] != 0xFF) return true;
            return false;
        }

        static bool IsLinked(byte[] p)
        {
            // Earbuds report one byte for each side.
            for (int i = 0; i < p.Length && i < 2; i++)
                if (p[i] == 1) return true;
            return false;
        }

        void SetLinked(bool linked)
        {
            bool changed;
            lock (gate)
            {
                changed = state.Linked != linked;
                state.Linked = linked;
                if (changed && !linked)
                {
                    raw.Clear();
                    state.Volume = state.Balance = state.NoiseMode = state.AmbientLevel = state.AutoPowerOff = null;
                    state.FocusOnVoice = state.VoiceGuide = state.CallSwitching = null;
                    state.BatteryLeft = state.BatteryRight = state.BatteryCase = null;
                }
            }
            if (!changed) return;
            Log.Info(linked ? "Headset connected" : "Headset not reachable");
            Changed?.Invoke();
        }

        void ReadEverything()
        {
            if (State.ModelId == null) Ask(Setting.ModelInfo, MessageKind.Get, null);
            foreach (var id in settingsOf(State.ModelId))
            {
                // A key press should not wait for the rest of the list.
                while (SendNextPending()) { }
                if (disposed) return;
                if (silent.Contains(id)) continue;
                if (Ask(id, MessageKind.Get, null) != null || Ask(id, MessageKind.Get, null) != null) continue;
                Log.Info($"{id}: no answer");
                silent.Add(id);
            }
        }

        HciEvent Ask(Setting id, MessageKind kind, byte[] param)
        {
            var target = id == Setting.LinkStatus ? Target.Dongle : Target.Headset;
            var wait = new Awaited
            {
                Id = id,
                Transaction = ++transaction,
                Kind = kind == MessageKind.Get ? MessageKind.Reply : MessageKind.Notify,
            };
            lock (gate) awaited = wait;
            transport.Send(Hci.Command(target, (byte)id, kind, wait.Transaction, param));
            wait.Arrived.Wait(ReplyTimeoutMs);
            lock (gate) awaited = null;
            return wait.Answer;
        }

        void OnReceived(byte[] data, int offset, int count)
        {
            List<HciEvent> events;
            lock (assembler)
            {
                if (Now - lastReceive > 1000) assembler.Reset();
                lastReceive = Now;
                events = new List<HciEvent>(assembler.Push(data, offset, count));
            }
            foreach (var e in events) Handle(e);
        }

        void Handle(HciEvent e)
        {
            if (e.Kind != MessageKind.Reply && e.Kind != MessageKind.Notify && e.Kind != MessageKind.NotifyActive) return;
            var id = (Setting)e.Id;
            bool changed = false, linkEvent = false;
            Awaited answered = null;
            lock (gate)
            {
                bool ours = awaited != null && awaited.Id == id && awaited.Transaction == e.Transaction && awaited.Kind == e.Kind;
                if (ours) answered = awaited;
                if (id == Setting.LinkStatus) linkEvent = !ours && IsLinked(e.Param) != state.Linked;
                else
                {
                    // While a newer value is waiting to go out, an answer about the old one would make the key jump back.
                    bool settingInFlight = awaited != null && awaited.Id == id && awaited.Kind == MessageKind.Notify;
                    if (!pending.ContainsKey(id) && (ours || !settingInFlight))
                    {
                        changed = !raw.TryGetValue(id, out var before) || !Same(before, e.Param);
                        if (changed && Decode(id, e.Param)) raw[id] = e.Param;
                    }
                }
            }
            if (answered != null)
            {
                answered.Answer = e;
                answered.Arrived.Set();
            }
            if (linkEvent) Refresh();
            if (changed) Changed?.Invoke();
        }

        bool Decode(Setting id, byte[] p)
        {
            switch (id)
            {
                case Setting.ModelInfo:
                    if (p.Length < 1) return false;
                    state.ModelId = p[0];
                    return true;
                case Setting.Battery:
                    if (p.Length < 2) return false;
                    state.BatteryLeft = Percent(p[1]);
                    state.BatteryRight = p.Length >= 4 ? Percent(p[3]) : null;
                    state.BatteryCase = p.Length >= 6 ? Percent(p[5]) : null;
                    return true;
                case Setting.Volume:
                    if (p.Length < 2 || p[1] > 30) return false;
                    state.Volume = p[1];
                    return true;
                case Setting.Balance:
                    if (p.Length < 1 || p[0] > 100) return false;
                    state.Balance = p[0];
                    return true;
                case Setting.AmbientSound:
                    if (p.Length < 4 || p[0] > 2) return false;
                    state.NoiseMode = p[0];
                    state.AmbientLevel = p[1] >= 1 && p[1] <= 20 ? p[1] : (int?)null;
                    state.FocusOnVoice = p[3] == 0xFF ? (bool?)null : p[3] == 1;
                    return true;
                case Setting.AutoPowerOff:
                    if (p.Length < 1 || p[0] == 0xFF) return false;
                    state.AutoPowerOff = p[0];
                    return true;
                case Setting.VoiceGuide:
                    if (p.Length < 1 || p[0] > 1) return false;
                    state.VoiceGuide = p[0] == 1;
                    return true;
                case Setting.CallSwitching:
                    if (p.Length < 1 || p[0] > 1) return false;
                    state.CallSwitching = p[0] == 1;
                    return true;
                default:
                    return false;
            }
        }

        static int? Percent(byte b) => b <= 100 ? b : (int?)null;
        static byte Clamp(int v, int min, int max) => (byte)Math.Max(min, Math.Min(max, v));
        static long Now => Clock.ElapsedMilliseconds;

        static bool Same(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        public void Dispose()
        {
            if (disposed) return;
            Action<bool> unanswered;
            lock (gate)
            {
                disposed = true;
                awaited?.Arrived.Set();
                unanswered = batteryRequested;
                batteryRequested = null;
            }
            wake.Set();
            unanswered?.Invoke(false);
            transport.Dispose();
        }
    }
}
