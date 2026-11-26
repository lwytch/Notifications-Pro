using System.ComponentModel;
using System.Runtime.CompilerServices;
using NotificationsPro.Helpers;

namespace NotificationsPro.ViewModels;

public class MuteKeywordEntry : INotifyPropertyChanged
{
    private string _keyword;
    public string Keyword
    {
        get => _keyword;
        set
        {
            var normalized = value?.Trim() ?? string.Empty;
            if (string.Equals(_keyword, normalized, StringComparison.Ordinal))
                return;

            _keyword = normalized;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SummaryText));
        }
    }

    private bool _isRegex;
    public bool IsRegex
    {
        get => _isRegex;
        set
        {
            if (_isRegex == value) return;
            _isRegex = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SummaryText));
        }
    }

    private string _scope = NotificationMatchScopeHelper.TitleAndBody;
    public string Scope
    {
        get => _scope;
        set
        {
            var normalized = NotificationMatchScopeHelper.Normalize(value);
            if (string.Equals(_scope, normalized, StringComparison.Ordinal)) return;
            _scope = normalized;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SummaryText));
        }
    }

    private string _appFilter = string.Empty;
    public string AppFilter
    {
        get => _appFilter;
        set
        {
            var normalized = value?.Trim() ?? string.Empty;
            if (string.Equals(_appFilter, normalized, StringComparison.Ordinal)) return;
            _appFilter = normalized;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SummaryText));
        }
    }

    private bool _isExpanded;
    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (_isExpanded == value)
                return;

            _isExpanded = value;
            OnPropertyChanged();
        }
    }

    public string SummaryText
    {
        get
        {
            var parts = new List<string> { Scope };
            if (!string.IsNullOrWhiteSpace(AppFilter))
                parts.Add($"App: {AppFilter}");
            if (IsRegex)
                parts.Add("Regex");
            return string.Join(" · ", parts);
        }
    }

    public MuteKeywordEntry(
        string keyword,
        bool isRegex = false,
        string? scope = null,
        string? appFilter = null,
        bool isExpanded = false)
    {
        _keyword = keyword?.Trim() ?? string.Empty;
        _isRegex = isRegex;
        _scope = NotificationMatchScopeHelper.Normalize(scope);
        _appFilter = appFilter?.Trim() ?? string.Empty;
        _isExpanded = isExpanded;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
