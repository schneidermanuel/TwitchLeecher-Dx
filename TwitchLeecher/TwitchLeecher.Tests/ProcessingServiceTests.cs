using TwitchLeecher.Core.Models;
using TwitchLeecher.Services.Services;

namespace TwitchLeecher.Tests;

public class ProcessingServiceTests
{
    // a seek this close to a chunk's start loses the first 2 seconds of picture
    [Theory]
    [InlineData(true, 0, false)]
    [InlineData(true, 0.125, false)]
    [InlineData(true, 0.13, true)]
    [InlineData(true, 5.3, true)]
    [InlineData(false, 0, false)]
    public void ClipThatStartsWithAChunk_IsNotSeeked(bool cropStart, double start, bool seeks)
    {
        Assert.Equal(seeks, ProcessingService.NeedsSeek(new CropInfo(cropStart, true, start, 5)));
    }
}
