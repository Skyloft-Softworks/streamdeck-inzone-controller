using System;

namespace InzoneDeck.Protocol
{
    /// <summary>A connection to a dongle that carries whole command packets out and raw bytes in.</summary>
    public interface ITransport : IDisposable
    {
        event Action<byte[], int, int> Received;
        event Action Closed;
        void Start();
        void Send(byte[] packet);
    }
}
