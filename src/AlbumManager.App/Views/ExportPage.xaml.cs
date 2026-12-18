using AlbumManager.App.ViewModels;
using AlbumManager.Core.Export;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace AlbumManager.App.Views;

/// <summary>The export profile of the project (#21, REQ-EXP-01).</summary>
public sealed partial class ExportPage : Page
{
    public ExportPage()
    {
        var project = App.Current.Services.Shell.Project ?? throw new InvalidOperationException("No project is open.");
        // Kept by the project: an export goes on while other pages are open.
        ViewModel = project.Export;
        ViewModel.AskAboutManualCrops = AskAboutManualCropsAsync;
        ViewModel.ConfirmReplace = name => ConfirmAsync("ExportReplace_Title", "ExportReplace_Text", "ExportReplace_Replace", name);
        ViewModel.ConfirmDelete = name => ConfirmAsync("ExportDelete_Title", "ExportDelete_Text", "ExportDelete_Delete", name);
        ViewModel.AskAboutExisting = AskAboutExistingAsync;
        ViewModel.PickFolder = () => App.Current.Services.Pickers.PickFolderAsync();
        InitializeComponent();
        // Names, dates and exclusions may have changed on the other pages.
        Loaded += (_, _) => ViewModel.RefreshBatch();
    }

    public ExportViewModel ViewModel { get; }

    /// <summary>The padding colour as a swatch; transparent while a custom colour is not valid.</summary>
    public static Brush Swatch(FilterChoice<string>? choice, string custom)
    {
        string text = choice is null or { Value: "" } ? custom : choice.Value;
        return ExportProfile.ParseColor(text) is { } c
            ? new SolidColorBrush(ColorHelper.FromArgb(255, c.R, c.G, c.B))
            : new SolidColorBrush(Colors.Transparent);
    }

    public static InfoBarSeverity ResultSeverity(bool isError, bool cancelled) =>
        isError ? InfoBarSeverity.Warning : cancelled ? InfoBarSeverity.Informational : InfoBarSeverity.Success;

    // A new ratio refits manual crops (keeping their centre), which may cut what the user chose.
    private async Task<ManualCropChoice> AskAboutManualCropsAsync(IReadOnlyList<string> files)
    {
        var l = App.Current.Services.Localizer;
        string names = string.Join(", ", files.Take(5)) + (files.Count > 5 ? ", …" : "");
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = l.Get("ExportManualCrops_Title"),
            Content = new TextBlock { Text = l.Format("ExportManualCrops_Text", files.Count, names), TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = l.Get("ExportManualCrops_Refit"),
            SecondaryButtonText = l.Get("ExportManualCrops_Reset"),
            CloseButtonText = l.Get("Dialog_Cancel"),
            DefaultButton = ContentDialogButton.Primary,
        };
        return await dialog.ShowAsync() switch
        {
            ContentDialogResult.Primary => ManualCropChoice.Refit,
            ContentDialogResult.Secondary => ManualCropChoice.Reset,
            _ => ManualCropChoice.Cancel,
        };
    }

    // REQ-EXP-02: an existing output is never replaced without a yes.
    private async Task<ExistingChoice> AskAboutExistingAsync(int count)
    {
        var l = App.Current.Services.Localizer;
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = l.Get("ExportExisting_Title"),
            Content = new TextBlock { Text = l.Format("ExportExisting_Text", count), TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = l.Get("ExportExisting_Keep"),
            SecondaryButtonText = l.Get("ExportExisting_Replace"),
            CloseButtonText = l.Get("Dialog_Cancel"),
            DefaultButton = ContentDialogButton.Primary,
        };
        return await dialog.ShowAsync() switch
        {
            ContentDialogResult.Primary => ExistingChoice.Keep,
            ContentDialogResult.Secondary => ExistingChoice.Replace,
            _ => ExistingChoice.Cancel,
        };
    }

    private async Task<bool> ConfirmAsync(string titleKey, string textKey, string buttonKey, string name)
    {
        var l = App.Current.Services.Localizer;
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = l.Get(titleKey),
            Content = new TextBlock { Text = l.Format(textKey, name), TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = l.Get(buttonKey),
            CloseButtonText = l.Get("Dialog_Cancel"),
            DefaultButton = ContentDialogButton.Close,
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }
}
