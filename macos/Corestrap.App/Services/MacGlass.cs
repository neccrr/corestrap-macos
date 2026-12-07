using System.Runtime.InteropServices;

using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;

using Bloxstrap;

namespace CorestrapMac.Services;

/// <summary>
/// Native macOS window materials behind the Avalonia content.
///
/// macOS 26 (Tahoe) and later: the settings sidebar is a floating Liquid Glass panel
/// (<c>NSGlassEffectView</c>) and the window itself sits on a translucent material. Older macOS:
/// the same layout with <c>NSVisualEffectView</c> materials (sidebar vibrancy), like Sonoma/Sequoia apps.
///
/// Avalonia draws with a transparent background on top of these views (TransparencyLevel.Transparent).
/// Off macOS (headless UI tests) nothing changes and the windows keep their plain fallback backgrounds.
/// </summary>
public static class MacGlass
{
    /// <summary>Set on a window when native materials are behind it; styles switch to translucent fills.</summary>
    public const string GlassClass = "glass";

    /// <summary>Set when the sidebar is a floating Liquid Glass panel (macOS 26+).</summary>
    public const string LiquidGlassClass = "liquidglass";

    public enum Backdrop
    {
        /// <summary>Whole window translucent (launch menu, progress window, alerts).</summary>
        Window,
        /// <summary>Opaque-ish content area with a glass sidebar on the left (settings).</summary>
        Sidebar
    }

    public static bool IsLiquidGlassAvailable => OperatingSystem.IsMacOSVersionAtLeast(26) && ObjC.Class("NSGlassEffectView") != IntPtr.Zero;

    /// <summary>Call from the window's Opened event.</summary>
    public static void Apply(Window window, Backdrop backdrop, double sidebarWidth = 0, double sidebarInset = 8)
    {
        if (!OperatingSystem.IsMacOS())
            return;

        const string LOG_IDENT = "MacGlass::Apply";

        try
        {
            IntPtr nsWindow = GetNSWindow(window);
            if (nsWindow == IntPtr.Zero)
            {
                App.Logger.WriteLine(LOG_IDENT, "No NSWindow handle; keeping the plain background");
                return;
            }

            // full-size content view under a transparent, title-less title bar, so the materials reach the
            // window's top edge and the traffic lights sit on the glass. Done here rather than with Avalonia's
            // ExtendClientAreaToDecorationsHint, which leaves an opaque title bar strip on macOS 26.
            ulong styleMask = (ulong)ObjC.Send(nsWindow, "styleMask");
            ObjC.SendLong(nsWindow, "setStyleMask:", (long)(styleMask | NSWindowStyleMaskFullSizeContentView));
            ObjC.SendBool(nsWindow, "setTitlebarAppearsTransparent:", true);
            ObjC.SendLong(nsWindow, "setTitleVisibility:", 1); // NSWindowTitleHidden
            ObjC.SendLong(nsWindow, "setTitlebarSeparatorStyle:", 1); // NSTitlebarSeparatorStyleNone

            IntPtr contentView = ObjC.Send(nsWindow, "contentView");
            if (contentView == IntPtr.Zero)
                return;

            // the content view's own bounds: with the hidden title bar it is taller than Avalonia's ClientSize
            // can be at this point, and the panels must line up with the real window edges
            CGRect bounds = ObjC.SendRectResult(contentView, "bounds");
            var size = bounds.Width > 0 && bounds.Height > 0 ? new Avalonia.Size(bounds.Width, bounds.Height) : window.ClientSize;
            bool liquid = IsLiquidGlassAvailable;

            // 1. full-window material, behind everything Avalonia draws
            IntPtr material = CreateEffectView(new CGRect(0, 0, size.Width, size.Height),
                backdrop == Backdrop.Window ? NSVisualEffectMaterial.UnderWindowBackground : NSVisualEffectMaterial.WindowBackground);
            ObjC.SendLong(material, "setAutoresizingMask:", NSViewWidthSizable | NSViewHeightSizable);
            ObjC.SendAddSubview(contentView, material, NSWindowBelow, IntPtr.Zero);
            ObjC.Send(material, "release");

            // 2. sidebar: floating Liquid Glass panel on Tahoe, full-height sidebar vibrancy before it
            if (backdrop == Backdrop.Sidebar && sidebarWidth > 0)
            {
                IntPtr sidebar;

                if (liquid)
                {
                    var frame = new CGRect(sidebarInset, sidebarInset, sidebarWidth - sidebarInset, size.Height - 2 * sidebarInset);
                    sidebar = ObjC.SendRect(ObjC.Send(ObjC.Class("NSGlassEffectView"), "alloc"), "initWithFrame:", frame);
                    ObjC.SendDouble(sidebar, "setCornerRadius:", 18);
                }
                else
                {
                    sidebar = CreateEffectView(new CGRect(0, 0, sidebarWidth, size.Height), NSVisualEffectMaterial.Sidebar);
                }

                // fixed left edge and width, follows the window's height
                ObjC.SendLong(sidebar, "setAutoresizingMask:", NSViewHeightSizable | NSViewMaxXMargin);
                ObjC.SendAddSubview(contentView, sidebar, NSWindowAbove, material);
                ObjC.Send(sidebar, "release");
            }

            window.Background = Brushes.Transparent;
            window.Classes.Add(GlassClass);
            if (liquid)
                window.Classes.Add(LiquidGlassClass);

            SetAppearance(nsWindow, window.ActualThemeVariant, App.Settings.Prop.Theme);
            window.ActualThemeVariantChanged += (_, _) => SetAppearance(nsWindow, window.ActualThemeVariant, App.Settings.Prop.Theme);

            App.Logger.WriteLine(LOG_IDENT, $"{window.GetType().Name}: {(liquid ? "Liquid Glass" : "vibrancy")} backdrop ({backdrop}), content {size.Width}x{size.Height}, frame {ObjC.SendRectResult(nsWindow, "frame").Width}x{ObjC.SendRectResult(nsWindow, "frame").Height}, client {window.ClientSize.Width}x{window.ClientSize.Height}");
        }
        catch (Exception ex)
        {
            // never let a cosmetic effect stop the app; the plain background stays
            App.Logger.WriteException(LOG_IDENT, ex);
        }
    }

