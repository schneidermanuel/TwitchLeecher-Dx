using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using TwitchLeecher.Core.Constants;
using TwitchLeecher.Core.Models;
using TwitchLeecher.Gui.Interfaces;
using TwitchLeecher.Gui.Types;
using TwitchLeecher.Gui.ViewModels;
using TwitchLeecher.Services.Interfaces;
using TwitchLeecher.Shared.Communication;

namespace TwitchLeecher.Gui.Views
{
    public partial class MainWindow : Window
    {
        #region Fields

        private readonly IDialogService _dialogService;
        private readonly IRuntimeDataService _runtimeDataService;
        private readonly IPreferencesService _preferencesService;
        private readonly IDownloadService _downloadService;
        private readonly NamedPipeManager _namedPipeManager;
        private readonly MainWindowVM _viewModel;

        private bool _started;
        private bool _shown;

        private bool _trayPromptOpen;
        private bool _exitPromptOpen;
        private bool _exitConfirmed;

        #endregion Fields

        #region Constructors

        public MainWindow(
            MainWindowVM viewModel,
            IDialogService dialogService,
            IRuntimeDataService runtimeDataService,
            IPreferencesService preferencesService,
            IDownloadService downloadService)
        {
            _viewModel = viewModel;
            _dialogService = dialogService;
            _runtimeDataService = runtimeDataService;
            _preferencesService = preferencesService;
            _downloadService = downloadService;

            _namedPipeManager = new NamedPipeManager(Constants.PipeName);
            _namedPipeManager.OnMessage += OnPipeMessage;
            _namedPipeManager.StartServer();

            InitializeComponent();

            SizeChanged += (s, e) =>
            {
                if (WindowState == WindowState.Normal)
                {
                    WidthNormal = Width;
                    HeightNormal = Height;
                }
            };

            PositionChanged += (s, e) =>
            {
                if (WindowState == WindowState.Normal)
                {
                    TopNormal = Position.Y;
                    LeftNormal = Position.X;
                }
            };

            Loaded += (s, e) =>
            {
                Start();
                LoadWindowState();
            };

            PropertyChanged += (s, e) =>
            {
                if (e.Property != WindowStateProperty || WindowState != WindowState.Minimized)
                {
                    return;
                }

                Preferences preferences = _preferencesService.CurrentPreferences;

                // the tray icon in App.axaml brings the window back
                if (preferences.AppMinimiseToTray)
                {
                    Hide();
                }
                else if (!preferences.AppTrayPromptShown && !_trayPromptOpen)
                {
                    // let the minimise finish first
                    Dispatcher.UIThread.Post(AskAboutTray);
                }
            };

            Activated += (s, e) =>
            {
                if (viewModel != null && !_shown)
                {
                    _shown = true;
                    viewModel.Shown();
                }
            };

            Closing += async (s, e) =>
            {
                // never hold up a Windows or Linux shutdown; App.OnExit still stops the downloads
                if (_exitConfirmed || e.CloseReason == WindowCloseReason.OSShutdown || !DownloadsRunning)
                {
                    return;
                }

                e.Cancel = true;

                if (await ConfirmExit())
                {
                    Close();
                }
            };

            Closed += (s, e) =>
            {
                SaveWindowState();

                _namedPipeManager.StopServer();
            };
        }

        #endregion Constructors

        #region Properties

        public double WidthNormal { get; set; }

        public double HeightNormal { get; set; }

        public double TopNormal { get; set; }

        public double LeftNormal { get; set; }

        #endregion Properties

        #region Methods

        // The sign-in check, the saved queue, watched searches and the schedule. Runs when the window first opens, or
        // straight away for a start in the tray, where the window may not open for days.
        public void Start()
        {
            if (_started)
            {
                return;
            }

            _started = true;
            DataContext = _viewModel;
            _viewModel?.Loaded();
        }

        private bool DownloadsRunning => _downloadService.Downloads.ToList().Any(d => d.IsDownloading || d.IsQueued);

        // Asks before downloads are stopped by closing the app. Also used by Exit in the tray menu.
        public async Task<bool> ConfirmExit()
        {
            if (!DownloadsRunning)
            {
                return true;
            }

            if (_exitPromptOpen)
            {
                return false;
            }

            _exitPromptOpen = true;

            try
            {
                _exitConfirmed = await _dialogService.ShowMessageBox(
                    "Downloads are still running. Close Twitch Leecher anyway?" + Environment.NewLine + Environment.NewLine +
                    "They will be in the list as paused downloads next time.",
                    "Close", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;

                return _exitConfirmed;
            }
            catch (Exception ex)
            {
                _dialogService.ShowAndLogException(ex);
                return false;
            }
            finally
            {
                _exitPromptOpen = false;
            }
        }

        private void OnPipeMessage(string message)
        {
            if (message == "Activate")
            {
                BringToFront();
            }
        }

        public void BringToFront()
        {
            Dispatcher.UIThread.Invoke(() =>
            {
                // the window may be hidden in the tray
                Show();

                if (WindowState == WindowState.Minimized)
                {
                    WindowState = WindowState.Normal;
                }

                this.Topmost = true;

                this.Activate();

                Dispatcher.UIThread.InvokeAsync(() => { this.Topmost = false; });
            });
        }

        private void AskAboutTray()
        {
            _trayPromptOpen = true;

            // no owner: an owned dialog would be minimised along with this window
            TrayPromptWindow prompt = new TrayPromptWindow();

            prompt.Closed += (s, e) =>
            {
                _trayPromptOpen = false;

                if (prompt.UseTray is not bool useTray)
                {
                    return;
                }

                try
                {
                    Preferences preferences = _preferencesService.CurrentPreferences.Clone();
                    preferences.AppMinimiseToTray = useTray;
                    preferences.AppTrayPromptShown = prompt.DontAskAgainChecked;
                    _preferencesService.Save(preferences);
                }
                catch (Exception ex)
                {
                    _dialogService.ShowAndLogException(ex);
                }

                if (useTray && WindowState == WindowState.Minimized)
                {
                    Hide();
                }
            };

            prompt.Show();
        }

        public void LoadWindowState()
        {
            try
            {
                MainWindowInfo mainWindowInfo = _runtimeDataService.RuntimeData.MainWindowInfo;

                if (mainWindowInfo != null)
                {
                    Width = Math.Max(MinWidth, mainWindowInfo.Width);
                    Height = Math.Max(MinHeight, mainWindowInfo.Height);
                    PixelPoint position = new PixelPoint((int)mainWindowInfo.Left, (int)mainWindowInfo.Top);

                    // skip if the saved spot is no longer on any monitor (e.g. a display was unplugged)
                    if (Screens.ScreenFromPoint(position) != null)
                    {
                        Position = position;
                    }
                    WindowState = mainWindowInfo.IsMaximized ? WindowState.Maximized : WindowState.Normal;
                }
            }
            catch (Exception ex)
            {
                _dialogService.ShowAndLogException(ex);
            }
        }

        public void SaveWindowState()
        {
            try
            {
                MainWindowInfo mainWindowInfo = new MainWindowInfo()
                {
                    Width = WidthNormal,
                    Height = HeightNormal,
                    Top = TopNormal,
                    Left = LeftNormal,
                    IsMaximized = WindowState == WindowState.Maximized
                };

                _runtimeDataService.RuntimeData.MainWindowInfo = mainWindowInfo;
                _runtimeDataService.Save();
            }
            catch (Exception ex)
            {
                _dialogService.ShowAndLogException(ex);
            }
        }

        #endregion Methods

    }
}