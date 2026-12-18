using AlbumManager.App.ViewModels;
using AlbumManager.Core.Model;
using AlbumManager.Core.Planning;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.UI.Xaml.Shapes;
using Windows.System;
using Windows.UI.Core;

namespace AlbumManager.App.Views;

/// <summary>What the review grid passes to the editor.</summary>
/// <param name="Files">The images in the order shown, for next/previous.</param>
/// <param name="File">The image to open.</param>
public sealed record CropEditorArgs(IReadOnlyList<string> Files, string File);

/// <summary>
/// The crop editor's drawing and input. The frame is drawn in screen pixels from the plan;
/// moves and resizes are worked out in image pixels with <see cref="CropFrame"/> and stored
/// when the pointer is released (or at once for keys).
/// </summary>
public sealed partial class CropEditorPage : Page
{
    private const double StagePadding = 8;

    private double _scale = 1;
    private double _offsetX, _offsetY;   // the image's place on the board (pad canvas)
    private CropRect _frame;
    private CropRect _dragStartFrame;
    private Windows.Foundation.Point _dragStart;
    private FrameCorner? _corner;
    private bool _dragging;

    public CropEditorPage()
    {
        InitializeComponent();
        // Focus set in OnNavigatedTo does not stick (the page is not in the tree yet), so the
        // keys would do nothing until the first click.
        Loaded += (_, _) => DispatcherQueue.TryEnqueue(() => StageHost.Focus(FocusState.Programmatic));
    }

