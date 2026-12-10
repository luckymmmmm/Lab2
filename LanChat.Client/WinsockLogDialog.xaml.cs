using System.Collections.ObjectModel;
using System.Windows;
using LanChat.Contracts;

namespace LanChat.Client;

public sealed record LogLine(string Text, bool IsError);

/// <summary>Живий журнал викликів Winsock: WSAStartup, socket, bind, listen, accept, connect, send, recv, closesocket…</summary>
public partial class WinsockLogDialog : Window
{
    private const int MaxLines = WinsockLog.MaxEntries;
    private readonly ObservableCollection<LogLine> _lines = new();
    private bool _showIo = true;

    public WinsockLogDialog()
    {
        InitializeComponent();
        LogList.ItemsSource = _lines;
        InfoText.Text = WinsockApi.Summary + (WinsockApi.Description.Length > 0 ? $" · {WinsockApi.Description}" : "")
            + ". Кожен рядок — виклик відповідної функції бібліотеки (клієнтської та серверної частини цього застосунку).";
        SourceInitialized += (_, _) => TitleBarTheme.Apply(this, !((App)Application.Current).IsLightTheme());
        Reload();
        WinsockLog.Logged += OnLogged;
        Closed += (_, _) => WinsockLog.Logged -= OnLogged;
    }

    private void OnLogged(WinsockLogEntry entry) => Dispatcher.InvokeAsync(() => Append(entry));

    private bool IsVisibleEntry(WinsockLogEntry entry) => _showIo || entry.Function is not ("send()" or "recv()");

    private void Append(WinsockLogEntry entry)
    {
        if (!IsVisibleEntry(entry)) return;
        _lines.Add(new LogLine(entry.ToString(), entry.IsError));
        while (_lines.Count > MaxLines) _lines.RemoveAt(0);
        CountText.Text = $"Записів: {_lines.Count}";
        LogList.ScrollIntoView(_lines[^1]);
    }

    private void Reload()
    {
        _lines.Clear();
        foreach (var entry in WinsockLog.Snapshot()) if (IsVisibleEntry(entry)) _lines.Add(new LogLine(entry.ToString(), entry.IsError));
        CountText.Text = $"Записів: {_lines.Count}";
        if (_lines.Count > 0) LogList.ScrollIntoView(_lines[^1]);
    }

    private void ToggleIo_Click(object sender, RoutedEventArgs e)
    {
        _showIo = !_showIo;
        IoButton.Content = _showIo ? "Сховати send() / recv()" : "Показати send() / recv()";
        Reload();
    }

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        WinsockLog.Clear();
        Reload();
    }
}
