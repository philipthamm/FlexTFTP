using FlexTFTP.Properties;
using Timer = System.Windows.Forms.Timer;

namespace FlexTFTP;

internal sealed class OutputBox : IDisposable
{
    private const int MaxLinkLength = 45;
    private const string HistoryTextFileSuffix = ".text.conf";
    private const string HistoryIndexFileSuffix = ".index.conf";

    private readonly RichTextBox _richTextBox;
    private readonly FlexTftpForm _form;
    private readonly List<FileLink> _links = new();
    private readonly ToolTip _hoverTip = new();
    private readonly Timer _toolTipTimer = new() { Interval = 50 };
    private readonly ContextMenuStrip _menu = new();
    private bool _clearOnNextWrite;

    internal OutputBox(FlexTftpForm form, RichTextBox richTextBox)
    {
        _form = form;
        _richTextBox = richTextBox;

        _menu.Items.Add("Clear", null, (_, _) => Clear());
        _richTextBox.ContextMenuStrip = _menu;
        _richTextBox.MouseMove += MouseMove;
        _richTextBox.MouseClick += MouseClick;

        _toolTipTimer.Tick += (_, _) => _toolTipTimer.Stop();
    }

    internal void ClearOnNextWrite() => _clearOnNextWrite = true;

    internal void Clear()
    {
        _richTextBox.Clear();
        _links.Clear();
        _richTextBox.Enabled = false;
        _richTextBox.Enabled = true;
    }

    internal bool PathIsKnown(string path) => _links.Any(link => link.Path == path);

    internal void Add(string text) => Append(text, scroll: true);

    internal void AddLine(string text, bool scroll = true) => Append(text + Environment.NewLine, scroll);

    internal void AddLine(string text, Color color, bool time = false)
    {
        if (time)
            Append($"[{DateTime.Now:HH:mm:ss}] ", scroll: true, Color.DarkGray);
        Append(text + Environment.NewLine, scroll: true, color);
    }

    internal void AddLine(string text, FontFamily fontFamily, float size, bool scroll)
    {
        using var font = new Font(fontFamily, size);
        Append(text + Environment.NewLine, scroll, font: font);
    }

    private void Append(string text, bool scroll, Color? color = null, Font? font = null)
    {
        if (_clearOnNextWrite)
        {
            _clearOnNextWrite = false;
            Clear();
        }

        if (color != null || font != null)
        {
            _richTextBox.SelectionStart = _richTextBox.TextLength;
            _richTextBox.SelectionLength = 0;
            if (color is { } textColor)
                _richTextBox.SelectionColor = textColor;
            if (font != null)
                _richTextBox.SelectionFont = font;
        }

        _richTextBox.AppendText(text);
        if (scroll)
            Utils.ScrollToBottom(_richTextBox);
        if (color != null || font != null)
            _richTextBox.SelectionColor = _richTextBox.ForeColor;
    }

    internal void AddFilePath(string path)
    {
        string displayPath = path;
        string aliasPath = Path.GetDirectoryName(path) + "/alias.flextftp";
        if (File.Exists(path) && File.Exists(aliasPath) && File.ReadLines(aliasPath).LastOrDefault() is { } alias)
            displayPath = $"{Path.GetFileName(path)} '{alias}'";

        if (displayPath.Length > MaxLinkLength && !Settings.Default.ShowFullPath)
            displayPath = displayPath[^MaxLinkLength..];

        using var font = new Font(_richTextBox.Font.FontFamily, 8F, FontStyle.Underline);
        string text = $"[{_links.Count + 1}] {displayPath}";
        Append(text + Environment.NewLine, scroll: true, Color.Blue, font);
        _links.Add(new FileLink(path, displayPath));
    }

    private void MouseMove(object? sender, MouseEventArgs e)
    {
        if (_toolTipTimer.Enabled)
            return;

        var link = GetFileLink(_richTextBox.GetCharIndexFromPosition(e.Location));
        if (link == null)
        {
            if (!string.IsNullOrEmpty(_hoverTip.GetToolTip(_form)))
                _hoverTip.Hide(_form);

            _richTextBox.Cursor = Cursors.Arrow;
        }
        else
        {
            _richTextBox.Cursor = Cursors.Hand;
            if (string.IsNullOrEmpty(_hoverTip.GetToolTip(_form)))
            {
                var position = _richTextBox.Location;
                _hoverTip.Show(link.Path, _form, position.X + e.X + 20, position.Y + e.Y + 40, 10000);
            }
        }

        _toolTipTimer.Start();
    }

    private void MouseClick(object? sender, MouseEventArgs e)
    {
        if (GetFileLink(_richTextBox.GetCharIndexFromPosition(e.Location)) is { } link)
            _form.SetFilePath(link.Path);
    }

    private FileLink? GetFileLink(int position)
    {
        string text = _richTextBox.Text;
        if (position < 0 || position >= text.Length || text[position] == '\n')
            return null;

        int start = text.LastIndexOf('\n', position) + 1;
        if (text[start] != '[')
            return null;

        int end = text.IndexOf(']', start + 1, Math.Min(5, text.Length - start - 1));
        if (end < 0 || !int.TryParse(text.AsSpan(start + 1, end - start - 1), out int index) ||
            index <= 0 || index > _links.Count)
            return null;

        return _links[index - 1];
    }

    internal void LoadFile(string basePath)
    {
        string textPath = basePath + HistoryTextFileSuffix;
        string indexPath = basePath + HistoryIndexFileSuffix;
        if (!File.Exists(textPath) || !File.Exists(indexPath))
            return;

        _clearOnNextWrite = false;
        Clear();
        _richTextBox.LoadFile(textPath);
        foreach (var line in File.ReadLines(indexPath))
        {
            var fields = line.Split('|');
            if (fields.Length >= 2)
                _links.Add(new FileLink(fields[0], fields[1]));
        }

        Utils.ScrollToBottom(_richTextBox);
    }

    internal void SaveFile(string basePath)
    {
        _richTextBox.SaveFile(basePath + HistoryTextFileSuffix);
        File.WriteAllLines(basePath + HistoryIndexFileSuffix, _links.Select(link => $"{link.Path}|{link.Alias}"));
    }

    public void Dispose()
    {
        _richTextBox.MouseMove -= MouseMove;
        _richTextBox.MouseClick -= MouseClick;
        _toolTipTimer.Dispose();
        _hoverTip.Dispose();
        _menu.Dispose();
    }

    private sealed record FileLink(string Path, string Alias);
}
