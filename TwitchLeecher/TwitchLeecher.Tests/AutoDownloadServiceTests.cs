using System.Collections.ObjectModel;
using Avalonia.Threading;
using TwitchLeecher.Core.Enums;
using TwitchLeecher.Core.Models;
using TwitchLeecher.Gui.Services;
using TwitchLeecher.Services.Interfaces;
using TwitchLeecher.Services.Services;
using TwitchLeecher.Shared.Events;

namespace TwitchLeecher.Tests;

public class AutoDownloadServiceTests : IClassFixture<AutoDownloadServiceTests.UiThread>, IDisposable
{
    private readonly TestFolders _folders = new();
    private readonly QuickDownloads _downloads = new();
    private readonly AutoDownloadService _service;
    private volatile string[] _published = [];

    public AutoDownloadServiceTests()
    {
        IApiService api = ApiStub.Create(method => method == nameof(IApiService.Search)
            ? new ObservableCollection<TwitchVideo>(_published.Select(id => TestData.Video(id: id)))
            : null);
        _service = new AutoDownloadService(api, _downloads, new PreferencesService(_folders, new EventAggregator()),
            _folders, null, null);
        _service.Start();
    }

    public void Dispose() => Directory.Delete(_folders.GetAppDataFolder(), true);

    private void Check(params string[] published)
    {
        _published = published;
        DateTime? before = _service.LastCheck;
        _service.CheckNow();
        Assert.True(SpinWait.SpinUntil(() => _service.LastCheck != before, TimeSpan.FromSeconds(30)), "the check did not finish");
    }

    [Fact]
    public void SearchAddedAgain_StartsFresh()
    {
        WatchedSearch search = _service.Add("shroud", VideoType.Upload);
        Check("1");

        _service.Searches.Remove(search);
        _service.Add("shroud", VideoType.Upload);
        Check("2", "1");
        Assert.Empty(_downloads.Queued); // published while the search was gone

        Check("3", "2", "1");
        Assert.Equal(["3"], _downloads.Queued);
    }

    [Fact]
    public void FailingVideo_DoesNotStopTheOthers_AndIsTriedAgain()
    {
        _service.Add("shroud", VideoType.Upload);
        Check("1");

        _downloads.Failing = "2";
        Check("2", "3", "1");
        Assert.Equal(["3"], _downloads.Queued);

        _downloads.Failing = null;
        Check("2", "3", "1");
        Assert.Equal(["3", "2"], _downloads.Queued);
    }

    // the service asks the UI thread for its searches and to add downloads
    public sealed class UiThread : IDisposable
    {
        private readonly CancellationTokenSource _stop = new();

        public UiThread()
        {
            using var ready = new ManualResetEventSlim();
            new Thread(() =>
            {
                Dispatcher dispatcher = Dispatcher.UIThread; // belongs to the first thread that asks for it
                ready.Set();

                // Avalonia 11 has no main loop without a window system
                while (!_stop.IsCancellationRequested)
                {
                    dispatcher.RunJobs();
                    Thread.Sleep(5);
                }
            }) { IsBackground = true }.Start();
            ready.Wait();
        }

        public void Dispose() => _stop.Cancel();
    }

    private class QuickDownloads : IQuickDownloadService
    {
        public volatile string Failing;
        public List<string> Queued { get; } = [];

        public DownloadParameters CreateDownloadParams(TwitchVideo video, out string problem, DefaultQuality quality = null)
        {
            problem = null;
            return video.Id == Failing ? throw new HttpRequestException("no answer") : TestData.Params(video);
        }

        public string TryEnqueue(DownloadParameters downloadParams, bool startPaused = false)
        {
            Queued.Add(downloadParams.Video.Id);
            return null;
        }

        public string GetDefaultPath(TwitchVideo video, TwitchVideoQuality quality) => null;
    }
}
