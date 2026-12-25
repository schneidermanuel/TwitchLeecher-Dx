using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using TwitchLeecher.Core.Models;

namespace TwitchLeecher.Services.Interfaces
{
    public interface IApiService
    {
        // true = accepted, false = Twitch rejected the token, null = could not tell (offline, Twitch down)
        bool? ValidateAuthentication(string accessToken, bool subOnly);

        // Twitch login of the last main token that validated, for "Signed in as"
        string SignedInLogin { get; }

        void RevokeAuthentication(string accessToken, bool subOnly);

        TwitchVideoAuthInfo GetVodAuthInfo(string id);

        Dictionary<TwitchVideoQuality, string> GetPlaylistInfo(string vodId, TwitchVideoAuthInfo vodAuthInfo);

        List<TwitchChatMessage> GetChatMessages(string vodId, TimeSpan from, TimeSpan to, Action<TimeSpan> onPage);
        Dictionary<TwitchVideoQuality, string> GetClipQualities(string slug);

        bool ChannelExists(string channel);

        string GetChannelIdByName(string channel);

        ObservableCollection<TwitchVideo> Search(SearchParameters searchParams);
    }
}