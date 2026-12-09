using TwitchLeecher.Gui.Interfaces;

namespace TwitchLeecher.Gui.Services
{
    internal class DonationService : IDonationService
    {
        #region Constants

        private const string donationLink = "https://www.tipeeestream.com/brainyxs/donation";

        #endregion Constants

        #region Fields

        private readonly IDialogService _dialogService;

        #endregion Fields

        #region Constructor

        public DonationService(IDialogService dialogService)
        {
            _dialogService = dialogService;
        }

        #endregion Constructor

        #region Methods

        public void OpenDonationPage()
        {
            _dialogService.OpenInBrowser(GetDonationLink());
        }

        private string GetDonationLink()
        {
            return donationLink;
        }

        #endregion Methods
    }
}