using TwitchLeecher.Core.Events;
using TwitchLeecher.Core.Models;
using TwitchLeecher.Services.Interfaces;
using TwitchLeecher.Shared.Events;

namespace TwitchLeecher.Services.Services
{
    internal class AuthService : IAuthService
    {
        #region Fields

        private readonly IApiService _apiService;
        private readonly IEventAggregator _eventAggregator;
        private readonly IRuntimeDataService _runtimeDataService;

        private bool _isAuthenticatedSubOnly;

        #endregion Fields

        #region Constructors

        public AuthService(
            IApiService apiService,
            IEventAggregator eventAggregator,
            IRuntimeDataService runtimeDataService)
        {
            _apiService = apiService;
            _eventAggregator = eventAggregator;
            _runtimeDataService = runtimeDataService;

            _eventAggregator.GetEvent<SubOnlyAuthChangedEvent>().Subscribe(SubOnlyAuthChanged);
        }

        #endregion Constructors

        #region Properties

        public string UserName => _apiService.SignedInLogin;

        public bool IsAuthenticatedSubOnly
        {
            get
            {
                return _isAuthenticatedSubOnly;
            }
        }

        #endregion Properties

        #region Methods

        private void SubOnlyAuthChanged(bool isAuthenticatedSubOnly)
        {
            _isAuthenticatedSubOnly = isAuthenticatedSubOnly;
        }

        private AuthInfo GetCurrentAuthInfo()
        {
            AuthInfo curAuthInfo = _runtimeDataService.RuntimeData.AuthInfo;

            if (curAuthInfo == null)
            {
                return new AuthInfo();
            }

            return curAuthInfo;
        }

        public bool? ValidateAuthentication(string accessToken, bool subOnly)
        {
            AuthInfo authInfo = GetCurrentAuthInfo();

            if (!string.IsNullOrWhiteSpace(accessToken))
            {
                bool? valid = _apiService.ValidateAuthentication(accessToken, subOnly);

                if (valid == null)
                {
                    if (accessToken == (subOnly ? authInfo.AccessTokenSubOnly : authInfo.AccessToken))
                    {
                        FireIsAuthorizedChanged(authInfo);
                    }

                    return null;
                }

                if (valid.Value)
                {
                    if (subOnly)
                    {
                        authInfo.AccessTokenSubOnly = accessToken;
                    }
                    else
                    {
                        authInfo.AccessToken = accessToken;
                    }

                    FireIsAuthorizedChanged(authInfo);

                    return true;
                }
            }

            if (subOnly)
            {
                RevokeAuthenticationSubOnly();
            }
            else
            {
                _apiService.RevokeAuthentication(accessToken, false);
                RevokeAuthentication();
            }

            return false;
        }

        public void RevokeAuthentication()
        {
            RevokeAuthenticationSubOnly();

            AuthInfo authInfo = GetCurrentAuthInfo();

            if (!string.IsNullOrWhiteSpace(authInfo.AccessToken))
            {
                _apiService.RevokeAuthentication(authInfo.AccessToken, false);
                authInfo.AccessToken = null;
                FireIsAuthorizedChanged(authInfo);
            }
        }

        public void RevokeAuthenticationSubOnly()
        {
            AuthInfo authInfo = GetCurrentAuthInfo();

            if (!string.IsNullOrWhiteSpace(authInfo.AccessTokenSubOnly))
            {
                // only forgotten here: it is the token of the user's browser, cancelling it could sign them out of twitch.tv
                authInfo.AccessTokenSubOnly = null;
                FireIsAuthorizedChanged(authInfo);
            }
        }

        private void FireIsAuthorizedChanged(AuthInfo authInfo)
        {
            if (authInfo == null || (string.IsNullOrWhiteSpace(authInfo.AccessToken) && string.IsNullOrWhiteSpace(authInfo.AccessTokenSubOnly)))
            {
                _runtimeDataService.RuntimeData.AuthInfo = null;
            }
            else
            {
                AuthInfo newAuthInfo = new AuthInfo();

                if (!string.IsNullOrWhiteSpace(authInfo.AccessToken))
                {
                    newAuthInfo.AccessToken = authInfo.AccessToken;
                }

                if (!string.IsNullOrWhiteSpace(authInfo.AccessTokenSubOnly))
                {
                    newAuthInfo.AccessTokenSubOnly = authInfo.AccessTokenSubOnly;
                }

                _runtimeDataService.RuntimeData.AuthInfo = newAuthInfo;
            }

            _runtimeDataService.Save();

            _eventAggregator.GetEvent<SubOnlyAuthChangedEvent>().Publish(!string.IsNullOrWhiteSpace(authInfo.AccessTokenSubOnly));
            _eventAggregator.GetEvent<AuthChangedEvent>().Publish(!string.IsNullOrWhiteSpace(authInfo.AccessToken));
        }

        #endregion Methods
    }
}