using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using SpreadFolder.Core.Infrastructure;
using SpreadFolder.Services;

namespace SpreadFolder.Views;

public partial class MainWindow
{
    private readonly Dictionary<string, long> _searchTypingLogTimes = new(StringComparer.Ordinal);

    private void WireSearchDiagnostics()
    {
        ComponentDispatcher.ThreadFilterMessage += OnSearchThreadMessage;
        Closed += (_, _) => ComponentDispatcher.ThreadFilterMessage -= OnSearchThreadMessage;
        AddHandler(PreviewKeyDownEvent, new KeyEventHandler(OnSearchDiagnosticKeyDown), handledEventsToo: true);
        Activated += (_, _) => LogSearchInput("window activated");
        Deactivated += (_, _) => LogSearchInput("window deactivated");
    }

    private void OnSearchThreadMessage(ref MSG message, ref bool handled)
    {
        const int keyDown = 0x0100;
        const int systemKeyDown = 0x0104;
        const int virtualF3 = 0x72;
        const int previouslyDown = 1 << 30;
        // Observe the message before WPF routes it. Leave the dispatch and handled flag alone.
        if (message.message is (keyDown or systemKeyDown) && message.wParam == virtualF3
            && (message.lParam.ToInt64() & previouslyDown) == 0)
        {
            LogSearchInput($"Win32 F3 target=0x{message.hwnd:x}, system={message.message == systemKeyDown}, time={message.time}");
        }
    }

    private void OnSearchDiagnosticKeyDown(object sender, KeyEventArgs e)
    {
        var key = e.Key switch
        {
            Key.System => e.SystemKey,
            Key.ImeProcessed => e.ImeProcessedKey,
            _ => e.Key,
        };
        if (key == Key.F3 && !e.IsRepeat)
        {
            LogSearchInput($"WPF F3 key={e.Key}, handled={e.Handled}, time={e.Timestamp}");
        }
    }

    private void LogSearchTyping(string stage)
    {
        long now = Environment.TickCount64;
        if (_searchTypingLogTimes.TryGetValue(stage, out long last) && now - last < 2_000)
        {
            return;
        }

        _searchTypingLogTimes[stage] = now;
        LogSearchInput($"text input {stage}");
    }

    private void LogSearchInput(string stage)
    {
        var focused = Keyboard.FocusedElement;
        string focus = ReferenceEquals(focused, SearchEdit) ? "SearchEdit"
            : ReferenceEquals(focused, this) ? "MainWindow" : focused?.GetType().Name ?? "none";
        AppLog.Info($"search input: {stage}; main=0x{new WindowInteropHelper(this).Handle:x}, active={IsActive}, "
            + $"focus={focus}, within={IsKeyboardFocusWithin}, modifiers={Keyboard.Modifiers}, "
            + $"tab={_vm.ActivePane.Kind}, view={_vm.ActivePane.CardShape}, split={_vm.IsSplit}, paneAdjust={_vm.IsPaneAdjusting}, "
            + $"rename={_rename.IsOpen}, creating={_creatingItem}, committingRename={_committingRename}, "
            + $"marquee={ActiveList.IsMarqueeRunning}, menu={IsMenuTakingKeys()}, {_cascade.DiagnosticState}, "
            + $"search={SearchBox.IsVisible}/{SearchEdit.IsKeyboardFocusWithin}; {DesktopInputProbe.DescribeCurrentThreadInput()}");
    }
}
