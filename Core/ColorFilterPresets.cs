using System.Drawing;
using System.Globalization;
using DeepDimmer.Localization;

namespace DeepDimmer.Core;

/// <summary>
/// Defines optically grounded screen filter color presets, hex/RGB parsers, and the NEMA DICOM PS3.14
/// Barten human-eye JND lookup table that maps any user-configured negative scale (<c>0..NegativeScaleLimit</c>,
/// default <c>500</c>) strictly monotonically onto the <c>0..4080</c> Blue-Noise sub-pixel alpha grid.
/// </summary>
internal static class ColorFilterPresets
{
    /// <summary>Total physical Blue-Noise sub-steps across <c>0..255</c> (<c>255 * 16 = 4080</c>).</summary>
    public const int MaxFineUnits = 4080;

    public const string PureBlackId = "PureBlack";
    public const string ScotopicRedId = "ScotopicRed";
    public const string Candle1900KId = "Candle1900K";
    public const string MelatoninAmber2300KId = "MelatoninAmber";
    public const string WarmReading2700KId = "WarmReading2700K";
    public const string CustomId = "Custom";

    /// <summary>Describes a selectable color filter preset with its optical color and localized metadata.</summary>
    internal sealed record PresetDefinition(
        string Id,
        Color Color,
        string Hex,
        Func<string> GetTitle,
        Func<string> GetDescription);

    public static readonly IReadOnlyList<PresetDefinition> All =
    [
        new(
            PureBlackId,
            Color.FromArgb(0, 0, 0),
            "#000000",
            () => Strings.PresetPureBlackTitle,
            () => Strings.PresetPureBlackDesc),
        new(
            ScotopicRedId,
            Color.FromArgb(217, 0, 0),
            "#D90000",
            () => Strings.PresetScotopicRedTitle,
            () => Strings.PresetScotopicRedDesc),
        new(
            Candle1900KId,
            Color.FromArgb(255, 137, 18),
            "#FF8912",
            () => Strings.PresetCandle1900KTitle,
            () => Strings.PresetCandle1900KDesc),
        new(
            MelatoninAmber2300KId,
            Color.FromArgb(255, 158, 61),
            "#FF9E3D",
            () => Strings.PresetAmber2300KTitle,
            () => Strings.PresetAmber2300KDesc),
        new(
            WarmReading2700KId,
            Color.FromArgb(255, 177, 110),
            "#FFB16E",
            () => Strings.PresetWarm2700KTitle,
            () => Strings.PresetWarm2700KDesc),
        new(
            CustomId,
            Color.FromArgb(0, 0, 0),
            "#000000",
            () => Strings.PresetCustomTitle,
            () => Strings.PresetCustomDesc)
    ];

    /// <summary>Resolves the active RGB color from the selected preset ID and custom hex string.</summary>
    public static Color ResolveActiveColor(string presetId, string customHex)
    {
        if (!string.Equals(presetId, CustomId, StringComparison.OrdinalIgnoreCase))
        {
            foreach (PresetDefinition preset in All)
            {
                if (string.Equals(preset.Id, presetId, StringComparison.OrdinalIgnoreCase))
                    return preset.Color;
            }
        }

        return TryParseHexColor(customHex, out Color parsed) ? parsed : Color.Black;
    }

