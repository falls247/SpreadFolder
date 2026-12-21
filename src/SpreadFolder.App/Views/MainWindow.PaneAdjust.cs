using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using SpreadFolder.Core.Layout;
using SpreadFolder.ViewModels;

namespace SpreadFolder.Views;

// ---- ペイン調整モード (Ctrl + Shift + P): the keys, and the frames, close buttons and edge grips over the panes ------

public partial class MainWindow
{
    /// <summary>A grip being dragged: the pane whose edge it is, which edge, where the press was (layer coordinates), and the preview frame.</summary>
    private sealed record EdgeDrag(PaneViewModel Pane, PaneDirection Direction, Point Start, Rect From, Border Preview);

    private EdgeDrag? _edgeDrag;

    /// <summary>
    /// A pane pressed in the mode (#25): which, where the press was (layer coordinates), and once it moved past
    /// <see cref="EdgeClick"/> the marks of the drag (the pane's picture under the pointer, the frame on the pane it
    /// would change places with). A release on another pane swaps the two; a release without moving activates it.
    /// </summary>
    private sealed class SwapDrag(PaneViewModel pane, Point start, Rect from)
    {
        public PaneViewModel Pane { get; } = pane;
        public Point Start { get; } = start;
        public Rect From { get; } = from;
        public Border? Ghost { get; set; }
        public Border? Target { get; set; }
        public PaneViewModel? Over { get; set; }
    }

    private SwapDrag? _swapDrag;

    /// <summary>How close (DIP) to a line of another pane (or the area's edge) a dragged edge snaps to it.</summary>
    private const double EdgeSnap = 24;

    /// <summary>A drag shorter than this (DIP) is a click on the grip: the pane grows over its neighbour (as Shift + arrow).</summary>
    private const double EdgeClick = 4;

    private const double GripThickness = 10;

    /// <summary>Called once from the constructor: the layer follows the mode, the layout and the active pane.</summary>
    private void WirePaneAdjust()
    {
        _vm.PropertyChanged += OnPaneAdjustVmChanged;
        PaneAdjustLayer.SizeChanged += (_, _) => QueuePaneAdjustMarks();
        PaneAdjustLayer.MouseLeftButtonDown += OnPaneAdjustLayerDown;
        PaneAdjustLayer.MouseMove += OnPaneAdjustLayerMove;
        PaneAdjustLayer.MouseLeftButtonUp += OnPaneAdjustLayerUp;
        PaneAdjustLayer.LostMouseCapture += (_, _) => CancelSwapDrag();
        PaneAdjustLayer.MouseRightButtonUp += (_, e) => e.Handled = true; // no menu of the list under it
        PaneAdjustLayer.PreviewMouseWheel += (_, e) => e.Handled = true;
        Deactivated += (_, _) => _vm.EndPaneAdjust(); // another window: the mode does not wait behind it
    }

