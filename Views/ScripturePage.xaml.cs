using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.ApplicationModel.DataTransfer;
using Windows.UI;
using WinUiStarter.Models;
using WinUiStarter.Services;

namespace WinUiStarter.Views;

/// <summary>
/// Scripture reader, auto-complete search, and live output preview backed by SQLite Bible databases.
/// </summary>
public sealed partial class ScripturePage : Page
{
    private readonly BibleService _bibleService = new();
    private IReadOnlyList<BibleBook> _currentBooks = [];
    private IReadOnlyList<BibleVerse> _currentVerses = [];
    private List<VerseRow> _currentRows = [];
    private BibleBook? _currentBook;
    private int _currentChapter = 1;
    private readonly double _verseFontSize = 18;
    private bool _isInitializing = true;
    private bool _isSubscribed;
    private CancellationTokenSource? _suggestCts;

    public ScripturePage()
    {
        InitializeComponent();
        LoadTranslations();
    }

    private void Page_Loaded(object sender, RoutedEventArgs e)
    {
        if (Application.Current is App app)
        {
            if (!_isSubscribed)
            {
                app.OutputService.StateChanged += OnOutputStateChanged;
                _isSubscribed = true;
            }

            RenderPreview(app.OutputService.GetSnapshot());
        }
    }

    private void Page_Unloaded(object sender, RoutedEventArgs e)
    {
        if (_isSubscribed && Application.Current is App app)
        {
            app.OutputService.StateChanged -= OnOutputStateChanged;
            _isSubscribed = false;
        }
    }

    private void OnOutputStateChanged(ScriptureOutputState state)
    {
        DispatcherQueue.TryEnqueue(() => RenderPreview(state));
    }

    private void RenderPreview(ScriptureOutputState state)
    {
        ScripturePreviewVerseText.Text = state.Text;
        ScripturePreviewRefText.Text = state.Reference;
        ScripturePreviewTransText.Text = state.Translation;

        var font = new FontFamily(string.IsNullOrWhiteSpace(state.FontFamily) ? "Cambria" : state.FontFamily);
        ScripturePreviewVerseText.FontFamily = font;
        ScripturePreviewRefText.FontFamily = font;
        ScripturePreviewTransText.FontFamily = font;

        ScripturePreviewVerseText.FontSize = string.Equals(state.SizeMode, "Custom", StringComparison.OrdinalIgnoreCase)
            ? Math.Clamp(state.CustomFontSize * 0.72, 18, 84)
            : ComputeAutoPreviewSize(state.Text);

        ScripturePreviewBgImage.Visibility = Visibility.Collapsed;
        if (string.Equals(state.BackgroundMode, "Color", StringComparison.OrdinalIgnoreCase))
        {
            ScripturePreviewBgBorder.Background = new SolidColorBrush(ParseHexColor(state.BackgroundColor));
        }
        else if (string.Equals(state.BackgroundMode, "Image", StringComparison.OrdinalIgnoreCase) &&
                 Application.Current is App app)
        {
            var path = app.OutputService.GetMediaFile().FilePath;
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
            {
                ScripturePreviewBgBorder.Background = new SolidColorBrush(Colors.Black);
                ScripturePreviewBgImage.Source = new BitmapImage(new Uri(path));
                ScripturePreviewBgImage.Visibility = Visibility.Visible;
            }
            else
            {
                ScripturePreviewBgBorder.Background = new SolidColorBrush(Color.FromArgb(255, 24, 24, 27));
            }
        }
        else
        {
            ScripturePreviewBgBorder.Background = new SolidColorBrush(Color.FromArgb(255, 24, 24, 27));
        }

        ScripturePreviewMetaText.Text = string.IsNullOrWhiteSpace(state.Text)
            ? "Output cleared • Click any verse below to send it to /output/scripture"
            : $"Live: {state.Reference} ({state.Translation})";
    }

    private void LoadTranslations()
    {
        _isInitializing = true;
        var translations = _bibleService.GetTranslations();
        TranslationComboBox.ItemsSource = translations;

        if (translations.Count == 0)
        {
            StatusInfoBar.Severity = InfoBarSeverity.Warning;
            StatusInfoBar.Title = "No Bible databases found";
            StatusInfoBar.Message = "Place .db or .sqlite Bible files in Assets\\Bibles to begin reading.";
            StatusInfoBar.IsOpen = true;
            _isInitializing = false;
            return;
        }

        TranslationComboBox.SelectedIndex = 0;
        _isInitializing = false;
        LoadChapterForSelectedTranslation(bookId: null, chapter: 1);
    }

