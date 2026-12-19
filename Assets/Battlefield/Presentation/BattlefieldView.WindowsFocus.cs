#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Runtime.InteropServices;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattlefieldView
    {
        private IntPtr playerWindow;
        private const int ExtendedWindowStyle = -20;
        private const int TopmostStyle = 0x0008;
        private const uint KeepSizePositionAndFocus = 0x0001 | 0x0002 | 0x0010;
        private static readonly IntPtr NotTopmost = new(-2);

        private void RememberPlayerWindow()
        {
            var active = GetActiveWindow();
            if (active != IntPtr.Zero) playerWindow = active;
        }

        private void ReleaseTopmostWindow()
        {
            // An external launcher or QA tool can promote the window after startup.
            // Keep it behind the focused application without changing display mode or geometry.
            if (playerWindow != IntPtr.Zero && (GetWindowLongW(playerWindow, ExtendedWindowStyle) & TopmostStyle) != 0)
                SetWindowPos(playerWindow, NotTopmost, 0, 0, 0, 0, KeepSizePositionAndFocus);
        }

        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern IntPtr GetActiveWindow();

        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern int GetWindowLongW(IntPtr window, int index);

        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y, int width, int height, uint flags);
    }
}
#endif
