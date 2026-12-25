using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows.Input;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Input;
using TwitchLeecher.Core;
using TwitchLeecher.Core.Enums;
using TwitchLeecher.Core.Events;
using TwitchLeecher.Core.Models;
using TwitchLeecher.Gui.Interfaces;
using TwitchLeecher.Gui.Types;
using TwitchLeecher.Services.Interfaces;
using TwitchLeecher.Shared.Commands;
using TwitchLeecher.Shared.Events;

namespace TwitchLeecher.Gui.ViewModels
{
    public partial class SearchResultViewModel : ViewModelBase, INavigationState
    {
        #region Fields

        private readonly IEventAggregator _eventAggregator;
        private readonly IApiService _apiService;
        private readonly IDialogService _dialogService;
        private readonly INavigationService _navigationService;
        private readonly IPreferencesService _preferencesService;
        private readonly ISearchService _searchService;
        private readonly IFilenameService _filenameService;
        private readonly IDownloadService _downloadService;
        private readonly INotificationService _notificationService;

        private readonly object _commandLockObject;

        private ICommand _viewCommand;
        private ICommand _showMoreCommand;
        private ICommand _downloadCommand;
        private ICommand _seachCommand;

        private bool _isAuthenticatedSubOnly;

        // the search these results came from; SearchService resets its LastSearchParams when preferences are saved
        private SearchParameters _resultParams;
        private string _channelDisplayName;
        private Bitmap _channelAvatar;

        private bool _hideDownloaded;
        private bool _statusRefreshPending;

        // default save path per video id, so badges don't rebuild filenames on every queue change
        private readonly Dictionary<string, string> _defaultPaths = new Dictionary<string, string>();
        private int _sortIndex;
        private bool _isListView;
        private List<TwitchVideo> _displayed = new List<TwitchVideo>();

        // Every card on the page loads its thumbnail and sub-only check, on screen or not, so show one page at a time.
        private const int PAGE_SIZE = 60;
        private readonly ObservableCollection<TwitchVideo> _shown = new ObservableCollection<TwitchVideo>();
        private List<TwitchVideo> _hookedVideos = new List<TwitchVideo>();
        private ObservableCollection<TwitchVideo> _hookedCollection;

        // estimated bytes per video id; 0 = unknown, missing = not fetched yet
        private readonly Dictionary<string, long> _estimatedBytes = new Dictionary<string, long>();

        #endregion Fields

        #region Constructors

        public SearchResultViewModel(
            IEventAggregator eventAggregator,
            IApiService apiService,
            IAuthService authService,
            IDialogService dialogService,
            INavigationService navigationService,
            IPreferencesService preferencesService,
            ISearchService searchService,
            IFilenameService filenameService,
            IDownloadService downloadService,
            INotificationService notificationService)
        {
            _eventAggregator = eventAggregator;
            _apiService = apiService;
            _dialogService = dialogService;
            _navigationService = navigationService;
            _preferencesService = preferencesService;
            _searchService = searchService;
            _filenameService = filenameService;
            _downloadService = downloadService;
            _notificationService = notificationService;

            _searchService.PropertyChanged += SearchService_PropertyChanged;

            _commandLockObject = new object();

            _eventAggregator.GetEvent<SubOnlyAuthChangedEvent>().Subscribe(SubOnlyAuthChanged);

            _isAuthenticatedSubOnly = authService.IsAuthenticatedSubOnly;

            // favourites may be edited in Settings while this page is kept alive
            _eventAggregator.GetEvent<PreferencesSavedEvent>().Subscribe(() => FirePropertyChanged(nameof(IsFavourite)));

            _resultParams = _searchService.LastSearchParams;
            LoadChannelHeader();

            // queue changes may come from a background thread (e.g. automatic downloads)
            // queue changes may come from a background thread (e.g. automatic downloads); a finished download
            // changes state without leaving the list, so watch each item's state too
            _downloadService.Downloads.CollectionChanged += Downloads_CollectionChanged;

            foreach (TwitchVideoDownload download in _downloadService.Downloads)
            {
                download.PropertyChanged += Download_PropertyChanged;
            }

            // folder or filename settings may have changed
            _eventAggregator.GetEvent<PreferencesSavedEvent>().Subscribe(() =>
            {
                _defaultPaths.Clear();
                RequestStatusRefresh();
            });

            HookVideos();
        }

