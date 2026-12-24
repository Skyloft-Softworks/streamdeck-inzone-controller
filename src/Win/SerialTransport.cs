using System;
using System.IO.Ports;
using System.Threading;
using InzoneDeck.Protocol;

namespace InzoneDeck.Win
{
    /// <summary>
    /// The H9 and H7 dongle, which takes the same packets over a USB serial port. Only one program can
    /// hold the port, so it is opened only while INZONE Hub is closed.
    /// </summary>
    sealed class SerialTransport : ITransport
    {
        readonly SerialPort port;
        int closed;

        public event Action<byte[], int, int> Received;
        public event Action Closed;

        public SerialTransport(string portName)
        {
            port = new SerialPort(portName, 460800, Parity.None, 8, StopBits.One)
            {
                RtsEnable = true, DtrEnable = true, WriteTimeout = 1000, ReadTimeout = 500,
            };
            port.Open();
        }

        public void Start() => new Thread(ReadLoop) { IsBackground = true, Name = "Serial reader" }.Start();

        void ReadLoop()
        {
            var buffer = new byte[256];
            try
            {
                while (closed == 0)
                {
                    try
                    {
                        int count = port.Read(buffer, 0, buffer.Length);
                        if (count > 0) Received?.Invoke(buffer, 0, count);
                    }
                    catch (TimeoutException) { }
                }
            }
            catch (Exception ex)
            {
                if (Interlocked.Exchange(ref closed, 1) != 0) return;
                Log.Error("Serial read", ex);
                Closed?.Invoke();
            }
        }

        public void Send(byte[] packet) => port.Write(packet, 0, packet.Length);

        public void Dispose()
        {
            Interlocked.Exchange(ref closed, 1);
            try { port.Dispose(); }
            catch (Exception ex) { Log.Error("Serial close", ex); }
        }
    }
}
