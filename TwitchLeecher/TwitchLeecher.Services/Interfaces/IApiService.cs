using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using TwitchLeecher.Core.Models;

namespace TwitchLeecher.Services.Interfaces
{
    public interface IApiService
    {
        bool ValidateAuthentication(string accessToken, bool subOnly);

        // Twitch login of the last main token that validated, for "Signed in as"
        string SignedInLogin { get; }

        // true = Twitch accepts the token, false = Twitch rejected it (expired, revoked, password changed),
        // null = could not tell (offline, Twitch down). Unlike ValidateAuthentication it changes nothing.
        bool? CheckToken(string accessToken, bool subOnly);

        void RevokeAuthentication(string accessToken, bool subOnly);

        TwitchVideoAuthInfo GetVodAuthInfo(string id);

        Dictionary<TwitchVideoQuality, string> GetPlaylistInfo(string vodId, TwitchVideoAuthInfo vodAuthInfo);

        TwitchStoryboard GetStoryboard(string vodId);

        List<TwitchChatMessage> GetChatMessages(string vodId, TimeSpan from, TimeSpan to, Action<TimeSpan> onPage);
        Dictionary<TwitchVideoQuality, string> GetClipQualities(string slug);

        bool ChannelExists(string channel);

        string GetChannelIdByName(string channel);

        // Helix users: display name and avatar URL, null when the channel is not found
        (string DisplayName, string ProfileImageUrl)? GetChannelInfo(string channel);

        ObservableCollection<TwitchVideo> Search(SearchParameters searchParams);
    }
}