namespace TwitchLeecher.Services.Interfaces
{
    public interface IAuthListener
    {
        // Listens on localhost for a token, in place of any earlier listener.
        // Returns a one-time code: a token only counts together with it (OAuth "state", or "code" next to "sub_token").
        string StartListenForToken();
    }
}