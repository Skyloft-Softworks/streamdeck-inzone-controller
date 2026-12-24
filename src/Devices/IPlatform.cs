using System.Collections.Generic;
using InzoneDeck.Protocol;

namespace InzoneDeck.Devices
{
    public sealed class Dongle
    {
        public string Path;
        public int ProductId;
        public bool Serial;
    }

    public sealed class AudioEndpoint
    {
        /// <summary>Windows' id, such as {0.0.0.00000000}.{guid}.</summary>
        public string Id;
        public string Name;
        public bool Capture;
        /// <summary>Zero for an endpoint that is not on USB.</summary>
        public int VendorId;
        public int ProductId;

        /// <summary>The part of the id INZONE Hub names its files by.</summary>
        public string Guid => Id.Substring(Id.LastIndexOf('{'));
    }

    /// <summary>Everything the plugin needs from Windows, so that tests can stand in for it.</summary>
    public interface IPlatform
    {
        string AppDataFolder { get; }
        string ProgramDataFolder { get; }
        string BackupFolder { get; }

        IList<Dongle> FindDongles();
        ITransport Open(Dongle dongle);

        /// <summary>The active playback and recording devices.</summary>
        IList<AudioEndpoint> FindEndpoints();
        int? GetVolume(string endpointId);
        void SetVolume(string endpointId, int percent);

        /// <summary>The one battery level Windows shows for a Bluetooth headset.</summary>
        int? BluetoothBattery(Model model);

        bool IsHubRunning();
        /// <summary>Closes INZONE Hub if it is running and starts it again. Throws if it will not close.</summary>
        void RestartHub();
        string SelectedProfileId { get; set; }
        bool IsEarTipSoundConfigured();
    }
}
