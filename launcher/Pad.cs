// Reads a controller for the launcher's menu, through the XInput that is part of Windows. PlayStation.cs reads the others.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Madden25
{
    class Pad
    {
        [StructLayout(LayoutKind.Sequential)]
        struct State
        {
            public uint Packet;
            public ushort Buttons;
            public byte LeftTrigger, RightTrigger;
            public short LeftX, LeftY, RightX, RightY;
        }

        [DllImport("xinput1_4.dll")] static extern int XInputGetState(int user, out State state);

        const int Stick = 18000, Again = 12, Repeat = 4;
        static readonly Keys[] Order = { Keys.Up, Keys.Down, Keys.Left, Keys.Right, Keys.Enter, Keys.Escape, Keys.PageUp, Keys.PageDown };
        readonly int[] held = new int[8];
        bool missing;
        // The player uses a controller, and not the keyboard or the mouse.
        public static bool InUse;
        // The last one that was used is a PlayStation controller, so the hints show its buttons.
        public static bool Sony;
        readonly PlayStation sony = new PlayStation();
        int wait;
        bool fresh;

        public static string A { get { return Sony ? "X" : "A"; } }
        public static string B { get { return Sony ? "O" : "B"; } }
        public static string LB { get { return Sony ? "L1" : "LB"; } }
        public static string RB { get { return Sony ? "R1" : "RB"; } }

        public void Start() { sony.Start(); }

        // While another window is in front. What is held when the launcher comes back was not pressed for it.
        public void Rest()
        {
            fresh = true;
            sony.Forget();
        }

        // The keys that the controllers press now. Directions repeat while they are held. Call it every 40 ms.
        public List<Keys> Read()
        {
            List<Keys> keys = new List<Keys>();
            bool[] down = new bool[8];
            // Asking for a controller that is not there is slow, so ask less often then.
            if (!missing && wait-- <= 0 && !ReadXbox(down)) wait = 50;
            if (Array.IndexOf(down, true) >= 0) Sony = false;
            if (sony.AddTo(down)) Sony = true;
            Apply(down, keys);
            return keys;
        }

        // False when there is none.
        bool ReadXbox(bool[] down)
        {
            bool any = false;
            try
            {
                for (int user = 0; user < 4; user++)
                {
                    State state;
                    if (XInputGetState(user, out state) != 0) continue;
                    any = true;
                    down[0] |= (state.Buttons & 1) != 0 || state.LeftY > Stick;
                    down[1] |= (state.Buttons & 2) != 0 || state.LeftY < -Stick;
                    down[2] |= (state.Buttons & 4) != 0 || state.LeftX < -Stick;
                    down[3] |= (state.Buttons & 8) != 0 || state.LeftX > Stick;
                    down[4] |= (state.Buttons & 0x1000) != 0;
                    down[5] |= (state.Buttons & 0x2000) != 0;
                    down[6] |= (state.Buttons & 0x100) != 0;  // LB
                    down[7] |= (state.Buttons & 0x200) != 0;  // RB
                }
            }
            catch (DllNotFoundException) { missing = true; }
            catch (EntryPointNotFoundException) { missing = true; }
            return any;
        }

        void Apply(bool[] down, List<Keys> keys)
        {
            for (int i = 0; i < down.Length; i++)
            {
                held[i] = down[i] ? held[i] + (fresh ? 2 : 1) : 0;
                if (held[i] == 1 || i < 4 && held[i] > Again && (held[i] - Again) % Repeat == 0) keys.Add(Order[i]);
            }
            fresh = false;
        }
    }
}
