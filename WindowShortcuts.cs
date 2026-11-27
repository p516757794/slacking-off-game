namespace MiniGameWindow
{
    using System;
    using System.Runtime.InteropServices;
    using System.Windows.Forms;

    internal enum WindowShortcut { None, Collapse, Expand }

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

        private int ctrlKeys;
        private int altKeys;
        private bool collapseArmed;
        private bool expandArmed;
        internal bool IsRegistered { get; private set; }

        internal WindowShortcuts(IntPtr window)
        {
            IsRegistered = RegisterKeyboard(InputSink, window);
        }

        internal void CancelCollapse()
        {
            collapseArmed = false;
        }

        internal WindowShortcut Read(IntPtr input, bool minimized, bool foreground)
        {
            RawKeyboardInput data;
            uint size = KeyboardInputSize;
            if (GetRawInputData(input, ReadInput, out data, ref size, HeaderSize) != KeyboardInputSize ||
                data.Header.Type != KeyboardInput || data.Keyboard.VirtualKey == 0xFF)
                return WindowShortcut.None;

            Keys key = (Keys)data.Keyboard.VirtualKey;
            bool isCtrl = key == Keys.ControlKey || key == Keys.LControlKey || key == Keys.RControlKey;
            bool isAlt = key == Keys.Menu || key == Keys.LMenu || key == Keys.RMenu;
            bool released = (data.Keyboard.Flags & KeyReleased) != 0;

            if (!isCtrl && !isAlt)
            {
                if (!released)
                {
                    collapseArmed = false;
                    expandArmed = false;
                }
                return WindowShortcut.None;
            }

            bool hadCtrl = ctrlKeys != 0;
            bool hadChord = hadCtrl && altKeys != 0;
            bool rightSide = key == Keys.RControlKey || key == Keys.RMenu ||
                (data.Keyboard.Flags & ExtendedKey) != 0;
            int side = rightSide ? 2 : 1;

            if (isCtrl)
                ctrlKeys = released ? ctrlKeys & ~side : ctrlKeys | side;
            else
                altKeys = released ? altKeys & ~side : altKeys | side;

            bool hasCtrl = ctrlKeys != 0;
            bool hasChord = hasCtrl && altKeys != 0;
            if (!released && !hadCtrl && isCtrl)
                collapseArmed = !minimized && foreground && !hasChord && !OtherModifierDown();
            if (hasChord)
                collapseArmed = false;
            if (!hadChord && hasChord)
                expandArmed = minimized && !OtherModifierDown();

            if (hadChord && !hasChord)
            {
                bool expand = expandArmed && minimized;
                expandArmed = false;
                if (expand)
                    return WindowShortcut.Expand;
            }
            if (hadCtrl && !hasCtrl)
            {
                bool collapse = collapseArmed && !minimized && foreground;
                collapseArmed = false;
                if (collapse)
                    return WindowShortcut.Collapse;
            }
            return WindowShortcut.None;
        }

        private static bool OtherModifierDown()
        {
            return GetAsyncKeyState((int)Keys.ShiftKey) < 0 ||
                GetAsyncKeyState((int)Keys.LWin) < 0 ||
                GetAsyncKeyState((int)Keys.RWin) < 0;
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
