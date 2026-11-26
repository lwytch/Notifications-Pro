using System.ComponentModel;
using System.Runtime.CompilerServices;
using NotificationsPro.Helpers;

namespace NotificationsPro.ViewModels;

public class NarrationRuleEntry : INotifyPropertyChanged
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

    private string _action = NarrationRuleActionHelper.ReadAloud;
    public string Action
    {
        get => _action;
        set
        {
            var normalized = NarrationRuleActionHelper.Normalize(value);
            if (string.Equals(_action, normalized, StringComparison.Ordinal)) return;
            _action = normalized;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SummaryText));
        }
    }

    private string _readMode = NarrationRuleReadModeHelper.UseGlobal;
    public string ReadMode
    {
        get => _readMode;
        set
        {
            var normalized = NarrationRuleReadModeHelper.Normalize(value);
            if (string.Equals(_readMode, normalized, StringComparison.Ordinal)) return;
            _readMode = normalized;
            OnPropertyChanged();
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
            var parts = new List<string> { Action, Scope };
            if (!string.IsNullOrWhiteSpace(AppFilter))
                parts.Add($"App: {AppFilter}");
            if (IsRegex)
                parts.Add("Regex");
            return string.Join(" · ", parts);
        }
    }

    public NarrationRuleEntry(
        string keyword,
        bool isRegex = false,
        string? scope = null,
        string? appFilter = null,
        string? action = null,
        string? readMode = null,
        bool isExpanded = false)
    {
        _keyword = keyword?.Trim() ?? string.Empty;
        _isRegex = isRegex;
        _scope = NotificationMatchScopeHelper.Normalize(scope);
        _appFilter = appFilter?.Trim() ?? string.Empty;
        _action = NarrationRuleActionHelper.Normalize(action);
        _readMode = NarrationRuleReadModeHelper.Normalize(readMode);
        _isExpanded = isExpanded;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
