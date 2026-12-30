using System.ComponentModel;

namespace WinUiStarter.Models;

/// <summary>
/// Metadata for a discovered SQLite Bible translation.
/// </summary>
public sealed record BibleTranslation(
    string Code,
    string Title,
    string License,
    string DbPath,
    string BooksTable,
    string VersesTable)
{
    public string DisplayName => Code;
    public string FullDescription => string.IsNullOrWhiteSpace(Title) ? Code : $"{Code} — {Title}";
}

/// <summary>
/// Represents a single Bible book within a translation.
/// </summary>
public sealed record BibleBook(int Id, string Name);

/// <summary>
/// Represents a single verse within a chapter.
/// </summary>
public sealed record BibleVerse(int BookId, int Chapter, int Verse, string Text);

/// <summary>
/// Represents a verse match returned by full-text search.
/// </summary>
public sealed record BibleSearchResult(
    int BookId,
    string BookName,
    int Chapter,
    int Verse,
    string Text)
{
    public string Reference => $"{BookName} {Chapter}:{Verse}";
}

/// <summary>
/// Auto-complete suggestion for the Scripture search bar.
/// </summary>
public sealed record ScriptureSuggestion(
    string Reference,
    string PreviewText,
    int BookId,
    int Chapter,
    int? Verse)
{
    public string DisplayText => string.IsNullOrEmpty(PreviewText)
        ? Reference
        : $"{Reference} — {PreviewText}";

    public override string ToString() => DisplayText;
}

/// <summary>
/// Public bindable verse item for WinUI 3 ListView rendering.
/// </summary>
public sealed class VerseRow : INotifyPropertyChanged
{
    private double _fontSize;

    public VerseRow(int bookId, int chapter, int verse, string text, double fontSize)
    {
        BookId = bookId;
        Chapter = chapter;
        Verse = verse;
        Text = text;
        _fontSize = fontSize;
    }

    public int BookId { get; }
    public int Chapter { get; }
    public int Verse { get; }
    public string Text { get; }

    public double FontSize
    {
        get => _fontSize;
        set
        {
            if (Math.Abs(_fontSize - value) > 0.01)
            {
                _fontSize = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FontSize)));
            }
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}
