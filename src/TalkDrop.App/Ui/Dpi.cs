using System.Runtime.InteropServices;

namespace TalkDrop.App.Ui;

/// <summary>
/// Windows display scaling. Fonts are given in points and grow by themselves, everything given in pixels has
/// to go through <see cref="Px"/>. The app is "system aware": one factor for all monitors, and Windows adapts
/// the picture on a second monitor with a different scaling.
/// </summary>
internal static class Dpi
{
    public static float Factor { get; private set; } = GetDpiForSystem() / 96f;

    /// <summary>Only differs from 1 when a scaling is simulated for screenshots.</summary>
    public static float FontFactor { get; private set; } = 1f;

    public static int Px(int pixels) => (int)MathF.Round(pixels * Factor);

    public static Size Px(int width, int height) => new(Px(width), Px(height));

    public static Padding Pad(int left, int top, int right, int bottom) => new(Px(left), Px(top), Px(right), Px(bottom));

    /// <summary>Must run before the first window or font is created.</summary>
    public static void Simulate(float factor)
    {
        FontFactor = factor / Factor;
        Factor = factor;
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForSystem();
}
