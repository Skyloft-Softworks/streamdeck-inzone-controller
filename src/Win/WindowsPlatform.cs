using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using InzoneDeck.Devices;
using InzoneDeck.Protocol;
using Microsoft.Win32;

namespace InzoneDeck.Win
{
    sealed class WindowsPlatform : IPlatform
    {
        const string HubKey = @"SOFTWARE\Sony Corporation\INZONE Hub";
        static readonly Guid ComPort = new Guid("86E0D1E0-8089-11D0-9CE4-08003E301F73");
        static readonly Native.PropertyKey BluetoothBatteryKey = new Native.PropertyKey("104EA319-6EE2-4701-BD47-8DDBF425BBE5", 2);
        static readonly Native.PropertyKey FriendlyName = new Native.PropertyKey("a45c254e-df1c-4efd-8020-67d146a850e0", 14);

        readonly HashSet<string> controlChannels = new HashSet<string>();

        public string AppDataFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Sony", "INZONE Hub");
        public string ProgramDataFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Sony", "INZONE Hub");
        public string BackupFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "InzoneDeck", "Backup");

        public IList<Dongle> FindDongles()
        {
            var found = new List<Dongle>();
            Native.HidD_GetHidGuid(out var hid);
            foreach (var path in Native.InterfacePaths(hid))
            {
                if (Native.HexAfter(path, "vid_") != Models.SonyVendorId) continue;
                int product = Native.HexAfter(path, "pid_");
                var model = Models.ByProduct(product, null);
                if (model == null || model.Serial || model.Features == Feature.None) continue;
                if (!controlChannels.Contains(path) && !HidTransport.IsControlChannel(path)) continue;
                controlChannels.Add(path);
                found.Add(new Dongle { Path = path, ProductId = product });
            }
            foreach (var path in Native.InterfacePaths(ComPort))
            {
                if (Native.HexAfter(path, "vid_") != Models.SonyVendorId || path.IndexOf("mi_06", StringComparison.OrdinalIgnoreCase) < 0) continue;
                int product = Native.HexAfter(path, "pid_");
                if (Models.ByProduct(product, null)?.Serial == true) found.Add(new Dongle { Path = path, ProductId = product, Serial = true });
            }
            return found;
        }

        public ITransport Open(Dongle dongle) =>
            dongle.Serial ? (ITransport)new SerialTransport(PortName(dongle.Path)) : new HidTransport(dongle.Path);

        /// <summary>Finds "COM5" for a path like \\?\usb#vid_054c&amp;pid_0e53&amp;mi_06#7&amp;1a2b&amp;0&amp;0006#{class}.</summary>
        static string PortName(string path)
        {
            var parts = path.Split('#');
            using (var key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Enum\USB\{parts[1]}\{parts[2]}\Device Parameters"))
                return key?.GetValue("PortName") as string ?? throw new IOException("The dongle's serial port has no name.");
        }

        public IList<AudioEndpoint> FindEndpoints() => CoreAudio.Endpoints();
        public int? GetVolume(string endpointId) => CoreAudio.GetVolume(endpointId);
        public void SetVolume(string endpointId, int percent) => CoreAudio.SetVolume(endpointId, percent);

        public int? BluetoothBattery(Model model)
        {
            foreach (var bus in new[] { "BTHENUM", "BTHLE", "BTHLEDEVICE" })
                foreach (var id in Native.DeviceIds(bus))
                {
                    var level = Native.DeviceProperty(id, BluetoothBatteryKey);
                    if (level == null || level.Length == 0 || level[0] > 100) continue;
                    if (Models.ByName(Native.DeviceText(id, FriendlyName)) == model) return level[0];
                }
            return null;
        }

        public bool IsHubRunning()
        {
            var running = Process.GetProcessesByName(HubProcess.Name);
            foreach (var p in running) p.Dispose();
            return running.Length > 0;
        }

        public void RestartHub() => HubProcess.Restart();

        public string SelectedProfileId
        {
            get
            {
                using (var key = Registry.CurrentUser.OpenSubKey(HubKey)) return key?.GetValue("SelectedSoundProfileID") as string;
            }
            set
            {
                using (var key = Registry.CurrentUser.CreateSubKey(HubKey)) key.SetValue("SelectedSoundProfileID", value);
            }
        }

        public bool IsEarTipSoundConfigured()
        {
            using (var key = Registry.CurrentUser.OpenSubKey(HubKey + @"\Impress\WF-G700N"))
            {
                var value = key?.GetValue("Configured")?.ToString();
                return value == "1" || string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
            }
        }
    }
}
