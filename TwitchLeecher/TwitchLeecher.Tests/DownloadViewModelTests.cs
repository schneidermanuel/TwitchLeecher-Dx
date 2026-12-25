using TwitchLeecher.Core.Models;
using TwitchLeecher.Gui.ViewModels;
using TwitchLeecher.Services.Interfaces;
using TwitchLeecher.Services.Services;
using TwitchLeecher.Shared.Events;

namespace TwitchLeecher.Tests;

public class DownloadViewModelTests
{
    // seconds in the ?t= of the link, for a video of two hours
    [Theory]
    [InlineData(3723, true)]
    [InlineData(null, false)]
    [InlineData(0, false)]
    [InlineData(7200, false)]
    public void LinkWithAStartTime_StartsTheRangeThere(int? link, bool cropped)
    {
        var folders = new TestFolders();

        try
        {
            IApiService api = ApiStub.Create(_ => null);
            var preferences = new PreferencesService(folders, new EventAggregator());
            var filenames = new FilenameService();
            TwitchVideo video = TestData.Video(length: TimeSpan.FromHours(2));
            video.StartTime = link is int seconds ? TimeSpan.FromSeconds(seconds) : null;
            DownloadParameters parameters = TestData.Params(video);
            parameters.CropStartTime = video.StartTime ?? TimeSpan.Zero; // as the search results do

            var window = new DownloadViewModel(api, null, null, filenames, preferences, null, null) { DownloadParams = parameters };

            Assert.Equal(cropped, parameters.CropStart);
            Assert.Equal(cropped ? link.Value : 0, window.RangeStart);
            Assert.Equal(7200, window.RangeEnd);
        }
        finally
        {
            Directory.Delete(folders.GetAppDataFolder(), true);
        }
    }
}
