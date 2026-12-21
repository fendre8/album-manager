using System.Collections.ObjectModel;
using System.Globalization;
using AlbumManager.App.Services;
using AlbumManager.Core.Export;
using AlbumManager.Core.Localization;
using AlbumManager.Core.Model;
using AlbumManager.Core.Planning;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AlbumManager.App.ViewModels;

/// <summary>What to do with manual crops that a new ratio refits.</summary>
public enum ManualCropChoice
{
    Cancel,
    Refit,
    Reset,
}

/// <summary>A profile in the profile list: a built-in preset or one of the user's own.</summary>
public sealed record ProfileChoice(ExportProfile Profile, string Text, bool IsBuiltIn);

/// <summary>
/// The export settings of the open project (#21, REQ-EXP-01): pick a preset or a saved
/// profile, change any value, then apply it to the project. Applying re-plans the automatic
/// crops; manual crops that a new ratio would refit are named first (the page asks). Profiles
/// can be saved for the user, to be copied into other projects. The export itself is in
/// ExportViewModel.Run.cs. One instance per open project (<see cref="ProjectViewModel.Export"/>).
/// </summary>
public sealed partial class ExportViewModel : ObservableObject
{
    private readonly ProjectViewModel _project;
    private readonly AppServices _services;
    private readonly ILocalizer _l;
    private bool _loading;

    public ExportViewModel(ProjectViewModel project, AppServices services)
    {
        _project = project;
        _services = services;
        _l = services.Localizer;
        Formats = [new(OutputFormat.Jpeg, _l.Get("ExportFormat_Jpeg")), new(OutputFormat.KeepPng, _l.Get("ExportFormat_KeepPng"))];
        Chromas = [new(ChromaSubsampling.Full, _l.Get("ExportChroma_Full")), new(ChromaSubsampling.Half, _l.Get("ExportChroma_Half"))];
        ColorSpaces = [new(ColorSpaceMode.Srgb, _l.Get("ExportColorSpace_Srgb")), new(ColorSpaceMode.KeepEmbedded, _l.Get("ExportColorSpace_KeepEmbedded"))];
        PadColors = [new("#000000", _l.Get("ExportPad_Black")), new("#FFFFFF", _l.Get("ExportPad_White")), new("", _l.Get("ExportPad_Custom"))];
        _project.EditsRestored += OnEditsRestored;
        LoadProfiles();
        Load(Current);
        RefreshBatch();
    }

    public string Title => _project.Title;

    /// <summary>The open project, for the undo and redo buttons.</summary>
    public ProjectViewModel Project => _project;

    private ExportProfile Current => _project.Project.Settings.Export;

    // An undo may change the project's profile: show it, unless the user is editing.
    private void OnEditsRestored(object? sender, EventArgs e)
    {
        if (!IsChanged)
        {
            Load(Current);
        }
        Update();
        RefreshBatch();
    }

    public ObservableCollection<ProfileChoice> Profiles { get; } = [];

    public IReadOnlyList<FilterChoice<OutputFormat>> Formats { get; }

    public IReadOnlyList<FilterChoice<ChromaSubsampling>> Chromas { get; }

    public IReadOnlyList<FilterChoice<ColorSpaceMode>> ColorSpaces { get; }

    /// <summary>Black, white or custom; the custom choice has an empty value.</summary>
    public IReadOnlyList<FilterChoice<string>> PadColors { get; }

    // ---- The values being edited ----

    [ObservableProperty]
    public partial ProfileChoice? SelectedProfile { get; set; }

    [ObservableProperty]
    public partial string Name { get; set; } = "";

    [ObservableProperty]
    public partial double PrintLongCm { get; set; }

    [ObservableProperty]
    public partial double PrintShortCm { get; set; }

    [ObservableProperty]
    public partial double AspectLong { get; set; }

    [ObservableProperty]
    public partial double AspectShort { get; set; }

    [ObservableProperty]
    public partial double Dpi { get; set; }

    [ObservableProperty]
    public partial FilterChoice<OutputFormat> SelectedFormat { get; set; } = null!;

    [ObservableProperty]
    public partial double JpegQuality { get; set; }

    [ObservableProperty]
    public partial FilterChoice<ChromaSubsampling> SelectedChroma { get; set; } = null!;

    [ObservableProperty]
    public partial FilterChoice<ColorSpaceMode> SelectedColorSpace { get; set; } = null!;

    [ObservableProperty]
    public partial FilterChoice<string> SelectedPadColor { get; set; } = null!;

    [ObservableProperty]
    public partial string CustomPadColor { get; set; } = "";

    [ObservableProperty]
    public partial bool KeepExif { get; set; }

    [ObservableProperty]
    public partial bool StripGps { get; set; }

    // ---- What the values give ----

    [ObservableProperty]
    public partial string PixelsText { get; set; } = "";

    [ObservableProperty]
    public partial string CurrentText { get; set; } = "";

    [ObservableProperty]
    public partial string? Problem { get; set; }

    [ObservableProperty]
    public partial bool IsChanged { get; set; }

