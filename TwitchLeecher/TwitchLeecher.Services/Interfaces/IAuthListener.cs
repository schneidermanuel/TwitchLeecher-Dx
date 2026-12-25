namespace TwitchLeecher.Services.Interfaces
{
    public interface IAuthListener
    {
        // Listens on localhost for a token, in place of any earlier listener
        void StartListenForToken();
    }
}