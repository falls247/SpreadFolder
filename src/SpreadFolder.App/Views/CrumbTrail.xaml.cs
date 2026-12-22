using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SpreadFolder.ViewModels;

namespace SpreadFolder.Views;

/// <summary>
/// The crumbs of an address bar (<see cref="PaneViewModel.Breadcrumbs"/>; the first ones give way to "…" when they do not
/// fit, <see cref="TrailPanel"/>): the toolbar's, and a pane's own (#34, <see cref="PaneView"/>). A click navigates
/// (<c>NavigateCrumbCommand</c> of the window). The pointer events of a crumb go to the window, which hangs the cascade on
/// it (<c>MainWindow.WireCrumbs</c>): their sender is the crumb's element, its DataContext the <see cref="BreadcrumbItem"/>.
/// </summary>
public partial class CrumbTrail : UserControl
{
    public static readonly DependencyProperty CrumbsProperty = DependencyProperty.Register(
        nameof(Crumbs), typeof(IReadOnlyList<BreadcrumbItem>), typeof(CrumbTrail),
        new PropertyMetadata(null, (d, e) => ((CrumbTrail)d).ReportGone(e.OldValue as IReadOnlyList<BreadcrumbItem>)));

    public static readonly DependencyProperty FullPathProperty =
        DependencyProperty.Register(nameof(FullPath), typeof(string), typeof(CrumbTrail), new PropertyMetadata(null));

    public CrumbTrail()
    {
        InitializeComponent();
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible)
            {
                ReportGone(Crumbs);
            }
        };
    }

    public IReadOnlyList<BreadcrumbItem>? Crumbs
    {
        get => (IReadOnlyList<BreadcrumbItem>?)GetValue(CrumbsProperty);
        set => SetValue(CrumbsProperty, value);
    }

    /// <summary>The whole path: the tooltip of the "…".</summary>
    public string? FullPath
    {
        get => (string?)GetValue(FullPathProperty);
        set => SetValue(FullPathProperty, value);
    }

    public event MouseEventHandler? CrumbEntered;

    public event MouseEventHandler? CrumbMoved;

    public event MouseEventHandler? CrumbLeft;

    public event MouseButtonEventHandler? CrumbPressed;

    /// <summary>
    /// A crumb is no longer on screen. Crumbs are replaced without input (the path changes, another tab or pane, the bar
    /// hides), and an element that goes away raises no MouseLeave: the window calls off the list under it, or a hover
    /// waiting to open one.
    /// </summary>
    public event Action<BreadcrumbItem>? CrumbGone;

    private void ReportGone(IReadOnlyList<BreadcrumbItem>? crumbs)
    {
        foreach (var crumb in crumbs ?? [])
        {
            CrumbGone?.Invoke(crumb);
        }
    }

    private void OnEnter(object sender, MouseEventArgs e) => CrumbEntered?.Invoke(sender, e);

    private void OnMove(object sender, MouseEventArgs e) => CrumbMoved?.Invoke(sender, e);

    private void OnLeave(object sender, MouseEventArgs e) => CrumbLeft?.Invoke(sender, e);

    private void OnPress(object sender, MouseButtonEventArgs e) => CrumbPressed?.Invoke(sender, e);
}
