using SpreadFolder.Core.Infrastructure;

namespace SpreadFolder.Core.Stores;

/// <summary>All data files under <c>%LOCALAPPDATA%\SpreadFolder\</c> (§13.1).</summary>
public sealed class DataStores
{
    public DataStores(string dataDirectory, IClock clock)
    {
        DataDirectory = dataDirectory;
        Registered = new RegisteredFoldersStore(Path.Combine(dataDirectory, RegisteredFoldersStore.DefaultFileName), clock);
        Files = new RegisteredFoldersStore(Path.Combine(dataDirectory, RegisteredFoldersStore.FilesFileName), clock, PathKind.File);
        History = new HistoryStore(Path.Combine(dataDirectory, HistoryStore.DefaultFileName), clock);
        Pins = new PinStore(Path.Combine(dataDirectory, PinStore.DefaultFileName), clock);
        Excluded = new ExcludedStore(Path.Combine(dataDirectory, ExcludedStore.DefaultFileName), clock);
        Settings = new SettingsStore(Path.Combine(dataDirectory, SettingsStore.DefaultFileName), clock);
        CardOrders = new CardOrderStore(Path.Combine(dataDirectory, CardOrderStore.DefaultFileName), clock);
        Panes = new RegisteredPanesStore(Path.Combine(dataDirectory, RegisteredPanesStore.DefaultFileName), clock);
        Bookmarks = new BookmarksStore(Path.Combine(dataDirectory, BookmarksStore.DefaultFileName), clock);
    }

    public static string DefaultDataDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SpreadFolder");

    public string DataDirectory { get; }

    public RegisteredFoldersStore Registered { get; }

    /// <summary>登録ファイル: files listed above 登録フォルダ, opened with a click.</summary>
    public RegisteredFoldersStore Files { get; }

    public HistoryStore History { get; }

    public PinStore Pins { get; }

    public ExcludedStore Excluded { get; }

    public SettingsStore Settings { get; }

    /// <summary>Drag &amp; drop order of the top level of "最近の履歴" and "よく使う項目".</summary>
    public CardOrderStore CardOrders { get; }

    /// <summary>登録ペイン: saved pane groups.</summary>
    public RegisteredPanesStore Panes { get; }

    /// <summary>ブックマーク: web pages opened in a browser tab.</summary>
    public BookmarksStore Bookmarks { get; }

    /// <summary>The browser tabs' profile (cookies, cache): WebView2's user data folder. Not a store.</summary>
    public string WebViewDirectory => Path.Combine(DataDirectory, "WebView2");

    public IEnumerable<StoreBase> All => [Registered, Files, History, Pins, Excluded, Settings, CardOrders, Panes, Bookmarks];

    /// <summary>Loads every store (blocking I/O).</summary>
    public void LoadAll()
    {
        try
        {
            Directory.CreateDirectory(DataDirectory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Error($"Could not create data folder {DataDirectory}", ex);
        }

        foreach (var store in All)
        {
            store.Load();
        }
    }

    public void FlushAll()
    {
        foreach (var store in All)
        {
            try
            {
                store.Flush();
            }
            catch (Exception ex)
            {
                AppLog.Error($"Could not save {store.FilePath}", ex);
            }
        }
    }
}
