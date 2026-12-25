namespace TwitchLeecher.Services.Interfaces
{
    public interface IAuthService
    {
        bool IsAuthenticatedSubOnly { get; }

        // Twitch login of the signed-in account, or null
        string UserName { get; }

        // Stores an accepted token and drops a rejected one. null = could not tell (offline, Twitch down):
        // a saved token is kept and still used, a new one is not stored.
        bool? ValidateAuthentication(string accessToken, bool subOnly);

        void RevokeAuthentication();

        void RevokeAuthenticationSubOnly();
    }
}