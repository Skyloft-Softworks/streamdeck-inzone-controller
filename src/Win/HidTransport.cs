using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using InzoneDeck.Protocol;
using Microsoft.Win32.SafeHandles;

namespace InzoneDeck.Win
{
    /// <summary>The control channel most dongles have: 64-byte HID reports, shared with INZONE Hub.</summary>
    sealed class HidTransport : ITransport
    {
        const ushort ControlUsagePage = 0xFF04;
        const byte ReportId = 0x02;
        const int WriteTimeoutMs = 1000;

        readonly SafeFileHandle handle;
        readonly int inputLength, outputLength;
        readonly ManualResetEvent stop = new ManualResetEvent(false);
        readonly object writing = new object();
        int closed;

        public event Action<byte[], int, int> Received;
        public event Action Closed;

        public HidTransport(string path)
        {
            handle = Native.CreateFileW(path, Native.GenericRead | Native.GenericWrite, Native.ShareReadWrite,
                IntPtr.Zero, Native.OpenExisting, Native.Overlapped, IntPtr.Zero);
            if (handle.IsInvalid) throw new Win32Exception();
            var caps = Caps(handle) ?? throw new IOException("Not a HID device.");
            inputLength = caps.InputLength;
            outputLength = caps.OutputLength;
        }

        public static bool IsControlChannel(string path)
        {
            // No access is asked for, which also works while another program holds the device.
            using (var probe = Native.CreateFileW(path, 0, Native.ShareReadWrite, IntPtr.Zero, Native.OpenExisting, 0, IntPtr.Zero))
            {
                if (probe.IsInvalid) return false;
                var caps = Caps(probe);
                return caps != null && caps.Value.UsagePage == ControlUsagePage && caps.Value.InputLength >= 64 && caps.Value.OutputLength >= 64;
            }
        }

        static Native.HidCaps? Caps(SafeFileHandle device)
        {
            if (!Native.HidD_GetPreparsedData(device, out var data)) return null;
            try { return Native.HidP_GetCaps(data, out var caps) == Native.HidpStatusSuccess ? caps : (Native.HidCaps?)null; }
            finally { Native.HidD_FreePreparsedData(data); }
        }

        public void Start() => new Thread(ReadLoop) { IsBackground = true, Name = "HID reader" }.Start();

        void ReadLoop()
        {
            var report = new byte[inputLength];
            try
            {
                while (true)
                {
                    int count = Transfer(report, false, Timeout.Infinite);
                    if (count < 0) return;
                    if (count < 2 || report[0] != ReportId) continue;
                    int length = Math.Min(report[1], count - 2);
                    if (length > 0) Received?.Invoke(report, 2, length);
                }
            }
            catch (Exception ex)
            {
                Log.Error("HID read", ex);
                if (Interlocked.Exchange(ref closed, 1) == 0) Closed?.Invoke();
            }
        }

        public void Send(byte[] packet)
        {
            lock (writing)
            {
                for (int offset = 0; offset < packet.Length; offset += outputLength - 2)
                {
                    int length = Math.Min(outputLength - 2, packet.Length - offset);
                    var report = new byte[outputLength];
                    report[0] = ReportId;
                    report[1] = (byte)length;
                    Buffer.BlockCopy(packet, offset, report, 2, length);
                    if (Transfer(report, true, WriteTimeoutMs) < 0) throw new IOException("The dongle did not take the report.");
                }
            }
        }

        /// <summary>One read or write that can be called off. Returns the byte count, or -1 if stopped or timed out.</summary>
        int Transfer(byte[] data, bool write, int timeout)
        {
            var buffer = Marshal.AllocHGlobal(data.Length);
            var overlapped = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(NativeOverlapped)));
            using (var done = new ManualResetEvent(false))
            {
                try
                {
                    if (write) Marshal.Copy(data, 0, buffer, data.Length);
                    Marshal.StructureToPtr(new NativeOverlapped { EventHandle = done.SafeWaitHandle.DangerousGetHandle() }, overlapped, false);
                    bool finished = write
                        ? Native.WriteFile(handle, buffer, data.Length, IntPtr.Zero, overlapped)
                        : Native.ReadFile(handle, buffer, data.Length, IntPtr.Zero, overlapped);
                    if (!finished && Marshal.GetLastWin32Error() != Native.ErrorIoPending) throw new Win32Exception();

                    bool stopped = WaitHandle.WaitAny(new WaitHandle[] { done, stop }, timeout) != 0;
                    if (stopped) Native.CancelIoEx(handle, overlapped);
                    // Waits for the cancelled transfer too, because Windows writes to this memory until it ends.
                    bool ok = Native.GetOverlappedResult(handle, overlapped, out int count, true);
                    if (stopped) return -1;
                    if (!ok) throw new Win32Exception();
                    if (!write) Marshal.Copy(buffer, data, 0, count);
                    return count;
                }
                finally
                {
                    Marshal.FreeHGlobal(overlapped);
                    Marshal.FreeHGlobal(buffer);
                }
            }
        }

        public void Dispose()
        {
            Interlocked.Exchange(ref closed, 1);
            stop.Set();
            // The handle is left for the finalizer: a transfer that is being cancelled may still need it.
        }
    }
}