        #endregion Constructors

        #region Properties

        public Vector ScrollPosition { get; set; }

        public ObservableCollection<TwitchVideo> Videos
        {
            get { return _searchService.Videos; }
        }

        // Search summary bar: "somestreamer" + "Broadcasts · last 10 · 10 results"
        public string SearchTitle
        {
            get
            {
                SearchParameters p = _resultParams;

                switch (p.SearchType)
                {
                    case SearchType.Urls: return "Video URLs";
                    case SearchType.Ids: return "Video IDs";
                    case SearchType.Favorites: return "Favourites";
                    default: return _channelDisplayName ?? p.Channel;
                }
            }
        }

        // Channel header: avatar and favourite star, channel searches only
        public bool IsChannelSearch => _resultParams.SearchType == SearchType.Channel;

        public Bitmap ChannelAvatar
        {
            get => _channelAvatar;
            private set => SetProperty(ref _channelAvatar, value, nameof(ChannelAvatar));
        }

        public bool IsFavourite =>
            IsChannelSearch
            && _preferencesService.CurrentPreferences.SearchFavouriteChannels.Any(c =>
                c.Equals(_resultParams.Channel, StringComparison.OrdinalIgnoreCase));

        public string SearchSummary
        {
            get
            {
                SearchParameters p = _resultParams;
                List<string> parts = new List<string>();

                if (p.SearchType == SearchType.Channel || p.SearchType == SearchType.Favorites)
                {
                    parts.Add(p.VideoType switch
                    {
                        VideoType.Highlight => "Highlights",
                        VideoType.Upload => "Uploads",
                        VideoType.Clip => "Clips",
                        _ => "Broadcasts"
                    });

                    parts.Add(p.LoadLimitType switch
                    {
                        LoadLimitType.LastVods => "last " + p.LoadLastVods,
                        LoadLimitType.OnlyToday => "today",
                        _ => p.LoadFrom?.ToString("d MMM") + " – " + p.LoadTo?.ToString("d MMM")
                    });
                }

                int count = Videos?.Count ?? 0;
                string results = count == 1 ? "1 result" : count + " results";
                int hidden = count - _displayed.Count;

                parts.Add(hidden > 0 ? results + " (" + hidden + " hidden)" : results);

                return string.Join(" · ", parts);
            }
        }

        public bool HideDownloaded
        {
            get { return _hideDownloaded; }
            set
            {
                if (SetProperty(ref _hideDownloaded, value))
                {
                    RefreshDisplayed();
                }
            }
        }

        // 0 newest, 1 oldest, 2 longest, 3 most viewed (order of the dropdown items)
        public int SortIndex
        {
            get { return _sortIndex; }
            set
            {
                if (SetProperty(ref _sortIndex, value))
                {
                    RefreshDisplayed();
                }
            }
        }

        public bool IsListView
        {
            get { return _isListView; }
            set
            {
                if (SetProperty(ref _isListView, value))
                {
                    FirePropertyChanged(nameof(GridVideos));
                    FirePropertyChanged(nameof(ListVideos));
                }
            }
        }

        // only the visible layout gets items, so the hidden one never builds cards or loads thumbnails
        public ObservableCollection<TwitchVideo> GridVideos => _isListView ? null : _shown;

        public ObservableCollection<TwitchVideo> ListVideos => _isListView ? _shown : null;

        public bool HasMore => _shown.Count < _displayed.Count;

        public string ShowMoreText => "Show more (" + (_displayed.Count - _shown.Count) + " left)";

        public ICommand ShowMoreCommand => _showMoreCommand ??= new DelegateCommand(() => ShowUpTo(_shown.Count + PAGE_SIZE));

        public bool AllSelected
        {
            get
            {
                List<TwitchVideo> selectable = _displayed.Where(v => !v.Live).ToList();
                return selectable.Count > 0 && selectable.All(v => v.IsSelected);
            }
            set
            {
                foreach (TwitchVideo video in _displayed.Where(v => !v.Live))
                {
                    video.IsSelected = value;
                }
            }
        }

        // same filter as DownloadSelected, so the count matches what the button queues
        private List<TwitchVideo> Selected => Videos?.Where(v => v.IsSelected && !v.Live).ToList() ?? new List<TwitchVideo>();

