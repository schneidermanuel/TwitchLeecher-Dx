using TwitchLeecher.Services.Services;

namespace TwitchLeecher.Tests;

public class ProcessingServiceTests
{
    // macOS shows no thumbnail for H.265 without this tag, and ffmpeg fails when another codec gets it
    [Theory]
    [InlineData("libx265", true)]
    [InlineData("hevc_nvenc", true)]
    [InlineData("libx264", false)]
    [InlineData("h264_qsv", false)]
    public void OnlyH265_GetsTheTagForMacOs(string codec, bool tagged)
    {
        Assert.Equal(tagged ? ["-tag:v", "hvc1"] : [], ProcessingService.VideoTagArgs(codec));
    }
}
