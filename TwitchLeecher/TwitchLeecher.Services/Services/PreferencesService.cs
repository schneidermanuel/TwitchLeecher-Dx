using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using TwitchLeecher.Core.Enums;
using TwitchLeecher.Core.Events;
using TwitchLeecher.Core.Models;
using TwitchLeecher.Services.Interfaces;
using TwitchLeecher.Shared.Events;
using TwitchLeecher.Shared.Extensions;
using TwitchLeecher.Shared.Helpers;
using TwitchLeecher.Shared.IO;
using TwitchLeecher.Shared.Reflection;

namespace TwitchLeecher.Services.Services
{
    internal class PreferencesService : IPreferencesService
    {
        #region Constants

        private const string CONFIG_FILE = "config.xml";

        private const string PREFERENCES_EL = "Preferences";
        private const string PREFERENCES_VERSION_ATTR = "Version";

        private const string APP_EL = "Application";

        private const string APP_THEME = "Theme";
        private const string APP_CHECKFORUPDATES_EL = "CheckForUpdates";
        private const string APP_SHOWDONATIONBUTTON_EL = "ShowDonationButton";
        private const string APP_MINIMISETOTRAY_EL = "MinimiseToTray";
        private const string APP_TRAYPROMPTSHOWN_EL = "TrayPromptShown";
        private const string APP_STARTWITHOS_EL = "StartWithOs";
        private const string APP_STARTMINIMISED_EL = "StartMinimised";

        private const string SEARCH_EL = "Search";
        private const string SEARCH_FAVCHANNELS_EL = "FavChannels";
        private const string SEARCH_CHANNELNAME_EL = "ChannelName";
        private const string SEARCH_VIDEOTYPE_EL = "VideoType";
        private const string SEARCH_LOADLIMITTYPE_EL = "LoadLimitType";
        private const string SEARCH_LOADLASTDAYS_EL = "LoadLastDays";
        private const string SEARCH_LOADLASTVODS_EL = "LoadLastVods";
        private const string SEARCH_SEARCHONSTARTUP_EL = "SearchOnStartup";
        private const string SEARCH_DEFAULTFAVOURITES_EL = "DefaultFavourites";

        private const string DOWNLOAD_EL = "Download";
        private const string DOWNLOAD_TEMPFOLDER_EL = "TempFolder";
        private const string DOWNLOAD_FOLDER_EL = "Folder";
        private const string DOWNLOAD_FILENAME_EL = "FileName";
        private const string DOWNLOAD_DEFAULTQUALITY_EL = "DefaultQuality";
        private const string DOWNLOAD_SUBFOLDERSFORFAV_EL = "SubfoldersForFav";
        private const string DOWNLOAD_REMOVECOMPLETED_EL = "RemoveCompleted";
        private const string DOWNLOAD_KEEPTSONFAILURE_EL = "KeepTsOnFailure";
        private const string DOWNLOAD_CHATREALTIME_EL = "ChatRealTime";
        private const string DOWNLOAD_DISABLECONVERSION_EL = "DisableConversion";
        private const string DOWNLOAD_QUICKDOWNLOAD_EL = "QuickDownload";
        private const string AUTODOWNLOAD_EL = "AutoDownload";
        private const string AUTODOWNLOAD_ENABLED_EL = "Enabled";
        private const string AUTODOWNLOAD_INTERVAL_EL = "Interval";
        private const string AUTODOWNLOAD_CHANNELS_EL = "Channels";
        private const string AUTODOWNLOAD_CLIPS_EL = "Clips";
        private const string AUTODOWNLOAD_CLIPMINVIEWS_EL = "ClipMinViews";

        private const string MISC_EL = "Misc";
        private const string MISC_USEEXTERNALPLAYER_EL = "UseExternalPlayer";
        private const string MISC_EXTERNALPLAYER_EL = "ExternalPlayer";

        private const string MAX_CONNECTIONS_EL = "MaxConnections";

        #endregion Constants

        #region Fields

        private readonly IFolderService _folderService;
        private readonly IEventAggregator _eventAggregator;

        private Preferences _currentPreferences;
        private readonly Version _tlVersion;

        private readonly object _commandLockObject;

        #endregion Fields

        #region Constructors