        public bool HasSelection => Selected.Count > 0;

        public string SelectionSummary
        {
            get
            {
                List<TwitchVideo> selected = Selected;
                string summary = selected.Count + " selected";
                long known = selected.Sum(v => _estimatedBytes.TryGetValue(v.Id, out long b) ? b : 0);

                if (known <= 0)
                {
                    return summary;
                }

                bool allKnown = selected.All(v => _estimatedBytes.TryGetValue(v.Id, out long b) && b > 0);
                double gb = known / 1024.0 / 1024.0 / 1024.0;
                string size = gb >= 1 ? gb.ToString("0.0") + " GB" : (known / 1024.0 / 1024.0).ToString("0") + " MB";

                return summary + " · ~" + size + (allKnown ? "" : " + unknown");
            }
        }

        public string DownloadSelectedLabel
        {
            get
            {
                int count = Selected.Count;
                return count == 1 ? "Download 1 video" : "Download " + count + " videos";
            }
        }

        public ICommand ViewCommand
        {
            get
            {
                if (_viewCommand == null)
                {
                    _viewCommand = new DelegateCommand<string>(ViewVideo);
                }

                return _viewCommand;
            }
        }

        public ICommand DownloadCommand
        {
            get
            {
                if (_downloadCommand == null)
                {
                    _downloadCommand = new DelegateCommand<string>(DownloadVideo);
                }

                return _downloadCommand;
            }
        }

        public ICommand SeachCommnad
        {
            get
            {
                if (_seachCommand == null)
                {
                    _seachCommand = new DelegateCommand(ShowSearch);
                }

                return _seachCommand;
            }
        }

        #endregion Properties

        #region Methods

        private void SubOnlyAuthChanged(bool isAuthenticatedSubOnly)
        {
            _isAuthenticatedSubOnly = isAuthenticatedSubOnly;
        }

