using CodectoryCore.UI.Wpf;
using Newtonsoft.Json;
using System.Globalization;

namespace AutoActions.Profiles.Actions
{
    public partial class DisplayAction
    {
        private string _resolutionText;
        private string _refreshRateText;
        private bool _resolutionInputValid = true;
        private bool _refreshRateInputValid = true;

        [JsonIgnore]
        public string ResolutionText
        {
            get => _resolutionText ?? $"{Resolution.Width}x{Resolution.Height}";
            set
            {
                _resolutionText = value ?? string.Empty;
                _resolutionInputValid = SizeTextConverter.TryParse(_resolutionText, out var size)
                    && size.Width > 0 && size.Height > 0;
                if (_resolutionInputValid)
                {
                    _resolution = size;
                    OnPropertyChanged(nameof(Resolution));
                }
                OnPropertyChanged();
            }
        }

        [JsonIgnore]
        public string RefreshRateText
        {
            get => _refreshRateText ?? RefreshRate.ToString(CultureInfo.InvariantCulture);
            set
            {
                _refreshRateText = value ?? string.Empty;
                _refreshRateInputValid = int.TryParse(_refreshRateText, NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out int rate) && rate > 0;
                if (_refreshRateInputValid)
                {
                    _refreshRate = rate;
                    OnPropertyChanged(nameof(RefreshRate));
                }
                OnPropertyChanged();
            }
        }
    }
}
