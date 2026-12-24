using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using InzoneDeck.Devices;
using Newtonsoft.Json.Linq;

namespace InzoneDeck.Deck
{
    /// <summary>Joins the keys on the Stream Deck to the headsets.</summary>
    public sealed class Plugin
    {
        const int HoldMs = 450, RepeatMs = 160;
        // Stream Deck asks plugins to stay under ten images a second for each key.
        const int DrawEveryMs = 110;

        sealed class Key
        {
            public string Context;
            public KeyAction Action;
            public JObject Settings;
            public string Drawn;
            public Timer Repeat;
        }

        readonly StreamDeckClient deck;
        readonly DeviceManager devices;
        readonly ConcurrentDictionary<string, Key> keys = new ConcurrentDictionary<string, Key>();
        readonly BlockingCollection<Action> presses = new BlockingCollection<Action>();
        readonly AutoResetEvent redraw = new AutoResetEvent(false);
        string panel;           // the key whose settings are open
        string panelContent;

        public Plugin(StreamDeckClient deck, DeviceManager devices)
        {
            this.deck = deck;
            this.devices = devices;
            devices.Changed += () => redraw.Set();
            new Thread(DrawLoop) { IsBackground = true, Name = "Drawing" }.Start();
            new Thread(PressLoop) { IsBackground = true, Name = "Key presses" }.Start();
        }

        public void Received(JObject e)
        {
            var context = (string)e["context"];
            var payload = e["payload"] as JObject;
            switch ((string)e["event"])
            {
                case "willAppear":
                    var action = KeyActions.Find((string)e["action"]);
                    if (action == null) return;
                    keys[context] = new Key { Context = context, Action = action, Settings = SettingsIn(payload) };
                    redraw.Set();
                    break;
                case "willDisappear":
                    if (keys.TryRemove(context, out var gone)) StopRepeat(gone);
                    break;
                case "didReceiveSettings":
                    if (keys.TryGetValue(context, out var changed)) changed.Settings = SettingsIn(payload);
                    redraw.Set();
                    break;
                case "titleParametersDidChange":
                    if (keys.TryGetValue(context, out var titled)) TitleChanged(titled, payload);
                    break;
                case "keyDown":
                    // A press inside a multi-action has no key of its own to appear first.
                    var pressed = keys.TryGetValue(context, out var known) ? known
                        : new Key { Context = context, Action = KeyActions.Find((string)e["action"]), Settings = SettingsIn(payload) };
                    if (pressed.Action != null) KeyDown(pressed, (bool?)payload?["isInMultiAction"] ?? false);
                    break;
                case "keyUp":
                    if (keys.TryGetValue(context, out var released)) StopRepeat(released);
                    break;
                case "propertyInspectorDidAppear":
                    panel = context;
                    panelContent = null;
                    devices.Rescan();
                    redraw.Set();
                    break;
                case "propertyInspectorDidDisappear":
                    if (panel == context) panel = null;
                    break;
                case "sendToPlugin":
                    if ((string)payload?["request"] == "report") ThreadPool.QueueUserWorkItem(_ => Report.WriteAndOpen(devices));
                    else { panel = context; panelContent = null; redraw.Set(); }
                    break;
                case "systemDidWakeUp":
                    devices.Rescan();
                    break;
            }
        }

        static JObject SettingsIn(JObject payload) => payload?["settings"] as JObject ?? new JObject();

        KeyRequest Request(Key key)
        {
            var model = Models.ByKey((string)key.Settings["device"]) ?? devices.Preferred();
            return new KeyRequest { View = devices.View(model), Devices = devices, Settings = key.Settings, Done = ok => { if (!ok) deck.ShowAlert(key.Context); } };
        }

        // ---- Presses ---------------------------------------------------------------------------

