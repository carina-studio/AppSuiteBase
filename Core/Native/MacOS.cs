using CarinaStudio.MacOS;
using CarinaStudio.MacOS.AppKit;
using CarinaStudio.MacOS.CoreFoundation;
using CarinaStudio.MacOS.CoreGraphics;
using CarinaStudio.MacOS.ObjectiveC;
using System;
using System.Runtime.InteropServices;

namespace CarinaStudio.AppSuite.Native;

static class MacOS
{
    // Constants.
    const int CGSAllSpacesMask = 0x7;


    // Static fields.
    static unsafe readonly delegate* unmanaged<int, int, IntPtr, IntPtr> CGSCopySpacesForWindows; // Private API
    static unsafe readonly delegate* unmanaged<int> CGSMainConnectionID; // Private API
    
    
    // Static constructor.
    static MacOS()
    {
        // check platform
        if (Platform.IsNotMacOS)
            return;
        
        // find functions
        unsafe
        {
            // find private functions to get spaces of window, they may be unavailable on future versions of macOS
            var libHandle = NativeLibraryHandles.CoreGraphics;
            if (NativeLibrary.TryGetExport(libHandle, nameof(CGSCopySpacesForWindows), out var funcPtr))
                CGSCopySpacesForWindows = (delegate* unmanaged<int, int, IntPtr, IntPtr>)funcPtr;
            if (NativeLibrary.TryGetExport(libHandle, nameof(CGSMainConnectionID), out funcPtr))
                CGSMainConnectionID = (delegate* unmanaged<int>)funcPtr;
        }
    }


    // Get width of the display which contains the given rectangle, in pixels. Returns 0 if the width is unavailable.
    public static uint GetDisplayPixelWidth(CGRect rect)
    {
        // check platform
        if (Platform.IsNotMacOS)
            return 0;
        
        // find the display which contains the rectangle
        var display = Display.GetDisplayFromRect(rect);
        if (display == Display.Invalid)
            display = Display.GetMainDisplay();

        // get width from the mode of the display
        return (uint)Display.GetDisplayPixelSize(display).Width;
    }


    // Check whether getting ID of space which contains a window is supported or not.
    public static bool IsWindowSpaceIdSupported
    {
        get
        {
            if (Platform.IsNotMacOS)
                return false;
            unsafe
            {
                return CGSCopySpacesForWindows is not null && CGSMainConnectionID is not null;
            }
        }
    }


    // Try getting ID of space (desktop) which contains the given window.
    public static bool TryGetWindowSpaceId(NSWindow window, out ulong spaceId)
    {
        // check state
        spaceId = 0;
        if (!IsWindowSpaceIdSupported)
            return false;
        
        // get number of window
        var windowNumber = window.WindowNumber;
        if (windowNumber <= 0 || windowNumber > int.MaxValue)
            return false;
        
        // create array of window number, CFNumber and CFArray are toll-free bridged with NSNumber and NSArray
        using var windowNumberValue = new CFNumber((int)windowNumber);
        using var windowNumberObject = NSObject.FromHandle(windowNumberValue.Handle).AsNonNull();
        using var windowNumbers = new NSArray<NSObject>(windowNumberObject);
        
        // get spaces of window
        IntPtr spacesHandle;
        unsafe
        {
            spacesHandle = CGSCopySpacesForWindows(CGSMainConnectionID(), CGSAllSpacesMask, windowNumbers.Handle);
        }
        using var spaces = NSObject.FromHandle<NSArray<NSObject>>(spacesHandle, true);
        if (spaces is null || spaces.Count <= 0)
            return false;
        
        // get ID of first space
        using var spaceIdObject = spaces[0];
        using var spaceIdValue = CFObject.FromHandle<CFNumber>(spaceIdObject.Handle);
        spaceId = spaceIdValue?.ToUInt64() ?? 0;
        return spaceId != 0;
    }
}