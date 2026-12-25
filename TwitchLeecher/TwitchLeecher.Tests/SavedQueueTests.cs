using System.Text.Json;
using TwitchLeecher.Core.Models;
using TwitchLeecher.Services.Services;
using TwitchLeecher.Shared.Events;

namespace TwitchLeecher.Tests;

public sealed class SavedQueueTests : IDisposable
{
    private readonly TestFolders _folders = new();

    public void Dispose() => Directory.Delete(_folders.GetAppDataFolder(), true);

    private DownloadService Service()
    {
        // the service listens on the UI thread, which the event aggregator takes from here
        SynchronizationContext.SetSynchronizationContext(new SynchronizationContext());
        var events = new EventAggregator();
        var service = new DownloadService(null, new PreferencesService(_folders, events), null, events, _folders);
        service.Pause(); // nothing starts by itself
        return service;
    }

    [Fact]
    public void LockedQueueFile_IsNotOverwritten()
    {
        string file = Path.Combine(_folders.GetAppDataFolder(), "downloads.json");
        var saved = new TwitchVideoDownload(TestData.Params(), new string('a', 32));
        File.WriteAllText(file, JsonSerializer.Serialize(new SavedDownloadQueue { Downloads = [SavedDownload.From(saved)] },
            SavedDownloadQueueJson.Default.SavedDownloadQueue));
        string before = File.ReadAllText(file);
        DownloadService service = Service();

        using (File.Open(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            service.Restore();
        }

        Assert.Empty(service.Downloads);
        service.StopForExit(); // saves the queue
        Assert.Equal(before, File.ReadAllText(file));

        service.Restore();
        Assert.Equal(saved.Id, service.Downloads.Single().Id);
    }
}
