using System.Text.Json;
using TwitchLeecher.Core.Enums;
using TwitchLeecher.Core.Models;
using TwitchLeecher.Services.Services;

namespace TwitchLeecher.Tests;

public class SavedDownloadQueueTests
{
    [Fact]
    public void ChatChoices_SurviveSaveAndLoad()
    {
        DownloadParameters p = TestData.Params();
        p.DownloadChat = true;
        p.ChatFormat = ChatFormat.HtmlEmbedded;

        var queue = new SavedDownloadQueue();
        queue.Downloads.Add(SavedDownload.From(new TwitchVideoDownload(p)));

        string json = JsonSerializer.Serialize(queue, SavedDownloadQueueJson.Default.SavedDownloadQueue);
        SavedDownload loaded = Assert.Single(JsonSerializer.Deserialize(json, SavedDownloadQueueJson.Default.SavedDownloadQueue).Downloads);

        DownloadParameters restored = loaded.ToDownload().DownloadParams;
        Assert.True(restored.DownloadChat);
        Assert.Equal(ChatFormat.HtmlEmbedded, restored.ChatFormat);
    }
}