    public CropEditorViewModel ViewModel { get; private set; } = null!;

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        var args = (CropEditorArgs)e.Parameter;
        var services = App.Current.Services;
        ViewModel = new CropEditorViewModel(services.Shell.Project!, args.Files, args.File, services.Localizer, services.Thumbnails);
        ViewModel.PlanChanged += (_, _) => Draw();
        Bindings.Update();
        Draw();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        ViewModel.Detach();
    }

    private void OnBack(object sender, RoutedEventArgs e)
    {
        if (Frame.CanGoBack)
        {
            Frame.GoBack();
        }
    }

    private void OnStageSizeChanged(object sender, SizeChangedEventArgs e) => Draw();

    // ---- drawing ----

    private void Draw()
    {
        if (ViewModel?.Plan is not { } plan || Stage.ActualWidth <= 0)
        {
            return;
        }
        double cw = plan.Pad?.CanvasWidth ?? plan.Width, ch = plan.Pad?.CanvasHeight ?? plan.Height;
        _scale = Math.Min((Stage.ActualWidth - 2 * StagePadding) / cw, (Stage.ActualHeight - 2 * StagePadding) / ch);
        Board.Width = cw * _scale;
        Board.Height = ch * _scale;
        Board.Margin = new Thickness((Stage.ActualWidth - Board.Width) / 2, (Stage.ActualHeight - Board.Height) / 2, 0, 0);
        _offsetX = plan.Pad?.ImageX ?? 0;
        _offsetY = plan.Pad?.ImageY ?? 0;
        Place(Photo, _offsetX, _offsetY, plan.Width, plan.Height);

        FacesLayer.Children.Clear();
        foreach (var f in plan.Faces)
        {
            var box = new Rectangle { Stroke = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(255, 76, 194, 255)), StrokeThickness = 1.5, IsHitTestVisible = false };
            Place(box, _offsetX + f.X * plan.Width, _offsetY + f.Y * plan.Height, f.Width * plan.Width, f.Height * plan.Height);
            FacesLayer.Children.Add(box);
        }

        _frame = plan.Crop ?? plan.Pad!.Window;
        DrawFrame(_frame, editable: plan.Fit == FitMode.Crop);
    }

    private void DrawFrame(CropRect frame, bool editable)
    {
        // The frame is in image pixels for crop, canvas pixels for pad.
        double ox = editable ? _offsetX : 0, oy = editable ? _offsetY : 0;
        double l = ox + frame.X, t = oy + frame.Y, r = l + frame.Width, b = t + frame.Height;
        double cw = Board.Width / _scale, ch = Board.Height / _scale;
        Place(ShadeTop, 0, 0, cw, t);
        Place(ShadeBottom, 0, b, cw, ch - b);
        Place(ShadeLeft, 0, t, l, frame.Height);
        Place(ShadeRight, r, t, cw - r, frame.Height);
        Place(CropBorder, l, t, frame.Width, frame.Height);

        var visibility = editable ? Visibility.Visible : Visibility.Collapsed;
        foreach (var (handle, x, y) in new[] { (HandleTopLeft, l, t), (HandleTopRight, r, t), (HandleBottomLeft, l, b), (HandleBottomRight, r, b) })
        {
            handle.Visibility = visibility;
            Canvas.SetLeft(handle, x * _scale - handle.Width / 2);
            Canvas.SetTop(handle, y * _scale - handle.Height / 2);
        }
        CropBorder.IsHitTestVisible = editable;
    }

    private void Place(FrameworkElement element, double x, double y, double w, double h)
    {
        Canvas.SetLeft(element, x * _scale);
        Canvas.SetTop(element, y * _scale);
        element.Width = Math.Max(0, w * _scale);
        element.Height = Math.Max(0, h * _scale);
    }

    // ---- pointer ----

    private void OnFramePressed(object sender, PointerRoutedEventArgs e) => StartDrag(e, null);

    private void OnHandlePressed(object sender, PointerRoutedEventArgs e) =>
        StartDrag(e, Enum.Parse<FrameCorner>((string)((FrameworkElement)sender).Tag));

    private void StartDrag(PointerRoutedEventArgs e, FrameCorner? corner)
    {
        if (!ViewModel.IsCrop)
        {
            return;
        }
        _dragging = true;
        _corner = corner;
        _dragStart = e.GetCurrentPoint(Board).Position;
        _dragStartFrame = _frame;
        ((UIElement)e.OriginalSource).CapturePointer(e.Pointer);
        StageHost.Focus(FocusState.Pointer);
        e.Handled = true;
    }

    private void OnPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_dragging)
        {
            return;
        }
        var p = e.GetCurrentPoint(Board).Position;
        var plan = ViewModel.Plan;
        var settings = ViewModel.Settings.ToCropSettings();
        _frame = _corner is { } corner
            ? CropFrame.ResizeFromCorner(_dragStartFrame, corner, p.X / _scale - _offsetX, p.Y / _scale - _offsetY, plan.Width, plan.Height, settings)
            : CropFrame.Move(_dragStartFrame, (int)Math.Round((p.X - _dragStart.X) / _scale), (int)Math.Round((p.Y - _dragStart.Y) / _scale), plan.Width, plan.Height);
        DrawFrame(_frame, editable: true);
        ViewModel.ShowFrame(_frame);
        e.Handled = true;
    }

    private void OnPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (!_dragging)
        {
            return;
        }
        _dragging = false;
        ((UIElement)sender).ReleasePointerCaptures();
        if (_frame != _dragStartFrame)
        {
            ViewModel.SetCrop(_frame);
        }
    }

    // ---- keyboard: arrows move, Shift = 10× step, + / - resize ----

    private void OnStageKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (!ViewModel.IsCrop || IsDown(VirtualKey.Control))
        {
            return;
        }
        var plan = ViewModel.Plan;
        int step = Step(plan, fast: IsDown(VirtualKey.Shift));
        CropRect? next = e.Key switch
        {
            VirtualKey.Left => CropFrame.Move(_frame, -step, 0, plan.Width, plan.Height),
            VirtualKey.Right => CropFrame.Move(_frame, step, 0, plan.Width, plan.Height),
            VirtualKey.Up => CropFrame.Move(_frame, 0, -step, plan.Width, plan.Height),
            VirtualKey.Down => CropFrame.Move(_frame, 0, step, plan.Width, plan.Height),
            _ => null,
        };
        Apply(next, e);
    }

    // + and - come from the typed character: the key that types "+" differs by layout
    // (Shift+3 on a Hungarian keyboard, Shift+= on a US one, and the numpad on both).
    private void OnStageCharacterReceived(UIElement sender, CharacterReceivedRoutedEventArgs e)
    {
        if (!ViewModel.IsCrop || IsDown(VirtualKey.Control))
        {
            return;
        }
        var plan = ViewModel.Plan;
        int delta = e.Character switch
        {
            '+' or '=' => 2 * Step(plan, fast: false),
            '-' or '\u2212' => -2 * Step(plan, fast: false),
            _ => 0,
        };
        if (delta != 0)
        {
            Apply(CropFrame.Resize(_frame, _frame.Width + delta, plan.Width, plan.Height, ViewModel.Settings.ToCropSettings()), e);
        }
    }

    // Shift speeds up the arrows only: on most layouts "+" itself needs Shift.
    private static int Step(ImagePlan plan, bool fast) =>
        Math.Max(1, (int)Math.Round(Math.Max(plan.Width, plan.Height) * (fast ? 0.05 : 0.005)));

    private void Apply(CropRect? next, RoutedEventArgs e)
    {
        if (next is not { } frame)
        {
            return;
        }
        if (frame != _frame)
        {
            ViewModel.SetCrop(frame);
        }
        switch (e)
        {
            case KeyRoutedEventArgs k: k.Handled = true; break;
            case CharacterReceivedRoutedEventArgs c: c.Handled = true; break;
        }
    }

    private static bool IsDown(VirtualKey key) =>
        InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(CoreVirtualKeyStates.Down);
}
