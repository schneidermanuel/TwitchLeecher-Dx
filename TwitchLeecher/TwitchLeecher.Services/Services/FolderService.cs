using System;
using System.IO;
using TwitchLeecher.Services.Interfaces;
using TwitchLeecher.Shared.Reflection;

namespace TwitchLeecher.Services.Services
{
    internal class FolderService : IFolderService
    {
        #region Fields

        private string appDataFolder;
        private string downloadsTempFolder;
        private string downloadsFolder;

        #endregion Fields

        #region Methods

        public string GetAppDataFolder()
        {
            if (string.IsNullOrWhiteSpace(appDataFolder))
            {
                string productName = AssemblyUtil.Get.GetProductName();
                // DoNotVerify: on Linux the folder may not exist yet on a new account, and without it the path comes back empty
                appDataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify), productName);
            }

            return appDataFolder;
        }

        public string GetTempFolder()
        {
            if (string.IsNullOrWhiteSpace(downloadsTempFolder))
            {
                downloadsTempFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify), "Temp");
            }

            return downloadsTempFolder;
        }

        public string GetDownloadFolder()
        {
            if (string.IsNullOrWhiteSpace(downloadsFolder))
            {
                downloadsFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile, Environment.SpecialFolderOption.DoNotVerify), "Downloads");
            }

            return downloadsFolder;
        }

        #endregion Methods
    }
}