    public bool HasProblem => Problem is not null;

    public bool IsCustomPad => SelectedPadColor is { Value: "" };

    public bool IsJpegOnly => SelectedFormat?.Value == OutputFormat.Jpeg;

    public bool CanDelete => SelectedProfile is { IsBuiltIn: false };

    /// <summary>The profile the values make, or null with <see cref="Problem"/> set.</summary>
    public ExportProfile? Draft { get; private set; }

    partial void OnSelectedProfileChanged(ProfileChoice? value)
    {
        if (!_loading && value is not null)
        {
            Load(value.Profile);
        }
        OnPropertyChanged(nameof(CanDelete));
        DeleteProfileCommand.NotifyCanExecuteChanged();
    }

    // A new print size proposes its ratio; the ratio can then be changed on its own.
    partial void OnPrintLongCmChanged(double value) => ProposeAspect();

    partial void OnPrintShortCmChanged(double value) => ProposeAspect();

    partial void OnSelectedPadColorChanged(FilterChoice<string> value) => OnPropertyChanged(nameof(IsCustomPad));

    partial void OnSelectedFormatChanged(FilterChoice<OutputFormat> value) => OnPropertyChanged(nameof(IsJpegOnly));

    partial void OnProblemChanged(string? value) => OnPropertyChanged(nameof(HasProblem));

    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (!_loading && e.PropertyName is nameof(Name) or nameof(PrintLongCm) or nameof(PrintShortCm) or nameof(AspectLong) or nameof(AspectShort)
            or nameof(Dpi) or nameof(SelectedFormat) or nameof(JpegQuality) or nameof(SelectedChroma) or nameof(SelectedColorSpace)
            or nameof(SelectedPadColor) or nameof(CustomPadColor) or nameof(KeepExif) or nameof(StripGps))
        {
            Update();
        }
    }

    private void ProposeAspect()
    {
        if (_loading || double.IsNaN(PrintLongCm) || double.IsNaN(PrintShortCm))
        {
            return;
        }
        double longCm = Math.Max(PrintLongCm, PrintShortCm), shortCm = Math.Min(PrintLongCm, PrintShortCm);
        var ratio = ExportProfile.RatioOf(longCm * 10, shortCm * 10);
        (AspectLong, AspectShort) = (ratio.LongSide, ratio.ShortSide);
    }

    private void Load(ExportProfile profile)
    {
        _loading = true;
        Name = profile.Name;
        PrintLongCm = profile.PrintLongMm / 10;
        PrintShortCm = profile.PrintShortMm / 10;
        AspectLong = profile.Aspect.LongSide;
        AspectShort = profile.Aspect.ShortSide;
        Dpi = profile.Dpi;
        SelectedFormat = Formats.First(f => f.Value == profile.Format);
        JpegQuality = profile.JpegQuality;
        SelectedChroma = Chromas.First(c => c.Value == profile.Chroma);
        SelectedColorSpace = ColorSpaces.First(c => c.Value == profile.ColorSpace);
        var pad = PadColors.FirstOrDefault(p => string.Equals(p.Value, profile.PadColor, StringComparison.OrdinalIgnoreCase)) ?? PadColors[^1];
        SelectedPadColor = pad;
        CustomPadColor = profile.PadColor;
        KeepExif = profile.KeepExif;
        StripGps = profile.StripGps;
        SelectedProfile = Profiles.FirstOrDefault(p => p.Profile == profile) ?? Profiles.FirstOrDefault(p => p.Profile.SameSettings(profile) && p.Profile.Name == profile.Name);
        _loading = false;
        Update();
    }

    // Builds the profile from the values and says what it needs, and whether it differs from the project's.
    private void Update()
    {
        var current = Current;
        CurrentText = _l.Format("Export_Current", current.Name, Describe(current));
        Draft = null;
        if (double.IsNaN(AspectLong) || double.IsNaN(AspectShort) || AspectShort < 1 || AspectLong < AspectShort || AspectLong > 100
            || Math.Round(AspectLong) != AspectLong || Math.Round(AspectShort) != AspectShort)
        {
            Problem = _l.Get("ExportProblem_Aspect");
        }
        else if (double.IsNaN(Dpi) || double.IsNaN(JpegQuality) || double.IsNaN(PrintLongCm) || double.IsNaN(PrintShortCm))
        {
            Problem = _l.Get("ExportProblem_Missing");
        }
        else
        {
            var draft = new ExportProfile
            {
                Name = Name.Trim(),
                Aspect = new AspectRatio((int)AspectLong, (int)AspectShort),
                PrintLongMm = Math.Round(Math.Max(PrintLongCm, PrintShortCm) * 10, 1),
                PrintShortMm = Math.Round(Math.Min(PrintLongCm, PrintShortCm) * 10, 1),
                Dpi = (int)Math.Round(Dpi),
                Format = SelectedFormat.Value,
                JpegQuality = (int)Math.Round(JpegQuality),
                Chroma = SelectedChroma.Value,
                ColorSpace = SelectedColorSpace.Value,
                PadColor = (IsCustomPad ? CustomPadColor : SelectedPadColor.Value).Trim().ToUpperInvariant(),
                KeepExif = KeepExif,
                StripGps = KeepExif && StripGps,
            };
            var problem = draft.Check();
            Problem = problem == ExportProfileProblem.None ? null : _l.Get($"ExportProblem_{problem}");
            if (problem == ExportProfileProblem.None)
            {
                Draft = draft;
            }
        }
        IsChanged = Draft is null || Draft != current;
        PixelsText = Draft is { } d
            ? _l.Format("Export_Pixels", d.MinimumPixels.LongSide, d.MinimumPixels.ShortSide, d.Aspect.ToString())
            : "";
        ApplyCommand.NotifyCanExecuteChanged();
        RevertCommand.NotifyCanExecuteChanged();
        StartExportCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(UnappliedHint));
        SaveProfileCommand.NotifyCanExecuteChanged();
    }

    private string Describe(ExportProfile p) => _l.Format("Export_Describe",
        Cm(p.PrintShortMm), Cm(p.PrintLongMm), p.Aspect.ToString(), p.Dpi);

    /// <summary>Millimetres as centimetres for the UI, e.g. 150 → "15", 127 → "12.7".</summary>
    internal static string Cm(double mm) => (mm / 10).ToString("0.#", CultureInfo.CurrentCulture);

    // ---- Applying ----

    private bool CanApply => Draft is not null && IsChanged;

    /// <summary>Asks what to do with the manual crops a new ratio refits (set by the page).</summary>
    public Func<IReadOnlyList<string>, Task<ManualCropChoice>>? AskAboutManualCrops { get; set; }

    /// <summary>Asks before a saved profile is replaced or deleted (set by the page); gets the profile's name.</summary>
    public Func<string, Task<bool>>? ConfirmReplace { get; set; }

    /// <inheritdoc cref="ConfirmReplace"/>
    public Func<string, Task<bool>>? ConfirmDelete { get; set; }

    /// <summary>Applies the values to the project, asking first about manual crops a new ratio refits.</summary>
    [RelayCommand(CanExecute = nameof(CanApply))]
    public async Task ApplyAsync()
    {
        if (Draft is not { } d)
        {
            return;
        }
        var choice = ManualCropChoice.Refit;
        var affected = ExportProfileChange.AffectedManualCrops(_project.Project, d);
        if (affected.Count > 0 && AskAboutManualCrops is { } ask)
        {
            choice = await ask(affected);
        }
        if (choice != ManualCropChoice.Cancel)
        {
            _project.ApplyExportProfile(d, resetManualCrops: choice == ManualCropChoice.Reset);
            Update();
            RefreshBatch();
        }
    }

    private bool CanRevert => IsChanged;

    /// <summary>Back to the project's profile.</summary>
    [RelayCommand(CanExecute = nameof(CanRevert))]
    public void Revert() => Load(Current);

    // ---- The user's own profiles ----

    private bool CanSave => Draft is not null;

    /// <summary>Saves the values as one of the user's profiles, asking before one of the same name is replaced.</summary>
    [RelayCommand(CanExecute = nameof(CanSave))]
    public async Task SaveProfileAsync()
    {
        if (Draft is not { } d)
        {
            return;
        }
        if (ExportPresets.BuiltIn.Any(p => string.Equals(p.Name, d.Name, StringComparison.CurrentCultureIgnoreCase)))
        {
            Problem = _l.Get("ExportProblem_BuiltInName");
            return;
        }
        bool replaces = _services.SettingsStore.Load().ExportProfiles.Any(p => string.Equals(p.Name.Trim(), d.Name, StringComparison.CurrentCultureIgnoreCase));
        if (replaces && ConfirmReplace is { } confirm && !await confirm(d.Name))
        {
            return;
        }
        _services.SettingsStore.Update(s => s.WithExportProfile(d));
        LoadProfiles();
        _loading = true;
        SelectedProfile = Profiles.FirstOrDefault(p => !p.IsBuiltIn && p.Profile == d);
        _loading = false;
    }

    [RelayCommand(CanExecute = nameof(CanDelete))]
    public async Task DeleteProfileAsync()
    {
        if (SelectedProfile is { IsBuiltIn: false } chosen && (ConfirmDelete is not { } confirm || await confirm(chosen.Profile.Name)))
        {
            _services.SettingsStore.Update(s => s.WithoutExportProfile(chosen.Profile.Name));
            LoadProfiles();
            Load(Draft ?? Current);
        }
    }

    private void LoadProfiles()
    {
        bool loading = _loading;
        _loading = true;
        Profiles.Clear();
        foreach (var p in ExportPresets.BuiltIn)
        {
            Profiles.Add(new ProfileChoice(p, _l.Format("ExportProfile_BuiltIn", p.Name, p.Aspect.ToString()), true));
        }
        foreach (var p in _services.SettingsStore.Load().ExportProfiles.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            Profiles.Add(new ProfileChoice(p, _l.Format("ExportProfile_Own", p.Name, p.Aspect.ToString()), false));
        }
        _loading = loading;
    }
}
