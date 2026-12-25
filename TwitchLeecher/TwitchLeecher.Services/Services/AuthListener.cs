using System;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using TwitchLeecher.Core.Constants;
using TwitchLeecher.Core.Events;
using TwitchLeecher.Services.Interfaces;
using TwitchLeecher.Shared.Events;
using TwitchLeecher.Shared.Extensions;

namespace TwitchLeecher.Services.Services
{
    internal class AuthListener : IAuthListener
    {
        private readonly IAuthService _authService;
        private readonly IEventAggregator _eventAggregator;

        private HttpListener _httpListener;

        public AuthListener(IAuthService authService, IEventAggregator eventAggregator)
        {
            _authService = authService;
            _eventAggregator = eventAggregator;
        }

        public string StartListenForToken()
        {
            // Only one listener can own the port, so a new request replaces the old one and its code
            _httpListener?.Close();

            string code = Constants.NewOneTimeCode();
            _httpListener = new HttpListener();
            _httpListener.Prefixes.Add(Constants.RedirectUrl + "/");
            _httpListener.Start();

            _ = Listen(_httpListener, code);

            return code;
        }

        private async Task Listen(HttpListener httpListener, string code)
        {
            try
            {
                while (true)
                {
                    var context = await httpListener.GetContextAsync();

                    try
                    {
                        if (await HandleRequest(context, httpListener, code))
                        {
                            return;
                        }
                    }
                    catch (Exception) when (httpListener.IsListening)
                    {
                        // A dropped connection must not end the listener: the sign-in redirect is still to come
                        context.Response.Abort();
                    }
                }
            }
            catch (Exception) when (!httpListener.IsListening)
            {
                // Replaced by a newer sign-in
            }
        }

        // true = a token was accepted and the listener is closed
        private async Task<bool> HandleRequest(HttpListenerContext context, HttpListener httpListener, string code)
        {
            var query = context.Request.QueryString;
            bool subOnly = query.ContainsKey("sub_token");

            if (!subOnly && !query.ContainsKey("access_token"))
            {
                // Twitch puts the token in the URL fragment, which the browser never sends; turn it into a query
                await Respond(context, 200,
                    "<script>let url = window.location.href.split(\"#\");window.location.href=url[0] + \"?\" + url[1]</script>");
                return false;
            }

            // Any page in the user's browser can call localhost, so a token only counts together with the one-time code
            if (query[subOnly ? "code" : "state"] != code)
            {
                await Respond(context, 403, "This sign-in is no longer valid. Please start it again from Twitch Leecher.");
                return false;
            }

            string token = query[subOnly ? "sub_token" : "access_token"];

            // An empty token (the script ran while signed out of twitch.tv) must not drop a working one
            if (string.IsNullOrWhiteSpace(token) || _authService.ValidateAuthentication(token, subOnly) != true)
            {
                // Keep listening, so the user can simply try again
                await Respond(context, 400, "Twitch could not confirm the sign-in. Please check that you are signed in to Twitch and try again.");
                return false;
            }

            try
            {
                await Respond(context, 200, "Token received, you can close this window!");

                // Closing cuts open connections: give the browser time to receive the page
                await Task.Delay(500);
            }
            catch (Exception)
            {
                // The browser went away; the sign-in itself worked
            }

            httpListener.Close();

            if (!subOnly)
            {
                _eventAggregator.GetEvent<AuthResultEvent>().Publish(true);
            }

            return true;
        }

        private static async Task Respond(HttpListenerContext context, int statusCode, string body)
        {
            context.Response.StatusCode = statusCode;
            var buffer = Encoding.UTF8.GetBytes(body);
            await context.Response.OutputStream.WriteAsync(buffer, 0, buffer.Length);
            context.Response.Close();
        }
    }
}