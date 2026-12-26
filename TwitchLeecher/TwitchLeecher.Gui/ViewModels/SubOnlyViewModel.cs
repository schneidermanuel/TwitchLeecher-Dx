using TwitchLeecher.Core.Constants;
using TwitchLeecher.Core.Events;
using TwitchLeecher.Gui.Interfaces;
using TwitchLeecher.Services.Interfaces;
using TwitchLeecher.Shared.Events;

namespace TwitchLeecher.Gui.ViewModels
{
    public class SubOnlyViewModel : ViewModelBase
    {
        private readonly IAuthListener _authListener;
        private readonly IEventAggregator _eventAggregator;
        private readonly INavigationService _navigationService;

        private string _script;

        public SubOnlyViewModel(IAuthListener authListener, IEventAggregator eventAggregator,
            INavigationService navigationService)
        {
            _authListener = authListener;
            _eventAggregator = eventAggregator;
            _navigationService = navigationService;
        }

        public string Script
        {
            get => _script;
            private set => SetProperty(ref _script, value);
        }

        public override void OnBeforeShown()
        {
            string code = _authListener.StartListenForToken();
            Script = @"let token = document.cookie.match('(^|;)\\s*auth-token\\s*=\\s*([^;]+)')?.pop() || ''; " +
                     $"window.location.href = '{Constants.RedirectUrl}?code={code}&sub_token=' + token;";

            _eventAggregator.GetEvent<SubOnlyAuthChangedEvent>().Subscribe(Changed);
            base.OnBeforeShown();
        }

        public override void OnBeforeHidden()
        {
            _eventAggregator.GetEvent<SubOnlyAuthChangedEvent>().Unsubscribe(Changed);
            base.OnBeforeHidden();
        }

        private void Changed(bool obj)
        {
            _navigationService.NavigateBack();
        }
    }
}