using System.ComponentModel;
using AlbumManager.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Windows.System;

namespace AlbumManager.App.Views;

/// <summary>What the review grid passes to the comparison.</summary>
/// <param name="Groups">The groups to step through, each as its files.</param>
/// <param name="Index">The group to show first.</param>
public sealed record DuplicateCompareArgs(IReadOnlyList<IReadOnlyList<string>> Groups, int Index);

/// <summary>
/// The duplicate comparison (#62): one column per copy, built in code so the previews can zoom
/// and pan together. Each preview fills the same box, so the same zoom and the same relative
/// scroll position show the same part of the picture in every copy.
/// </summary>
public sealed partial class DuplicateComparePage : Page
{
    private const float MaxZoom = 16f;
    private const float ZoomStep = 1.5f;

    private readonly List<MemberPanel> _panels = [];
    private bool _syncing;
    private ScrollViewer? _leader;

    public DuplicateComparePage()
    {
        InitializeComponent();
        Loaded += (_, _) => DispatcherQueue.TryEnqueue(FocusFirstPreview);
    }

    public DuplicateCompareViewModel ViewModel { get; private set; } = null!;

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        var args = (DuplicateCompareArgs)e.Parameter;
        var services = App.Current.Services;
        ViewModel = new DuplicateCompareViewModel(services.Shell.Project!, args.Groups, args.Index, services.Localizer, services.Thumbnails);
        ViewModel.GroupChanged += (_, _) => BuildPanels();
        Bindings.Update();
        BuildPanels();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        ViewModel.Detach();
        foreach (var panel in _panels)
        {
            panel.Detach();
        }
    }

    private void OnBack(object sender, RoutedEventArgs e)
    {
        if (Frame.CanGoBack)
        {
            Frame.GoBack();
        }
    }

    private void OnKeepSuggested(object sender, RoutedEventArgs e) => ViewModel.KeepSuggestedCommand.Execute(null);

    private void OnNotDuplicates(object sender, RoutedEventArgs e) => ViewModel.NotDuplicatesCommand.Execute(null);

    // ---- panels ----

    private void BuildPanels()
    {
        foreach (var panel in _panels)
        {
            panel.Detach();
        }
        _panels.Clear();
        _leader = null;
        Panels.Children.Clear();
        Panels.ColumnDefinitions.Clear();

        var l = App.Current.Services.Localizer;
        if (ViewModel.Members.Count == 0)
        {
            Panels.Children.Add(new TextBlock { Text = l.Get("Duplicates_Empty"), Style = (Style)Application.Current.Resources["BodyTextBlockStyle"], TextWrapping = TextWrapping.Wrap });
            return;
        }

        foreach (var member in ViewModel.Members)
        {
            Panels.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var panel = new MemberPanel(member, l);
            panel.Viewer.ViewChanged += OnViewChanged;
            // The preview the user works in leads; the others follow it (and never echo back).
            panel.Viewer.PointerEntered += (s, _) => _leader = (ScrollViewer)s;
            panel.Viewer.GotFocus += (s, _) => _leader = (ScrollViewer)s;
            panel.KeepButton.Click += (_, _) => ViewModel.Keep(member);
            // 1–9 keep that copy.
            if (member.Number <= 9)
            {
                panel.KeepButton.KeyboardAccelerators.Add(new KeyboardAccelerator { Key = VirtualKey.Number1 + (member.Number - 1) });
            }
            Grid.SetColumn(panel.Root, _panels.Count);
            Panels.Children.Add(panel.Root);
            _panels.Add(panel);
        }
    }

    private void FocusFirstPreview()
    {
        if (_panels.Count > 0)
        {
            _panels[0].Viewer.Focus(FocusState.Programmatic);
        }
    }

    // ---- synchronised zoom and pan ----

    // A zoom or pan in one preview (wheel, pinch, scroll bars, arrow keys) is copied to the
    // others as a relative position, so previews of different sizes stay on the same detail.
    private void OnViewChanged(object? sender, ScrollViewerViewChangedEventArgs e)
    {
        if (_syncing || sender is not ScrollViewer source || !ReferenceEquals(source, _leader ?? _panels[0].Viewer))
        {
            return;
        }
        _syncing = true;
        try
        {
            float zoom = source.ZoomFactor;
            double rx = Relative(source.HorizontalOffset, source.ScrollableWidth);
            double ry = Relative(source.VerticalOffset, source.ScrollableHeight);
            foreach (var panel in _panels)
            {
                var target = panel.Viewer;
                if (ReferenceEquals(target, source))
                {
                    continue;
                }
                // The target's scrollable size at the new zoom: its content grows with the zoom.
                double sw = Math.Max(0, panel.ContentWidth * zoom - target.ViewportWidth);
                double sh = Math.Max(0, panel.ContentHeight * zoom - target.ViewportHeight);
                target.ChangeView(rx * sw, ry * sh, zoom, disableAnimation: true);
            }
        }
        finally
        {
            _syncing = false;
        }
    }

    private static double Relative(double offset, double scrollable) => scrollable <= 0 ? 0.5 : Math.Clamp(offset / scrollable, 0, 1);

    private void OnZoomIn(object sender, RoutedEventArgs e) => Zoom(ZoomStep);

    private void OnZoomOut(object sender, RoutedEventArgs e) => Zoom(1 / ZoomStep);

    private void OnZoomFit(object sender, RoutedEventArgs e) => ZoomTo(1f);

    private void Zoom(float factor)
    {
        if (_panels.Count > 0)
        {
            ZoomTo(_panels[0].Viewer.ZoomFactor * factor);
        }
    }

    // Zooms every preview around its centre (the first one leads, the others follow it).
    private void ZoomTo(float zoom)
    {
        if (_panels.Count == 0)
        {
            return;
        }
        var viewer = _panels[0].Viewer;
        _leader = viewer;
        zoom = Math.Clamp(zoom, 1f, MaxZoom);
        double cx = (viewer.HorizontalOffset + viewer.ViewportWidth / 2) / viewer.ZoomFactor;
        double cy = (viewer.VerticalOffset + viewer.ViewportHeight / 2) / viewer.ZoomFactor;
        viewer.ChangeView(Math.Max(0, cx * zoom - viewer.ViewportWidth / 2), Math.Max(0, cy * zoom - viewer.ViewportHeight / 2), zoom, disableAnimation: true);
    }

    // + and - come from the typed character, as in the crop editor: the key differs by layout.
    private void OnCharacterReceived(UIElement sender, CharacterReceivedRoutedEventArgs e)
    {
        switch (e.Character)
        {
            case '+' or '=':
                Zoom(ZoomStep);
                e.Handled = true;
                break;
            case '-' or '\u2212':
                Zoom(1 / ZoomStep);
                e.Handled = true;
                break;
        }
    }

    /// <summary>The controls of one copy: a heading, the zoomable preview, the facts and "keep this".</summary>
    private sealed class MemberPanel
    {
        private readonly DuplicateMemberViewModel _member;
        private readonly Core.Localization.ILocalizer _l;
        private readonly Border _frame;
        private readonly TextBlock _status;
        private readonly Image _image;
        private readonly TextBlock[] _values;

        public MemberPanel(DuplicateMemberViewModel member, Core.Localization.ILocalizer l)
        {
            _member = member;
            _l = l;
            var resources = Application.Current.Resources;

            var heading = new TextBlock
            {
                Text = $"{member.Number}. {member.Name}",
                Style = (Style)resources["BodyStrongTextBlockStyle"],
                TextTrimming = TextTrimming.CharacterEllipsis,
            };
            ToolTipService.SetToolTip(heading, member.File);
            AutomationProperties.SetHeadingLevel(heading, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level2);
            _status = new TextBlock { Style = (Style)resources["CaptionTextBlockStyle"] };

            _image = new Image { Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            Viewer = new ScrollViewer
            {
                ZoomMode = ZoomMode.Enabled,
                MinZoomFactor = 1f,
                MaxZoomFactor = MaxZoom,
                HorizontalScrollMode = ScrollMode.Enabled,
                VerticalScrollMode = ScrollMode.Enabled,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                IsTabStop = true,
                UseSystemFocusVisuals = true,
                Background = (Brush)resources["ControlStrongFillColorDefaultBrush"],
                Content = _image,
            };
            AutomationProperties.SetName(Viewer, l.Format("Duplicates_PreviewName", member.Name));
            // The picture fills the visible box at zoom 1, so every copy has the same layout.
            Viewer.SizeChanged += (_, e) =>
            {
                _image.Width = e.NewSize.Width;
                _image.Height = e.NewSize.Height;
            };

            string[] labels = ["Duplicates_PixelSizeLabel", "Duplicates_FileSizeLabel", "Duplicates_FormatLabel", "Duplicates_SourceLabel", "Duplicates_DateLabel", "Duplicates_ExifLabel"];
            var facts = new Grid { ColumnSpacing = 12, RowSpacing = 2 };
            facts.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            facts.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _values = new TextBlock[labels.Length];
            for (int i = 0; i < labels.Length; i++)
            {
                facts.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var label = new TextBlock { Text = l.Get(labels[i]), Foreground = (Brush)resources["TextFillColorSecondaryBrush"], Style = (Style)resources["CaptionTextBlockStyle"] };
                var value = new TextBlock { Style = (Style)resources["CaptionTextBlockStyle"], TextWrapping = TextWrapping.Wrap };
                Grid.SetRow(label, i);
                Grid.SetRow(value, i);
                Grid.SetColumn(value, 1);
                facts.Children.Add(label);
                facts.Children.Add(value);
                _values[i] = value;
            }

            KeepButton = new Button { Content = member.KeepText, HorizontalAlignment = HorizontalAlignment.Stretch };
            AutomationProperties.SetName(KeepButton, member.KeepAccessibleName);

            var layout = new Grid { RowSpacing = 8 };
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var top = new StackPanel { Spacing = 2, Children = { heading, _status } };
            Grid.SetRow(Viewer, 1);
            Grid.SetRow(facts, 2);
            Grid.SetRow(KeepButton, 3);
            layout.Children.Add(top);
            layout.Children.Add(Viewer);
            layout.Children.Add(facts);
            layout.Children.Add(KeepButton);

            _frame = new Border
            {
                Padding = new Thickness(8),
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(2),
                Background = (Brush)resources["CardBackgroundFillColorDefaultBrush"],
                Child = layout,
            };
            Root = _frame;

            member.PropertyChanged += OnMemberChanged;
            Refresh();
        }

        public FrameworkElement Root { get; }

        public ScrollViewer Viewer { get; }

        public Button KeepButton { get; }

        /// <summary>The preview's size at zoom 1.</summary>
        public double ContentWidth => _image.Width is > 0 and var w ? w : Viewer.ViewportWidth;

        public double ContentHeight => _image.Height is > 0 and var h ? h : Viewer.ViewportHeight;

        public void Detach() => _member.PropertyChanged -= OnMemberChanged;

        private void OnMemberChanged(object? sender, PropertyChangedEventArgs e) => Refresh();

        private void Refresh()
        {
            var m = _member;
            var resources = Application.Current.Resources;
            _image.Source = m.Preview;
            _status.Text = m.Status;
            _status.Foreground = (Brush)resources[m.IsExcluded ? "TextFillColorSecondaryBrush" : "TextFillColorPrimaryBrush"];
            string[] values = [m.PixelSize, m.FileSize, m.Format, m.Source, m.Date, m.Exif];
            for (int i = 0; i < values.Length; i++)
            {
                _values[i].Text = values[i];
            }
            // The suggested keeper stands out; excluded copies are dimmed like in the grid.
            _frame.BorderBrush = (Brush)resources[m.IsSuggested ? "AccentFillColorDefaultBrush" : "CardStrokeColorDefaultBrush"];
            _image.Opacity = m.IsExcluded ? 0.5 : 1.0;
            AutomationProperties.SetName(_frame, m.AccessibleName);
        }
    }
}