    private static IntPtr GetNSWindow(Window window)
    {
        var handle = window.TryGetPlatformHandle();

        if (handle is IMacOSTopLevelPlatformHandle mac)
            return mac.NSWindow;

        return handle?.HandleDescriptor switch
        {
            "NSWindow" => handle.Handle,
            "NSView" => ObjC.Send(handle.Handle, "window"),
            _ => IntPtr.Zero
        };
    }

    private static IntPtr CreateEffectView(CGRect frame, NSVisualEffectMaterial material)
    {
        IntPtr view = ObjC.SendRect(ObjC.Send(ObjC.Class("NSVisualEffectView"), "alloc"), "initWithFrame:", frame);
        ObjC.SendLong(view, "setMaterial:", (long)material);
        ObjC.SendLong(view, "setBlendingMode:", 0); // NSVisualEffectBlendingModeBehindWindow
        ObjC.SendLong(view, "setState:", 0);        // NSVisualEffectStateFollowsWindowActiveState
        return view;
    }

    /// <summary>Make native materials match Corestrap's theme setting (Light/Dark), or follow the system.</summary>
    private static void SetAppearance(IntPtr nsWindow, ThemeVariant actual, Bloxstrap.Enums.Theme setting)
    {
        IntPtr appearance = IntPtr.Zero; // nil: follow the system

        if (setting != Bloxstrap.Enums.Theme.Default)
        {
            string name = actual == ThemeVariant.Dark ? "NSAppearanceNameDarkAqua" : "NSAppearanceNameAqua";
            appearance = ObjC.SendPtr(ObjC.Class("NSAppearance"), "appearanceNamed:", ObjC.NSString(name));
        }

        ObjC.SendPtr(nsWindow, "setAppearance:", appearance);
    }

    private const ulong NSWindowStyleMaskFullSizeContentView = 1 << 15;
    private const long NSViewMaxXMargin = 4;
    private const long NSViewWidthSizable = 2;
    private const long NSViewHeightSizable = 16;
    private const long NSWindowBelow = -1;
    private const long NSWindowAbove = 1;

