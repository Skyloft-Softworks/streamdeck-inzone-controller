using System;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace InzoneDeck.Deck
{
    /// <summary>The WebSocket connection to the Stream Deck app.</summary>
    public sealed class StreamDeckClient
    {
        readonly ClientWebSocket socket = new ClientWebSocket();
        readonly SemaphoreSlim sending = new SemaphoreSlim(1);
        readonly string pluginId;

        public StreamDeckClient(string pluginId) => this.pluginId = pluginId;

        /// <summary>Runs until the Stream Deck app goes away.</summary>
        public async Task Run(int port, string registerEvent, Action<JObject> received)
        {
            await socket.ConnectAsync(new Uri($"ws://127.0.0.1:{port}"), CancellationToken.None).ConfigureAwait(false);
            await Send(new JObject { ["event"] = registerEvent, ["uuid"] = pluginId }).ConfigureAwait(false);

            var chunk = new byte[16 * 1024];
            var message = new MemoryStream();
            while (socket.State == WebSocketState.Open)
            {
                var part = await socket.ReceiveAsync(new ArraySegment<byte>(chunk), CancellationToken.None).ConfigureAwait(false);
                if (part.MessageType == WebSocketMessageType.Close) return;
                message.Write(chunk, 0, part.Count);
                if (!part.EndOfMessage) continue;
                var text = Encoding.UTF8.GetString(message.GetBuffer(), 0, (int)message.Length);
                message.SetLength(0);
                try { received(JObject.Parse(text)); }
                catch (Exception ex) { Log.Error("Stream Deck message", ex); }
            }
        }

        async Task Send(JObject message)
        {
            var bytes = Encoding.UTF8.GetBytes(message.ToString(Formatting.None));
            await sending.WaitAsync().ConfigureAwait(false);
            try
            {
                if (socket.State == WebSocketState.Open)
                    await socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, CancellationToken.None).ConfigureAwait(false);
            }
            // The receiving side notices a lost connection and ends the program.
            catch (WebSocketException ex) { Log.Error("Stream Deck send", ex); }
            finally { sending.Release(); }
        }

        void Post(string name, string context, JObject payload = null)
        {
            var message = new JObject { ["event"] = name };
            if (context != null) message["context"] = context;
            if (payload != null) message["payload"] = payload;
            Send(message).Wait();
        }

        public void SetImage(string context, string svg) => Post("setImage", context, new JObject
        {
            ["image"] = "data:image/svg+xml;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(svg)),
            ["target"] = 0,
        });

        public void SetSettings(string context, JObject settings) => Post("setSettings", context, settings);
        public void ShowAlert(string context) => Post("showAlert", context);
        public void SendToPanel(string context, JObject payload) => Post("sendToPropertyInspector", context, payload);
    }
}
