using System.Net;
using System.Net.Sockets;
using TwitchLeecher.Core.Constants;
using TwitchLeecher.Core.Events;
using TwitchLeecher.Services.Interfaces;
using TwitchLeecher.Services.Services;
using TwitchLeecher.Shared.Events;

namespace TwitchLeecher.Tests;

public class AuthListenerTests
{
    private readonly FakeAuthService _auth = new();
    private readonly TaskCompletionSource<bool> _signedIn = new();
    private readonly AuthListener _listener;

    public AuthListenerTests()
    {
        var events = new EventAggregator();
        events.GetEvent<AuthResultEvent>().Subscribe(result => _signedIn.TrySetResult(result), true);
        _listener = new AuthListener(_auth, events);
    }

    private static async Task<HttpStatusCode> Get(string query)
    {
        using var client = new HttpClient();
        using var response = await client.GetAsync(Constants.RedirectUrl + "/?" + query);
        return response.StatusCode;
    }

    [Fact]
    public async Task SignIn_WorksAfterARestart_ADroppedRequestAndAFailedCheck()
    {
        _listener.StartListenForToken();
        _listener.StartListenForToken();

        using (var tcp = new TcpClient())
        {
            await tcp.ConnectAsync("localhost", new Uri(Constants.RedirectUrl).Port);
            await tcp.GetStream().WriteAsync("GET / HTTP/1.1\r\nHost: localhost:9342\r\n\r\n"u8.ToArray());
            tcp.LingerState = new LingerOption(true, 0);
        }

        // Twitch can't be reached, then it can
        Assert.Equal(HttpStatusCode.BadRequest, await Get("access_token=abc"));
        _auth.Answer = true;
        Assert.Equal(HttpStatusCode.BadRequest, await Get("sub_token="));
        Assert.Equal(HttpStatusCode.OK, await Get("access_token=abc"));

        Assert.True(await _signedIn.Task.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Equal(new[] { "abc", "abc" }, _auth.Tokens);
    }

    private class FakeAuthService : IAuthService
    {
        public bool? Answer { get; set; }
        public List<string> Tokens { get; } = new();

        public bool IsAuthenticatedSubOnly => false;
        public string UserName => null;
        public void RevokeAuthentication() { }
        public void RevokeAuthenticationSubOnly() { }

        public bool? ValidateAuthentication(string accessToken, bool subOnly)
        {
            Tokens.Add(accessToken);
            return Answer;
        }
    }
}
