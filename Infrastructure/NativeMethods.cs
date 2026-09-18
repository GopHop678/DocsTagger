using System;
using System.Runtime.InteropServices;

namespace DocsTagger.Infrastructure
{
    /// <summary>Минимальные вызовы Win32, нужные приложению (сообщение до создания окна).</summary>
    internal static class NativeMethods
    {
        private const uint MbIconInformation = 0x00000040;
        private const uint MbIconWarning = 0x00000030;

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int MessageBoxW(IntPtr hWnd, string text, string caption, uint type);

        public static void ShowInfo(string text, string caption = "DocsTagger")
        {
            MessageBoxW(IntPtr.Zero, text, caption, MbIconInformation);
        }

        public static void ShowWarning(string text, string caption = "DocsTagger")
        {
            MessageBoxW(IntPtr.Zero, text, caption, MbIconWarning);
        }
    }
}