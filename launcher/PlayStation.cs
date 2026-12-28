// Reads PlayStation 4 and 5 controllers for the launcher's menu. XInput does not know them, so this takes what they
// send from Windows' raw input. The places of the buttons are the ones in Linux' hid-playstation.c.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Madden25
{
    class PlayStation : IMessageFilter
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Wanted
        {
            public ushort Page, Usage;
            public uint Flags;
            public IntPtr Window;
        }

        [DllImport("user32.dll")] static extern bool RegisterRawInputDevices(Wanted[] devices, uint count, uint size);
        [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr input, uint command, byte[] data, ref uint size, uint header);
        [DllImport("user32.dll", EntryPoint = "GetRawInputDeviceInfoW")] static extern uint GetRawInputDeviceInfo(IntPtr device, uint command, byte[] data, ref uint size);

        const int Input = 0x00FF;
        const uint Data = 0x10000003, Info = 0x2000000B;
        const int Center = 128, Far = 70;  // About the same part of the way as in Pad
        const int Old = 1000;  // Milliseconds. A controller that is gone does not say that its buttons are up.

        enum Kind { Other, Four, Five }

        class Device
        {
            public Kind Kind;
            public bool[] Down;
            public int When;
        }

        readonly Dictionary<IntPtr, Device> devices = new Dictionary<IntPtr, Device>();

        // Windows sends it only while the launcher is in front.
        public void Start()
        {
            try
            {
                Wanted[] pads = new Wanted[1];
                pads[0].Page = 1;
                pads[0].Usage = 5;  // Gamepads
                if (RegisterRawInputDevices(pads, 1, (uint)Marshal.SizeOf(typeof(Wanted)))) Application.AddMessageFilter(this);
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
        }

        public bool PreFilterMessage(ref Message message)
        {
            if (message.Msg == Input) Take(message.LParam);
            return false;  // Windows frees the message itself.
        }

        void Take(IntPtr input)
        {
            uint header = (uint)(8 + 2 * IntPtr.Size), size = 0;
            if (GetRawInputData(input, Data, null, ref size, header) != 0 || size < header + 8 || size > 65536) return;
            byte[] data = new byte[size];
            if (GetRawInputData(input, Data, data, ref size, header) != data.Length || BitConverter.ToInt32(data, 0) != 2) return;
            IntPtr id = IntPtr.Size == 8 ? new IntPtr(BitConverter.ToInt64(data, 8)) : new IntPtr(BitConverter.ToInt32(data, 8));
            Device device;
            if (!devices.TryGetValue(id, out device))
            {
                device = new Device();
                device.Kind = KindOf(id);
                devices[id] = device;
            }
            if (device.Kind == Kind.Other) return;
            int length = BitConverter.ToInt32(data, (int)header), count = BitConverter.ToInt32(data, (int)header + 4), start = (int)header + 8;
            if (length <= 0 || count <= 0 || (long)length * count > data.Length - start) return;
            // The last one is the newest.
            byte[] report = new byte[length];
            Array.Copy(data, start + (count - 1) * length, report, 0, length);
            bool[] down = Read(report, device.Kind == Kind.Five);
            if (down == null) return;
            device.Down = down;
            device.When = Environment.TickCount;
        }

        static Kind KindOf(IntPtr device)
        {
            byte[] info = new byte[32];
            BitConverter.GetBytes(info.Length).CopyTo(info, 0);
            uint size = (uint)info.Length;
            uint got = GetRawInputDeviceInfo(device, Info, info, ref size);
            if (got == 0 || got == uint.MaxValue || BitConverter.ToInt32(info, 4) != 2 || BitConverter.ToInt32(info, 8) != 0x054C) return Kind.Other;
            int product = BitConverter.ToInt32(info, 12);
            return product == 0x05C4 || product == 0x09CC || product == 0x0BA0 ? Kind.Four : product == 0x0CE6 || product == 0x0DF2 ? Kind.Five : Kind.Other;
        }

        // The buttons in the order of Pad, or null for a report without them.
        public static bool[] Read(byte[] report, bool five)
        {
            if (report.Length < 10) return null;
            int stick, buttons;
            // By cable. Over Bluetooth a PlayStation 5 controller sends the short form of the older one until a game asks for more.
            if (report[0] == 0x01) { stick = 1; buttons = five && report.Length == 64 ? 8 : 5; }
            else if (report[0] == 0x11 && !five) { stick = 3; buttons = 7; }
            else if (report[0] == 0x31 && five) { stick = 2; buttons = 9; }
            else return null;
            if (report.Length < buttons + 2) return null;
            int x = report[stick] - Center, y = report[stick + 1] - Center, face = report[buttons], more = report[buttons + 1];
            int hat = face & 15;  // From up, clockwise. 8 is none.
            bool[] down = new bool[8];
            down[0] = hat == 7 || hat == 0 || hat == 1 || y < -Far;
            down[1] = hat >= 3 && hat <= 5 || y > Far;
            down[2] = hat >= 5 && hat <= 7 || x < -Far;
            down[3] = hat >= 1 && hat <= 3 || x > Far;
            down[4] = (face & 0x20) != 0;  // Cross
            down[5] = (face & 0x40) != 0;  // Circle
            down[6] = (more & 1) != 0;  // L1
            down[7] = (more & 2) != 0;  // R1
            return down;
        }

        // Adds what is down now. Returns false when nothing is.
        public bool AddTo(bool[] down)
        {
            bool any = false;
            foreach (Device device in devices.Values)
            {
                if (device.Down == null || unchecked(Environment.TickCount - device.When) > Old) continue;
                for (int i = 0; i < down.Length; i++) if (device.Down[i]) down[i] = any = true;
            }
            return any;
        }

        public void Forget() { foreach (Device device in devices.Values) device.Down = null; }
    }
}