    /// <summary>Parses a <c>#RRGGBB</c>, <c>RRGGBB</c>, or <c>R,G,B</c> text into a solid RGB <see cref="Color"/>.</summary>
    public static bool TryParseHexColor(string? input, out Color color)
    {
        color = Color.Black;
        if (string.IsNullOrWhiteSpace(input))
            return false;

        string trimmed = input.Trim();
        if (trimmed.Contains(','))
        {
            string[] parts = trimmed.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 3
                && byte.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out byte r)
                && byte.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out byte g)
                && byte.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out byte b))
            {
                color = Color.FromArgb(r, g, b);
                return true;
            }
            return false;
        }

        if (trimmed.StartsWith('#'))
            trimmed = trimmed[1..];

        if (trimmed.Length == 6
            && uint.TryParse(trimmed, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint rgb))
        {
            color = Color.FromArgb(
                (int)((rgb >> 16) & 0xFF),
                (int)((rgb >> 8) & 0xFF),
                (int)(rgb & 0xFF));
            return true;
        }

        return false;
    }

    /// <summary>Formats a <see cref="Color"/> as uppercase <c>#RRGGBB</c>.</summary>
    public static string ToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    /// <summary>
    /// Builds a lookup table of length <c>scaleLimit + 1</c> mapping each discrete user dimmer step
    /// (<c>0..scaleLimit</c>) onto the <c>0..4080</c> Blue-Noise pixel grid without dead/duplicate steps.
    /// </summary>
    public static int[] BuildFineUnitsLut(int scaleLimit, int maxOpacityPercent, bool usePerceptualCurve)
    {
        int n = Math.Clamp(scaleLimit, 10, MaxFineUnits);
        double maxAlpha = Math.Clamp(maxOpacityPercent, 10, 100) / 100.0;
        int targetMaxUnits = Math.Clamp((int)Math.Round(maxAlpha * MaxFineUnits, MidpointRounding.AwayFromZero), 1, MaxFineUnits);

        int[] lut = new int[n + 1];
        lut[0] = 0;
        lut[n] = targetMaxUnits;

        if (usePerceptualCurve)
        {
            // Reference IPS low-backlight luminance model (Win11=0 ~21.6 cd/m^2, 800:1 IPS contrast floor + minimal dark-room ambient).
            const double lWhiteAtWin0 = 21.6;
            const double lFloor = lWhiteAtWin0 / 800.0 + 0.025; // ~0.052 cd/m^2 (within NEMA DICOM PS3.14 domain >= 0.05)
            const double gamma = 2.2;

            double lStart = lFloor + (lWhiteAtWin0 - lFloor);
            double lEnd = lFloor + (lWhiteAtWin0 - lFloor) * Math.Pow(Math.Max(0.0, 1.0 - maxAlpha), gamma);
            double jStart = ComputeDicomJnd(lStart);
            double jEnd = ComputeDicomJnd(lEnd);

            for (int s = 1; s < n; s++)
            {
                double u = (double)s / n;
                double jTarget = jStart - u * (jStart - jEnd);
                double lTarget = InvertDicomJnd(jTarget, lEnd, lStart);
                double transmittance = Math.Pow(Math.Clamp((lTarget - lFloor) / (lWhiteAtWin0 - lFloor), 0.0, 1.0), 1.0 / gamma);
                double alpha = Math.Clamp(1.0 - transmittance, 0.0, maxAlpha);
                lut[s] = Math.Clamp((int)Math.Round(alpha * MaxFineUnits, MidpointRounding.AwayFromZero), 1, targetMaxUnits);
            }
        }
        else
        {
            for (int s = 1; s < n; s++)
            {
                lut[s] = Math.Clamp((int)Math.Round((double)s * targetMaxUnits / n, MidpointRounding.AwayFromZero), 1, targetMaxUnits);
            }
        }

        // When targetMaxUnits >= n (e.g. default scaleLimit=500, targetMaxUnits=3998), enforce strict monotonicity
        // lut[0] < lut[1] < ... < lut[n] so NOT A SINGLE 1-point step ever produces zero pixel change.
        if (targetMaxUnits >= n)
        {
            for (int s = 1; s < n; s++)
            {
                if (lut[s] <= lut[s - 1])
                    lut[s] = lut[s - 1] + 1;
            }
            for (int s = n - 1; s >= 1; s--)
            {
                if (lut[s] >= lut[s + 1])
                    lut[s] = lut[s + 1] - 1;
            }
        }
        else
        {
            for (int s = 1; s <= n; s++)
            {
                if (lut[s] < lut[s - 1])
                    lut[s] = lut[s - 1];
            }
        }

        return lut;
    }

    /// <summary>Evaluates the official NEMA DICOM PS3.14 Barten human-eye JND index polynomial for luminance <paramref name="luminanceNits"/>.</summary>
    static double ComputeDicomJnd(double luminanceNits)
    {
        const double A = 71.498068;
        const double B = 94.593053;
        const double C = 41.912053;
        const double D = 9.8247004;
        const double E = 0.28175407;
        const double F = -1.1878455;
        const double G = -0.18014349;
        const double H = 0.14710899;
        const double I = -0.017046845;

        double x = Math.Log10(Math.Max(0.05, luminanceNits));
        double x2 = x * x;
        double x3 = x2 * x;
        double x4 = x2 * x2;
        return A + B * x + C * x2 + D * x3 + E * x4
               + F * (x4 * x) + G * (x3 * x3) + H * (x4 * x3) + I * (x4 * x4);
    }

    /// <summary>Inverts <see cref="ComputeDicomJnd"/> monotonically on <c>[minL, maxL]</c> via 48-iteration bisection.</summary>
    static double InvertDicomJnd(double targetJnd, double minL, double maxL)
    {
        double lo = Math.Max(0.05, minL);
        double hi = Math.Max(lo, maxL);
        for (int iter = 0; iter < 48; iter++)
        {
            double mid = 0.5 * (lo + hi);
            if (ComputeDicomJnd(mid) < targetJnd)
                lo = mid;
            else
                hi = mid;
        }
        return 0.5 * (lo + hi);
    }
}