        public PreferencesService(IFolderService folderService, IEventAggregator eventAggregator)
        {
            _folderService = folderService;
            _eventAggregator = eventAggregator;

            _tlVersion = AssemblyUtil.Get.GetAssemblyVersion().Trim();
            _commandLockObject = new object();
        }

        #endregion Constructors

        #region Properties

        public Preferences CurrentPreferences
        {
            get
            {
                if (_currentPreferences == null)
                {
                    _currentPreferences = Load();
                }

                return _currentPreferences;
            }
        }

        public IEnumerable<string> AvailableThemes => new[] { "Original", "New", "Coyote" };

        #endregion Properties

        #region Methods

        public bool IsChannelInFavourites(string channel)
        {
            if (string.IsNullOrWhiteSpace(channel))
            {
                return false;
            }

            string searchChannelName = CurrentPreferences.SearchChannelName;

            if (!string.IsNullOrWhiteSpace(searchChannelName) &&
                searchChannelName.Equals(channel, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            string existingEntry =
                CurrentPreferences.SearchFavouriteChannels.FirstOrDefault(c =>
                    c.Equals(channel, StringComparison.OrdinalIgnoreCase));

            if (!string.IsNullOrWhiteSpace(existingEntry))
            {
                return true;
            }

            return false;
        }

        public void Save(Preferences preferences)
        {
            lock (_commandLockObject)
            {
                XDocument doc = new XDocument(new XDeclaration("1.0", "UTF-8", null));

                XElement preferencesEl = new XElement(PREFERENCES_EL);
                preferencesEl.Add(new XAttribute(PREFERENCES_VERSION_ATTR, _tlVersion));
                doc.Add(preferencesEl);

                XElement appEl = new XElement(APP_EL);
                preferencesEl.Add(appEl);

                XElement searchEl = new XElement(SEARCH_EL);
                preferencesEl.Add(searchEl);

                XElement downloadEl = new XElement(DOWNLOAD_EL);
                preferencesEl.Add(downloadEl);

                XElement miscEl = new XElement(MISC_EL);
                preferencesEl.Add(miscEl);

                XElement autoDownloadEl = new XElement(AUTODOWNLOAD_EL);
                preferencesEl.Add(autoDownloadEl);

                // Application
                XElement appCheckForUpdatesEl = new XElement(APP_CHECKFORUPDATES_EL);
                appCheckForUpdatesEl.SetValue(preferences.AppCheckForUpdates);
                appEl.Add(appCheckForUpdatesEl);

                XElement themeEl = new XElement(APP_THEME);
                themeEl.SetValue(preferences.Theme);
                appEl.Add(themeEl);

                XElement appShowDonationButtonEl = new XElement(APP_SHOWDONATIONBUTTON_EL);
                appShowDonationButtonEl.SetValue(preferences.AppShowDonationButton);
                appEl.Add(appShowDonationButtonEl);

                XElement appMinimiseToTrayEl = new XElement(APP_MINIMISETOTRAY_EL);
                appMinimiseToTrayEl.SetValue(preferences.AppMinimiseToTray);
                appEl.Add(appMinimiseToTrayEl);

                XElement appTrayPromptShownEl = new XElement(APP_TRAYPROMPTSHOWN_EL);
                appTrayPromptShownEl.SetValue(preferences.AppTrayPromptShown);
                appEl.Add(appTrayPromptShownEl);

                XElement appStartWithOsEl = new XElement(APP_STARTWITHOS_EL);
                appStartWithOsEl.SetValue(preferences.AppStartWithOs);
                appEl.Add(appStartWithOsEl);

                XElement appStartMinimisedEl = new XElement(APP_STARTMINIMISED_EL);
                appStartMinimisedEl.SetValue(preferences.AppStartMinimised);
                appEl.Add(appStartMinimisedEl);

                // Search
                RangeObservableCollection<string> favChannels = preferences.SearchFavouriteChannels;

                if (favChannels != null && favChannels.Count > 0)
                {
                    XElement favChannelsEl = new XElement(SEARCH_FAVCHANNELS_EL);
                    favChannelsEl.SetValue(string.Join(";", preferences.SearchFavouriteChannels));
                    searchEl.Add(favChannelsEl);
                }

                if (!string.IsNullOrWhiteSpace(preferences.SearchChannelName))
                {
                    XElement searchChannelNameEl = new XElement(SEARCH_CHANNELNAME_EL);
                    searchChannelNameEl.SetValue(preferences.SearchChannelName);
                    searchEl.Add(searchChannelNameEl);
                }

                XElement searchVideoTypeEl = new XElement(SEARCH_VIDEOTYPE_EL);
                searchVideoTypeEl.SetValue(preferences.SearchVideoType);
                searchEl.Add(searchVideoTypeEl);

                XElement searchLoadLimitTypeEl = new XElement(SEARCH_LOADLIMITTYPE_EL);
                searchLoadLimitTypeEl.SetValue(preferences.SearchLoadLimitType);
                searchEl.Add(searchLoadLimitTypeEl);

                XElement searchLoadLastDaysEl = new XElement(SEARCH_LOADLASTDAYS_EL);
                searchLoadLastDaysEl.SetValue(preferences.SearchLoadLastDays);
                searchEl.Add(searchLoadLastDaysEl);

                XElement searchLoadLastVodsEl = new XElement(SEARCH_LOADLASTVODS_EL);
                searchLoadLastVodsEl.SetValue(preferences.SearchLoadLastVods);
                searchEl.Add(searchLoadLastVodsEl);

                XElement searchOnStartupEl = new XElement(SEARCH_SEARCHONSTARTUP_EL);
                searchOnStartupEl.SetValue(preferences.SearchOnStartup);
                searchEl.Add(searchOnStartupEl);

                XElement searchDefaultFavouritesEl = new XElement(SEARCH_DEFAULTFAVOURITES_EL);
                searchDefaultFavouritesEl.SetValue(preferences.SearchDefaultFavourites);
                searchEl.Add(searchDefaultFavouritesEl);

                // Download
                if (!string.IsNullOrWhiteSpace(preferences.DownloadTempFolder))
                {
                    XElement downloadTempFolderEl = new XElement(DOWNLOAD_TEMPFOLDER_EL);
                    downloadTempFolderEl.SetValue(preferences.DownloadTempFolder);
                    downloadEl.Add(downloadTempFolderEl);
                }

                if (!string.IsNullOrWhiteSpace(preferences.DownloadFolder))
                {
                    XElement downloadFolderEl = new XElement(DOWNLOAD_FOLDER_EL);
                    downloadFolderEl.SetValue(preferences.DownloadFolder);
                    downloadEl.Add(downloadFolderEl);
                }

                if (!string.IsNullOrWhiteSpace(preferences.DownloadFileName))
                {
                    XElement downloadFileNameEl = new XElement(DOWNLOAD_FILENAME_EL);
                    downloadFileNameEl.SetValue(preferences.DownloadFileName);
                    downloadEl.Add(downloadFileNameEl);
                }

                XElement downloadDefaultQualityEl = new XElement(DOWNLOAD_DEFAULTQUALITY_EL);
                downloadDefaultQualityEl.SetValue(preferences.DownloadDefaultQuality.VerticalResolution);
                downloadEl.Add(downloadDefaultQualityEl);

                XElement downloadSubfoldersForFavEl = new XElement(DOWNLOAD_SUBFOLDERSFORFAV_EL);
                downloadSubfoldersForFavEl.SetValue(preferences.DownloadSubfoldersForFav);
                downloadEl.Add(downloadSubfoldersForFavEl);

                XElement downloadRemoveCompletedEl = new XElement(DOWNLOAD_REMOVECOMPLETED_EL);
                downloadRemoveCompletedEl.SetValue(preferences.DownloadRemoveCompleted);
                downloadEl.Add(downloadRemoveCompletedEl);

                XElement downloadKeepTsOnFailureEl = new XElement(DOWNLOAD_KEEPTSONFAILURE_EL);
                downloadKeepTsOnFailureEl.SetValue(preferences.DownloadKeepTsOnFailure);
                downloadEl.Add(downloadKeepTsOnFailureEl);

                XElement downloadChatRealTimeEl = new XElement(DOWNLOAD_CHATREALTIME_EL);
                downloadChatRealTimeEl.SetValue(preferences.DownloadChatRealTime);
                downloadEl.Add(downloadChatRealTimeEl);

                XElement downloadDisableConversionEl = new XElement(DOWNLOAD_DISABLECONVERSION_EL);
                downloadDisableConversionEl.SetValue(preferences.DownloadDisableConversion);
                downloadEl.Add(downloadDisableConversionEl);

                XElement downloadQuickDownloadEl = new XElement(DOWNLOAD_QUICKDOWNLOAD_EL);
                downloadQuickDownloadEl.SetValue(preferences.DownloadQuickDownload);
                downloadEl.Add(downloadQuickDownloadEl);

                downloadEl.Add(new XElement("ScheduleEnabled", preferences.ScheduleEnabled));
                downloadEl.Add(new XElement("ScheduleStartHour", preferences.ScheduleStartHour));
                downloadEl.Add(new XElement("ScheduleEndHour", preferences.ScheduleEndHour));
                downloadEl.Add(new XElement("ScheduleIncludePaused", preferences.ScheduleIncludePaused));
                downloadEl.Add(new XElement("SchedulePauseAtEnd", preferences.SchedulePauseAtEnd));

                // Auto download
                autoDownloadEl.Add(new XElement(AUTODOWNLOAD_ENABLED_EL, preferences.AutoDownloadEnabled));
                autoDownloadEl.Add(new XElement(AUTODOWNLOAD_INTERVAL_EL, preferences.AutoDownloadInterval));
                autoDownloadEl.Add(new XElement(AUTODOWNLOAD_CHANNELS_EL, preferences.AutoDownloadChannels ?? string.Empty));
                autoDownloadEl.Add(new XElement(AUTODOWNLOAD_CLIPS_EL, preferences.AutoDownloadClips));
                autoDownloadEl.Add(new XElement(AUTODOWNLOAD_CLIPMINVIEWS_EL, preferences.AutoDownloadClipMinViews));

                // Miscellanious
                XElement miscUseExternalPlayerEl = new XElement(MISC_USEEXTERNALPLAYER_EL);
                miscUseExternalPlayerEl.SetValue(preferences.MiscUseExternalPlayer);
                miscEl.Add(miscUseExternalPlayerEl);

                if (!string.IsNullOrWhiteSpace(preferences.MiscExternalPlayer))
                {
                    XElement miscExternalPlayerEl = new XElement(MISC_EXTERNALPLAYER_EL);
                    miscExternalPlayerEl.SetValue(preferences.MiscExternalPlayer);
                    miscEl.Add(miscExternalPlayerEl);
                }

                var maxConnectionEl = new XElement(MAX_CONNECTIONS_EL);
                maxConnectionEl.SetValue(preferences.MaxConnectionCount);
                preferencesEl.Add(maxConnectionEl);

                string appDataFolder = _folderService.GetAppDataFolder();

                FileSystem.CreateDirectory(appDataFolder);

                string configFile = Path.Combine(appDataFolder, CONFIG_FILE);

                doc.Save(configFile);

                _currentPreferences = preferences;

                _eventAggregator.GetEvent<PreferencesSavedEvent>().Publish();
            }
        }

        private Preferences Load()
        {
            lock (_commandLockObject)
            {
                string configFile = Path.Combine(_folderService.GetAppDataFolder(), CONFIG_FILE);

                Preferences preferences = CreateDefault();

                if (File.Exists(configFile))
                {
                    XDocument doc = XDocument.Load(configFile);

                    XElement preferencesEl = doc.Root;

                    if (preferencesEl != null)
                    {
                        XAttribute prefVersionAttr = preferencesEl.Attribute(PREFERENCES_VERSION_ATTR);

                        if (prefVersionAttr != null && Version.TryParse(prefVersionAttr.Value, out Version prefVersion))
                        {
                            preferences.Version = prefVersion;
                        }
                        else
                        {
                            preferences.Version = new Version(1, 0);
                        }

                        XElement appEl = preferencesEl.Element(APP_EL);

                        if (appEl != null)
                        {
                            XElement appCheckForUpdatesEl = appEl.Element(APP_CHECKFORUPDATES_EL);

                            if (appCheckForUpdatesEl != null)
                            {
                                try
                                {
                                    preferences.AppCheckForUpdates = appCheckForUpdatesEl.GetValueAsBool();
                                }
                                catch
                                {
                                    // Value from config file could not be loaded, use default value
                                }
                            }

                            XElement appShowDonationButtonEl = appEl.Element(APP_SHOWDONATIONBUTTON_EL);

                            if (appShowDonationButtonEl != null)
                            {
                                try
                                {
                                    preferences.AppShowDonationButton = appShowDonationButtonEl.GetValueAsBool();
                                }
                                catch
                                {
                                    // Value from config file could not be loaded, use default value
                                }
                            }

                            XElement appMinimiseToTrayEl = appEl.Element(APP_MINIMISETOTRAY_EL);

                            if (appMinimiseToTrayEl != null)
                            {
                                try
                                {
                                    preferences.AppMinimiseToTray = appMinimiseToTrayEl.GetValueAsBool();
                                }
                                catch
                                {
                                    // Value from config file could not be loaded, use default value
                                }
                            }

                            XElement appTrayPromptShownEl = appEl.Element(APP_TRAYPROMPTSHOWN_EL);

                            if (appTrayPromptShownEl != null)
                            {
                                try
                                {
                                    preferences.AppTrayPromptShown = appTrayPromptShownEl.GetValueAsBool();
                                }
                                catch
                                {
                                    // Value from config file could not be loaded, use default value
                                }
                            }

                            XElement appStartWithOsEl = appEl.Element(APP_STARTWITHOS_EL);

                            if (appStartWithOsEl != null)
                            {
                                try
                                {
                                    preferences.AppStartWithOs = appStartWithOsEl.GetValueAsBool();
                                }
                                catch
                                {
                                    // Value from config file could not be loaded, use default value
                                }
                            }

                            XElement appStartMinimisedEl = appEl.Element(APP_STARTMINIMISED_EL);

                            if (appStartMinimisedEl != null)
                            {
                                try
                                {
                                    preferences.AppStartMinimised = appStartMinimisedEl.GetValueAsBool();
                                }
                                catch
                                {
                                    // Value from config file could not be loaded, use default value
                                }
                            }

                            var themeEl = appEl.Element(APP_THEME);
                            if (themeEl != null)
                            {
                                try
                                {
                                    preferences.Theme = themeEl.GetValueAsString();
                                    if (!AvailableThemes.Contains(preferences.Theme))
                                    {
                                        preferences.Theme = "New";
                                    }
                                }
                                catch
                                {
                                    preferences.Theme = "New";
                                }
                            }
                        }

                        var maxConnectionsEl = preferencesEl.Element(MAX_CONNECTIONS_EL);
                        if (maxConnectionsEl != null)
                        {
                            preferences.MaxConnectionCount = maxConnectionsEl.GetValueAsInt();
                        }
                        else
                        {
                            preferences.MaxConnectionCount = 10;
                        }

                        XElement searchEl = preferencesEl.Element(SEARCH_EL);

                        if (searchEl != null)
                        {
                            XElement searchFavChannelsEl = searchEl.Element(SEARCH_FAVCHANNELS_EL);

                            if (searchFavChannelsEl != null)
                            {
                                try
                                {
                                    string favChannelsStr = searchFavChannelsEl.GetValueAsString();

                                    if (!string.IsNullOrWhiteSpace(favChannelsStr))
                                    {
                                        string[] channelList = favChannelsStr.Split(new char[] { ';' },
                                            StringSplitOptions.RemoveEmptyEntries);

                                        if (channelList.Length > 0)
                                        {
                                            preferences.SearchFavouriteChannels.AddRange(channelList);
                                        }
                                    }
                                }
                                catch
                                {
                                    // Value from config file could not be parsed
                                }
                            }

                            XElement searchChannelNameEl = searchEl.Element(SEARCH_CHANNELNAME_EL);

                            if (searchChannelNameEl != null)
                            {
                                try
                                {
                                    preferences.SearchChannelName = searchChannelNameEl.GetValueAsString();
                                }
                                catch
                                {
                                    // Value from config file could not be loaded, use default value
                                }
                            }

                            XElement searchVideoTypeEl = searchEl.Element(SEARCH_VIDEOTYPE_EL);

                            if (searchVideoTypeEl != null)
                            {
                                try
                                {
                                    preferences.SearchVideoType = searchVideoTypeEl.GetValueAsEnum<VideoType>();
                                }
                                catch
                                {
                                    // Value from config file could not be loaded, use default value
                                }
                            }

                            XElement searchLoadLimitTypeEl = searchEl.Element(SEARCH_LOADLIMITTYPE_EL);

                            if (searchLoadLimitTypeEl != null)
                            {
                                try
                                {
                                    preferences.SearchLoadLimitType =
                                        searchLoadLimitTypeEl.GetValueAsEnum<LoadLimitType>();
                                }
                                catch
                                {
                                    // Value from config file could not be loaded, use default value
                                }
                            }

                            XElement searchLoadLastDaysEl = searchEl.Element(SEARCH_LOADLASTDAYS_EL);

                            if (searchLoadLastDaysEl != null)
                            {
                                try
                                {
                                    preferences.SearchLoadLastDays = searchLoadLastDaysEl.GetValueAsInt();
                                }
                                catch
                                {
                                    // Value from config file could not be loaded, use default value
                                }
                            }

                            XElement searchLoadLastVodsEl = searchEl.Element(SEARCH_LOADLASTVODS_EL);

                            if (searchLoadLastVodsEl != null)
                            {
                                try
                                {
                                    preferences.SearchLoadLastVods = searchLoadLastVodsEl.GetValueAsInt();
                                }
                                catch
                                {
                                    // Value from config file could not be loaded, use default value
                                }
                            }

                            XElement searchOnStartupEl = searchEl.Element(SEARCH_SEARCHONSTARTUP_EL);

                            if (searchOnStartupEl != null)
                            {
                                try
                                {
                                    preferences.SearchOnStartup = searchOnStartupEl.GetValueAsBool();
                                }
                                catch
                                {
                                    // Value from config file could not be loaded, use default value
                                }
                            }

                            XElement searchDefaultFavouritesEl = searchEl.Element(SEARCH_DEFAULTFAVOURITES_EL);

                            if (searchDefaultFavouritesEl != null)
                            {
                                try
                                {
                                    preferences.SearchDefaultFavourites = searchDefaultFavouritesEl.GetValueAsBool();
                                }
                                catch
                                {
                                    // Value from config file could not be loaded, use default value
                                }
                            }
                        }

                        XElement downloadEl = preferencesEl.Element(DOWNLOAD_EL);

                        if (downloadEl != null)
                        {
                            XElement downloadTempFolderEl = downloadEl.Element(DOWNLOAD_TEMPFOLDER_EL);

                            if (downloadTempFolderEl != null)
                            {
                                try
                                {
                                    preferences.DownloadTempFolder = downloadTempFolderEl.GetValueAsString();
                                }
                                catch
                                {
                                    // Value from config file could not be loaded, use default value
                                }
                            }

                            XElement downloadFolderEl = downloadEl.Element(DOWNLOAD_FOLDER_EL);

                            if (downloadFolderEl != null)
                            {
                                try
                                {
                                    preferences.DownloadFolder = downloadFolderEl.GetValueAsString();
                                }
                                catch
                                {
                                    // Value from config file could not be loaded, use default value
                                }
                            }

                            XElement downloadFileNameEl = downloadEl.Element(DOWNLOAD_FILENAME_EL);

                            if (downloadFileNameEl != null)
                            {
                                try
                                {
                                    if (preferences.Version.Pad() >= new Version(2, 0, 0, 0))
                                    {
                                        preferences.DownloadFileName = downloadFileNameEl.GetValueAsString();
                                    }
                                }
                                catch
                                {
                                    // Value from config file could not be loaded, use default value
                                }
                            }

                            XElement downloadDefaultQualityEl = downloadEl.Element(DOWNLOAD_DEFAULTQUALITY_EL);

                            if (downloadDefaultQualityEl != null)
                            {
                                try
                                {
                                    preferences.DownloadDefaultQuality = Preferences.DefaultQualities.Find(q =>
                                        q.VerticalResolution == downloadDefaultQualityEl.GetValueAsInt());
                                }
                                catch
                                {
                                    // Value from config file could not be loaded, use default value
                                }
                            }

                            XElement donwloadSubfolderForFavEl = downloadEl.Element(DOWNLOAD_SUBFOLDERSFORFAV_EL);

                            if (donwloadSubfolderForFavEl != null)
                            {
                                try
                                {
                                    preferences.DownloadSubfoldersForFav = donwloadSubfolderForFavEl.GetValueAsBool();
                                }
                                catch
                                {
                                    // Value from config file could not be loaded, use default value
                                }
                            }

                            XElement donwloadRemoveCompletedEl = downloadEl.Element(DOWNLOAD_REMOVECOMPLETED_EL);

                            if (donwloadRemoveCompletedEl != null)
                            {
                                try
                                {
                                    preferences.DownloadRemoveCompleted = donwloadRemoveCompletedEl.GetValueAsBool();
                                }
                                catch
                                {
                                    // Value from config file could not be loaded, use default value
                                }
                            }

                            XElement downloadChatRealTimeEl = downloadEl.Element(DOWNLOAD_CHATREALTIME_EL);

                            if (downloadChatRealTimeEl != null)
                            {
                                try
                                {
                                    preferences.DownloadChatRealTime = downloadChatRealTimeEl.GetValueAsBool();
                                }
                                catch
                                {
                                    // Value from config file could not be loaded, use default value
                                }
                            }

                            XElement downloadKeepTsOnFailureEl = downloadEl.Element(DOWNLOAD_KEEPTSONFAILURE_EL);

                            if (downloadKeepTsOnFailureEl != null)
                            {
                                try
                                {
                                    preferences.DownloadKeepTsOnFailure = downloadKeepTsOnFailureEl.GetValueAsBool();
                                }
                                catch
                                {
                                    // Value from config file could not be loaded, use default value
                                }
                            }

                            XElement donwloadDisableConversionEl = downloadEl.Element(DOWNLOAD_DISABLECONVERSION_EL);

                            if (donwloadDisableConversionEl != null)
                            {
                                try
                                {
                                    preferences.DownloadDisableConversion =
                                        donwloadDisableConversionEl.GetValueAsBool();
                                }
                                catch
                                {
                                    // Value from config file could not be loaded, use default value
                                }
                            }

                            XElement scheduleEnabledEl = downloadEl.Element("ScheduleEnabled");

                            if (scheduleEnabledEl != null)
                            {
                                try
                                {
                                    preferences.ScheduleEnabled = scheduleEnabledEl.GetValueAsBool();
                                }
                                catch
                                {
                                    // Value from config file could not be loaded, use default value
                                }
                            }

                            XElement scheduleStartHourEl = downloadEl.Element("ScheduleStartHour");

                            if (scheduleStartHourEl != null)
                            {
                                try
                                {
                                    preferences.ScheduleStartHour = scheduleStartHourEl.GetValueAsInt();
                                }
                                catch
                                {
                                    // Value from config file could not be loaded, use default value
                                }
                            }

                            XElement scheduleEndHourEl = downloadEl.Element("ScheduleEndHour");

                            if (scheduleEndHourEl != null)
                            {
                                try
                                {
                                    preferences.ScheduleEndHour = scheduleEndHourEl.GetValueAsInt();
                                }
                                catch
                                {
                                    // Value from config file could not be loaded, use default value
                                }
                            }

                            XElement scheduleIncludePausedEl = downloadEl.Element("ScheduleIncludePaused");

                            if (scheduleIncludePausedEl != null)
                            {
                                try
                                {
                                    preferences.ScheduleIncludePaused = scheduleIncludePausedEl.GetValueAsBool();
                                }
                                catch
                                {
                                    // Value from config file could not be loaded, use default value
                                }
                            }

                            XElement schedulePauseAtEndEl = downloadEl.Element("SchedulePauseAtEnd");

                            if (schedulePauseAtEndEl != null)
                            {
                                try
                                {
                                    preferences.SchedulePauseAtEnd = schedulePauseAtEndEl.GetValueAsBool();
                                }
                                catch
                                {
                                    // Value from config file could not be loaded, use default value
                                }
                            }

                            XElement downloadQuickDownloadEl = downloadEl.Element(DOWNLOAD_QUICKDOWNLOAD_EL);

                            if (downloadQuickDownloadEl != null)
                            {
                                try
                                {
                                    preferences.DownloadQuickDownload = downloadQuickDownloadEl.GetValueAsBool();
                                }
                                catch
                                {
                                    // Value from config file could not be loaded, use default value
                                }
                            }
                        }

                        XElement autoDownloadEl = preferencesEl.Element(AUTODOWNLOAD_EL);

                        if (autoDownloadEl != null)
                        {
                            // each value on its own so one bad entry keeps the others; a bad value keeps the default
                            try { preferences.AutoDownloadEnabled = autoDownloadEl.Element(AUTODOWNLOAD_ENABLED_EL).GetValueAsBool(); } catch { }
                            try { preferences.AutoDownloadInterval = autoDownloadEl.Element(AUTODOWNLOAD_INTERVAL_EL).GetValueAsInt(); } catch { }
                            try { preferences.AutoDownloadChannels = autoDownloadEl.Element(AUTODOWNLOAD_CHANNELS_EL).GetValueAsString(); } catch { }
                            try { preferences.AutoDownloadClips = autoDownloadEl.Element(AUTODOWNLOAD_CLIPS_EL).GetValueAsBool(); } catch { }
                            try { preferences.AutoDownloadClipMinViews = autoDownloadEl.Element(AUTODOWNLOAD_CLIPMINVIEWS_EL).GetValueAsInt(); } catch { }
                        }

                        XElement miscEl = preferencesEl.Element(MISC_EL);

                        if (miscEl != null)
                        {
                            XElement miscUseExternalPlayerEl = miscEl.Element(MISC_USEEXTERNALPLAYER_EL);

                            if (miscUseExternalPlayerEl != null)
                            {
                                try
                                {
                                    preferences.MiscUseExternalPlayer = miscUseExternalPlayerEl.GetValueAsBool();
                                }
                                catch
                                {
                                    // Value from config file could not be loaded, use default value
                                }
                            }

                            XElement miscExternalPlayerEl = miscEl.Element(MISC_EXTERNALPLAYER_EL);

                            if (miscExternalPlayerEl != null)
                            {
                                try
                                {
                                    preferences.MiscExternalPlayer = miscExternalPlayerEl.GetValueAsString();
                                }
                                catch
                                {
                                    // Value from config file could not be loaded, use default value
                                }
                            }
                        }
                    }
                }

                return preferences;
            }
        }

        public Preferences CreateDefault()
        {
            Preferences preferences = new Preferences()
            {
                Version = _tlVersion,
                AppCheckForUpdates = true,
                AppShowDonationButton = true,
                AppMinimiseToTray = false,
                AppTrayPromptShown = false,
                AppStartWithOs = false,
                AppStartMinimised = false,
                SearchChannelName = null,
                SearchVideoType = VideoType.Broadcast,
                SearchLoadLimitType = LoadLimitType.Timespan,
                SearchLoadLastDays = 10,
                SearchLoadLastVods = 10,
                SearchOnStartup = false,
                SearchDefaultFavourites = false,
                DownloadTempFolder = _folderService.GetTempFolder(),
                DownloadFolder = _folderService.GetDownloadFolder(),
                DownloadFileName = FilenameWildcards.YEAR + FilenameWildcards.MONTH + FilenameWildcards.DAY + "_" +
                                   FilenameWildcards.CHANNEL + "_" + FilenameWildcards.ID,
                DownloadDefaultQuality = Preferences.DefaultQualities.First(),
                DownloadRemoveCompleted = false,
                DownloadKeepTsOnFailure = true,
                DownloadDisableConversion = false,
                DownloadQuickDownload = false,
                ScheduleEnabled = false,
                ScheduleStartHour = 1,
                ScheduleEndHour = 7,
                ScheduleIncludePaused = true,
                SchedulePauseAtEnd = true,
                AutoDownloadEnabled = false,
                AutoDownloadInterval = 15,
                AutoDownloadChannels = null,
                AutoDownloadClips = false,
                AutoDownloadClipMinViews = 100,
                MiscUseExternalPlayer = false,
                MiscExternalPlayer = null,
                MaxConnectionCount = 10,
                Theme = "New"
            };

            return preferences;
        }

        #endregion Methods
    }
}