    private void OnPaneAdjustVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(MainViewModel.IsPaneAdjusting):
                ApplyPaneAdjust();
                break;
            case nameof(MainViewModel.ShownLayout) or nameof(MainViewModel.ActivePane) when _vm.IsPaneAdjusting:
                QueuePaneAdjustMarks(); // after BuildPanes and its layout pass: the views are where they will be
                break;
        }
    }

    private void ApplyPaneAdjust()
    {
        bool on = _vm.IsPaneAdjusting;
        CancelEdgeDrag();
        CancelSwapDrag();
        _cascade.CloseAll();
        PaneAdjustLayer.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        PaneAdjustHint.Visibility = PaneAdjustLayer.Visibility;
        HidePagesForDrag(on); // WPF cannot draw over a page (a window of its own); the panes' frames must show on every pane
        if (on)
        {
            EndAddressEdit();
            Focus(); // the keys come to the window (a page or a box may have had them)
            QueuePaneAdjustMarks();
        }
        else
        {
            PaneAdjustLayer.Children.Clear();
        }
    }

    private void QueuePaneAdjustMarks() => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, LayOutPaneAdjustMarks);

    /// <summary>Where <paramref name="view"/> is on the layer.</summary>
    private Rect RectOnLayer(PaneView view) =>
        new(view.TranslatePoint(new Point(0, 0), PaneAdjustLayer), new Size(view.ActualWidth, view.ActualHeight));

    /// <summary>Each pane on screen gets its frame (its colour; thicker for the active one), a close button at its top right and a grip on each edge that has a pane beyond it.</summary>
    private void LayOutPaneAdjustMarks()
    {
        if (!_vm.IsPaneAdjusting || _edgeDrag is not null || _swapDrag is not null)
        {
            return;
        }

        PaneAdjustLayer.Children.Clear();
        var layout = _vm.ShownLayout;
        foreach (var (pane, view) in _shownViews)
        {
            if (!view.IsVisible || !layout.Contains(pane))
            {
                continue;
            }

            var rect = RectOnLayer(view);
            int slot = Math.Max(0, _vm.SlotOf(pane));
            bool active = ReferenceEquals(pane, _vm.ActivePane);

            var tint = new Rectangle { Width = rect.Width, Height = rect.Height, Opacity = active ? 0.15 : 0.35, IsHitTestVisible = false };
            tint.SetResourceReference(Shape.FillProperty, $"Brush.Pane{slot}");
            Place(tint, rect.X, rect.Y);

            var frame = new Border { Width = rect.Width, Height = rect.Height, BorderThickness = new Thickness(active ? 4 : 2), IsHitTestVisible = false };
            frame.SetResourceReference(Border.BorderBrushProperty, $"Brush.Pane{slot}Strong");
            Place(frame, rect.X, rect.Y);

            var close = new Button
            {
                Content = "", // Cancel
                FontFamily = new FontFamily("Segoe MDL2 Assets"),
                FontSize = 14,
                Width = 32,
                Height = 32,
                Cursor = Cursors.Hand,
                ToolTip = "このペインを閉じる（Delete）",
                Focusable = false,
            };
            close.SetResourceReference(Control.BackgroundProperty, "Brush.Surface");
            close.SetResourceReference(Control.ForegroundProperty, "Brush.Text");
            close.SetResourceReference(Control.BorderBrushProperty, $"Brush.Pane{slot}Strong");
            close.Click += (_, _) => _vm.ClosePane(pane);
            Place(close, rect.Right - 40, rect.Y + 8);

            foreach (var direction in new[] { PaneDirection.Left, PaneDirection.Right, PaneDirection.Up, PaneDirection.Down })
            {
                if (layout.Neighbor(pane, direction) is not null)
                {
                    AddGrip(pane, direction, rect, slot);
                }
            }
        }
    }

    private void Place(UIElement element, double x, double y)
    {
        Canvas.SetLeft(element, x);
        Canvas.SetTop(element, y);
        PaneAdjustLayer.Children.Add(element);
    }

    private void AddGrip(PaneViewModel pane, PaneDirection direction, Rect rect, int slot)
    {
        bool horizontal = direction is PaneDirection.Left or PaneDirection.Right;
        double length = Math.Max(24, (horizontal ? rect.Height : rect.Width) * 0.4);
        var grip = new Border
        {
            Width = horizontal ? GripThickness : length,
            Height = horizontal ? length : GripThickness,
            CornerRadius = new CornerRadius(GripThickness / 2),
            Cursor = horizontal ? Cursors.SizeWE : Cursors.SizeNS,
            ToolTip = "ドラッグで辺を動かす（隣の端まで引くと隣を閉じて伸ばす）。クリックで隣まで伸ばす",
        };
        grip.SetResourceReference(Border.BackgroundProperty, $"Brush.Pane{slot}Strong");
        double x = direction switch
        {
            PaneDirection.Left => rect.X + 2,
            PaneDirection.Right => rect.Right - GripThickness - 2,
            _ => rect.X + ((rect.Width - length) / 2),
        };
        double y = direction switch
        {
            PaneDirection.Up => rect.Y + 2,
            PaneDirection.Down => rect.Bottom - GripThickness - 2,
            _ => rect.Y + ((rect.Height - length) / 2),
        };
        Place(grip, x, y);

        grip.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            var preview = new Border { BorderThickness = new Thickness(3), IsHitTestVisible = false, Visibility = Visibility.Collapsed };
            preview.SetResourceReference(Border.BorderBrushProperty, "Brush.Accent");
            PaneAdjustLayer.Children.Add(preview);
            _edgeDrag = new EdgeDrag(pane, direction, e.GetPosition(PaneAdjustLayer), rect, preview);
            grip.CaptureMouse();
        };
        grip.MouseMove += (_, e) =>
        {
            if (_edgeDrag is { } drag && grip.IsMouseCaptured)
            {
                ShowEdgePreview(drag, e.GetPosition(PaneAdjustLayer));
            }
        };
        grip.MouseLeftButtonUp += (_, e) =>
        {
            if (_edgeDrag is not { } drag || !grip.IsMouseCaptured)
            {
                return;
            }

            e.Handled = true;
            var at = e.GetPosition(PaneAdjustLayer);
            _edgeDrag = null;
            grip.ReleaseMouseCapture(); // LostMouseCapture finds no drag: nothing to cancel
            var (width, height) = PaneAreaSize();
            if ((at - drag.Start).Length < EdgeClick)
            {
                _vm.ActivatePane(drag.Pane);
                _vm.ExtendActivePane(drag.Direction, width, height);
            }
            else if (EdgeTarget(drag, at) is { } to)
            {
                _vm.GrowPane(drag.Pane, drag.Direction, to, width, height);
            }

            QueuePaneAdjustMarks(); // also when nothing changed: the preview goes
        };
        grip.LostMouseCapture += (_, _) => CancelEdgeDrag();
    }

    /// <summary>The area the panes share (DIP).</summary>
    private (double Width, double Height) PaneAreaSize() => (PaneArea.ActualWidth, PaneArea.ActualHeight);

    /// <summary>
    /// Where the dragged edge would go, as a coordinate of the layout's unit square: the pointer, snapped to
    /// a line of another pane or the area's edge within <see cref="EdgeSnap"/>; null when it is not outside the edge.
    /// </summary>
    private double? EdgeTarget(EdgeDrag drag, Point at)
    {
        var (width, height) = PaneAreaSize();
        bool horizontal = drag.Direction is PaneDirection.Left or PaneDirection.Right;
        double extent = horizontal ? width : height;
        if (extent <= 0 || !_vm.ShownLayout.Contains(drag.Pane))
        {
            return null;
        }

        var origin = PaneArea.TranslatePoint(new Point(0, 0), PaneAdjustLayer);
        double to = Math.Clamp(((horizontal ? at.X - origin.X : at.Y - origin.Y)) / extent, 0, 1);
        foreach (double stop in _vm.ShownLayout.GrowStops(drag.Pane, drag.Direction))
        {
            if (Math.Abs(stop - to) * extent <= EdgeSnap)
            {
                to = stop;
                break; // nearest first
            }
        }

        double edge = drag.Direction switch
        {
            PaneDirection.Left => (drag.From.Left - origin.X) / extent,
            PaneDirection.Right => (drag.From.Right - origin.X) / extent,
            PaneDirection.Up => (drag.From.Top - origin.Y) / extent,
            _ => (drag.From.Bottom - origin.Y) / extent,
        };
        bool outward = drag.Direction is PaneDirection.Right or PaneDirection.Down ? to > edge + (EdgeClick / extent) : to < edge - (EdgeClick / extent);
        return outward ? to : null;
    }

    /// <summary>The frame the dragged pane would take; red when <see cref="PaneLayout{T}.Grow"/> refuses that place.</summary>
    private void ShowEdgePreview(EdgeDrag drag, Point at)
    {
        if (EdgeTarget(drag, at) is not { } to)
        {
            drag.Preview.Visibility = Visibility.Collapsed;
            return;
        }

        var (width, height) = PaneAreaSize();
        var origin = PaneArea.TranslatePoint(new Point(0, 0), PaneAdjustLayer);
        var r = drag.From;
        double x = origin.X + (to * width), y = origin.Y + (to * height);
        var target = drag.Direction switch
        {
            PaneDirection.Left => new Rect(new Point(x, r.Top), new Point(r.Right, r.Bottom)),
            PaneDirection.Right => new Rect(new Point(r.Left, r.Top), new Point(x, r.Bottom)),
            PaneDirection.Up => new Rect(new Point(r.Left, y), new Point(r.Right, r.Bottom)),
            _ => new Rect(new Point(r.Left, r.Top), new Point(r.Right, y)),
        };
        bool fits = _vm.ShownLayout.Grow(drag.Pane, drag.Direction, to, width, height) is not null;
        drag.Preview.SetResourceReference(Border.BorderBrushProperty, fits ? "Brush.Accent" : "Brush.Danger");
        drag.Preview.Width = target.Width;
        drag.Preview.Height = target.Height;
        Canvas.SetLeft(drag.Preview, target.X);
        Canvas.SetTop(drag.Preview, target.Y);
        drag.Preview.Visibility = Visibility.Visible;
    }

    private void CancelEdgeDrag()
    {
        if (_edgeDrag is not { } drag)
        {
            return;
        }

        _edgeDrag = null;
        PaneAdjustLayer.Children.Remove(drag.Preview);
        if (Mouse.Captured is UIElement held && PaneAdjustLayer.Children.Contains(held))
        {
            held.ReleaseMouseCapture();
        }
    }

    /// <summary>The pane on screen under <paramref name="at"/> (layer coordinates), empty panes too.</summary>
    private (PaneViewModel Pane, Rect Rect)? PaneOnLayerAt(Point at)
    {
        foreach (var (pane, view) in _shownViews)
        {
            var rect = RectOnLayer(view);
            if (view.IsVisible && _vm.ShownLayout.Contains(pane) && rect.Contains(at))
            {
                return (pane, rect);
            }
        }

        return null;
    }

    /// <summary>A press on a pane (not on its button or grips): a click makes it the active pane, a drag moves it onto another (<see cref="SwapDrag"/>).</summary>
    private void OnPaneAdjustLayerDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        var at = e.GetPosition(PaneAdjustLayer);
        if (_edgeDrag is null && PaneOnLayerAt(at) is { } hit)
        {
            _swapDrag = new SwapDrag(hit.Pane, at, hit.Rect);
            PaneAdjustLayer.CaptureMouse();
        }
    }

    private void OnPaneAdjustLayerMove(object sender, MouseEventArgs e)
    {
        if (_swapDrag is not { } drag || !PaneAdjustLayer.IsMouseCaptured)
        {
            return;
        }

        var at = e.GetPosition(PaneAdjustLayer);
        if (drag.Ghost is null)
        {
            if ((at - drag.Start).Length < EdgeClick)
            {
                return;
            }

            BeginSwapMarks(drag);
        }

        // the picture of the dragged pane follows the pointer, at the place it was pressed in it
        Canvas.SetLeft(drag.Ghost, at.X - ((drag.Start.X - drag.From.X) * GhostScale));
        Canvas.SetTop(drag.Ghost, at.Y - ((drag.Start.Y - drag.From.Y) * GhostScale));

        var over = PaneOnLayerAt(at) is { } hit && !ReferenceEquals(hit.Pane, drag.Pane) ? hit : ((PaneViewModel, Rect)?)null;
        drag.Over = over?.Item1;
        if (over is { } target)
        {
            drag.Target!.Width = target.Item2.Width;
            drag.Target.Height = target.Item2.Height;
            Canvas.SetLeft(drag.Target, target.Item2.X);
            Canvas.SetTop(drag.Target, target.Item2.Y);
            drag.Target.Visibility = Visibility.Visible;
        }
        else
        {
            drag.Target!.Visibility = Visibility.Collapsed;
        }
    }

    /// <summary>How big the picture of the dragged pane is, against the pane.</summary>
    private const double GhostScale = 0.4;

    /// <summary>The marks of a swap: the dragged pane dimmed with a dashed frame, its picture under the pointer, and the (hidden) frame of the target.</summary>
    private void BeginSwapMarks(SwapDrag drag)
    {
        var source = new System.Windows.Shapes.Rectangle
        {
            Width = drag.From.Width,
            Height = drag.From.Height,
            StrokeThickness = 3,
            StrokeDashArray = [4, 3],
            Opacity = 0.9,
            IsHitTestVisible = false,
        };
        source.SetResourceReference(Shape.StrokeProperty, "Brush.Accent");
        source.SetResourceReference(Shape.FillProperty, "Brush.Surface");
        Place(source, drag.From.X, drag.From.Y);

        int slot = Math.Max(0, _vm.SlotOf(drag.Pane));
        var title = new TextBlock
        {
            Text = _vm.IsEmptyPane(drag.Pane) ? "空のペイン" : drag.Pane.Title,
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8),
        };
        title.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text");
        drag.Ghost = new Border
        {
            Width = Math.Max(80, drag.From.Width * GhostScale),
            Height = Math.Max(48, drag.From.Height * GhostScale),
            BorderThickness = new Thickness(2),
            CornerRadius = new CornerRadius(6),
            Opacity = 0.85,
            IsHitTestVisible = false,
            Child = title,
        };
        drag.Ghost.SetResourceReference(Border.BackgroundProperty, $"Brush.Pane{slot}");
        drag.Ghost.SetResourceReference(Border.BorderBrushProperty, $"Brush.Pane{slot}Strong");

        var label = new TextBlock
        {
            Text = "⇄ ここと入れ替え",
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        label.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Accent");
        drag.Target = new Border
        {
            BorderThickness = new Thickness(4),
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed,
            Child = label,
        };
        drag.Target.SetResourceReference(Border.BorderBrushProperty, "Brush.Accent");
        drag.Target.SetResourceReference(Border.BackgroundProperty, "Brush.AccentSoft");
        PaneAdjustLayer.Children.Add(drag.Target);
        PaneAdjustLayer.Children.Add(drag.Ghost); // over the target's frame
    }

    private void OnPaneAdjustLayerUp(object sender, MouseButtonEventArgs e)
    {
        if (_swapDrag is not { } drag)
        {
            return;
        }

        e.Handled = true;
        _swapDrag = null;
        PaneAdjustLayer.ReleaseMouseCapture(); // LostMouseCapture finds no drag: nothing to cancel
        if (drag.Ghost is null)
        {
            _vm.ActivatePane(drag.Pane); // a click
        }
        else if (drag.Over is { } target)
        {
            _vm.SwapPanes(drag.Pane, target);
        }

        QueuePaneAdjustMarks(); // the marks of the drag go, the frames follow the panes
    }

    /// <summary>The swap ends without a change (Esc, the capture lost).</summary>
    private void CancelSwapDrag()
    {
        if (_swapDrag is null)
        {
            return;
        }

        _swapDrag = null;
        if (PaneAdjustLayer.IsMouseCaptured)
        {
            PaneAdjustLayer.ReleaseMouseCapture();
        }

        QueuePaneAdjustMarks();
    }

    /// <summary>
    /// A key while the mode is on (the start of OnPreviewKeyDown): every key is the mode's, so none reaches the
    /// list (Delete must close the pane, never delete files). Alt + F4 still closes the window.
    /// </summary>
    private void HandlePaneAdjustKey(KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var mods = Keyboard.Modifiers;
        if (key == Key.F4 && mods == ModifierKeys.Alt)
        {
            return;
        }

        e.Handled = true;
        if (_swapDrag is not null)
        {
            if (key == Key.Escape)
            {
                CancelSwapDrag();
            }

            return;
        }

        if (_edgeDrag is not null)
        {
            if (key == Key.Escape)
            {
                CancelEdgeDrag();
                QueuePaneAdjustMarks();
            }

            return;
        }

        var direction = key switch
        {
            Key.Left => PaneDirection.Left,
            Key.Right => PaneDirection.Right,
            Key.Up => PaneDirection.Up,
            Key.Down => (PaneDirection?)PaneDirection.Down,
            _ => null,
        };
        var (width, height) = PaneAreaSize();
        switch (key)
        {
            case Key.Escape or Key.Enter:
            case Key.P when mods == (ModifierKeys.Control | ModifierKeys.Shift):
                if (!e.IsRepeat)
                {
                    _vm.EndPaneAdjust();
                }

                break;
            case Key.Left or Key.Right or Key.Up or Key.Down when mods == ModifierKeys.None:
                _vm.MoveToPane(direction!.Value);
                break;
            case Key.Left or Key.Right or Key.Up or Key.Down when mods == ModifierKeys.Shift:
                if (!e.IsRepeat)
                {
                    _vm.ExtendActivePane(direction!.Value, width, height);
                }

                break;
            case Key.Left or Key.Right or Key.Up or Key.Down when mods == ModifierKeys.Control:
                _vm.NudgeSplit(direction!.Value, width, height);
                break;
            case Key.Delete or Key.X when mods == ModifierKeys.None:
                if (!e.IsRepeat)
                {
                    _vm.CloseActivePaneCommand.Execute(null);
                }

                break;
            case Key.OemPlus or Key.Add:
            case Key.OemMinus when mods == ModifierKeys.Shift: // = on a Japanese keyboard
                if (!e.IsRepeat)
                {
                    _vm.EqualizePanes();
                }

                break;
            case Key.Tab or Key.F6 when (mods & ~ModifierKeys.Shift) == ModifierKeys.None:
                _vm.SelectAdjacentPane(back: (mods & ModifierKeys.Shift) != 0);
                break;
        }
    }
}
