using TwitchLeecher.Core.Enums;
using TwitchLeecher.Core.Models;
using TwitchLeecher.Services.Interfaces;
using TwitchLeecher.Services.Services;
using TwitchLeecher.Shared.Events;

namespace TwitchLeecher.Tests;

public sealed class DownloadServiceTests : IDisposable
{
    private readonly TestFolders _folders = new();

    public void Dispose() => Directory.Delete(_folders.GetAppDataFolder(), true);

    private DownloadService Service()
    {
        // the service listens on the UI thread, which the event aggregator takes from here
        SynchronizationContext.SetSynchronizationContext(new SynchronizationContext());
        var events = new EventAggregator();
        var service = new DownloadService(null, new PreferencesService(_folders, events), null, events);
        service.Pause(); // nothing starts by itself
        return service;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ResumedDownloadInTheQueue_LeavesNoChunks(bool remove)
    {
        DownloadService service = Service();
        service.Enqueue(TestData.Params());
        TwitchVideoDownload download = service.Downloads.Single();
        service.Pause(download.Id);
        string chunks = Path.Combine(_folders.GetTempFolder(), download.Id);
        Directory.CreateDirectory(chunks);
        File.WriteAllText(Path.Combine(chunks, "0.ts"), "chunk");

        service.Resume(download.Id);
        Assert.Equal(DownloadState.Queued, download.DownloadState);
        Assert.True(Directory.Exists(chunks));

        if (remove)
        {
            service.Remove(download.Id);
        }
        else
        {
            service.Cancel(download.Id);
        }

        Assert.False(Directory.Exists(chunks));
    }

    [Fact]
    public void PausedDownload_ShowsItsLogOnlyAfterAnError()
    {
        var download = new TwitchVideoDownload(TestData.Params());
        download.SetDownloadState(DownloadState.Paused);
        Assert.False(download.ShowsLog);

        download.SetFailureReason("Network error");
        Assert.True(download.ShowsLog);
    }

    private class TestFolders : IFolderService
    {
        private readonly string _folder = Directory.CreateTempSubdirectory("tl-tests-").FullName;

        public string GetAppDataFolder() => _folder;
        public string GetTempFolder() => _folder;
        public string GetDownloadFolder() => _folder;
    }
}
