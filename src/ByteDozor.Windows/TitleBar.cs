using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace ByteDozor.Windows;

internal static class TitleBar
{
    private const int DarkMode = 20, BorderColor = 34, CaptionColor = 35, TextColor = 36;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, in int value, int size);

    internal static void Attach(Window window)
    {
        // Limit only the initial size. A maximized HWND includes off-screen resize borders.
        if(window.ResizeMode is ResizeMode.CanResize or ResizeMode.CanResizeWithGrip)
        {
            var area=SystemParameters.WorkArea;
            if(window.Width>area.Width) window.Width=area.Width;
            if(window.Height>area.Height) window.Height=area.Height;
        }
        Palette.Apply(window);
        window.SourceInitialized += (_, _) => Apply(window);
        window.Loaded += (_, _) => { Apply(window);if(Labels.English)Labels.Apply(window,true); };
    }

    internal static bool Apply(Window window)
    {
        if (SystemParameters.HighContrast) return false;
        var handle = new WindowInteropHelper(window).Handle;
        // Windows 10 supports dark captions. Per-window colors require Windows 11.
        int darkAttribute = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 18985) ? DarkMode : 19;
        bool dark = DwmSetWindowAttribute(handle, darkAttribute, Palette.Active==2?0:1, sizeof(int)) >= 0;
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)) return dark;

        return SetColor(CaptionColor, "Night")
             & SetColor(TextColor, "Primary")
             & SetColor(BorderColor, "Line");

        bool SetColor(int attribute, string resource)
        {
            var color = ((SolidColorBrush)window.FindResource(resource)).Color;
            int rgb = color.R | color.G << 8 | color.B << 16;
            return DwmSetWindowAttribute(handle, attribute, rgb, sizeof(int)) >= 0;
        }
    }
}
