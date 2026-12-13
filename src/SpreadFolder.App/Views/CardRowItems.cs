using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Data;
using SpreadFolder.ViewModels;

namespace SpreadFolder.Views;

/// <summary>
/// The cards of one row of the grid, side by side. The grid recycles its rows (CardGrid.xaml): a row that
/// scrolls out is given the cards of a row that scrolls in. An ItemsControl here threw its CardViews away
/// on every new <see cref="Cards"/> and built new ones (about 10 ms a card: a row of 6 stalled the scrolling
/// for 50–100 ms, a jump of the scroll bar that replaces every realized row for about a second). This panel
/// keeps its CardViews and only gives each one its new item (<see cref="FrameworkElement.DataContext"/>;
/// CardView.OnDataContextChanged drops what belonged to the old one and tells the cascade).
/// For UI Automation it is a plain group whose children are the cards' <see cref="ItemViewAutomationPeer"/>.
/// </summary>
public sealed class CardRowItems : StackPanel
{
    public static readonly DependencyProperty CardsProperty = DependencyProperty.Register(
        nameof(Cards), typeof(IReadOnlyList<CardViewModel>), typeof(CardRowItems),
        new PropertyMetadata(null, (d, e) => ((CardRowItems)d).Fill((IReadOnlyList<CardViewModel>?)e.NewValue)));

    public CardRowItems() => Orientation = Orientation.Horizontal;

    public IReadOnlyList<CardViewModel>? Cards
    {
        get => (IReadOnlyList<CardViewModel>?)GetValue(CardsProperty);
        set => SetValue(CardsProperty, value);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new PlainItemsPeer(this, AutomationControlType.Group, "CardRow");

    private void Fill(IReadOnlyList<CardViewModel>? cards)
    {
        int count = cards?.Count ?? 0;
        while (Children.Count > count)
        {
            Children.RemoveAt(Children.Count - 1); // a shorter row (the last one): the spare cards unload
        }

        for (int i = 0; i < count; i++)
        {
            if (i < Children.Count)
            {
                ((CardView)Children[i]).DataContext = cards![i];
            }
            else
            {
                Children.Add(NewCard(cards![i]));
            }
        }
    }

    private static CardView NewCard(CardViewModel item)
    {
        var card = new CardView { Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Top, DataContext = item };
        card.SetBinding(WidthProperty, new Binding("Metrics.CardWidth")
        {
            RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(CardGrid), 1),
        });
        return card;
    }
}
