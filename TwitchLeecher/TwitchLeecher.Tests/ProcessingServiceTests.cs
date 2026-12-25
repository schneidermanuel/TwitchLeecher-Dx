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

    // macOS shows no thumbnail for H.265 without this tag, and ffmpeg fails when another codec gets it
    [Theory]
    [InlineData("hvc1.1.6.L153.B0,mp4a.40.2", true)]
    [InlineData("hev1.1.6.L153.B0,mp4a.40.2", true)]
    [InlineData("avc1.64002A,mp4a.40.2", false)]
    [InlineData("av01.0.09M.08,mp4a.40.2", false)]
    [InlineData(null, false)]
    public void OnlyH265_GetsTheTagForMacOs(string codec, bool tagged)
    {
        Assert.Equal(tagged ? ["-tag:v", "hvc1"] : [], ProcessingService.VideoTagArgs(codec));
    }
}
