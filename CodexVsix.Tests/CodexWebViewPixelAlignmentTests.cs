using System;
using System.Windows;
using System.Windows.Media;
using CodexVsix.UI;
using Xunit;

namespace CodexVsix.Tests;

public sealed class CodexWebViewPixelAlignmentTests
{
    [Theory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(1.75)]
    [InlineData(2.0)]
    public void FractionalDockPositionAlignsWithPhysicalPixels(double scale)
    {
        var matrix = new Matrix(scale, 0, 0, scale, 0, 0);
        var origin = new Point(23.37, 89.71);
        var offset = CodexWebViewPixelAlignment.CalculateOffset(origin, matrix);
        var aligned = matrix.Transform(origin + offset);
        Assert.Equal(Math.Round(aligned.X), aligned.X, 9);
        Assert.Equal(Math.Round(aligned.Y), aligned.Y, 9);
        Assert.InRange(Math.Abs(offset.X * scale), 0, 0.5);
        Assert.InRange(Math.Abs(offset.Y * scale), 0, 0.5);
        Assert.Equal(new Vector(), CodexWebViewPixelAlignment.CalculateOffset(new Point(40, 80), matrix));
    }
}
