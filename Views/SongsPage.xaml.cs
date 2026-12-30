using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.UI;
using WinUiStarter.Models;
using WinUiStarter.Services;

namespace WinUiStarter.Views;

/// <summary>
/// Songs library with left search/list, center/bottom clickable lyrics, top-right live preview, and right-click editor modal.
/// </summary>
public sealed partial class SongsPage : Page
{
    private readonly SongsService _songsService = new();
    private Storyboard? _titleStoryboard;
    private bool _isSubscribed;

    public SongsPage()
    {
        InitializeComponent();
        LoadSongs();
    }

    private void Page_Loaded(object sender, RoutedEventArgs e)
    {
        if (Application.Current is App app)
        {
            if (!_isSubscribed)
            {
                app.SongOutputService.StateChanged += OnSongOutputChanged;
                _isSubscribed = true;
            }

            RenderPreview(app.SongOutputService.GetSnapshot());
        }
    }

    private void Page_Unloaded(object sender, RoutedEventArgs e)
    {
        if (_isSubscribed && Application.Current is App app)
        {
            app.SongOutputService.StateChanged -= OnSongOutputChanged;
            _isSubscribed = false;
        }
    }

    private void LoadSongs(int? selectSongId = null)
    {
        var songs = _songsService.GetSongs(SongSearchBox.Text);
        SongsListView.ItemsSource = songs;

        if (songs.Count == 0)
        {
            SectionsListView.ItemsSource = null;
            SelectedSongTitleText.Text = "No songs found";
            UpdateTitleMarquee();
            return;
        }

        var target = selectSongId.HasValue
            ? songs.FirstOrDefault(s => s.Id == selectSongId.Value) ?? songs[0]
            : songs[0];

        SongsListView.SelectedItem = target;
    }

