namespace GammaHotkey;

public readonly record struct ColorPreset(string Name, int Temperature, double Tint);

internal static class ColorBalance
{
    public static IReadOnlyList<ColorPreset> Presets { get; } =
    [
        new("Neutral", GammaProfile.DefaultTemperature, 0.0),
        new("Eye Saver", 4200, 0.0),
        new("Warm", 3500, 0.0),
        new("Cool", 8500, 0.0)
    ];

    private static readonly (double R, double G, double B) Reference6500 = PlanckianSrgb(GammaProfile.DefaultTemperature);

    // Relative sRGB channel gains normalized so the peak channel stays 1.0 (preserves brightness).
    // Negative tint shifts toward green; positive shifts toward magenta.
    internal static (double R, double G, double B) ChannelGains(int temperature, double tint)
    {
        if (temperature == GammaProfile.DefaultTemperature && tint == 0)
            return (1.0, 1.0, 1.0);

        var (pr, pg, pb) = PlanckianSrgb(temperature);
        var r = pr / Reference6500.R;
        var g = pg / Reference6500.G * Math.Pow(2.0, -tint * 0.5);
        var b = pb / Reference6500.B;
        var max = Math.Max(r, Math.Max(g, b));
        return (r / max, g / max, b / max);
    }

    // Kang et al. (2002) Planckian locus chromaticity -> CIE XYZ -> linear sRGB (D65) -> sRGB transfer.
    private static (double R, double G, double B) PlanckianSrgb(double kelvin)
    {
        var k2 = kelvin * kelvin;
        var k3 = k2 * kelvin;
        var cx = kelvin <= 4000
            ? -0.2661239e9 / k3 - 0.2343589e6 / k2 + 0.8776956e3 / kelvin + 0.179910
            : -3.0258469e9 / k3 + 2.1070379e6 / k2 + 0.2226347e3 / kelvin + 0.240390;

        var cx2 = cx * cx;
        var cx3 = cx2 * cx;
        double cy;
        if (kelvin <= 2222)
            cy = -1.1063814 * cx3 - 1.34811020 * cx2 + 2.18555832 * cx - 0.20219683;
        else if (kelvin <= 4000)
            cy = -0.9549476 * cx3 - 1.37418593 * cx2 + 2.09137015 * cx - 0.16748867;
        else
            cy = 3.0817580 * cx3 - 5.87338670 * cx2 + 3.75112997 * cx - 0.37001483;

        var x = cx / cy;
        const double y = 1.0;
        var z = (1.0 - cx - cy) / cy;

        var r = Math.Max(0.0, 3.2404542 * x - 1.5371385 * y - 0.4985314 * z);
        var g = Math.Max(0.0, -0.9692660 * x + 1.8760108 * y + 0.0415560 * z);
        var b = Math.Max(0.0, 0.0556434 * x - 0.2040259 * y + 1.0572252 * z);

        var max = Math.Max(r, Math.Max(g, b));
        return (EncodeSrgb(r / max), EncodeSrgb(g / max), EncodeSrgb(b / max));
    }

    private static double EncodeSrgb(double linear) =>
        linear <= 0.0031308 ? 12.92 * linear : 1.055 * Math.Pow(linear, 1.0 / 2.4) - 0.055;
}
