using System.Text.Json;

namespace WinUiStarter.Services;

/// <summary>
/// Immutable snapshot of the live Songs output state and per-song display mode.
/// </summary>
public sealed record SongOutputState(
    string SongTitle,
    string SectionLabel,
    string Lyrics,
    string OutputMode,
    string FontFamily,
    string SizeMode,
    int CustomFontSize,
    string BackgroundMode,
    string BackgroundColor);

/// <summary>
/// Manages the active Song slide and output settings shared with /output/songs and the Songs preview.
/// </summary>
public sealed class SongOutputService
{
    private readonly object _gate = new();
    private SongOutputState _state = new(
        SongTitle: string.Empty,
        SectionLabel: string.Empty,
        Lyrics: string.Empty,
        OutputMode: "Normal",
        FontFamily: "Cambria",
        SizeMode: "Auto",
        CustomFontSize: 56,
        BackgroundMode: "None",
        BackgroundColor: "#000000");

    public event Action<SongOutputState>? StateChanged;

    public SongOutputState GetSnapshot()
    {
        lock (_gate)
        {
            return _state;
        }
    }

    public string GetSnapshotJson()
    {
        return JsonSerializer.Serialize(GetSnapshot(), JsonOptions);
    }

    public void SetSongSlide(
        string songTitle,
        string sectionLabel,
        string lyrics,
        string outputMode,
        string fontFamily,
        string sizeMode,
        int customFontSize,
        string backgroundMode,
        string backgroundColor)
    {
        SongOutputState updated;
        lock (_gate)
        {
            updated = new SongOutputState(
                SongTitle: songTitle,
                SectionLabel: sectionLabel,
                Lyrics: lyrics,
                OutputMode: outputMode,
                FontFamily: fontFamily,
                SizeMode: sizeMode,
                CustomFontSize: Math.Clamp(customFontSize, 24, 140),
                BackgroundMode: backgroundMode,
                BackgroundColor: string.IsNullOrWhiteSpace(backgroundColor) ? "#000000" : backgroundColor);
            _state = updated;
        }

        StateChanged?.Invoke(updated);
    }

    public void Clear()
    {
        SongOutputState updated;
        lock (_gate)
        {
            updated = _state with
            {
                SongTitle = string.Empty,
                SectionLabel = string.Empty,
                Lyrics = string.Empty,
            };
            _state = updated;
        }

        StateChanged?.Invoke(updated);
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };
}
