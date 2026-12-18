using AlbumManager.Core.Localization;
using AlbumManager.Core.Settings;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Windows.AppLifecycle;

namespace AlbumManager.App.ViewModels;

/// <summary>A language choice as shown in the settings list.</summary>
public sealed record LanguageChoice(string? Tag, string DisplayName);

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly UserSettingsStore _store;
    private readonly string? _languageInEffect;
    private UserSettings _settings;

    public SettingsViewModel(UserSettingsStore store, UserSettings settingsInEffect, ILocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(settingsInEffect);
        ArgumentNullException.ThrowIfNull(localizer);

        _store = store;
        _languageInEffect = settingsInEffect.Language;
        _settings = store.Load();

        Languages =
        [
            new LanguageChoice(null, localizer.Get("Settings_LanguageSystem")),
            .. AppLanguages.Shipped.Select(l => new LanguageChoice(l.Tag, l.NativeName)),
        ];
        SelectedLanguage = Languages.First(l => l.Tag == _settings.Language);
    }

    public IReadOnlyList<LanguageChoice> Languages { get; }

    [ObservableProperty]
    public partial LanguageChoice SelectedLanguage { get; set; }

    /// <summary>The saved language differs from the one this run started with.</summary>
    [ObservableProperty]
    public partial bool IsRestartRequired { get; set; }

    partial void OnSelectedLanguageChanged(LanguageChoice value)
    {
        if (value.Tag != _settings.Language)
        {
            _settings = _settings with { Language = value.Tag };
            _store.Save(_settings);
        }
        IsRestartRequired = value.Tag != _languageInEffect;
    }

    [RelayCommand]
    private static void Restart() => AppInstance.Restart(string.Empty);
}
