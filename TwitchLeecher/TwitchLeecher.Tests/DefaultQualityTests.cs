using TwitchLeecher.Core.Models;

namespace TwitchLeecher.Tests;

public class DefaultQualityTests
{
    [Theory]
    [InlineData(1080, "720p60")] // 1080 means source: none here, so the first
    [InlineData(720, "720p60")]
    [InlineData(480, "360p30")]
    [InlineData(160, "360p30")] // nothing below: the lowest above
    public void PickFrom_TakesTheClosestQuality(int wanted, string expected)
    {
        List<TwitchVideoQuality> qualities =
        [
            new("720p60", "720p60", "1280x720"),
            new("360p30", "360p30", "640x360"),
            new("audio_only", "Audio Only")
        ];

        Assert.Equal(expected, new DefaultQuality(wanted, wanted + "p").PickFrom(qualities).Id);
    }
}
