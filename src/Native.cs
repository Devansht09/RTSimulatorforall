using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Snaptap
{
    internal static class Native
    {
        public const int WH_KEYBOARD_LL = 13;
        public const int WM_KEYDOWN = 0x0100;
        public const int WM_KEYUP = 0x0101;
        public const int WM_SYSKEYDOWN = 0x0104;
        public const int WM_SYSKEYUP = 0x0105;
        public const int WM_HOTKEY = 0x0312;

        public const uint INPUT_KEYBOARD = 1;
        public const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
        public const uint KEYEVENTF_KEYUP = 0x0002;
        public const uint KEYEVENTF_SCANCODE = 0x0008;

        public const uint MOD_ALT = 0x0001;
        public const uint MOD_CONTROL = 0x0002;
        public const uint MOD_SHIFT = 0x0004;
        public const uint MOD_WIN = 0x0008;
        public const uint MOD_NOREPEAT = 0x4000;

        /// <summary>Tag placed on our own injected events so the hook lets them through.</summary>
        public static readonly IntPtr Signature = new IntPtr(0x534E4150); // "SNAP"

        public delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        public struct KBDLLHOOKSTRUCT
        {
            public uint vkCode;
            public uint scanCode;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Explicit)]
        public struct InputUnion
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct INPUT
        {
            public uint type;
            public InputUnion u;
        }

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll")]
        public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr GetModuleHandle(string lpModuleName);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        [DllImport("user32.dll")]
        public static extern uint MapVirtualKey(uint uCode, uint uMapType);

        [DllImport("user32.dll")]
        public static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetProcessDPIAware();

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool DestroyIcon(IntPtr hIcon);

        public static bool IsKeyDown(int vk)
        {
            return (GetAsyncKeyState(vk) & 0x8000) != 0;
        }

        private static bool IsExtended(int vk)
        {
            switch (vk)
            {
                case 0x21: case 0x22: case 0x23: case 0x24: // PgUp PgDn End Home
                case 0x25: case 0x26: case 0x27: case 0x28: // arrows
                case 0x2C: case 0x2D: case 0x2E:            // PrtSc Insert Delete
                case 0x5B: case 0x5C: case 0x5D:            // Win keys, Apps
                case 0x6F: case 0x90:                       // Numpad /, NumLock
                case 0xA3: case 0xA5:                       // RCtrl RAlt
                    return true;
            }
            return false;
        }

        /// <summary>Send key events with hardware scan codes (games reading raw input see them).</summary>
        public static void Send(KeyAction[] actions)
        {
            if (actions == null || actions.Length == 0) return;
            var inputs = new INPUT[actions.Length];
            for (int i = 0; i < actions.Length; i++)
            {
                int vk = actions[i].Vk;
                uint scan = MapVirtualKey((uint)vk, 0); // MAPVK_VK_TO_VSC
                uint flags = actions[i].Down ? 0u : KEYEVENTF_KEYUP;
                if (scan != 0) flags |= KEYEVENTF_SCANCODE;
                if (IsExtended(vk)) flags |= KEYEVENTF_EXTENDEDKEY;

                inputs[i].type = INPUT_KEYBOARD;
                inputs[i].u.ki = new KEYBDINPUT
                {
                    wVk = (ushort)vk,
                    wScan = (ushort)scan,
                    dwFlags = flags,
                    time = 0,
                    dwExtraInfo = Signature
                };
            }
            SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(INPUT)));
        }

        public static IntPtr CurrentModule()
        {
            using (var p = Process.GetCurrentProcess())
            using (var m = p.MainModule)
            {
                return GetModuleHandle(m.ModuleName);
            }
        }
    }

    /// <summary>Global low-level keyboard hook. Runs on the thread that installs it (UI thread).</summary>
    internal sealed class KeyboardHook : IDisposable
    {
        /// <summary>Return true to block the event.</summary>
        public Func<int, bool, bool> OnKey;

        private readonly Native.LowLevelKeyboardProc _proc; // keep a reference so the GC doesn't eat it
        private IntPtr _handle = IntPtr.Zero;

        public KeyboardHook()
        {
            _proc = HookProc;
        }

        public bool Install()
        {
            if (_handle != IntPtr.Zero) return true;
            _handle = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, _proc, Native.CurrentModule(), 0);
            return _handle != IntPtr.Zero;
        }

        public void Dispose()
        {
            if (_handle != IntPtr.Zero)
            {
                Native.UnhookWindowsHookEx(_handle);
                _handle = IntPtr.Zero;
            }
        }

        private IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && OnKey != null)
            {
                var info = (Native.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.KBDLLHOOKSTRUCT));
                if (info.dwExtraInfo != Native.Signature)
                {
                    int msg = wParam.ToInt32();
                    bool down = msg == Native.WM_KEYDOWN || msg == Native.WM_SYSKEYDOWN;
                    bool up = msg == Native.WM_KEYUP || msg == Native.WM_SYSKEYUP;
                    if ((down || up) && OnKey((int)info.vkCode, down))
                        return new IntPtr(1);
                }
            }
            return Native.CallNextHookEx(_handle, nCode, wParam, lParam);
        }
    }
}
