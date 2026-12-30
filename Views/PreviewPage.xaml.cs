using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.UI;
using WinUiStarter.Services;

namespace WinUiStarter.Views;

/// <summary>
/// Universal 16:9 previewer for both /output/scripture and /output/songs.
/// </summary>
public sealed partial class PreviewPage : Page
{
    private bool _isSubscribed;
    private string _latestChannel = "Scripture";

    public PreviewPage()
    {
        InitializeComponent();
    }

    private void Page_Loaded(object sender, RoutedEventArgs e)
    {
        if (Application.Current is not App app)
        {
            return;
        }

        if (!_isSubscribed)
        {
            app.OutputService.StateChanged += OnScriptureStateChanged;
            app.SongOutputService.StateChanged += OnSongStateChanged;
            _isSubscribed = true;
        }

        RefreshActivePreview();
    }

    private void Page_Unloaded(object sender, RoutedEventArgs e)
    {
        if (_isSubscribed && Application.Current is App app)
        {
            app.OutputService.StateChanged -= OnScriptureStateChanged;
            app.SongOutputService.StateChanged -= OnSongStateChanged;
            _isSubscribed = false;
        }
    }

    private void OnScriptureStateChanged(ScriptureOutputState state)
    {
        _latestChannel = "Scripture";
        DispatcherQueue.TryEnqueue(RefreshActivePreview);
    }

    private void OnSongStateChanged(SongOutputState state)
    {
        _latestChannel = "Songs";
        DispatcherQueue.TryEnqueue(RefreshActivePreview);
    }

