using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using InzoneDeck.Devices;

namespace InzoneDeck.Win
{
    /// <summary>Windows' playback and recording devices, and their volume.</summary>
    static class CoreAudio
    {
        const int Render = 0, Capture = 1, Active = 1, ClsctxAll = 23, ReadOnly = 0;
        static readonly Native.PropertyKey FriendlyName = new Native.PropertyKey("a45c254e-df1c-4efd-8020-67d146a850e0", 14);

        public static IList<AudioEndpoint> Endpoints()
        {
            var found = new List<AudioEndpoint>();
            var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            try
            {
                foreach (int flow in new[] { Render, Capture })
                {
                    Check(enumerator.EnumAudioEndpoints(flow, Active, out var list));
                    Check(list.GetCount(out int count));
                    for (int i = 0; i < count; i++)
                    {
                        if (list.Item(i, out var device) != 0) continue;
                        try
                        {
                            Check(device.GetId(out var id));
                            var adapter = Adapter(device) ?? "";
                            found.Add(new AudioEndpoint
                            {
                                Id = id,
                                Name = Name(device) ?? "",
                                Capture = flow == Capture,
                                VendorId = Native.HexAfter(adapter, "vid_"),
                                ProductId = Native.HexAfter(adapter, "pid_"),
                            });
                        }
                        // A device can vanish between being listed and being asked.
                        catch (COMException) { }
                        finally { Release(device); }
                    }
                    Release(list);
                }
            }
            finally { Release(enumerator); }
            return found;
        }

        public static int? GetVolume(string endpointId)
        {
            int? percent = null;
            WithVolume(endpointId, v =>
            {
                if (v.GetMasterVolumeLevelScalar(out float level) == 0) percent = (int)Math.Round(level * 100);
            });
            return percent;
        }

        public static void SetVolume(string endpointId, int percent) => WithVolume(endpointId, v =>
        {
            var context = Guid.Empty;
            Check(v.SetMasterVolumeLevelScalar(percent / 100f, ref context));
        });

        static void WithVolume(string endpointId, Action<IAudioEndpointVolume> use)
        {
            var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            IMMDevice device = null;
            object volume = null;
            try
            {
                Check(enumerator.GetDevice(endpointId, out device));
                var iid = typeof(IAudioEndpointVolume).GUID;
                Check(device.Activate(ref iid, ClsctxAll, IntPtr.Zero, out volume));
                use((IAudioEndpointVolume)volume);
            }
            finally
            {
                Release(volume);
                Release(device);
                Release(enumerator);
            }
        }

        static string Name(IMMDevice device)
        {
            if (device.OpenPropertyStore(ReadOnly, out var store) != 0) return null;
            var value = new PropVariant();
            try
            {
                var key = FriendlyName;
                if (store.GetValue(ref key, out value) != 0 || value.Type != 31) return null; // VT_LPWSTR
                return Marshal.PtrToStringUni(value.Pointer);
            }
            finally
            {
                PropVariantClear(ref value);
                Release(store);
            }
        }

        /// <summary>The path of the sound card behind an endpoint, which has the USB ids in it.</summary>
        static string Adapter(IMMDevice device)
        {
            var iid = typeof(IDeviceTopology).GUID;
            if (device.Activate(ref iid, ClsctxAll, IntPtr.Zero, out object activated) != 0) return null;
            IConnector connector = null;
            try
            {
                if (((IDeviceTopology)activated).GetConnector(0, out connector) != 0) return null;
                return connector.GetDeviceIdConnectedTo(out var id) == 0 ? id : null;
            }
            finally
            {
                Release(connector);
                Release(activated);
            }
        }

        static void Check(int result) => Marshal.ThrowExceptionForHR(result);

        static void Release(object o)
        {
            if (o != null) Marshal.ReleaseComObject(o);
        }

        [DllImport("ole32.dll")]
        static extern int PropVariantClear(ref PropVariant value);

        [StructLayout(LayoutKind.Sequential)]
        struct PropVariant
        {
            public ushort Type, Reserved1, Reserved2, Reserved3;
            public IntPtr Pointer, Pointer2;
        }

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        class MMDeviceEnumerator { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int flow, int stateMask, out IMMDeviceCollection devices);
            [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
            [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
        }

        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceCollection
        {
            [PreserveSig] int GetCount(out int count);
            [PreserveSig] int Item(int index, out IMMDevice device);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object activated);
            [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore store);
            [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        }

        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyStore
        {
            [PreserveSig] int GetCount(out int count);
            [PreserveSig] int GetAt(int index, out Native.PropertyKey key);
            [PreserveSig] int GetValue(ref Native.PropertyKey key, out PropVariant value);
        }

        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioEndpointVolume
        {
            [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
            [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
            [PreserveSig] int GetChannelCount(out int count);
            [PreserveSig] int SetMasterVolumeLevel(float decibels, ref Guid context);
            [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid context);
            [PreserveSig] int GetMasterVolumeLevel(out float decibels);
            [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        }

        [ComImport, Guid("2A07407E-6497-4A18-9787-32F79BD0D98F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDeviceTopology
        {
            [PreserveSig] int GetConnectorCount(out int count);
            [PreserveSig] int GetConnector(int index, out IConnector connector);
        }

        [ComImport, Guid("9C2C4058-23F5-41DE-877A-DF3AF236A09E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IConnector
        {
            [PreserveSig] int GetType(out int type);
            [PreserveSig] int GetDataFlow(out int flow);
            [PreserveSig] int ConnectTo(IConnector other);
            [PreserveSig] int Disconnect();
            [PreserveSig] int IsConnected([MarshalAs(UnmanagedType.Bool)] out bool connected);
            [PreserveSig] int GetConnectedTo(out IConnector other);
            [PreserveSig] int GetConnectorIdConnectedTo([MarshalAs(UnmanagedType.LPWStr)] out string id);
            [PreserveSig] int GetDeviceIdConnectedTo([MarshalAs(UnmanagedType.LPWStr)] out string id);
        }
    }
}
