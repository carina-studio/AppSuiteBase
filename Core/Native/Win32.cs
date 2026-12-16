using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace CarinaStudio.AppSuite.Native;

static partial class Win32
{
    public static readonly Guid CLSID_TaskBarList = new("56fdf344-fd6d-11d0-958a-006097c9a090");
    public static readonly Guid CLSID_VirtualDesktopManager = new("aa509086-5ca9-4c25-8f95-589d3c07b48a");
    public static readonly StrategyBasedComWrappers ComWrappers = new(); // Built-in COM interop is unavailable with Native AOT, RCWs must be created explicitly
    public static readonly Guid IID_TaskBarList3 = new("ea1afb91-9e28-4b86-90e9-9e9f8a5eefaf");
    public static readonly Guid IID_VirtualDesktopManager = new("a5cd92ff-29be-454c-8d04-d82879fb3f1b");


    public enum CLSCTX : uint
    {
        INPROC_SERVER = 0x1,
    }


    public enum DWMWA : uint
    {
        CAPTION_COLOR = 35,
        USE_IMMERSIVE_DARK_MODE = 20,
        WINDOW_CORNER_PREFERENCE = 33,
    }

    public enum DWMWCP
    {
        ROUND = 2,
    }

    public enum EVENT : uint
    {
        OBJECT_CLOAKED = 0x8017,
        OBJECT_UNCLOAKED = 0x8018,
    }


    public enum GA : uint
    {
        ROOTOWNER = 3,
    }


    public enum GW : uint
    {
        HWNDNEXT = 2,
        HWNDPREV = 3,
    }


    public enum GWL : int
    {
        EXSTYLE = -20,
        HINSTANCE = -6,
        HWNDPARENT = -8,
        ID = -12,
        STYLE = -16,
        USERDATA = -21,
        WNDPROC = -4,
    }


