using System;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using TwitchLeecher.Shared.Extensions;

namespace TwitchLeecher.Core.Models
{
    public class AuthInfo
    {
        #region Constants

        public const string AUTHENTICATION_EL = "Authentication";

        private const string AUTHENTICATION_ACCESSTOKEN_EL = "AccessToken";
        private const string PROTECTED_ATTR = "Protected";
        private const string PROTECTED_DPAPI = "DPAPI";

        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("TwitchLeecher-Dx.AuthInfo");

        #endregion Constants

        #region Properties

        public string AccessToken { get; set; }

        // Gives full access to the Twitch account: kept in memory only, never written to disk
        public string AccessTokenSubOnly { get; set; }

        #endregion Properties

        #region Methods

        public XElement GetXml()
        {
            if (string.IsNullOrWhiteSpace(AccessToken) && string.IsNullOrWhiteSpace(AccessTokenSubOnly))
            {
                return null;
            }

            XElement authenticationEl = new XElement(AUTHENTICATION_EL);

            if (!string.IsNullOrWhiteSpace(AccessToken))
            {
                authenticationEl.Add(GetTokenXml(AccessToken));
            }

            return authenticationEl;
        }

        private static XElement GetTokenXml(string token)
        {
            XElement tokenEl = new XElement(AUTHENTICATION_ACCESSTOKEN_EL);

            if (OperatingSystem.IsWindows())
            {
                tokenEl.SetAttributeValue(PROTECTED_ATTR, PROTECTED_DPAPI);
                token = Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(token), Entropy, DataProtectionScope.CurrentUser));
            }

            // shortcut: plain text outside Windows (RuntimeDataService makes the file owner-only), use the system keyring if users ask for it
            tokenEl.SetValue(token);
            return tokenEl;
        }

        private static string ReadToken(XElement tokenEl)
        {
            string value = tokenEl.GetValueAsString();

            // No attribute: plain text, from Linux/macOS or an older version. On Windows the next save protects it.
            if (tokenEl.Attribute(PROTECTED_ATTR) == null)
            {
                return value;
            }

            if (!OperatingSystem.IsWindows())
            {
                throw new PlatformNotSupportedException("The token was protected on Windows.");
            }

            return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(value), Entropy, DataProtectionScope.CurrentUser));
        }

        #endregion Methods

        #region Static Methods

        public static AuthInfo GetFromXml(XElement authenticationEl)
        {
            AuthInfo runtimeAuthInfo = new AuthInfo();

            bool entryFound = false;

            if (authenticationEl != null)
            {
                XElement accessTokenEl = authenticationEl.Element(AUTHENTICATION_ACCESSTOKEN_EL);

                if (accessTokenEl != null)
                {
                    try
                    {
                        runtimeAuthInfo.AccessToken = ReadToken(accessTokenEl);
                        entryFound = true;
                    }
                    catch
                    {
                        // Malformed XML, or protected for another Windows user: the user signs in again
                        return null;
                    }
                }
            }

            if (entryFound)
            {
                return runtimeAuthInfo;
            }
            else
            {
                return null;
            }
        }

        #endregion Static Methods
    }
}