        void KeyDown(Key key, bool inMultiAction)
        {
            presses.Add(() => Press(key));
            if (inMultiAction || !key.Action.Repeats(new KeyRequest { Settings = key.Settings })) return;
            StopRepeat(key);
            key.Repeat = new Timer(_ =>
            {
                // Skips a beat instead of piling up when the headset is slow, so it stops when the key is let go.
                if (presses.Count == 0) presses.Add(() => { if (key.Repeat != null) Press(key); });
            }, null, HoldMs, RepeatMs);
        }

        static void StopRepeat(Key key)
        {
            key.Repeat?.Dispose();
            key.Repeat = null;
        }

        void PressLoop()
        {
            foreach (var press in presses.GetConsumingEnumerable()) press();
        }

        void Press(Key key)
        {
            try { key.Action.Press(Request(key)); }
            catch (Exception ex)
            {
                StopRepeat(key);
                if (ex is UnavailableException) Log.Info("Key press ignored: " + ex.Message);
                else Log.Error("Key press", ex);
                deck.ShowAlert(key.Context);
            }
            redraw.Set();
        }

        // ---- Drawing ---------------------------------------------------------------------------

        /// <summary>Makes room for the user's own title by leaving out the text in the same place.</summary>
        void TitleChanged(Key key, JObject payload)
        {
            var parameters = payload?["titleParameters"] as JObject;
            bool shown = !string.IsNullOrWhiteSpace((string)payload?["title"]) && ((bool?)parameters?["showTitle"] ?? true);
            var place = shown ? (string)parameters?["titleAlignment"] ?? "bottom" : "";
            if (((string)key.Settings["titleAt"] ?? "") == place) return;
            // Kept with the key, because Stream Deck does not repeat the title when the key appears again.
            var settings = (JObject)key.Settings.DeepClone();
            settings["titleAt"] = place;
            key.Settings = settings;
            deck.SetSettings(key.Context, settings);
            redraw.Set();
        }

        void DrawLoop()
        {
            while (true)
            {
                redraw.WaitOne();
                foreach (var key in keys.Values)
                {
                    try { Draw(key); }
                    catch (Exception ex) { Log.Error("Drawing", ex); }
                }
                try { UpdatePanel(); }
                catch (Exception ex) { Log.Error("Settings panel", ex); }
                Thread.Sleep(DrawEveryMs);
            }
        }

        void Draw(Key key)
        {
            var request = Request(key);
            var face = key.Action.Draw(request);
            var title = request.Text("titleAt", "");
            face.HideLabel = title == "top" || !request.Flag("showLabel", true);
            face.HideValue = title == "bottom" || !request.Flag("showValue", true);
            var svg = face.ToSvg();
            if (svg == key.Drawn) return;
            key.Drawn = svg;
            deck.SetImage(key.Context, svg);
        }

        /// <summary>Tells the open settings panel which headsets and profiles there are.</summary>
        void UpdatePanel()
        {
            var context = panel;
            if (context == null) return;
            var content = new JObject
            {
                ["preferred"] = devices.Preferred().Key,
                ["devices"] = new JArray(Models.All.Select(m =>
                {
                    var v = devices.View(m);
                    return new JObject
                    {
                        ["key"] = m.Key, ["name"] = m.Name, ["features"] = (int)m.Features,
                        ["minutes"] = new JArray(m.PowerOffMinutes), ["status"] = Status(v), ["ready"] = v.HeadsetOn && !v.HeldByHub,
                    };
                })),
                ["profiles"] = new JArray(devices.Profiles().Select(p => new JObject { ["id"] = p.Id, ["name"] = p.Name })),
            };
            var text = content.ToString();
            if (text == panelContent) return;
            panelContent = text;
            deck.SendToPanel(context, content);
        }

        public static string Status(DeviceView v)
        {
            if (v.Connection == Connection.None) return "Not connected";
            if (v.Connection == Connection.Bluetooth) return "Connected over Bluetooth: only volume, microphone volume and battery work. Use the USB transceiver for the rest.";
            if (v.HeldByHub) return "INZONE Hub is using this headset's transceiver. Close INZONE Hub to use these keys.";
            return v.HeadsetOn ? "Connected over USB" : "Transceiver plugged in, headset off or out of reach";
        }
    }
}