    // Methods must be kept in vtable order.
    [GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16)]
    [Guid("ea1afb91-9e28-4b86-90e9-9e9f8a5eefaf")]
    public partial interface ITaskbarList3
    {
        // ITaskbarList
        void HrInit();
        void AddTab(IntPtr hwnd);
        void DeleteTab(IntPtr hwnd);
        void ActivateTab(IntPtr hwnd);
        void SetActiveAlt(IntPtr hwnd);

        // ITaskbarList2
        void MarkFullscreenWindow(IntPtr hwnd, [MarshalAs(UnmanagedType.Bool)] bool fFullscreen);

        // ITaskbarList3
        void SetProgressValue(IntPtr hwnd, ulong ullCompleted, ulong ullTotal);
        void SetProgressState(IntPtr hwnd, Win32.TBPF tbpFlags);
        void RegisterTab(IntPtr hwndTab, IntPtr hwndMDI);
        void UnregisterTab(IntPtr hwndTab);
        void SetTabOrder(IntPtr hwndTab, IntPtr hwndInsertBefore);
        void SetTabActive(IntPtr hwndTab, IntPtr hwndMDI);
        void ThumbBarAddButtons(IntPtr hwnd, uint cButtons, IntPtr pButton);
        void ThumbBarUpdateButtons(IntPtr hwnd, uint cButtons, IntPtr pButton);
        void ThumbBarSetImageList(IntPtr hwnd, IntPtr himl);
        void SetOverlayIcon(IntPtr hwnd, IntPtr hIcon, string? pszDescription);
        void SetThumbnailTooltip(IntPtr hwnd, string? pszTip);
        void SetThumbnailClip(IntPtr hwnd, IntPtr prcClip);
    }


    // Methods must be kept in vtable order.
    [GeneratedComInterface]
    [Guid("a5cd92ff-29be-454c-8d04-d82879fb3f1b")]
    public partial interface IVirtualDesktopManager
    {
        [return: MarshalAs(UnmanagedType.Bool)]
        bool IsWindowOnCurrentVirtualDesktop(IntPtr topLevelWindow);
        Guid GetWindowDesktopId(IntPtr topLevelWindow);
        void MoveWindowToDesktop(IntPtr topLevelWindow, in Guid desktopId);
    }


    public enum OBJID : int
    {
        WINDOW = 0,
    }


    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int left;
        public int top;
        public int right;
        public int bottom;
    }


    public enum SW : int
    {
        SHOWNOACTIVATE = 4,
    }


    [Flags]
    public enum SWP : uint
    {
        NOACTIVATE = 0x0010,
        NOMOVE = 0x0002,
        NOSIZE = 0x0001,
    }


    [Flags]
    public enum TBPF : uint
    {
        ERROR = 0x4,
        INDETERMINATE = 0x1,
        NOPROGRESS = 0x0,
        NORMAL = 0x2,
        PAUSED = 0x8,
    }


    [Flags]
    public enum WINEVENT : uint
    {
        OUTOFCONTEXT = 0x0,
    }


    public delegate nint WNDPROC(nint hWnd, uint Msg, nint wParam, nint lParam);


    [Flags]
    public enum WS : int
    {
        CAPTION	= 0x00C00000,
        MAXIMIZEBOX = 0x00010000,
        MINIMIZEBOX	= 0x00020000,
        SYSMENU	= 0x00080000,
    }


    [Flags]
    public enum WS_EX : int
    {
        TOPMOST = 0x00000008,
    }


    [DllImport("User32", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern nint CallWindowProc(nint lpPrevWndFunc, nint hWnd, uint Msg, nint wParam, nint lParam);


    [DllImport("Ole32", SetLastError = true)]
    public static extern int CoCreateInstance(in Guid rclsid, IntPtr pUnkOuter, CLSCTX dwClsContext, in Guid riid, out IntPtr ppv);


    [DllImport("Ole32", SetLastError = true)]
    public static extern int CoInitialize(IntPtr pvReserved = 0);


    [DllImport("User32", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern nint DefWindowProc(nint hWnd, uint Msg, nint wParam, nint lParam);


    [DllImport("Dwmapi", SetLastError = true)]
    public static extern int DwmSetWindowAttribute(IntPtr hwnd, DWMWA dwAttribute, in int pvAttribute, uint cbAttribute);


    [DllImport("User32", SetLastError = true)]
    public static extern IntPtr GetAncestor(IntPtr hwnd, GA gaFlags);


    [DllImport("User32")]
    public static extern IntPtr GetForegroundWindow();


    [DllImport("User32", SetLastError = true)]
    public static extern IntPtr GetWindow(IntPtr hWnd, GW uCmd);


    [DllImport("User32", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern int GetWindowLong(IntPtr hWnd, GWL nIndex);


    // Get value from extra window memory, falls back to GetWindowLong in 32-bit process where user32 exports no *LongPtr* entry point.
    public static nint GetWindowLongPtr(IntPtr hWnd, GWL nIndex) =>
        Environment.Is64BitProcess ? GetWindowLongPtr64(hWnd, nIndex) : GetWindowLong(hWnd, nIndex);


    // Must not be called in 32-bit process, the entry point is exported by 64-bit user32 only.
    [DllImport("User32", CharSet = CharSet.Unicode, EntryPoint = "GetWindowLongPtr", SetLastError = true)]
    static extern nint GetWindowLongPtr64(IntPtr hWnd, GWL nIndex);


    [DllImport("User32", SetLastError = true)]
    public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);


    [DllImport("User32", SetLastError = true)]
    public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);


    [DllImport("User32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool IsIconic(IntPtr hWnd);


    [DllImport("User32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool IsWindowVisible(IntPtr hWnd);


    [DllImport("User32", SetLastError = true)]
    public static extern bool SetForegroundWindow(IntPtr hWnd);


    [DllImport("User32", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern int SetWindowLong(IntPtr hWnd, GWL nIndex, int dwNewLong);


    [DllImport("User32", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern int SetWindowLong(IntPtr hWnd, GWL nIndex, [MarshalAs(UnmanagedType.FunctionPtr)] WNDPROC dwNewLong);


    // Set value into extra window memory, falls back to SetWindowLong in 32-bit process where nint is 32-bit and user32 exports no *LongPtr* entry point.
    public static nint SetWindowLongPtr(IntPtr hWnd, GWL nIndex, nint dwNewLong) =>
        Environment.Is64BitProcess ? SetWindowLongPtr64(hWnd, nIndex, dwNewLong) : SetWindowLong(hWnd, nIndex, (int)dwNewLong);


    // Set window procedure, falls back to SetWindowLong in 32-bit process where user32 exports no *LongPtr* entry point.
    public static nint SetWindowLongPtr(IntPtr hWnd, GWL nIndex, WNDPROC dwNewLong) =>
        Environment.Is64BitProcess ? SetWindowLongPtr64(hWnd, nIndex, dwNewLong) : SetWindowLong(hWnd, nIndex, dwNewLong);


    // Must not be called in 32-bit process, the entry point is exported by 64-bit user32 only.
    [DllImport("User32", CharSet = CharSet.Unicode, EntryPoint = "SetWindowLongPtr", SetLastError = true)]
    static extern nint SetWindowLongPtr64(IntPtr hWnd, GWL nIndex, nint dwNewLong);


    // Must not be called in 32-bit process, the entry point is exported by 64-bit user32 only.
    [DllImport("User32", CharSet = CharSet.Unicode, EntryPoint = "SetWindowLongPtr", SetLastError = true)]
    static extern nint SetWindowLongPtr64(IntPtr hWnd, GWL nIndex, [MarshalAs(UnmanagedType.FunctionPtr)] WNDPROC dwNewLong);


    [DllImport("User32", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, SWP uFlags);


    [DllImport("User32", SetLastError = true)]
    public static extern IntPtr SetWinEventHook(EVENT eventMin, EVENT eventMax, IntPtr hmodWinEventProc, IntPtr pfnWinEventProc, uint idProcess, uint idThread, WINEVENT dwFlags);


    [DllImport("User32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool ShowWindow(IntPtr hWnd, SW nCmdShow);


    [DllImport("User32", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool UnhookWinEvent(IntPtr hWinEventHook);
}
