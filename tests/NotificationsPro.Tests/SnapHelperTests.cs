using System.Windows;
using NotificationsPro.Helpers;
using Drawing = System.Drawing;
using Point = System.Windows.Point;

namespace NotificationsPro.Tests;

public class SnapHelperTests
{
    private static readonly Rect WorkArea = new(0, 0, 1920, 1080);

    [Theory]
    [InlineData(1.0, 0, -8, 20)]
    [InlineData(1.5, -1200, -1212, 30)]
    public void GetUnsnappedDragRect_ReleasesTopEdgeAfterCumulativeMovement(
        double scale, int top, int snappedTop, int threshold)
    {
        var area = new Drawing.Rectangle(0, top, 2560, 1200);
        var window = new Drawing.Rectangle(1060, snappedTop, 654, 77);
        Drawing.Size? grab = null;
        for (int step = 0; step <= threshold + 1; step++)
        {
            // Model a move loop that feeds the previous snapped position back into each proposal.
            if (step > 0)
                window.Offset(0, 1);
            var cursor = new Drawing.Point(1100, snappedTop + 35 + step);
            var raw = DpiCoordinateHelper.GetUnsnappedDragRect(window, cursor, ref grab);
            window = DpiCoordinateHelper.SnapPhysicalWindowRectToWorkArea(raw, area, scale, scale, 20);
            Assert.Equal(step <= threshold ? snappedTop : snappedTop + step, window.Top);
        }
    }

    [Fact]
    public void GetUnsnappedDragRect_PreservesNewSizeAndAcceptsNewGrabPoint()
    {
        Drawing.Size? grab = null;
        var first = new Drawing.Rectangle(1060, -8, 654, 77);
        Assert.Equal(first, DpiCoordinateHelper.GetUnsnappedDragRect(first, new(1100, 27), ref grab));
        var resized = new Drawing.Rectangle(1060, -8, 981, 116);
        var moved = DpiCoordinateHelper.GetUnsnappedDragRect(resized, new(1060, -70), ref grab);
        Assert.Equal(new Drawing.Rectangle(1020, -105, 981, 116), moved);

        grab = null;
        Assert.Equal(moved, DpiCoordinateHelper.GetUnsnappedDragRect(moved, new(1400, -40), ref grab));
    }

    [Fact]
    public void SnapToEdges_SnapsToLeftEdge()
    {
        var result = SnapHelper.SnapToEdges(10, 500, 380, 300, WorkArea, 20);
        Assert.Equal(-8, result.X);
    }

    [Fact]
    public void SnapToEdges_SnapsToTopEdge()
    {
        var result = SnapHelper.SnapToEdges(500, 10, 380, 300, WorkArea, 20);
        Assert.Equal(-8, result.Y);
    }

    [Fact]
    public void SnapToEdges_SnapsToRightEdge()
    {
        var result = SnapHelper.SnapToEdges(1920 - 380 - 5, 500, 380, 300, WorkArea, 20);
        Assert.Equal(1920 - 380 + 8, result.X);
    }

    [Fact]
    public void SnapToEdges_SnapsToBottomEdge()
    {
        var result = SnapHelper.SnapToEdges(500, 790, 380, 300, WorkArea, 20);
        Assert.Equal(1080 - 300 + 24, result.Y);
    }

    [Fact]
    public void SnapToEdges_NoSnapWhenFarFromEdge()
    {
        var result = SnapHelper.SnapToEdges(500, 500, 380, 300, WorkArea, 20);
        Assert.Equal(500, result.X);
        Assert.Equal(500, result.Y);
    }

    [Fact]
    public void SnapToEdges_SnapsToCorner()
    {
        var result = SnapHelper.SnapToEdges(5, 8, 380, 300, WorkArea, 20);
        Assert.Equal(-8, result.X);
        Assert.Equal(-8, result.Y);
    }

    [Fact]
    public void GetDefaultPosition_PlacesTopRight()
    {
        var pos = SnapHelper.GetDefaultPosition(380, 300, WorkArea);
        Assert.Equal(1920 - 380 - 16, pos.X);
        Assert.Equal(16, pos.Y);
    }
}
