using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SpreadFolder.Core.Paths;

namespace SpreadFolder.Views;

/// <summary>
/// ブックマークの追加・編集: a name and a URL. The URL is what a browser tab shows: typed as in the address bar
/// (<c>www.example.com</c> gets <c>https://</c>, <see cref="WebAddress.FromTyped"/>) or an absolute http / https / file
/// URL. OK stays disabled while the name is blank or the URL is none; <see cref="Result"/> holds both after OK.
/// </summary>
public partial class BookmarkDialog : Window
{
    public BookmarkDialog(string title, string name, string url)
    {
        InitializeComponent();
        Title = title;
        TitleText.Text = title;
        NameBox.Text = name;
        UrlBox.Text = url;
        UpdateOk();
        Loaded += (_, _) =>
        {
            var first = name.Length == 0 && url.Length > 0 ? NameBox : url.Length == 0 ? UrlBox : NameBox;
            first.Focus();
            first.SelectAll();
        };
        SourceInitialized += (_, _) => (Application.Current as App)?.Theme?.ApplyTitleBar(this);
        PreviewKeyDown += (_, e) =>
        {
            if (e.IsRepeat && e.Key == Key.Enter)
            {
                e.Handled = true; // an Enter still held from the menu item that opened the dialog
            }
        };
    }

    /// <summary>The trimmed name and the absolute URL after OK; null while open or after キャンセル.</summary>
    public (string Name, string Url)? Result { get; private set; }

    /// <summary>The URL the text stands for: typed as in the address bar, or any URL a browser tab shows.</summary>
    private static string? UrlOf(string text)
    {
        string trimmed = text.Trim();
        return WebAddress.FromTyped(trimmed) ?? (WebAddress.IsShowable(trimmed) ? trimmed : null);
    }

    private void OnTextChanged(object sender, TextChangedEventArgs e) => UpdateOk();

    private void UpdateOk()
    {
        bool urlOk = UrlOf(UrlBox.Text) is not null;
        UrlError.Visibility = urlOk || UrlBox.Text.Trim().Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        OkButton.IsEnabled = urlOk && !string.IsNullOrWhiteSpace(NameBox.Text);
    }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        if (UrlOf(UrlBox.Text) is not { } url || NameBox.Text.Trim() is not { Length: > 0 } name)
        {
            return;
        }

        Result = (name, url);
        DialogResult = true;
    }
}
