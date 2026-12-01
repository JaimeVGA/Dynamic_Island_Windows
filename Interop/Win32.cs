using System.Runtime.InteropServices;

namespace DynamicIsland.Interop;

internal static class Win32
{
    public const int GWL_EXSTYLE = -20;
    public const int WS_EX_TRANSPARENT = 0x00000020;
    public const int WS_EX_TOOLWINDOW = 0x00000080;
    public const int WS_EX_LAYERED = 0x00080000;
    public const int WS_EX_NOACTIVATE = 0x08000000;

    public const int WM_MOUSEACTIVATE = 0x0021;
    public const int WM_NCHITTEST = 0x0084;
    public const int MA_NOACTIVATE = 3;
    public const int HTTRANSPARENT = -1;
    public const int HTCLIENT = 1;

    public static readonly IntPtr HWND_TOPMOST = new(-1);
    public const uint SWP_NOSIZE = 0x0001;
    public const uint SWP_NOMOVE = 0x0002;
    public const uint SWP_NOACTIVATE = 0x0010;
    public const uint SWP_SHOWWINDOW = 0x0040;

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

    public static int GetExStyle(IntPtr hwnd) => (int)GetWindowLongPtr(hwnd, GWL_EXSTYLE);

    public static void AddExStyle(IntPtr hwnd, int flags)
        => SetWindowLongPtr(hwnd, GWL_EXSTYLE, (IntPtr)(GetExStyle(hwnd) | flags));

