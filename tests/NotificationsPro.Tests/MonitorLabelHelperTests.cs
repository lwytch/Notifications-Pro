using NotificationsPro.Helpers;

namespace NotificationsPro.Tests;

public class MonitorLabelHelperTests
{
    [Theory]
    [InlineData(0, " PG27UCDM ", 3840, 2160, true, "Monitor 1 – PG27UCDM (3840 × 2160) · Primary")]
    [InlineData(2, "ASUS PG278Q", 2560, 1440, false, "Monitor 3 – ASUS PG278Q (2560 × 1440)")]
    [InlineData(1, "Generic PnP Monitor", 1080, 1920, false, "Monitor 2 (1080 × 1920)")]
    [InlineData(1, "Generic Non-PnP Monitor", 0, 0, false, "Monitor 2")]
    [InlineData(0, null, 0, 0, true, "Monitor 1 · Primary")]
    [InlineData(3, "Panel", 0, 1080, false, "Monitor 4 – Panel")]
    public void Format_ShowsOnlyAvailableDetails(
        int index, string? name, int width, int height, bool primary, string expected)
    {
        Assert.Equal(expected, MonitorLabelHelper.Format(index, name, width, height, primary));
    }
}
