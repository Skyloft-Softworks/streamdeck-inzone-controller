using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using InzoneDeck.Deck;
using InzoneDeck.Devices;

namespace InzoneDeck
{
    /// <summary>A plain text summary to send along when something does not work. Holds no serial numbers.</summary>
    static class Report
    {
        public static string Folder = AppDomain.CurrentDomain.BaseDirectory;

        public static string Build(DeviceManager devices)
        {
            var t = new StringBuilder();
            t.AppendLine("INZONE Hub Controls for Stream Deck: diagnostic report");
            t.AppendLine($"Plugin {typeof(Report).Assembly.GetName().Version.ToString(3)}, {Environment.OSVersion}, {DateTime.Now:yyyy-MM-dd HH:mm}");
            t.AppendLine();
            foreach (var line in devices.Describe()) t.AppendLine(line);
            foreach (var model in Models.All)
            {
                var v = devices.View(model);
                if (v.Connection == Connection.None) continue;
                var h = v.Headset;
                t.AppendLine();
                t.AppendLine($"{model.Name}: {Plugin.Status(v)}");
                t.AppendLine($"  Sound Profile        {Or(v.ProfileName)}");
                t.AppendLine($"  Equalizer            {Or(v.Sound.Preset)}");
                t.AppendLine($"  Dynamic Range        {Or(v.Sound.Drc)}");
                t.AppendLine($"  Spatial Sound        {Or(v.Sound.Spatial)}");
                t.AppendLine($"  Auto Gain Control    {Or(v.Sound.AutoGain)}");
                t.AppendLine($"  Microphone volume    {Or(v.MicVolume)}");
                t.AppendLine($"  Master volume (0-30) {Or(h.Volume)}");
                t.AppendLine($"  Game/Chat (0-100)    {Or(h.Balance)}");
                t.AppendLine($"  Noise mode           {Or(h.NoiseMode)}  (0 off, 1 noise cancelling, 2 ambient sound)");
                t.AppendLine($"  Ambient level (1-20) {Or(h.AmbientLevel)}");
                t.AppendLine($"  Focus on Voice       {Or(h.FocusOnVoice)}");
                t.AppendLine($"  Auto power off (min) {Or(h.AutoPowerOff)}");
                t.AppendLine($"  Voice guide          {Or(h.VoiceGuide)}");
                t.AppendLine($"  Call switching       {Or(h.CallSwitching)}");
                t.AppendLine($"  Battery L / R / case {Or(h.BatteryLeft)} / {Or(h.BatteryRight)} / {Or(h.BatteryCase)}");
            }
            t.AppendLine();
            t.AppendLine("Latest log lines");
            foreach (var line in Log.Tail()) t.AppendLine("  " + line);
            return t.ToString();
        }

        static string Or(object value) => value?.ToString() ?? "-";

        public static void WriteAndOpen(DeviceManager devices)
        {
            try
            {
                var path = Path.Combine(Folder, "INZONE report.txt");
                File.WriteAllText(path, Build(devices));
                Process.Start(new ProcessStartInfo("notepad.exe", $"\"{path}\"") { UseShellExecute = false });
            }
            catch (Exception ex) { Log.Error("Report", ex); }
        }
    }
}
