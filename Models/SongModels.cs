namespace WinUiStarter.Models;

/// <summary>
/// Represents a song and its per-song output configuration.
/// </summary>
public sealed record SongRecord(
    int Id,
    string Title,
    string Author,
    string OutputMode,
    string FontFamily,
    string SizeMode,
    int CustomFontSize,
    string BackgroundMode,
    string BackgroundColor)
{
    public string Subtitle => string.IsNullOrWhiteSpace(Author)
        ? OutputModeLabel
        : $"{Author} • {OutputModeLabel}";

    public string OutputModeLabel => string.Equals(OutputMode, "LowerThird", StringComparison.OrdinalIgnoreCase)
        ? "Lower Third"
        : "Normal";
}

/// <summary>
/// Represents a single clickable lyric section (Verse, Chorus, Bridge, etc.) of a song.
/// </summary>
public sealed record SongSection(
    int Id,
    int SongId,
    int SortOrder,
    string Label,
    string Lyrics);
