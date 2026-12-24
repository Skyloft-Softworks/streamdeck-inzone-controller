using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace InzoneDeck.Win
{
    /// <summary>The parts of the Windows device API this plugin calls.</summary>
    static class Native
    {
        public const uint GenericRead = 0x80000000, GenericWrite = 0x40000000;
        public const uint ShareReadWrite = 3, OpenExisting = 3, Overlapped = 0x40000000;
        public const int ErrorIoPending = 997;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool ReadFile(SafeFileHandle file, IntPtr buffer, int count, IntPtr read, IntPtr overlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool WriteFile(SafeFileHandle file, IntPtr buffer, int count, IntPtr written, IntPtr overlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GetOverlappedResult(SafeFileHandle file, IntPtr overlapped, out int count, bool wait);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CancelIoEx(SafeFileHandle file, IntPtr overlapped);

        [DllImport("hid.dll")]
        public static extern void HidD_GetHidGuid(out Guid guid);

        [DllImport("hid.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        public static extern bool HidD_GetPreparsedData(SafeFileHandle device, out IntPtr data);

        [DllImport("hid.dll")]
        [return: MarshalAs(UnmanagedType.U1)]
        public static extern bool HidD_FreePreparsedData(IntPtr data);

        [DllImport("hid.dll")]
        public static extern int HidP_GetCaps(IntPtr data, out HidCaps caps);

        public const int HidpStatusSuccess = 0x00110000;

        [StructLayout(LayoutKind.Sequential)]
        public struct HidCaps
        {
            public ushort Usage, UsagePage, InputLength, OutputLength, FeatureLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 27)]
            public ushort[] Rest;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct PropertyKey
        {
            public Guid Format;
            public uint Id;
            public PropertyKey(string format, uint id) { Format = new Guid(format); Id = id; }
        }

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Get_Device_Interface_List_SizeW(out int length, ref Guid interfaceClass, string device, uint flags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Get_Device_Interface_ListW(ref Guid interfaceClass, string device, [Out] char[] buffer, int length, uint flags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Get_Device_ID_List_SizeW(out int length, string filter, uint flags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Get_Device_ID_ListW(string filter, [Out] char[] buffer, int length, uint flags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Locate_DevNodeW(out int node, string id, uint flags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Get_DevNode_PropertyW(int node, ref PropertyKey key, out uint type, [Out] byte[] buffer, ref int size, uint flags);

        const uint FilterEnumerator = 0x1, FilterPresent = 0x100;

        /// <summary>Paths of the connected devices that offer an interface.</summary>
        public static string[] InterfacePaths(Guid interfaceClass)
        {
            if (CM_Get_Device_Interface_List_SizeW(out int length, ref interfaceClass, null, 0) != 0 || length < 2) return new string[0];
            var buffer = new char[length];
            return CM_Get_Device_Interface_ListW(ref interfaceClass, null, buffer, length, 0) == 0 ? Split(buffer) : new string[0];
        }

        /// <summary>Ids of the connected devices below one bus, such as BTHENUM.</summary>
        public static string[] DeviceIds(string bus)
        {
            const uint flags = FilterEnumerator | FilterPresent;
            if (CM_Get_Device_ID_List_SizeW(out int length, bus, flags) != 0 || length < 2) return new string[0];
            var buffer = new char[length];
            return CM_Get_Device_ID_ListW(bus, buffer, length, flags) == 0 ? Split(buffer) : new string[0];
        }

        public static byte[] DeviceProperty(string deviceId, PropertyKey key)
        {
            if (CM_Locate_DevNodeW(out int node, deviceId, 0) != 0) return null;
            var buffer = new byte[512];
            int size = buffer.Length;
            if (CM_Get_DevNode_PropertyW(node, ref key, out _, buffer, ref size, 0) != 0) return null;
            Array.Resize(ref buffer, size);
            return buffer;
        }

        public static string DeviceText(string deviceId, PropertyKey key)
        {
            var raw = DeviceProperty(deviceId, key);
            return raw == null ? null : Encoding.Unicode.GetString(raw).TrimEnd('\0');
        }

        static string[] Split(char[] list) => new string(list).Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries);

        /// <summary>Reads the number after a marker such as "pid_" in a device path.</summary>
        public static int HexAfter(string path, string marker)
        {
            int at = path.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (at < 0 || at + marker.Length + 4 > path.Length) return 0;
            return int.TryParse(path.Substring(at + marker.Length, 4), System.Globalization.NumberStyles.HexNumber, null, out int n) ? n : 0;
        }
    }
}
