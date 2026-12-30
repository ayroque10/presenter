using System.Text.Json;

namespace WinUiStarter.Services;

/// <summary>
/// Immutable snapshot of the live Scripture output state and display settings.
/// </summary>
public sealed record ScriptureOutputState(
    string Reference,
    string Text,
    string Translation,
    string FontFamily,
    string SizeMode,
    int CustomFontSize,
    string BackgroundMode,
    string BackgroundColor,
    string MediaUrl);

/// <summary>
/// Manages the active Scripture verse and output display settings shared with the HTTP service.
/// </summary>
public sealed class ScriptureOutputService
{
    private readonly object _gate = new();
    private long _mediaVersion;
    private string? _mediaFilePath;
    private string _mediaMimeType = string.Empty;

    private ScriptureOutputState _state = new(
        Reference: "Genesis 1:1",
        Text: "In the beginning God created the heaven and the earth.",
        Translation: "KJV",
        FontFamily: "Cambria",
        SizeMode: "Auto",
        CustomFontSize: 56,
        BackgroundMode: "None",
        BackgroundColor: "#000000",
        MediaUrl: string.Empty);

    public event Action<ScriptureOutputState>? StateChanged;

    public ScriptureOutputState GetSnapshot()
    {
        lock (_gate)
        {
            return _state;
        }
    }

    public (string? FilePath, string MimeType) GetMediaFile()
    {
        lock (_gate)
        {
            return (_mediaFilePath, _mediaMimeType);
        }
    }

    public string GetSnapshotJson()
    {
        return JsonSerializer.Serialize(GetSnapshot(), JsonOptions);
    }

    public void SetVerse(string reference, string text, string translation)
    {
        ScriptureOutputState updated;
        lock (_gate)
        {
            updated = _state with
            {
                Reference = reference,
                Text = text,
                Translation = translation,
            };
            _state = updated;
        }

        StateChanged?.Invoke(updated);
    }

    public void UpdateDisplaySettings(string fontFamily, string sizeMode, int customFontSize)
    {
        ScriptureOutputState updated;
        lock (_gate)
        {
            updated = _state with
            {
                FontFamily = fontFamily,
                SizeMode = sizeMode,
                CustomFontSize = Math.Clamp(customFontSize, 24, 140),
            };
            _state = updated;
        }

        StateChanged?.Invoke(updated);
    }

    public void UpdateBackgroundSettings(string backgroundMode, string backgroundColor, string? mediaFilePath = null)
    {
        ScriptureOutputState updated;
        lock (_gate)
        {
            if (mediaFilePath is not null)
            {
                _mediaFilePath = mediaFilePath;
                _mediaMimeType = ResolveMimeType(mediaFilePath);
                _mediaVersion++;
            }

            var mediaUrl = (backgroundMode is "Image" or "Video") && !string.IsNullOrEmpty(_mediaFilePath)
                ? $"/api/scripture/media?v={_mediaVersion}"
                : string.Empty;

            updated = _state with
            {
                BackgroundMode = backgroundMode,
                BackgroundColor = string.IsNullOrWhiteSpace(backgroundColor) ? "#000000" : backgroundColor,
                MediaUrl = mediaUrl,
            };
            _state = updated;
        }

        StateChanged?.Invoke(updated);
    }

    private static string ResolveMimeType(string path)
    {
        return Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".webp" => "image/webp",
            ".gif" => "image/gif",
            ".bmp" => "image/bmp",
            ".mp4" or ".m4v" => "video/mp4",
            ".webm" => "video/webm",
            ".mov" => "video/quicktime",
            _ => "application/octet-stream",
        };
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };
}
