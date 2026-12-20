using System;
using System.Windows;
using System.Windows.Media;

namespace CodexVsix.UI;

internal static class CodexWebViewPixelAlignment
{
    internal static Vector CalculateOffset(Point origin, Matrix transformToDevice)
    {
        var pixel = transformToDevice.Transform(origin);
        var correction = new Vector(Math.Round(pixel.X) - pixel.X, Math.Round(pixel.Y) - pixel.Y);
        transformToDevice.Invert();
        return transformToDevice.Transform(correction);
    }
}
