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
        ViewModel.AskAboutPlan = AskAboutPlanAsync;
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

    // #64: the plan of a re-export before it runs. REQ-EXP-02: a file no export recorded is
    // replaced, and an obsolete output deleted or moved, only when the user says so here.
    private async Task<ExportPlanChoice?> AskAboutPlanAsync(ExportChangeSet changes)
    {
        var l = App.Current.Services.Localizer;
        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(new TextBlock
        {
            Text = l.Format("ExportPlan_Text", changes.NewCount, changes.ChangedCount, changes.UnchangedCount),
            TextWrapping = TextWrapping.Wrap,
        });

        CheckBox? replaceUnrecorded = null;
        if (changes.UnrecordedCount > 0)
        {
            replaceUnrecorded = new CheckBox { Content = l.Format("ExportPlan_ReplaceUnrecorded", changes.UnrecordedCount) };
            panel.Children.Add(replaceUnrecorded);
        }

        RadioButtons? obsolete = null;
        if (changes.Obsolete.Count > 0)
        {
            var names = changes.Obsolete.Select(e => e.Output).ToList();
            obsolete = new RadioButtons
            {
                Header = l.Format("ExportPlan_Obsolete", names.Count, string.Join(", ", names.Take(5)) + (names.Count > 5 ? ", …" : "")),
                ItemsSource = new[] { l.Get("ExportPlan_ObsoleteKeep"), l.Get("ExportPlan_ObsoleteMove"), l.Get("ExportPlan_ObsoleteDelete") },
                SelectedIndex = 0,
            };
            panel.Children.Add(obsolete);
        }

        var copyChanges = new CheckBox { Content = l.Get("ExportPlan_CopyChanges") };
        panel.Children.Add(copyChanges);

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = l.Get("ExportPlan_Title"),
            Content = new ScrollViewer { Content = panel },
            PrimaryButtonText = l.Format("ExportPlan_WriteChanges", changes.NewCount + changes.ChangedCount),
            SecondaryButtonText = l.Get("ExportPlan_RewriteAll"),
            CloseButtonText = l.Get("Dialog_Cancel"),
            DefaultButton = ContentDialogButton.Primary,
        };
        var answer = await dialog.ShowAsync();
        if (answer == ContentDialogResult.None)
        {
            return null;
        }
        var obsoleteAction = obsolete?.SelectedIndex switch
        {
            1 => ObsoleteAction.Move,
            2 => ObsoleteAction.Delete,
            _ => ObsoleteAction.Keep,
        };
        return new ExportPlanChoice(
            answer == ContentDialogResult.Primary ? ExportMode.Changes : ExportMode.RewriteAll,
            replaceUnrecorded?.IsChecked == true,
            obsoleteAction,
            copyChanges.IsChecked == true);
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