    private enum NSVisualEffectMaterial : long
    {
        Sidebar = 7,
        WindowBackground = 12,
        UnderWindowBackground = 21
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CGRect(double x, double y, double width, double height)
    {
        public double X = x, Y = y, Width = width, Height = height;
    }

    /// <summary>
    /// objc_msgSend with one exact prototype per call shape (required on arm64, where it is not variadic).
    /// The one struct return (NSRect) goes through objc_msgSend on arm64, where it comes back in registers,
    /// and objc_msgSend_stret on x86_64, where a 32-byte struct is returned through memory.
    /// </summary>
    private static class ObjC
    {
        private const string Lib = "/usr/lib/libobjc.A.dylib";

        [DllImport(Lib, EntryPoint = "objc_getClass")]
        private static extern IntPtr GetClass([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

        [DllImport(Lib, EntryPoint = "sel_registerName")]
        private static extern IntPtr Selector([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

        [DllImport(Lib, EntryPoint = "objc_msgSend")]
        private static extern IntPtr MsgSend(IntPtr receiver, IntPtr selector);

        [DllImport(Lib, EntryPoint = "objc_msgSend")]
        private static extern IntPtr MsgSendPtr(IntPtr receiver, IntPtr selector, IntPtr arg);

        [DllImport(Lib, EntryPoint = "objc_msgSend")]
        private static extern IntPtr MsgSendUtf8(IntPtr receiver, IntPtr selector, [MarshalAs(UnmanagedType.LPUTF8Str)] string arg);

        [DllImport(Lib, EntryPoint = "objc_msgSend")]
        private static extern void MsgSendLong(IntPtr receiver, IntPtr selector, long arg);

        [DllImport(Lib, EntryPoint = "objc_msgSend")]
        private static extern void MsgSendBool(IntPtr receiver, IntPtr selector, [MarshalAs(UnmanagedType.U1)] bool arg);

        [DllImport(Lib, EntryPoint = "objc_msgSend")]
        private static extern void MsgSendDouble(IntPtr receiver, IntPtr selector, double arg);

        [DllImport(Lib, EntryPoint = "objc_msgSend")]
        private static extern IntPtr MsgSendRect(IntPtr receiver, IntPtr selector, CGRect arg);

        [DllImport(Lib, EntryPoint = "objc_msgSend")]
        private static extern CGRect MsgSendRectResult(IntPtr receiver, IntPtr selector);

        [DllImport(Lib, EntryPoint = "objc_msgSend_stret")]
        private static extern void MsgSendStret(out CGRect result, IntPtr receiver, IntPtr selector);

        [DllImport(Lib, EntryPoint = "objc_msgSend")]
        private static extern void MsgSendAddSubview(IntPtr receiver, IntPtr selector, IntPtr view, long place, IntPtr relativeTo);

        public static IntPtr Class(string name) => GetClass(name);
        public static IntPtr Send(IntPtr r, string sel) => MsgSend(r, Selector(sel));
        public static IntPtr SendPtr(IntPtr r, string sel, IntPtr a) => MsgSendPtr(r, Selector(sel), a);
        public static void SendLong(IntPtr r, string sel, long a) => MsgSendLong(r, Selector(sel), a);
        public static void SendBool(IntPtr r, string sel, bool a) => MsgSendBool(r, Selector(sel), a);
        public static void SendDouble(IntPtr r, string sel, double a) => MsgSendDouble(r, Selector(sel), a);
        public static IntPtr SendRect(IntPtr r, string sel, CGRect a) => MsgSendRect(r, Selector(sel), a);

        public static CGRect SendRectResult(IntPtr r, string sel)
        {
            if (RuntimeInformation.ProcessArchitecture == Architecture.Arm64)
                return MsgSendRectResult(r, Selector(sel));

            MsgSendStret(out CGRect result, r, Selector(sel));
            return result;
        }

        public static void SendAddSubview(IntPtr r, IntPtr view, long place, IntPtr relativeTo) =>
            MsgSendAddSubview(r, Selector("addSubview:positioned:relativeTo:"), view, place, relativeTo);

        public static IntPtr NSString(string value) => MsgSendUtf8(Class("NSString"), Selector("stringWithUTF8String:"), value);
    }
}
