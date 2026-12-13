using System.Windows;
using System.Windows.Controls;
using SpreadFolder.ViewModels;

namespace SpreadFolder.Views;

/// <summary>
/// A row of a grouped sidebar section: a 登録グループ heading (or a ブックマーク folder) gets <see cref="Group"/>, an
/// entry <see cref="Item"/>.
/// </summary>
public sealed class SidebarRowTemplateSelector : DataTemplateSelector
{
    public DataTemplate? Group { get; set; }

    public DataTemplate? Item { get; set; }

    public override DataTemplate? SelectTemplate(object item, DependencyObject container) =>
        item is SidebarGroupViewModel or BookmarkFolderViewModel ? Group : Item;
}
