using System.Reflection;
using TwitchLeecher.Core.Models;
using TwitchLeecher.Services.Interfaces;
using TwitchLeecher.Services.Services;
using TwitchLeecher.Shared.Events;

namespace TwitchLeecher.Tests;

public class AuthServiceTests
{
    private readonly FakeRuntimeData _data = new() { RuntimeData = new RuntimeData { AuthInfo = new AuthInfo { AccessToken = "saved" } } };

    private FakeApi _api;

    private AuthService CreateService(bool? answer)
    {
        IApiService api = DispatchProxy.Create<IApiService, FakeApi>();
        _api = (FakeApi)(object)api;
        _api.Answer = answer;
        return new AuthService(api, new EventAggregator(), _data);
    }

    [Fact]
    public void TwitchUnreachable_KeepsTheSavedToken()
    {
        Assert.Null(CreateService(null).ValidateAuthentication("saved", false));
        Assert.Equal("saved", _data.RuntimeData.AuthInfo.AccessToken);
    }

    [Fact]
    public void TwitchUnreachable_DoesNotStoreANewToken()
    {
        Assert.Null(CreateService(null).ValidateAuthentication("new", false));
        Assert.Equal("saved", _data.RuntimeData.AuthInfo.AccessToken);
    }

    [Fact]
    public void RejectedToken_IsDropped()
    {
        Assert.False(CreateService(false).ValidateAuthentication("saved", false));
        Assert.Null(_data.RuntimeData.AuthInfo);
    }

    [Fact]
    public void RevokeSubOnly_KeepsTheLogin()
    {
        _data.RuntimeData.AuthInfo.AccessTokenSubOnly = "sub";
        CreateService(null).RevokeAuthenticationSubOnly();
        // the browser still uses this token: it must not be cancelled at Twitch
        Assert.Empty(_api.Revoked);
        Assert.Equal("saved", _data.RuntimeData.AuthInfo.AccessToken);
        Assert.Null(_data.RuntimeData.AuthInfo.AccessTokenSubOnly);
    }

    [Fact]
    public void LogOut_CancelsOnlyTheAppsOwnToken()
    {
        _data.RuntimeData.AuthInfo.AccessTokenSubOnly = "sub";
        CreateService(null).RevokeAuthentication();
        Assert.Null(_data.RuntimeData.AuthInfo);
        Assert.Equal(new[] { "saved" }, _api.Revoked);
    }

    [Fact]
    public void RejectedSubOnlyToken_IsNotCancelledAtTwitch()
    {
        _data.RuntimeData.AuthInfo.AccessTokenSubOnly = "sub";
        Assert.False(CreateService(false).ValidateAuthentication("sub", true));
        Assert.Empty(_api.Revoked);
        Assert.Equal("saved", _data.RuntimeData.AuthInfo.AccessToken);
        Assert.Null(_data.RuntimeData.AuthInfo.AccessTokenSubOnly);
    }

    private class FakeRuntimeData : IRuntimeDataService
    {
        public RuntimeData RuntimeData { get; set; }
        public void Save() { }
    }

    // answers only ValidateAuthentication
    public class FakeApi : DispatchProxy
    {
        public bool? Answer { get; set; }
        public List<string> Revoked { get; } = new();

        protected override object Invoke(MethodInfo method, object[] args)
        {
            if (method.Name == nameof(IApiService.RevokeAuthentication))
            {
                Revoked.Add((string)args[0]);
            }

            return method.Name == nameof(IApiService.ValidateAuthentication) ? Answer : null;
        }
    }
}