    private void SourceComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (IsLoaded)
        {
            RefreshActivePreview();
        }
    }

    private string GetEffectiveChannel()
    {
        var selected = (SourceComboBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "Auto";
        return string.Equals(selected, "Auto", StringComparison.OrdinalIgnoreCase)
            ? _latestChannel
            : selected;
    }

    private void RefreshActivePreview()
    {
        if (Application.Current is not App app)
        {
            return;
        }

        if (string.Equals(GetEffectiveChannel(), "Songs", StringComparison.OrdinalIgnoreCase))
        {
            RenderSong(app.SongOutputService.GetSnapshot());
        }
        else
        {
            RenderScripture(app, app.OutputService.GetSnapshot());
        }
    }

    private void RenderScripture(App app, ScriptureOutputState state)
    {
        LowerThirdLayer.Visibility = Visibility.Collapsed;
        NormalLayer.Visibility = Visibility.Visible;
        ReferenceRow.Visibility = Visibility.Visible;

        PreviewMainText.Text = state.Text;
        PreviewReferenceText.Text = state.Reference;
        PreviewTranslationText.Text = state.Translation;

        var font = new FontFamily(string.IsNullOrWhiteSpace(state.FontFamily) ? "Cambria" : state.FontFamily);
        PreviewMainText.FontFamily = font;
        PreviewReferenceText.FontFamily = font;
        PreviewTranslationText.FontFamily = font;

        PreviewMainText.FontSize = string.Equals(state.SizeMode, "Custom", StringComparison.OrdinalIgnoreCase)
            ? Math.Clamp(state.CustomFontSize * 0.72, 18, 86)
            : ComputeAutoPreviewFontSize(state.Text);

        PreviewBackgroundImage.Visibility = Visibility.Collapsed;
        if (string.Equals(state.BackgroundMode, "Color", StringComparison.OrdinalIgnoreCase))
        {
            PreviewBackgroundBorder.Background = new SolidColorBrush(ParseHexColor(state.BackgroundColor));
        }
        else if (string.Equals(state.BackgroundMode, "Image", StringComparison.OrdinalIgnoreCase))
        {
            var path = app.OutputService.GetMediaFile().FilePath;
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
            {
                PreviewBackgroundBorder.Background = new SolidColorBrush(Colors.Black);
                PreviewBackgroundImage.Source = new BitmapImage(new Uri(path));
                PreviewBackgroundImage.Visibility = Visibility.Visible;
            }
            else
            {
                PreviewBackgroundBorder.Background = new SolidColorBrush(Color.FromArgb(255, 24, 24, 27));
            }
        }
        else
        {
            PreviewBackgroundBorder.Background = new SolidColorBrush(Color.FromArgb(255, 24, 24, 27));
        }

        var bgLabel = state.BackgroundMode switch
        {
            "Color" => $"Color ({state.BackgroundColor})",
            "Image" => "Image",
            "Video" => "Video (live on browser)",
            _ => "Transparent (None)",
        };
        var sizeLabel = string.Equals(state.SizeMode, "Custom", StringComparison.OrdinalIgnoreCase)
            ? $"Custom ({state.CustomFontSize}px)"
            : "Automatic";

        OutputMetaText.Text = $"Scripture (/output/scripture)  •  Font: {state.FontFamily}  •  Size: {sizeLabel}  •  Background: {bgLabel}";
    }

    private void RenderSong(SongOutputState state)
    {
        PreviewBackgroundImage.Visibility = Visibility.Collapsed;
        var font = new FontFamily(string.IsNullOrWhiteSpace(state.FontFamily) ? "Cambria" : state.FontFamily);
        var isLower = string.Equals(state.OutputMode, "LowerThird", StringComparison.OrdinalIgnoreCase);

        if (isLower)
        {
            PreviewBackgroundBorder.Background = new SolidColorBrush(Color.FromArgb(255, 24, 24, 27));
            NormalLayer.Visibility = Visibility.Collapsed;
            var line = CollapseNewlines(state.Lyrics);
            LowerThirdLayer.Visibility = string.IsNullOrEmpty(line)
                ? Visibility.Collapsed
                : Visibility.Visible;
            PreviewLowerText.FontFamily = font;
            PreviewLowerText.Text = line;
        }
        else
        {
            PreviewBackgroundBorder.Background = string.Equals(state.BackgroundMode, "Color", StringComparison.OrdinalIgnoreCase)
                ? new SolidColorBrush(ParseHexColor(state.BackgroundColor))
                : new SolidColorBrush(Color.FromArgb(255, 24, 24, 27));

            LowerThirdLayer.Visibility = Visibility.Collapsed;
            NormalLayer.Visibility = Visibility.Visible;
            ReferenceRow.Visibility = Visibility.Collapsed;
            PreviewMainText.FontFamily = font;
            PreviewMainText.Text = state.Lyrics;
            PreviewMainText.FontSize = string.Equals(state.SizeMode, "Custom", StringComparison.OrdinalIgnoreCase)
                ? Math.Clamp(state.CustomFontSize * 0.72, 18, 86)
                : ComputeAutoPreviewFontSize(state.Lyrics);
        }

        var modeText = isLower ? "Lower Third (Transparent)" : $"Normal ({state.SizeMode})";
        OutputMetaText.Text = string.IsNullOrWhiteSpace(state.Lyrics)
            ? $"Songs (/output/songs)  •  {modeText}  •  Output cleared"
            : $"Songs (/output/songs)  •  {state.SongTitle} ({state.SectionLabel})  •  {modeText}";
    }

    private void ClearOutputButton_Click(object sender, RoutedEventArgs e)
    {
        if (Application.Current is not App app)
        {
            return;
        }

        if (string.Equals(GetEffectiveChannel(), "Songs", StringComparison.OrdinalIgnoreCase))
        {
            app.SongOutputService.Clear();
        }
        else
        {
            app.OutputService.SetVerse(string.Empty, string.Empty, string.Empty);
        }
    }

    private static string CollapseNewlines(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        return string.Join(
            ' ',
            text.Replace("\r\n", "\n")
                .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }

    private static double ComputeAutoPreviewFontSize(string text)
    {
        var len = text?.Length ?? 0;
        if (len <= 60) return 56;
        if (len <= 130) return 44;
        if (len <= 220) return 36;
        if (len <= 340) return 30;
        return 25;
    }

    private static Color ParseHexColor(string hex)
    {
        var clean = (hex ?? string.Empty).Trim().TrimStart('#');
        if (clean.Length == 6 &&
            byte.TryParse(clean[0..2], System.Globalization.NumberStyles.HexNumber, null, out var r) &&
            byte.TryParse(clean[2..4], System.Globalization.NumberStyles.HexNumber, null, out var g) &&
            byte.TryParse(clean[4..6], System.Globalization.NumberStyles.HexNumber, null, out var b))
        {
            return Color.FromArgb(255, r, g, b);
        }

        return Color.FromArgb(255, 24, 24, 27);
    }
}
