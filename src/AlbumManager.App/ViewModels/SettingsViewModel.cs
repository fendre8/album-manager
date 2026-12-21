using System.Reflection;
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
        VersionText = localizer.Format("Settings_Version", AppVersion);
    }

    /// <summary>
    /// The app's version: the release tag's for a package, 0.0.0-dev for a local build
    /// (Directory.Build.props), without the commit hash the SDK appends.
    /// </summary>
    public static string AppVersion { get; } =
        typeof(SettingsViewModel).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            .Split('+')[0] ?? "?";

    /// <summary>"Version …" for the About section.</summary>
    public string VersionText { get; }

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
            _settings = _store.Update(s => s with { Language = value.Tag });
        }
        IsRestartRequired = value.Tag != _languageInEffect;
    }

    [RelayCommand]
    private static void Restart() => AppInstance.Restart(string.Empty);
}
