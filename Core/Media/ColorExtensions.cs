using Avalonia.Media;
using System;

namespace CarinaStudio.AppSuite.Media;

/// <summary>
/// Extension methods for <see cref="Color"/>.
/// </summary>
public static class ColorExtensions
{
    extension(Color color)
    {
        /// <summary>
        /// Create a color with given perceived lightness and scaled chroma in OKLCH color space while keeping the hue of the color.
        /// The chroma is reduced further when needed to keep the color inside the sRGB gamut.
        /// </summary>
        /// <param name="lightness">OKLCH lightness of the created color, in range of [0.0, 1.0].</param>
        /// <param name="chromaScale">Scale of chroma relative to the color, in range of [0.0, 1.0].</param>
        /// <returns>Created color.</returns>
        public Color AdjustOklch(double lightness, double chromaScale)
        {
            // convert to OKLab
            var (_, okA, okB) = LinearToOklab(ToLinear(color.R), ToLinear(color.G), ToLinear(color.B));
            okA *= chromaScale;
            okB *= chromaScale;

            // use the color directly if it is inside the sRGB gamut
            var (r, g, b) = OklabToLinear(lightness, okA, okB);
            if (IsInsideGamut(r, g, b))
                return Color.FromArgb(color.A, ToSrgb(r), ToSrgb(g), ToSrgb(b));

            // find the largest chroma inside the sRGB gamut
            var minScale = 0.0;
            var maxScale = 1.0;
            for (var i = 0; i < 20; ++i)
            {
                var scale = (minScale + maxScale) / 2;
                (r, g, b) = OklabToLinear(lightness, okA * scale, okB * scale);
                if (IsInsideGamut(r, g, b))
                    minScale = scale;
                else
                    maxScale = scale;
            }

            // convert back to sRGB
            (r, g, b) = OklabToLinear(lightness, okA * minScale, okB * minScale);
            return Color.FromArgb(color.A, ToSrgb(r), ToSrgb(g), ToSrgb(b));
        }


        /// <summary>
        /// Blend the color into the target color with given ratio of target color.
        /// </summary>
        /// <param name="targetColor">Target color to blend into.</param>
        /// <param name="ratio">Ratio of target color in blended color, in range of [0.0, 1.0].</param>
        /// <returns>Blended color.</returns>
        public Color Blend(Color targetColor, double ratio)
        {
            var r = color.R + (targetColor.R - color.R) * ratio;
            var g = color.G + (targetColor.G - color.G) * ratio;
            var b = color.B + (targetColor.B - color.B) * ratio;
            return Color.FromArgb(color.A, (byte)(r + 0.5), (byte)(g + 0.5), (byte)(b + 0.5));
        }


        /// <summary>
        /// Desaturate the color by reducing its chroma in OKLCH color space while keeping its perceived lightness.
        /// </summary>
        /// <param name="amount">Amount of desaturation, in range of [0.0, 1.0].</param>
        /// <returns>Desaturated color.</returns>
        public Color Desaturate(double amount)
        {
            // convert to OKLab
            var (okL, okA, okB) = LinearToOklab(ToLinear(color.R), ToLinear(color.G), ToLinear(color.B));

            // reduce chroma
            var chromaScale = 1 - amount;
            okA *= chromaScale;
            okB *= chromaScale;

            // convert back to sRGB
            var (r, g, b) = OklabToLinear(okL, okA, okB);
            return Color.FromArgb(color.A, ToSrgb(r), ToSrgb(g), ToSrgb(b));
        }


        /// <summary>
        /// Transform RGB color values with given gamma.
        /// </summary>
        /// <param name="gamma">Gamma. Value greater than 1.0 darkens the color, value less than 1.0 lightens the color.</param>
        /// <returns>Transformed color.</returns>
        public Color GammaTransform(double gamma)
        {
            var r = (color.R / 255.0);
            var g = (color.G / 255.0);
            var b = (color.B / 255.0);
            var l = (r + g + b) / 3;
            var scale = Math.Pow(l, gamma) / l;
            return Color.FromArgb(color.A, 
                (byte)(Math.Min(255, r * scale * 255) + 0.5), 
                (byte)(Math.Min(255, g * scale * 255) + 0.5), 
                (byte)(Math.Min(255, b * scale * 255) + 0.5)
            );
        }
    }


    // Check whether given linear RGB color is inside the sRGB gamut.
    static bool IsInsideGamut(double r, double g, double b)
    {
        const double tolerance = 0.000001;
        return r >= -tolerance && r <= 1 + tolerance
            && g >= -tolerance && g <= 1 + tolerance
            && b >= -tolerance && b <= 1 + tolerance;
    }


    // Convert linear RGB to OKLab.
    static (double, double, double) LinearToOklab(double r, double g, double b)
    {
        // convert to cone responses
        var l = Math.Cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b);
        var m = Math.Cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b);
        var s = Math.Cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b);

        // convert to OKLab
        return (
            0.2104542553 * l + 0.7936177850 * m - 0.0040720468 * s,
            1.9779984951 * l - 2.4285922050 * m + 0.4505937099 * s,
            0.0259040371 * l + 0.7827717662 * m - 0.8086757660 * s
        );
    }


    // Convert OKLab to linear RGB.
    static (double, double, double) OklabToLinear(double okL, double okA, double okB)
    {
        // convert to cone responses
        var l = okL + 0.3963377774 * okA + 0.2158037573 * okB;
        var m = okL - 0.1055613458 * okA - 0.0638541728 * okB;
        var s = okL - 0.0894841775 * okA - 1.2914855480 * okB;
        l = l * l * l;
        m = m * m * m;
        s = s * s * s;

        // convert to linear RGB
        return (
            4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * s,
            -1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s,
            -0.0041960863 * l - 0.7034186147 * m + 1.7076147010 * s
        );
    }


    // Convert sRGB channel value to linear value.
    static double ToLinear(byte value)
    {
        var v = value / 255.0;
        return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
    }


    // Convert linear value to sRGB channel value.
    static byte ToSrgb(double value)
    {
        // encode
        var v = Math.Clamp(value, 0, 1);
        v = v <= 0.0031308 ? v * 12.92 : 1.055 * Math.Pow(v, 1 / 2.4) - 0.055;

        // convert to channel value
        return (byte)(v * 255 + 0.5);
    }
}