        private void ViewVideo(string id)
        {
            try
            {
                lock (_commandLockObject)
                {
                    if (!string.IsNullOrWhiteSpace(id))
                    {
                        TwitchVideo video = Videos.Where(v => v.Id == id).FirstOrDefault();

                        if (video != null && video.Url != null && video.Url.IsAbsoluteUri)
                        {
                            StartVideoStream(video);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _dialogService.ShowAndLogException(ex);
            }
        }

        private void StartVideoStream(TwitchVideo video)
        {
            try
            {
                // Do not execute any string as command
                if (!video.Url.ToString().StartsWith("https://")) {
                    throw new Exception("Unsupported video URL");
                }

                // always the browser: a video player can't open a Twitch page
                _dialogService.OpenInBrowser(video.Url.ToString());
            }
            catch (Exception ex)
            {
                _dialogService.ShowAndLogException(ex);
            }
        }

        private void DownloadVideo(string id)
        {
            try
            {
                lock (_commandLockObject)
                {
                    if (!string.IsNullOrWhiteSpace(id))
                    {
                        TwitchVideo video = Videos.Where(v => v.Id == id).FirstOrDefault();

                        if (video != null)
                        {
                            DownloadParameters downloadParams = CreateDownloadParams(video, out string problem);

                            if (downloadParams == null)
                            {
                                _dialogService.ShowMessageBox(problem, "Download", MessageBoxButton.OK,
                                    MessageBoxImage.Exclamation);
                                return;
                            }

                            if (_preferencesService.CurrentPreferences.DownloadQuickDownload)
                            {
                                // #96: skip the dialog and queue with the default settings
                                string notQueued = TryEnqueue(downloadParams);
                                _notificationService.ShowNotification(notQueued ?? "Download added");
                            }
                            else
                            {
                                _navigationService.ShowDownload(downloadParams);
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _dialogService.ShowAndLogException(ex);
            }
        }

        // Network calls only, no UI: also runs on a background thread for "Download Selected".
        private DownloadParameters CreateDownloadParams(TwitchVideo video, out string problem)
        {
            Dictionary<TwitchVideoQuality, string> playlistInfo;

            if (video.IsClip)
            {
                playlistInfo = _apiService.GetClipQualities(video.Id);
            }
            else
            {
                TwitchVideoAuthInfo vodAuthInfo = _apiService.GetVodAuthInfo(video.Id);

                if (!vodAuthInfo.Privileged && vodAuthInfo.SubOnly)
                {
                    problem = _isAuthenticatedSubOnly
                        ? "This video is sub-only but you are not subscribed to the channel!"
                        : "This video is sub-only! You need to enable sub-only video download support first!";
                    return null;
                }

                playlistInfo = _apiService.GetPlaylistInfo(video.Id, vodAuthInfo);
            }

            List<TwitchVideoQuality> qualities = playlistInfo.Keys.OrderBy(q => q).ToList();

            Preferences currentPrefs = _preferencesService.CurrentPreferences.Clone();

            TwitchVideoQuality selectedQuality = GetSelectedQuality(qualities, currentPrefs.DownloadDefaultQuality);

            (string folder, string filename, bool disableConversion) = GetDefaultTarget(video, currentPrefs, selectedQuality);

            DownloadParameters downloadParams = new DownloadParameters(video, qualities,
                selectedQuality, folder, filename, disableConversion);

            if (video.StartTime.HasValue)
            {
                downloadParams.CropStartTime = video.StartTime.Value;
            }

            problem = null;
            return downloadParams;
        }

        // Where quick download / Download Selected would save this video
        private (string folder, string filename, bool disableConversion) GetDefaultTarget(TwitchVideo video,
            Preferences prefs, TwitchVideoQuality quality)
        {
            string folder = prefs.DownloadSubfoldersForFav &&
                            _preferencesService.IsChannelInFavourites(video.Channel)
                ? Path.Combine(prefs.DownloadFolder, video.Channel)
                : prefs.DownloadFolder;

            // clips are always a ready-made mp4
            bool disableConversion = prefs.DownloadDisableConversion && !video.IsClip;

            string filename = _filenameService.SubstituteWildcards(prefs.DownloadFileName, video, quality);
            filename = _filenameService.EnsureExtension(filename, disableConversion);

            return (folder, filename, disableConversion);
        }

        private void Downloads_CollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            foreach (TwitchVideoDownload download in e.NewItems?.OfType<TwitchVideoDownload>() ?? Enumerable.Empty<TwitchVideoDownload>())
            {
                download.PropertyChanged += Download_PropertyChanged;
            }

            foreach (TwitchVideoDownload download in e.OldItems?.OfType<TwitchVideoDownload>() ?? Enumerable.Empty<TwitchVideoDownload>())
            {
                download.PropertyChanged -= Download_PropertyChanged;
            }

            RequestStatusRefresh();
        }

        private void Download_PropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(TwitchVideoDownload.DownloadState))
            {
                RequestStatusRefresh();
            }
        }

        // many queue events in a row (Download Selected, a watched-search check) cause one refresh, not one each
        private void RequestStatusRefresh()
        {
            if (_statusRefreshPending)
            {
                return;
            }

            _statusRefreshPending = true;
            Dispatcher.UIThread.Post(() =>
            {
                _statusRefreshPending = false;
                RefreshStatusesAndList();
            }, DispatcherPriority.Background);
        }

        private static bool FileExists(Dictionary<string, HashSet<string>> folderFiles, string path)
        {
            string folder = Path.GetDirectoryName(path) ?? string.Empty;

            if (!folderFiles.TryGetValue(folder, out HashSet<string> files))
            {
                files = Directory.Exists(folder)
                    ? new HashSet<string>(Directory.EnumerateFiles(folder), StringComparer.OrdinalIgnoreCase)
                    : new HashSet<string>();
                folderFiles[folder] = files;
            }

            return files.Contains(path);
        }

        private string DefaultPathOf(TwitchVideo video, Preferences prefs, TwitchVideoQuality quality)
        {
            (string folder, string filename, _) = GetDefaultTarget(video, prefs, quality);
            return Path.Combine(folder, filename);
        }

        private void RefreshStatusesAndList()
        {
            // only rebuild the cards when the hidden set changed, a rebuild loses the scroll position
            if (RefreshStatuses() && _hideDownloaded)
            {
                RefreshDisplayed();
            }
        }

        // Sets the QUEUED and DOWNLOADED badges; true when any DOWNLOADED badge changed
        private bool RefreshStatuses()
        {
            bool downloadedChanged = false;

            try
            {
                Preferences prefs = _preferencesService.CurrentPreferences;

                List<TwitchVideoDownload> active = _downloadService.Downloads
                    .Where(d => d.DownloadState == DownloadState.Queued || d.DownloadState == DownloadState.Paused ||
                                d.DownloadState == DownloadState.Downloading)
                    .ToList();
                HashSet<string> queuedIds = active.Select(d => d.DownloadParams.Video.Id).ToHashSet();
                HashSet<string> queuedPaths = active.Select(d => d.DownloadParams.FullPath)
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);

                // shortcut: only finds files saved under the default folder/filename, and not at all when the
                // filename uses {res} (the quality is unknown until the playlist is fetched); upgrade by keeping
                // a record of finished downloads by video id if renamed files should count too
                bool canGuessPath = !string.IsNullOrWhiteSpace(prefs.DownloadFileName) &&
                                    !prefs.DownloadFileName.Contains(FilenameWildcards.RES);
                TwitchVideoQuality anyQuality = new TwitchVideoQuality("chunked", "Source");

                // one directory listing per folder instead of a File.Exists per result
                Dictionary<string, HashSet<string>> folderFiles = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);

                foreach (TwitchVideo video in Videos ?? new ObservableCollection<TwitchVideo>())
                {
                    string path = null;

                    if (canGuessPath && !_defaultPaths.TryGetValue(video.Id, out path))
                    {
                        path = DefaultPathOf(video, prefs, anyQuality);
                        _defaultPaths[video.Id] = path;
                    }

                    bool downloaded = path != null && FileExists(folderFiles, path);
                    downloadedChanged |= downloaded != video.IsDownloaded;
                    video.IsDownloaded = downloaded;
                    video.IsQueued = !video.IsDownloaded &&
                                     (queuedIds.Contains(video.Id) || (path != null && queuedPaths.Contains(path)));
                }
            }
            catch (Exception ex)
            {
                _dialogService.ShowAndLogException(ex);
            }

            return downloadedChanged;
        }

        private void ShowUpTo(int count)
        {
            foreach (TwitchVideo video in _displayed.Take(count).Skip(_shown.Count).ToList())
            {
                _shown.Add(video);
            }

            FirePropertyChanged(nameof(HasMore));
            FirePropertyChanged(nameof(ShowMoreText));
        }

        private void RefreshDisplayed()
        {
            IEnumerable<TwitchVideo> videos = Videos ?? Enumerable.Empty<TwitchVideo>();

            if (_hideDownloaded)
            {
                videos = videos.Where(v => !v.IsDownloaded);
            }

            videos = _sortIndex switch
            {
                1 => videos.OrderBy(v => v.RecordedDate),
                2 => videos.OrderByDescending(v => v.Length),
                3 => videos.OrderByDescending(v => v.Views),
                _ => videos.OrderByDescending(v => v.RecordedDate)
            };

            _displayed = videos.ToList();

            // a refresh of the same results (sorting, a finished download) keeps the pages already opened
            int count = Math.Max(PAGE_SIZE, _shown.Count);
            _shown.Clear();
            ShowUpTo(count);

            FirePropertyChanged(nameof(SearchTitle));
            FirePropertyChanged(nameof(SearchSummary));
            FireSelectionChanged();
        }

        private async void LoadChannelHeader()
        {
            SearchParameters p = _resultParams;

            _channelDisplayName = null;
            ChannelAvatar = null;
            FirePropertyChanged(nameof(IsChannelSearch));
            FirePropertyChanged(nameof(IsFavourite));

            if (p.SearchType != SearchType.Channel || string.IsNullOrWhiteSpace(p.Channel))
            {
                return;
            }

            try
            {
                var info = await Task.Run(() => _apiService.GetChannelInfo(p.Channel));

                // a newer search may have finished meanwhile
                if (info == null || p != _resultParams)
                {
                    return;
                }

                _channelDisplayName = info.Value.DisplayName;
                FirePropertyChanged(nameof(SearchTitle));

                if (Uri.TryCreate(info.Value.ProfileImageUrl, UriKind.Absolute, out Uri avatarUrl))
                {
                    Bitmap avatar = await ImageHelper.LoadFromWeb(avatarUrl);

                    if (p == _resultParams)
                    {
                        ChannelAvatar = avatar;
                    }
                }
            }
            catch (Exception ex)
            {
                // the header is cosmetic, the results stay usable without it
                Console.WriteLine($"Could not load channel header for '{p.Channel}': {ex.Message}");
            }
        }

        [RelayCommand]
        private void ToggleFavourite()
        {
            try
            {
                lock (_commandLockObject)
                {
                    Preferences prefs = _preferencesService.CurrentPreferences;
                    string existing = prefs.SearchFavouriteChannels.FirstOrDefault(c =>
                        c.Equals(_resultParams.Channel, StringComparison.OrdinalIgnoreCase));

                    if (existing != null)
                    {
                        prefs.SearchFavouriteChannels.Remove(existing);
                    }
                    else
                    {
                        prefs.SearchFavouriteChannels.Add(_resultParams.Channel);
                    }

                    _preferencesService.Save(prefs);
                    _notificationService.ShowNotification(existing != null ? "Removed from favourites" : "Added to favourites");
                    FirePropertyChanged(nameof(IsFavourite));
                }
            }
            catch (Exception ex)
            {
                _dialogService.ShowAndLogException(ex);
            }
        }

        private void FireSelectionChanged()
        {
            FirePropertyChanged(nameof(AllSelected));
            FirePropertyChanged(nameof(HasSelection));
            FirePropertyChanged(nameof(SelectionSummary));
            FirePropertyChanged(nameof(DownloadSelectedLabel));
        }

        // Follows ticks on every result, for the footer and the size estimate
        private void HookVideos()
        {
            _defaultPaths.Clear();

            foreach (TwitchVideo video in _hookedVideos)
            {
                video.PropertyChanged -= Video_PropertyChanged;
            }

            if (_hookedCollection != null)
            {
                _hookedCollection.CollectionChanged -= Videos_CollectionChanged;
            }

            _hookedCollection = Videos;
            _hookedVideos = Videos?.ToList() ?? new List<TwitchVideo>();

            foreach (TwitchVideo video in _hookedVideos)
            {
                video.PropertyChanged += Video_PropertyChanged;
            }

            if (_hookedCollection != null)
            {
                _hookedCollection.CollectionChanged += Videos_CollectionChanged;
            }

            _shown.Clear();
            RefreshStatuses();
            RefreshDisplayed();
        }

        // shortcut: fetches the playlist (2 API calls) for every ticked video to learn its bitrate, so "Select all"
        // on a big search makes many requests; upgrade by estimating from a fixed bitrate per default quality
        private void EstimateSize(TwitchVideo video)
        {
            if (_estimatedBytes.ContainsKey(video.Id))
            {
                return;
            }

            _estimatedBytes[video.Id] = 0;

            Task.Run(() =>
            {
                DownloadParameters p = CreateDownloadParams(video, out _);
                long bandwidth = p?.SelectedQuality?.Bandwidth ?? 0;
                return (long)(bandwidth / 8.0 * video.Length.TotalSeconds);
            }).ContinueWith(task =>
            {
                // failures (sub-only, network) just stay unknown
                _estimatedBytes[video.Id] = task.IsCompletedSuccessfully ? task.Result : 0;
                FirePropertyChanged(nameof(SelectionSummary));
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        public override void OnBeforeShown()
        {
            base.OnBeforeShown();
            RefreshStatusesAndList();
        }

        // Same checks as the download dialog, minus the questions: never overwrites. Returns why it was skipped, or null.
        private string TryEnqueue(DownloadParameters downloadParams)
        {
            downloadParams.Validate();

            if (downloadParams.HasErrors)
            {
                return "Invalid download settings, check Settings > Download";
            }

            if (_downloadService.IsFileNameUsed(downloadParams.FullPath))
            {
                return "Already in the download queue";
            }

            if (File.Exists(downloadParams.FullPath))
            {
                return "File already exists";
            }

            _downloadService.Enqueue(downloadParams);
            return null;
        }

        [RelayCommand]
        private void ShowGrid() => IsListView = false;

        [RelayCommand]
        private void ShowList() => IsListView = true;

        [RelayCommand]
        private async Task DownloadSelected()
        {
            try
            {
                List<TwitchVideo> selected = Videos.Where(v => v.IsSelected && !v.Live).ToList();

                if (selected.Count == 0)
                {
                    _notificationService.ShowNotification("Tick the videos you want first");
                    return;
                }

                _dialogService.SetBusy();

                int added = 0;
                List<string> skipped = new List<string>();

                foreach (TwitchVideo video in selected)
                {
                    // API calls off the UI thread so the window stays responsive for long selections
                    (DownloadParameters downloadParams, string problem) = await Task.Run(() =>
                    {
                        DownloadParameters p = CreateDownloadParams(video, out string reason);
                        return (p, reason);
                    });

                    string notQueued = downloadParams == null ? problem : TryEnqueue(downloadParams);

                    if (notQueued == null)
                    {
                        added++;
                        video.IsSelected = false;
                    }
                    else
                    {
                        skipped.Add(video.Title + ": " + notQueued);
                    }
                }

                if (skipped.Count == 0)
                {
                    _notificationService.ShowNotification(added + " download(s) added");
                }
                else
                {
                    await _dialogService.ShowMessageBox(
                        added + " download(s) added. Skipped (still ticked):" + Environment.NewLine +
                        string.Join(Environment.NewLine, skipped),
                        "Download Selected", MessageBoxButton.OK, MessageBoxImage.Exclamation);
                }
            }
            catch (Exception ex)
            {
                _dialogService.ShowAndLogException(ex);
            }
        }

        private TwitchVideoQuality GetSelectedQuality(List<TwitchVideoQuality> qualities, DefaultQuality defaultQuality)
        {
            TwitchVideoQuality sourceQuality = qualities.Find(q => q.IsSource);

            if (sourceQuality == null)
            {
                sourceQuality = qualities[0];
            }

            if (defaultQuality.IsSource)
            {
                return sourceQuality;
            }

            if (defaultQuality.IsAudioOnly)
            {
                TwitchVideoQuality audioOnlyQuality = qualities.FirstOrDefault(q => q.IsAudioOnly);

                if (audioOnlyQuality != null)
                {
                    return audioOnlyQuality;
                }
                else
                {
                    return sourceQuality;
                }
            }

            IEnumerable<TwitchVideoQuality> visualQualities = qualities.Where(q => !q.IsAudioOnly);

            int defaultRes = defaultQuality.VerticalResolution;

            TwitchVideoQuality selectedQuality = null;

            foreach (TwitchVideoQuality quality in visualQualities)
            {
                if (quality.VerticalResolution <= defaultRes && (selectedQuality == null ||
                                                                 selectedQuality.VerticalResolution <
                                                                 quality.VerticalResolution))
                {
                    selectedQuality = quality;
                }
            }

            if (selectedQuality != null)
            {
                return selectedQuality;
            }

            foreach (TwitchVideoQuality quality in visualQualities)
            {
                if (quality.VerticalResolution >= defaultRes && (selectedQuality == null ||
                                                                 selectedQuality.VerticalResolution >
                                                                 quality.VerticalResolution))
                {
                    selectedQuality = quality;
                }
            }

            if (selectedQuality != null)
            {
                return selectedQuality;
            }

            return sourceQuality;
        }

        public void ShowSearch()
        {
            try
            {
                lock (_commandLockObject)
                {
                    _navigationService.ShowSearch();
                }
            }
            catch (Exception ex)
            {
                _dialogService.ShowAndLogException(ex);
            }
        }

        protected override List<MenuCommand> BuildMenu()
        {
            List<MenuCommand> menuCommands = base.BuildMenu();

            if (menuCommands == null)
            {
                menuCommands = new List<MenuCommand>();
            }

            menuCommands.Add(new MenuCommand(SeachCommnad, "New Search", "fa-solid fa-magnifying-glass"));
            menuCommands.Add(new MenuCommand(DownloadSelectedCommand, "Download Selected", "fa-solid fa-list-check", 190));

            return menuCommands;
        }

        #endregion Methods

        #region EventHandlers

        private void SearchService_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            string propertyName = e.PropertyName;

            FirePropertyChanged(propertyName);

            if (propertyName.Equals(nameof(Videos)))
            {
                _resultParams = _searchService.LastSearchParams;
                LoadChannelHeader();
                ScrollPosition = Vector.Zero;
                HookVideos();
            }
        }

        private void Videos_CollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            HookVideos();
        }

        private void Video_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(TwitchVideo.IsSelected))
            {
                TwitchVideo video = (TwitchVideo)sender;

                if (video.IsSelected && !video.Live)
                {
                    EstimateSize(video);
                }

                FireSelectionChanged();
            }
        }

        #endregion EventHandlers
    }
}