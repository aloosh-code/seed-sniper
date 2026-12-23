using System;
using System.Runtime.InteropServices;
using System.Threading;

public static class Native {
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] public struct MOUSEINPUT { public int dx, dy; public uint data, flags, time; public IntPtr extra; }
    [StructLayout(LayoutKind.Sequential)] public struct KEYBDINPUT { public ushort vk, scan; public uint flags, time; public IntPtr extra; }
    [StructLayout(LayoutKind.Explicit)] public struct UNION { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
    [StructLayout(LayoutKind.Sequential)] public struct INPUT { public uint type; public UNION u; }

    [DllImport("user32.dll", SetLastError = true)] public static extern uint SendInput(uint n, INPUT[] inputs, int size);
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref POINT p);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr ctx);

    static bool mouseDown;
    public static void Mouse(bool down) {
        if (down == mouseDown) return;
        INPUT[] a = new INPUT[1];
        a[0].type = 0; a[0].u.mi.flags = down ? 2u : 4u;
        SendInput(1, a, Marshal.SizeOf(typeof(INPUT)));
        mouseDown = down;
    }
    static void Key(ushort scan, bool up) {
        INPUT[] a = new INPUT[1];
        a[0].type = 1; a[0].u.ki.scan = scan; a[0].u.ki.flags = 8u | (up ? 2u : 0u);
        SendInput(1, a, Marshal.SizeOf(typeof(INPUT)));
    }
    public static void Wheel(int notches) { INPUT[] a = new INPUT[1]; a[0].type = 0; a[0].u.mi.flags = 0x800; a[0].u.mi.data = unchecked((uint)(notches * 120)); SendInput(1, a, Marshal.SizeOf(typeof(INPUT))); }
    public static void Nudge(int dx) { INPUT[] a = new INPUT[1]; a[0].type = 0; a[0].u.mi.flags = 1; a[0].u.mi.dx = dx; SendInput(1, a, Marshal.SizeOf(typeof(INPUT))); }
    // Scan codes are key positions, so these work on every keyboard layout.
    public static void Tap(ushort scan) { Key(scan, false); Thread.Sleep(20); Key(scan, true); }
}

