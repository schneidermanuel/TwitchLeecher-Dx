using System;
using System.Collections.Generic;
using System.Threading;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using TwitchLeecher.Core.Constants;
using TwitchLeecher.Core.Events;
using TwitchLeecher.Gui.Modules;
using TwitchLeecher.Gui.ViewModels;
using TwitchLeecher.Gui.Views;
using TwitchLeecher.Services.Interfaces;
using TwitchLeecher.Services.Modules;
using TwitchLeecher.Services.Services;
using TwitchLeecher.Shared.Communication;
using TwitchLeecher.Shared.Events;

namespace TwitchLeecher;

public partial class App : Application
{
    private readonly Mutex _singletonMutex;

    private IServiceProvider _services;
    private Dictionary<string, ResourceDictionary> _themes;
    private ResourceDictionary _sharedResources;

    public App()
    {
        _themes = new Dictionary<string, ResourceDictionary>();
        _singletonMutex = new Mutex(true, "TwitchLeecher", out bool isOnlyInstance);

        if (!isOnlyInstance)
        {
            new NamedPipeManager(Constants.PipeName).Write("Activate");

            Environment.Exit(0);
        }
    }

    private void OnExit(object? sender,
        ControlledApplicationLifetimeExitEventArgs controlledApplicationLifetimeExitEventArgs)
    {
        // before the mutex goes, so a new start can't read the queue too early
        _services?.GetRequiredService<TwitchLeecher.Services.Interfaces.IDownloadService>().StopForExit();

        if (_singletonMutex != null)
        {
            _singletonMutex.Dispose();
        }
    }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    private IServiceProvider CreateServices()
    {
        var services = new ServiceCollection();

        RegisterTypes(services);
        LoadModules(services);

        // ValidateOnBuild: a missing registration fails at start-up, not when a page first opens
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true });
    }

    private void RegisterTypes(IServiceCollection services)
    {
        services.AddSingleton<MainWindow>();
        services.AddSingleton<MainWindowVM>();
        services.AddSingleton<IEventAggregator, EventAggregator>();
    }

    private void LoadModules(IServiceCollection services)
    {
        GuiModule.Load(services);
        ServiceModule.Load(services);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        _services = CreateServices();

        _sharedResources = (ResourceDictionary)Resources["Shared"];
        _themes.Add("New", (ResourceDictionary)Resources["New"]);
        _themes.Add("Original", (ResourceDictionary)Resources["Original"]);
        _themes.Add("Coyote", (ResourceDictionary)Resources["Coyote"]);
        var themeService = _services.GetRequiredService<IThemeService>();
        themeService.StyleChanged += (sender, args) => { SetTheme(themeService.GetTheme()); };
        var preferencesService = _services.GetRequiredService<IPreferencesService>();
        SetTheme(string.IsNullOrEmpty(preferencesService.CurrentPreferences.Theme)
            ? "New"
            : preferencesService.CurrentPreferences.Theme);

        // re-sync at start-up in case the exe moved
        SyncAutoStart(preferencesService);
        _services.GetRequiredService<IEventAggregator>().GetEvent<PreferencesSavedEvent>()
            .Subscribe(() => SyncAutoStart(preferencesService), true);

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.Exit += OnExit;
            MainWindow mainWindow = _services.GetRequiredService<MainWindow>();

            if (Array.Exists(desktop.Args ?? [], arg => arg == AutoStart.MinimizedArg))
            {
                // the lifetime shows MainWindow when it starts; assigning it afterwards keeps it hidden in the tray
                Dispatcher.UIThread.Post(() =>
                {
                    desktop.MainWindow = mainWindow;
                    mainWindow.Start();
                });
            }
            else
            {
                desktop.MainWindow = mainWindow;
            }
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void TrayIcon_OnClicked(object sender, EventArgs e) => _services.GetRequiredService<MainWindow>().BringToFront();

    private void TrayOpen_OnClick(object sender, EventArgs e) => _services.GetRequiredService<MainWindow>().BringToFront();

    private void SyncAutoStart(IPreferencesService preferencesService)
    {
        try
        {
            AutoStart.Apply(preferencesService.CurrentPreferences);
        }
        catch (Exception ex)
        {
            _services.GetRequiredService<ILogService>().LogException(ex);
        }
    }

    private async void TrayExit_OnClick(object sender, EventArgs e)
    {
        // started with --minimized and never opened: no window to close
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime { Windows.Count: 0 } hidden)
        {
            if (await _services.GetRequiredService<MainWindow>().ConfirmExit())
            {
                hidden.Shutdown();
            }

            return;
        }

        // same path as the close button: saves window state, then the app exits with its last window
        (ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow?.Close();
    }

    private void SetTheme(string name)
    {
        Resources.Clear();

        foreach (var sharedResouce in _sharedResources)
        {
            Resources.Add(sharedResouce);
        }

        foreach (var themeResource in _themes[name])
        {
            Resources.Add(themeResource);
        }
    }
}