    private void SongSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        var currentId = (SongsListView.SelectedItem as SongRecord)?.Id;
        LoadSongs(currentId);
    }

    private void SongsListView_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (SongsListView.SelectedItem is not SongRecord song)
        {
            SectionsListView.ItemsSource = null;
            return;
        }

        SelectedSongTitleText.Text = string.IsNullOrWhiteSpace(song.Author)
            ? song.Title
            : $"{song.Title} — {song.Author}";
        UpdateTitleMarquee();
        SectionsListView.ItemsSource = _songsService.GetSections(song.Id);
    }

    private void SectionsListView_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (SongsListView.SelectedItem is not SongRecord song ||
            SectionsListView.SelectedItem is not SongSection section ||
            Application.Current is not App app)
        {
            return;
        }

        app.SongOutputService.SetSongSlide(
            song.Title,
            section.Label,
            section.Lyrics,
            song.OutputMode,
            song.FontFamily,
            song.SizeMode,
            song.CustomFontSize,
            song.BackgroundMode,
            song.BackgroundColor);
    }

    private void OnSongOutputChanged(SongOutputState state)
    {
        DispatcherQueue.TryEnqueue(() => RenderPreview(state));
    }

    private void RenderPreview(SongOutputState state)
    {
        var font = new FontFamily(string.IsNullOrWhiteSpace(state.FontFamily) ? "Cambria" : state.FontFamily);
        var isLower = string.Equals(state.OutputMode, "LowerThird", StringComparison.OrdinalIgnoreCase);

        if (isLower)
        {
            SongPreviewBgBorder.Background = new SolidColorBrush(Color.FromArgb(255, 24, 24, 27));
            PreviewNormalLayer.Visibility = Visibility.Collapsed;
            var line = CollapseNewlines(state.Lyrics);
            PreviewLowerLayer.Visibility = string.IsNullOrEmpty(line)
                ? Visibility.Collapsed
                : Visibility.Visible;
            PreviewLowerText.FontFamily = font;
            PreviewLowerText.Text = line;
        }
        else
        {
            SongPreviewBgBorder.Background = string.Equals(state.BackgroundMode, "Color", StringComparison.OrdinalIgnoreCase)
                ? new SolidColorBrush(ParseHexColor(state.BackgroundColor))
                : new SolidColorBrush(Color.FromArgb(255, 24, 24, 27));

            PreviewLowerLayer.Visibility = Visibility.Collapsed;
            PreviewNormalLayer.Visibility = Visibility.Visible;
            PreviewNormalText.FontFamily = font;
            PreviewNormalText.Text = state.Lyrics;
            PreviewNormalText.FontSize = string.Equals(state.SizeMode, "Custom", StringComparison.OrdinalIgnoreCase)
                ? Math.Clamp(state.CustomFontSize * 0.72, 18, 84)
                : ComputeAutoSize(state.Lyrics);
        }

        PreviewMetaText.Text = string.IsNullOrWhiteSpace(state.Lyrics)
            ? "Click a lyric section below to project"
            : $"Live: {state.SongTitle} ({state.SectionLabel})";
    }

    private void ClearSongOutputButton_Click(object sender, RoutedEventArgs e)
    {
        if (Application.Current is App app)
        {
            app.SongOutputService.Clear();
        }
    }

    private async void NewSongButton_Click(object sender, RoutedEventArgs e)
    {
        var blank = new SongRecord(0, string.Empty, string.Empty, "Normal", "Cambria", "Auto", 56, "None", "#000000");
        await OpenSongEditorAsync(blank, []);
    }

    private async void EditSongMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not SongRecord song)
        {
            return;
        }

        var sections = _songsService.GetSections(song.Id);
        await OpenSongEditorAsync(song, sections);
    }

    private void DeleteSongMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not SongRecord song)
        {
            return;
        }

        _songsService.DeleteSong(song.Id);
        LoadSongs();
    }

    private async Task OpenSongEditorAsync(SongRecord song, IReadOnlyList<SongSection> existingSections)
    {
        var titleBox = new TextBox { Header = "Title", Text = song.Title, PlaceholderText = "Song title..." };
        var authorBox = new TextBox { Header = "Author", Text = song.Author, PlaceholderText = "Author (optional)" };

        var lyricsBox = new TextBox
        {
            Header = "Lyrics (use [Verse 1], [Chorus] or blank lines between slides)",
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            Height = 200,
            Text = existingSections.Count > 0 ? SongsService.FormatSectionsToText(existingSections) : string.Empty,
        };
        ScrollViewer.SetVerticalScrollBarVisibility(lyricsBox, ScrollBarVisibility.Auto);

        var outputTypeCombo = new ComboBox
        {
            Header = "Song Output Type",
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        outputTypeCombo.Items.Add(new ComboBoxItem { Content = "Normal (Full-Screen Output)", Tag = "Normal" });
        outputTypeCombo.Items.Add(new ComboBoxItem { Content = "Lower Third (Transparent Overlay)", Tag = "LowerThird" });
        outputTypeCombo.SelectedIndex = string.Equals(song.OutputMode, "LowerThird", StringComparison.OrdinalIgnoreCase) ? 1 : 0;

        var fontCombo = new ComboBox { Header = "Font", HorizontalAlignment = HorizontalAlignment.Stretch };
        foreach (var f in new[] { "Cambria", "Georgia", "Palatino Linotype", "Segoe UI", "Arial" })
        {
            fontCombo.Items.Add(new ComboBoxItem { Content = f, Tag = f });
        }
        SelectComboByTag(fontCombo, song.FontFamily, 0);

        var sizeModeCombo = new ComboBox { Header = "Text Size", HorizontalAlignment = HorizontalAlignment.Stretch };
        sizeModeCombo.Items.Add(new ComboBoxItem { Content = "Automatic (Responsive)", Tag = "Auto" });
        sizeModeCombo.Items.Add(new ComboBoxItem { Content = "Custom", Tag = "Custom" });
        SelectComboByTag(sizeModeCombo, song.SizeMode, 0);

        var customSizeSlider = new Slider
        {
            Header = "Custom Size (px)",
            Minimum = 24,
            Maximum = 140,
            StepFrequency = 2,
            Value = song.CustomFontSize,
            Visibility = string.Equals(song.SizeMode, "Custom", StringComparison.OrdinalIgnoreCase)
                ? Visibility.Visible
                : Visibility.Collapsed,
        };

        var bgModeCombo = new ComboBox { Header = "Background", HorizontalAlignment = HorizontalAlignment.Stretch };
        bgModeCombo.Items.Add(new ComboBoxItem { Content = "None (Transparent)", Tag = "None" });
        bgModeCombo.Items.Add(new ComboBoxItem { Content = "Solid Color", Tag = "Color" });
        SelectComboByTag(bgModeCombo, song.BackgroundMode, 0);

        var bgColorBox = new TextBox
        {
            Header = "Background Color (Hex)",
            Text = song.BackgroundColor,
            PlaceholderText = "#000000",
            Visibility = string.Equals(song.BackgroundMode, "Color", StringComparison.OrdinalIgnoreCase)
                ? Visibility.Visible
                : Visibility.Collapsed,
        };

        var normalOptionsPanel = new StackPanel
        {
            Spacing = 10,
            Visibility = outputTypeCombo.SelectedIndex == 0 ? Visibility.Visible : Visibility.Collapsed,
        };
        normalOptionsPanel.Children.Add(sizeModeCombo);
        normalOptionsPanel.Children.Add(customSizeSlider);
        normalOptionsPanel.Children.Add(bgModeCombo);
        normalOptionsPanel.Children.Add(bgColorBox);

        outputTypeCombo.SelectionChanged += (_, _) =>
        {
            normalOptionsPanel.Visibility = outputTypeCombo.SelectedIndex == 0
                ? Visibility.Visible
                : Visibility.Collapsed;
        };
        sizeModeCombo.SelectionChanged += (_, _) =>
        {
            var isCustom = string.Equals((sizeModeCombo.SelectedItem as ComboBoxItem)?.Tag as string, "Custom", StringComparison.OrdinalIgnoreCase);
            customSizeSlider.Visibility = isCustom ? Visibility.Visible : Visibility.Collapsed;
        };
        bgModeCombo.SelectionChanged += (_, _) =>
        {
            var isColor = string.Equals((bgModeCombo.SelectedItem as ComboBoxItem)?.Tag as string, "Color", StringComparison.OrdinalIgnoreCase);
            bgColorBox.Visibility = isColor ? Visibility.Visible : Visibility.Collapsed;
        };

        var form = new StackPanel { Spacing = 10, MinWidth = 440 };
        form.Children.Add(titleBox);
        form.Children.Add(authorBox);
        form.Children.Add(lyricsBox);
        form.Children.Add(outputTypeCombo);
        form.Children.Add(fontCombo);
        form.Children.Add(normalOptionsPanel);

        var dialog = new ContentDialog
        {
            Title = song.Id > 0 ? $"Edit Song — {song.Title}" : "New Song",
            Content = new ScrollViewer { Content = form, MaxHeight = 540 },
            PrimaryButtonText = "Save",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot,
        };

        var result = await dialog.ShowAsync();
        if (result != ContentDialogResult.Primary)
        {
            return;
        }

        var title = titleBox.Text.Trim();
        if (string.IsNullOrEmpty(title))
        {
            return;
        }

        var updatedSong = new SongRecord(
            song.Id,
            title,
            authorBox.Text.Trim(),
            (outputTypeCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "Normal",
            (fontCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "Cambria",
            (sizeModeCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "Auto",
            (int)Math.Round(customSizeSlider.Value),
            (bgModeCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "None",
            bgColorBox.Text.Trim());

        var parsedSections = SongsService.ParseSectionsFromText(lyricsBox.Text);
        var savedId = _songsService.SaveSong(updatedSong, parsedSections);
        LoadSongs(savedId);

        // If a section is currently live for this song, push updated output settings immediately
        if (SectionsListView.SelectedItem is SongSection activeSection && Application.Current is App app)
        {
            app.SongOutputService.SetSongSlide(
                updatedSong.Title,
                activeSection.Label,
                activeSection.Lyrics,
                updatedSong.OutputMode,
                updatedSong.FontFamily,
                updatedSong.SizeMode,
                updatedSong.CustomFontSize,
                updatedSong.BackgroundMode,
                updatedSong.BackgroundColor);
        }
    }

    private static void SelectComboByTag(ComboBox comboBox, string tag, int fallbackIndex)
    {
        for (var i = 0; i < comboBox.Items.Count; i++)
        {
            if (comboBox.Items[i] is ComboBoxItem item &&
                string.Equals(item.Tag as string, tag, StringComparison.OrdinalIgnoreCase))
            {
                comboBox.SelectedIndex = i;
                return;
            }
        }

        comboBox.SelectedIndex = fallbackIndex;
    }

    private void TitleClipHost_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateTitleMarquee();
    }

    private void UpdateTitleMarquee()
    {
        _titleStoryboard?.Stop();
        TitleScrollTransform.X = 0;

        var hostWidth = TitleClipHost.ActualWidth;
        var hostHeight = TitleClipHost.ActualHeight > 0 ? TitleClipHost.ActualHeight : 32;
        if (hostWidth <= 0)
        {
            return;
        }

        TitleClipRect.Rect = new Windows.Foundation.Rect(0, 0, hostWidth, hostHeight);

        SelectedSongTitleText.Measure(new Windows.Foundation.Size(double.PositiveInfinity, hostHeight));
        var textWidth = SelectedSongTitleText.DesiredSize.Width;

        // Only scroll when the title overflows its container
        if (textWidth <= hostWidth)
        {
            return;
        }

        var seconds = Math.Max(6, (hostWidth + textWidth) / 55.0);
        var anim = new DoubleAnimation
        {
            From = hostWidth,
            To = -textWidth,
            Duration = new Duration(TimeSpan.FromSeconds(seconds)),
            RepeatBehavior = RepeatBehavior.Forever,
        };

        Storyboard.SetTarget(anim, TitleScrollTransform);
        Storyboard.SetTargetProperty(anim, "X");

        _titleStoryboard = new Storyboard();
        _titleStoryboard.Children.Add(anim);
        _titleStoryboard.Begin();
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

    private static double ComputeAutoSize(string text)
    {
        var len = text?.Length ?? 0;
        if (len <= 60) return 56;
        if (len <= 130) return 44;
        if (len <= 220) return 36;
        return 28;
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
