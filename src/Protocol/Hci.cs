using System;
using System.Collections.Generic;

namespace InzoneDeck.Protocol
{
    /// <summary>Settings the headset understands. The numbers are what goes over USB.</summary>
    public enum Setting : byte
    {
        LinkStatus = 0x01,
        ModelInfo = 0x02,
        Battery = 0x04,
        Volume = 0x21,
        Balance = 0x22,
        AmbientSound = 0x41,
        AutoPowerOff = 0x81,
        VoiceGuide = 0x84,
        CallSwitching = 0x8E,
    }

    public enum MessageKind : byte
    {
        Get = 0x01,
        Set = 0x02,
        Reply = 0x10,
        Notify = 0x20,
        NotifyActive = 0xA0,
    }

    public enum Target : byte
    {
        Dongle = 0x2,
        Headset = 0x4,
    }

    public sealed class HciEvent
    {
        public byte Source;
        public byte Id;
        public MessageKind Kind;
        public ushort Transaction;
        public byte[] Param;
    }

    /// <summary>
    /// The packet format shared by every INZONE dongle. Commands and events have different header
    /// lengths (4 and 3 bytes), and the checksum covers everything after the header.
    /// </summary>
    public static class Hci
    {
        const byte Pc = 0x1;
        const byte KeyLow = 0x96, KeyHigh = 0xC3;

        public static byte[] Command(Target target, byte id, MessageKind kind, ushort transaction, byte[] param)
        {
            param = param ?? new byte[0];
            var p = new byte[12 + param.Length];
            p[0] = 0x01;
            p[1] = 0x00;
            p[2] = 0xFC;
            p[3] = (byte)(8 + param.Length);
            p[4] = KeyLow;
            p[5] = KeyHigh;
            p[6] = (byte)((byte)target << 4 | Pc);
            p[7] = id;
            p[8] = (byte)kind;
            p[9] = (byte)transaction;
            p[10] = (byte)(transaction >> 8);
            Buffer.BlockCopy(param, 0, p, 11, param.Length);
            p[p.Length - 1] = Checksum(p, 4);
            return p;
        }

        public static bool TryParseEvent(byte[] p, out HciEvent e)
        {
            e = null;
            if (p.Length < 12 || p[0] != 0x04 || p[1] != 0xFF || p[2] != p.Length - 3) return false;
            if (p[4] != KeyLow || p[5] != KeyHigh) return false;
            if (p[p.Length - 1] != Checksum(p, 3)) return false;
            var param = new byte[p.Length - 12];
            Buffer.BlockCopy(p, 11, param, 0, param.Length);
            e = new HciEvent
            {
                Source = (byte)(p[6] & 0x0F),
                Id = p[7],
                Kind = (MessageKind)p[8],
                Transaction = (ushort)(p[9] | p[10] << 8),
                Param = param,
            };
            return true;
        }

        static byte Checksum(byte[] p, int from)
        {
            int sum = 0;
            for (int i = from; i < p.Length - 1; i++) sum += p[i];
            return (byte)sum;
        }
    }

    /// <summary>Cuts the incoming bytes into packets. Packets longer than one USB report arrive in pieces.</summary>
    public sealed class EventAssembler
    {
        readonly List<byte> buffer = new List<byte>();

        public IEnumerable<HciEvent> Push(byte[] data, int offset, int count)
        {
            for (int i = 0; i < count; i++) buffer.Add(data[offset + i]);
            var found = new List<HciEvent>();
            while (true)
            {
                int start = 0;
                while (start < buffer.Count &&
                       !(buffer[start] == 0x04 && (start + 1 >= buffer.Count || buffer[start + 1] == 0xFF)))
                    start++;
                if (start > 0) buffer.RemoveRange(0, start);
                if (buffer.Count < 3) break;
                int total = buffer[2] + 3;
                if (total < 12) { buffer.RemoveAt(0); continue; }
                if (buffer.Count < total) break;
                if (Hci.TryParseEvent(buffer.GetRange(0, total).ToArray(), out var e))
                {
                    found.Add(e);
                    buffer.RemoveRange(0, total);
                }
                else buffer.RemoveAt(0);
            }
            return found;
        }

        /// <summary>Drops a packet whose remaining pieces never came.</summary>
        public void Reset() => buffer.Clear();
    }
}