    private void LoadChapterForSelectedTranslation(int? bookId, int chapter, int? highlightVerse = null)
    {
        if (TranslationComboBox.SelectedItem is not BibleTranslation translation)
        {
            return;
        }

        _currentBooks = _bibleService.GetBooks(translation);
        _currentBook = bookId.HasValue
            ? _currentBooks.FirstOrDefault(b => b.Id == bookId.Value) ?? _currentBooks.FirstOrDefault()
            : _currentBooks.FirstOrDefault();

        if (_currentBook is null)
        {
            return;
        }

        var maxChapter = _bibleService.GetChapterCount(translation, _currentBook.Id);
        _currentChapter = Math.Clamp(chapter, 1, maxChapter);

        ShowReadingView();
        ChapterHeaderText.Text = $"{_currentBook.Name} {_currentChapter} ({translation.Code})";
        _currentVerses = _bibleService.GetChapterVerses(translation, _currentBook.Id, _currentChapter);

        _currentRows = _currentVerses
            .Select(v => new VerseRow(v.BookId, v.Chapter, v.Verse, v.Text, _verseFontSize))
            .ToList();

        VersesListView.ItemsSource = _currentRows;

        if (highlightVerse.HasValue)
        {
            var match = _currentRows.FirstOrDefault(r => r.Verse == highlightVerse.Value);
            if (match is not null)
            {
                VersesListView.SelectedItem = match;
                VersesListView.ScrollIntoView(match);
            }
        }
    }

    private void TranslationComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing)
        {
            return;
        }

        LoadChapterForSelectedTranslation(_currentBook?.Id, _currentChapter);
    }

    private void VersesListView_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (VersesListView.SelectedItem is not VerseRow verse ||
            TranslationComboBox.SelectedItem is not BibleTranslation translation ||
            _currentBook is null)
        {
            return;
        }

        if (Application.Current is App app)
        {
            app.OutputService.SetVerse(
                $"{_currentBook.Name} {verse.Chapter}:{verse.Verse}",
                verse.Text,
                translation.Code);
        }
    }

    private void ClearScriptureOutputButton_Click(object sender, RoutedEventArgs e)
    {
        if (Application.Current is App app)
        {
            app.OutputService.SetVerse(string.Empty, string.Empty, string.Empty);
        }
    }

    private void CopyVerseMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not VerseRow verse ||
            TranslationComboBox.SelectedItem is not BibleTranslation translation ||
            _currentBook is null)
        {
            return;
        }

        CopyToClipboard($"{_currentBook.Name} {verse.Chapter}:{verse.Verse} ({translation.Code}) — {verse.Text}");
    }

    private void CopyVerseTextOnlyMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not VerseRow verse)
        {
            return;
        }

        CopyToClipboard(verse.Text);
    }

    private static void CopyToClipboard(string content)
    {
        var package = new DataPackage();
        package.SetText(content);
        Clipboard.SetContent(package);
    }

    private async void SearchBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason != AutoSuggestionBoxTextChangeReason.UserInput)
        {
            return;
        }

        _suggestCts?.Cancel();
        _suggestCts = new CancellationTokenSource();
        var token = _suggestCts.Token;

        var query = sender.Text.Trim();
        if (string.IsNullOrEmpty(query) || TranslationComboBox.SelectedItem is not BibleTranslation translation)
        {
            sender.ItemsSource = null;
            return;
        }

        try
        {
            await Task.Delay(120, token);
            var books = _currentBooks;
            var suggestions = await Task.Run(
                () => _bibleService.GetSuggestions(translation, books, query, limit: 10),
                token);

            if (!token.IsCancellationRequested)
            {
                sender.ItemsSource = suggestions;
            }
        }
        catch (TaskCanceledException)
        {
        }
    }

    private void SearchBox_SuggestionChosen(AutoSuggestBox sender, AutoSuggestBoxSuggestionChosenEventArgs args)
    {
        if (args.SelectedItem is ScriptureSuggestion suggestion)
        {
            sender.Text = suggestion.Reference;
        }
    }

    private void SearchBox_QuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        if (args.ChosenSuggestion is ScriptureSuggestion suggestion)
        {
            LoadChapterForSelectedTranslation(suggestion.BookId, suggestion.Chapter, suggestion.Verse);
            return;
        }

        if (TranslationComboBox.SelectedItem is not BibleTranslation translation)
        {
            return;
        }

        var query = args.QueryText.Trim();
        if (string.IsNullOrEmpty(query))
        {
            ShowReadingView();
            return;
        }

        if (BibleService.IsReferenceQuery(query))
        {
            var quickSuggestions = _bibleService.GetSuggestions(translation, _currentBooks, query, limit: 1);
            if (quickSuggestions.Count > 0)
            {
                var top = quickSuggestions[0];
                LoadChapterForSelectedTranslation(top.BookId, top.Chapter, top.Verse);
                return;
            }
        }

        var matches = _bibleService.SearchVerses(translation, query);
        SearchSummaryText.Text = $"{matches.Count} match(es) for \"{query}\" in {translation.Code}";
        SearchResultsListView.ItemsSource = matches;

        VersesListView.Visibility = Visibility.Collapsed;
        SearchResultsView.Visibility = Visibility.Visible;
    }

    private void BackToReadingButton_Click(object sender, RoutedEventArgs e)
    {
        ShowReadingView();
    }

    private void SearchResultsListView_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is not BibleSearchResult result)
        {
            return;
        }

        LoadChapterForSelectedTranslation(result.BookId, result.Chapter, result.Verse);
    }

    private void ShowReadingView()
    {
        SearchResultsView.Visibility = Visibility.Collapsed;
        VersesListView.Visibility = Visibility.Visible;
    }

    private static double ComputeAutoPreviewSize(string text)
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
