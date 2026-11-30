namespace FlexTFTP;

internal sealed class AutoCompleteList
{
    private readonly AutoCompleteStringCollection _entries;

    internal AutoCompleteList(TextBox textBox)
    {
        _entries = textBox.AutoCompleteCustomSource ?? new AutoCompleteStringCollection();
        textBox.AutoCompleteCustomSource = _entries;
        textBox.AutoCompleteMode = AutoCompleteMode.SuggestAppend;
        textBox.AutoCompleteSource = AutoCompleteSource.CustomSource;
    }

    internal void AddEntry(string entry)
    {
        if (!_entries.Cast<string>().Contains(entry))
            _entries.Add(entry);
    }

    internal void AddEntries(IEnumerable<string> entries)
    {
        foreach (var entry in entries)
            AddEntry(entry);
    }

    internal void SaveFile(string filePath) => File.WriteAllLines(filePath, _entries.Cast<string>());

    internal void LoadFile(string filePath)
    {
        if (File.Exists(filePath))
            AddEntries(File.ReadLines(filePath));
    }
}
