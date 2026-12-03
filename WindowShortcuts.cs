namespace MiniGameWindow
{
    using System;
    using System.Runtime.InteropServices;
    using System.Windows.Forms;

    internal sealed class WindowShortcuts : IDisposable
    {
        internal const int InputMessage = 0x00FF;
        private const uint ReadInput = 0x10000003;
        private const uint KeyboardInput = 1;
        private const uint InputSink = 0x00000100;
        private const uint RemoveInput = 0x00000001;
        private const ushort KeyReleased = 0x01;
        private const ushort ExtendedKey = 0x02;

        private static readonly uint DeviceSize = (uint)Marshal.SizeOf(typeof(RawInputDevice));
        private static readonly uint HeaderSize = (uint)Marshal.SizeOf(typeof(RawInputHeader));
        private static readonly uint KeyboardInputSize = (uint)Marshal.SizeOf(typeof(RawKeyboardInput));

        private int held;
        private bool armed;
        internal Keys Binding { get; set; }
        internal bool IsRegistered { get; private set; }

        internal WindowShortcuts(IntPtr window, Keys binding)
        {
            Binding = binding;
            IsRegistered = RegisterKeyboard(InputSink, window);
        }

        internal bool ReadToggle(IntPtr input)
        {
            RawKeyboardInput data;
            uint size = KeyboardInputSize;
            if (GetRawInputData(input, ReadInput, out data, ref size, HeaderSize) != KeyboardInputSize ||
                data.Header.Type != KeyboardInput || data.Keyboard.VirtualKey == 0xFF)
                return false;

            int bit = KeyBit((Keys)data.Keyboard.VirtualKey, data.Keyboard.MakeCode, data.Keyboard.Flags);
            bool released = (data.Keyboard.Flags & KeyReleased) != 0;
            if (bit == 0)
            {
                if (!released)
                    armed = false;
                return false;
            }

            Keys before = Chord(held);
            held = released ? held & ~bit : held | bit;
            Keys after = Chord(held);
            if (before == after)
                return false;

            bool toggle = released && before == Binding && armed;
            armed = !released && after == Binding && !AnotherKeyHeld();
            return toggle;
        }

        private static int KeyBit(Keys key, ushort scanCode, ushort flags)
        {
            switch (key)
            {
                case Keys.ControlKey: return (flags & ExtendedKey) == 0 ? 1 : 2;
                case Keys.LControlKey: return 1;
                case Keys.RControlKey: return 2;
                case Keys.ShiftKey: return scanCode == 0x36 ? 8 : 4;
                case Keys.LShiftKey: return 4;
                case Keys.RShiftKey: return 8;
                case Keys.Menu: return (flags & ExtendedKey) == 0 ? 16 : 32;
                case Keys.LMenu: return 16;
                case Keys.RMenu: return 32;
                case Keys.F9: return 64;
                default: return 0;
            }
        }

        private static Keys Chord(int bits)
        {
            Keys keys = Keys.None;
            if ((bits & 3) != 0) keys |= Keys.Control;
            if ((bits & 12) != 0) keys |= Keys.Shift;
            if ((bits & 48) != 0) keys |= Keys.Alt;
            if ((bits & 64) != 0) keys |= Keys.F9;
            return keys;
        }

        private static bool AnotherKeyHeld()
        {
            // Read only the down flag when arming a chord, without consuming keyboard input.
            for (int key = (int)Keys.Back; key < 255; key++)
                if (KeyBit((Keys)key, 0, 0) == 0 && GetAsyncKeyState(key) < 0)
                    return true;
            return false;
        }

        private static bool RegisterKeyboard(uint flags, IntPtr window)
        {
            var devices = new[]
            {
                new RawInputDevice { UsagePage = 1, Usage = 6, Flags = flags, Target = window }
            };
            return RegisterRawInputDevices(devices, (uint)devices.Length, DeviceSize);
        }

        public void Dispose()
        {
            if (!IsRegistered)
                return;
            RegisterKeyboard(RemoveInput, IntPtr.Zero);
            IsRegistered = false;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RawInputDevice
        {
            internal ushort UsagePage;
            internal ushort Usage;
            internal uint Flags;
            internal IntPtr Target;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RawInputHeader
        {
            internal uint Type;
            internal uint Size;
            internal IntPtr Device;
            internal IntPtr Parameters;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RawKeyboard
        {
            internal ushort MakeCode;
            internal ushort Flags;
            internal ushort Reserved;
            internal ushort VirtualKey;
            internal uint Message;
            internal uint ExtraInformation;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RawKeyboardInput
        {
            internal RawInputHeader Header;
            internal RawKeyboard Keyboard;
        }

        [DllImport("user32.dll")]
        private static extern bool RegisterRawInputDevices([In] RawInputDevice[] devices, uint count, uint size);

        [DllImport("user32.dll")]
        private static extern uint GetRawInputData(IntPtr input, uint command, out RawKeyboardInput data,
            ref uint size, uint headerSize);

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int key);
    }
}
