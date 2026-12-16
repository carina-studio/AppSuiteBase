using System;
using System.Runtime.InteropServices;

namespace CarinaStudio.AppSuite.Native;

static class X11
{
    public const int Above = 0;
    public const int Below = 1;
    public const int ClientMessage = 33;
    public const int Success = 0;
    public static readonly IntPtr XA_ATOM = 4;
    public static readonly IntPtr XA_WINDOW = 33;
    public static readonly IntPtr XA_WM_TRANSIENT_FOR = 68;


    [Flags]
    public enum EventMask : long
    {
        SubstructureNotifyMask = 1L << 19,
        SubstructureRedirectMask = 1L << 20,
    }


    [StructLayout(LayoutKind.Sequential)]
    public struct XClientMessageEvent
    {
        public int type;
        public IntPtr serial;
        public int send_event;
        public IntPtr display;
        public IntPtr window;
        public IntPtr message_type;
        public int format;
        public IntPtr data0;
        public IntPtr data1;
        public IntPtr data2;
        public IntPtr data3;
        public IntPtr data4;
    }


    [DllImport("libX11.so.6")]
    public static extern IntPtr XDefaultRootWindow(IntPtr display);


    [DllImport("libX11.so.6")]
    public static extern int XFlush(IntPtr display);


    [DllImport("libX11.so.6")]
    public static extern int XFree(IntPtr data);


    [DllImport("libX11.so.6")]
    public static extern int XGetWindowProperty(IntPtr display, IntPtr w, IntPtr property, IntPtr long_offset, IntPtr long_length, [MarshalAs(UnmanagedType.Bool)] bool delete, IntPtr req_type, out IntPtr actual_type_return, out int actual_format_return, out IntPtr nitems_return, out IntPtr bytes_after_return, out IntPtr prop_return);


    [DllImport("libX11.so.6")]
    public static extern IntPtr XInternAtom(IntPtr display, [MarshalAs(UnmanagedType.LPUTF8Str)] string atom_name, [MarshalAs(UnmanagedType.Bool)] bool only_if_exists);


    [DllImport("libX11.so.6")]
    public static extern IntPtr XOpenDisplay(IntPtr display_name);


    // Get 32-bit format property (array of atoms or windows) of window. Returns null if the property is unavailable.
    public static IntPtr[]? GetWindowProperty32(IntPtr display, IntPtr window, IntPtr property, IntPtr type)
    {
        // get property
        if (XGetWindowProperty(display, window, property, IntPtr.Zero, 4096, false, type, out var actualType, out var actualFormat, out var itemCount, out _, out var data) != Success)
            return null;

        // copy items, which are stored as C long for 32-bit format
        try
        {
            if (data == IntPtr.Zero || actualType != type || actualFormat != 32)
                return null;
            var items = new IntPtr[(int)itemCount];
            Marshal.Copy(data, items, 0, items.Length);
            return items;
        }
        finally
        {
            if (data != IntPtr.Zero)
                XFree(data);
        }
    }


    // Send client message to root window, which is the way to request window manager to change state of window. The request is sent after calling XFlush().
    public static bool SendClientMessageToRoot(IntPtr display, IntPtr window, IntPtr messageType, IntPtr data0, IntPtr data1, IntPtr data2, IntPtr data3, IntPtr data4)
    {
        // prepare event
        var e = new XClientMessageEvent
        {
            type = ClientMessage,
            send_event = 1,
            display = display,
            window = window,
            message_type = messageType,
            format = 32,
            data0 = data0,
            data1 = data1,
            data2 = data2,
            data3 = data3,
            data4 = data4,
        };

        // send event, XSendEvent() reads the whole XEvent union which is 24 longs
        var root = XDefaultRootWindow(display);
        int result;
        unsafe
        {
            var eventBuffer = stackalloc IntPtr[24];
            new Span<IntPtr>(eventBuffer, 24).Clear();
            *(XClientMessageEvent*)eventBuffer = e;
            result = XSendEvent(display, root, false, (IntPtr)(EventMask.SubstructureNotifyMask | EventMask.SubstructureRedirectMask), (IntPtr)eventBuffer);
        }
        return result != 0;
    }


    [DllImport("libX11.so.6")]
    static extern int XSendEvent(IntPtr display, IntPtr w, [MarshalAs(UnmanagedType.Bool)] bool propagate, IntPtr event_mask, IntPtr event_send);
}