    public static void ReassertTopmost(IntPtr hwnd)
        => SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0,
            SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW);

    // ---- Detección de ventana maximizada / pantalla completa / acoplada (snap) en monitor principal ----
    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr hWndParent, IntPtr hWndChildAfter, string? lpszClass, string? lpszWindow);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);
    [DllImport("user32.dll")] private static extern bool GetLayeredWindowAttributes(IntPtr hwnd, out uint crKey, out byte bAlpha, out uint dwFlags);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder s, int n);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT r);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hWnd, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(POINT pt, uint flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr hMon, ref MONITORINFO mi);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hWnd, int attr, out int value, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hWnd, int attr, out RECT r, int size);

    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }

    private const uint MONITOR_DEFAULTTONEAREST = 2, MONITOR_DEFAULTTOPRIMARY = 1;
    private const uint GW_OWNER = 4;
    private const uint LWA_ALPHA = 0x02;
    private const int DWMWA_CLOAKED = 14;
    private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;

    /// <summary>
    /// true si existe alguna ventana visible (por delante del escritorio) maximizada, a pantalla completa
    /// o acoplada (snap/pantalla dividida) en el monitor principal, sin importar qué monitor tenga el foco.
    /// </summary>
    public static bool HasMaximizedWindowOnPrimary(uint ownPid)
    {
        var primary = MonitorFromPoint(new POINT(), MONITOR_DEFAULTTOPRIMARY);
        var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(primary, ref mi)) return false;

        int workTop = mi.rcWork.Top;
        int workHeight = mi.rcWork.Bottom - workTop;
        int workWidth = mi.rcWork.Right - mi.rcWork.Left;

        bool found = false;
        var cls = new System.Text.StringBuilder(64);

        EnumWindows((hwnd, lParam) =>
        {
            GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == ownPid) return true;

            if (!IsWindowVisible(hwnd) || IsIconic(hwnd)) return true;

            cls.Clear();
            GetClassName(hwnd, cls, cls.Capacity);
            string clsName = cls.ToString();

            // Si llegamos al escritorio en el orden Z, las ventanas detrás no están visibles al usuario
            if (clsName == "Progman" ||
                (clsName == "WorkerW" && FindWindowEx(hwnd, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero))
            {
                return false;
            }

            switch (clsName)
            {
                case "WorkerW":
                case "Shell_TrayWnd":
                case "Shell_SecondaryTrayWnd":
                case "NotifyIconOverflowWindow":
                case "TopLevelWindowForOverflowXamlIsland":
                case "XamlExplorerHostIslandWindow":
                case "Windows.UI.Core.CoreWindow":
                case "EdgeUiInputTopWndClass":
                case "CEF-OSC-WIDGET":
                    return true;
            }

            if (DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
                return true;

            int exStyle = GetExStyle(hwnd);
            if ((exStyle & (WS_EX_TOOLWINDOW | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE)) != 0)
                return true;

            if ((exStyle & WS_EX_LAYERED) != 0 &&
                GetLayeredWindowAttributes(hwnd, out uint _, out byte alpha, out uint lwaFlags) &&
                (lwaFlags & LWA_ALPHA) != 0 && alpha == 0)
                return true;

            if (GetWindow(hwnd, GW_OWNER) != IntPtr.Zero && !IsZoomed(hwnd))
                return true;

            if (MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST) != primary)
                return true;

            if (IsZoomed(hwnd))
            {
                found = true;
                return false;
            }

            RECT r;
            if (DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out r, Marshal.SizeOf<RECT>()) != 0 ||
                r.Right <= r.Left || r.Bottom <= r.Top)
            {
                if (!GetWindowRect(hwnd, out r)) return true;
            }

            // 1. Pantalla completa sin borde (juegos, vídeos a pantalla completa)
            if (r.Left <= mi.rcMonitor.Left + 5 && r.Top <= mi.rcMonitor.Top + 5 &&
                r.Right >= mi.rcMonitor.Right - 5 && r.Bottom >= mi.rcMonitor.Bottom - 5)
            {
                found = true;
                return false;
            }

            // 2. Ventana acoplada / Snap / Pantalla dividida (ej. 2 pestañas/ventanas lado a lado)
            int winWidth = r.Right - r.Left;
            int winHeight = r.Bottom - r.Top;

            bool touchesTop = r.Top <= workTop + 15 && Math.Abs(r.Top - workTop) <= 25;
            bool substantialHeight = winHeight >= workHeight * 0.40;
            bool substantialWidth = winWidth >= workWidth * 0.25;

            if (touchesTop && substantialHeight && substantialWidth)
            {
                found = true;
                return false;
            }

            return true;
        }, IntPtr.Zero);

        return found;
    }

    // ---- Cifrado local DPAPI (sin paquetes NuGet externos) ----
    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptProtectData(ref DATA_BLOB pDataIn, string? szDataDescr, IntPtr pOptionalEntropy,
        IntPtr pvReserved, IntPtr pPromptStruct, int dwFlags, out DATA_BLOB pDataOut);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptUnprotectData(ref DATA_BLOB pDataIn, IntPtr ppszDataDescr, IntPtr pOptionalEntropy,
        IntPtr pvReserved, IntPtr pPromptStruct, int dwFlags, out DATA_BLOB pDataOut);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr hMem);

    [StructLayout(LayoutKind.Sequential)]
    private struct DATA_BLOB { public int cbData; public IntPtr pbData; }

    public static string ProtectString(string plain)
    {
        if (string.IsNullOrEmpty(plain)) return "";
        byte[] bytes = System.Text.Encoding.UTF8.GetBytes(plain);
        var inBlob = new DATA_BLOB { cbData = bytes.Length, pbData = Marshal.AllocHGlobal(bytes.Length) };
        try
        {
            Marshal.Copy(bytes, 0, inBlob.pbData, bytes.Length);
            if (!CryptProtectData(ref inBlob, null, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out var outBlob))
                return "";
            try
            {
                byte[] res = new byte[outBlob.cbData];
                Marshal.Copy(outBlob.pbData, res, 0, outBlob.cbData);
                return Convert.ToBase64String(res);
            }
            finally { LocalFree(outBlob.pbData); }
        }
        finally { Marshal.FreeHGlobal(inBlob.pbData); }
    }

    public static string UnprotectString(string encryptedBase64)
    {
        if (string.IsNullOrEmpty(encryptedBase64)) return "";
        try
        {
            byte[] bytes = Convert.FromBase64String(encryptedBase64);
            var inBlob = new DATA_BLOB { cbData = bytes.Length, pbData = Marshal.AllocHGlobal(bytes.Length) };
            try
            {
                Marshal.Copy(bytes, 0, inBlob.pbData, bytes.Length);
                if (!CryptUnprotectData(ref inBlob, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out var outBlob))
                    return "";
                try
                {
                    byte[] res = new byte[outBlob.cbData];
                    Marshal.Copy(outBlob.pbData, res, 0, outBlob.cbData);
                    return System.Text.Encoding.UTF8.GetString(res);
                }
                finally { LocalFree(outBlob.pbData); }
            }
            finally { Marshal.FreeHGlobal(inBlob.pbData); }
        }
        catch { return ""; }
    }
}