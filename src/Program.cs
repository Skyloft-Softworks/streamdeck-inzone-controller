using System;
using System.IO;
using System.Threading;
using InzoneDeck.Deck;
using InzoneDeck.Devices;

namespace InzoneDeck
{
    static class Program
    {
        [MTAThread]
        static int Main(string[] args)
        {
            Report.Folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs");
            Log.Open(Report.Folder);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Log.Info("Crash: " + e.ExceptionObject);
#if SIMULATOR
            IPlatform platform = new Sim.SimPlatform(Environment.GetEnvironmentVariable("INZONE_SIM"));
#else
            IPlatform platform = new Win.WindowsPlatform();
#endif
            using (var devices = new DeviceManager(platform))
            {
                var port = Argument(args, "-port");
                if (port == null)
                {
                    // Started by hand instead of by Stream Deck: show what the plugin can see.
                    devices.Start();
                    Thread.Sleep(8000);
                    Report.WriteAndOpen(devices);
                    return 0;
                }
                var deck = new StreamDeckClient(Argument(args, "-pluginUUID"));
                var plugin = new Plugin(deck, devices);
                devices.Start();
                try { deck.Run(int.Parse(port), Argument(args, "-registerEvent"), plugin.Received).Wait(); }
                catch (AggregateException ex) { Log.Error("Stream Deck connection", ex.GetBaseException()); }
                return 0;
            }
        }

        static string Argument(string[] args, string name)
        {
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
    }
}
