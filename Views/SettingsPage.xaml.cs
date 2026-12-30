using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Windows.Storage.Pickers;
using Windows.UI;
using WinRT.Interop;

namespace WinUiStarter.Views;

/// <summary>
/// Application settings page for theme, Scripture output display, and environment details.
/// </summary>
public sealed partial class SettingsPage : Page
{
    private bool _isInitializing = true;

    public SettingsPage()
    {
        InitializeComponent();
        RuntimeInfoText.Text =
            $"Framework: {RuntimeInformation.FrameworkDescription}\n" +
            $"OS: {RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})";

        if (Application.Current is App app)
        {
            if (app.MainWindowInstance?.Content is FrameworkElement root)
            {
                ThemeComboBox.SelectedIndex = root.RequestedTheme switch
                {
                    ElementTheme.Light => 1,
                    ElementTheme.Dark => 2,
                    _ => 0,
                };
            }

            var output = app.OutputService.GetSnapshot();
            SelectComboByTag(OutputFontComboBox, output.FontFamily, fallbackIndex: 0);
            SelectComboByTag(OutputSizeModeComboBox, output.SizeMode, fallbackIndex: 0);
            OutputFontSizeSlider.Value = output.CustomFontSize;
            CustomSizePanel.Visibility = string.Equals(output.SizeMode, "Custom", StringComparison.OrdinalIgnoreCase)
                ? Visibility.Visible
                : Visibility.Collapsed;

            SelectComboByTag(OutputBackgroundModeComboBox, output.BackgroundMode, fallbackIndex: 0);
            BackgroundColorPicker.Color = ParseHexColor(output.BackgroundColor);
            var existingMedia = app.OutputService.GetMediaFile().FilePath;
            if (!string.IsNullOrEmpty(existingMedia))
            {
                SelectedMediaText.Text = Path.GetFileName(existingMedia);
            }
            UpdateBackgroundPanelsVisibility(output.BackgroundMode);
        }

        _isInitializing = false;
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

    private void ThemeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing ||
            ThemeComboBox.SelectedItem is not ComboBoxItem item ||
            item.Tag is not string tag ||
            Application.Current is not App app ||
            app.MainWindowInstance?.Content is not FrameworkElement root)
        {
            return;
        }

        root.RequestedTheme = tag switch
        {
            "Light" => ElementTheme.Light,
            "Dark" => ElementTheme.Dark,
            _ => ElementTheme.Default,
        };
    }

    private void OutputSetting_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing)
        {
            return;
        }

        PushOutputSettings();
    }

    private void OutputFontSizeSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_isInitializing)
        {
            return;
        }

        PushOutputSettings();
    }

    private void PushOutputSettings()
    {
        if (Application.Current is not App app)
        {
            return;
        }

        var font = (OutputFontComboBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "Cambria";
        var mode = (OutputSizeModeComboBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "Auto";
        var size = (int)Math.Round(OutputFontSizeSlider.Value);

        CustomSizePanel.Visibility = string.Equals(mode, "Custom", StringComparison.OrdinalIgnoreCase)
            ? Visibility.Visible
            : Visibility.Collapsed;

        app.OutputService.UpdateDisplaySettings(font, mode, size);
    }

    private void OutputBackgroundMode_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing)
        {
            return;
        }

        var mode = (OutputBackgroundModeComboBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "None";
        UpdateBackgroundPanelsVisibility(mode);
        PushBackgroundSettings();
    }

    private void BackgroundColorPicker_ColorChanged(ColorPicker sender, ColorChangedEventArgs args)
    {
        if (_isInitializing)
        {
            return;
        }

        PushBackgroundSettings();
    }

    private async void BrowseMediaButton_Click(object sender, RoutedEventArgs e)
    {
        if (Application.Current is not App app || app.MainWindowInstance is null)
        {
            return;
        }

        var mode = (OutputBackgroundModeComboBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "None";
        var picker = new FileOpenPicker();
        var hwnd = WindowNative.GetWindowHandle(app.MainWindowInstance);
        InitializeWithWindow.Initialize(picker, hwnd);

        if (string.Equals(mode, "Video", StringComparison.OrdinalIgnoreCase))
        {
            picker.FileTypeFilter.Add(".mp4");
            picker.FileTypeFilter.Add(".webm");
            picker.FileTypeFilter.Add(".mov");
            picker.FileTypeFilter.Add(".m4v");
        }
        else
        {
            picker.FileTypeFilter.Add(".png");
            picker.FileTypeFilter.Add(".jpg");
            picker.FileTypeFilter.Add(".jpeg");
            picker.FileTypeFilter.Add(".webp");
            picker.FileTypeFilter.Add(".gif");
            picker.FileTypeFilter.Add(".bmp");
        }

        var file = await picker.PickSingleFileAsync();
        if (file is null)
        {
            return;
        }

        SelectedMediaText.Text = file.Name;
        var hex = FormatHexColor(BackgroundColorPicker.Color);
        app.OutputService.UpdateBackgroundSettings(mode, hex, file.Path);
    }

    private void PushBackgroundSettings()
    {
        if (Application.Current is not App app)
        {
            return;
        }

        var mode = (OutputBackgroundModeComboBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "None";
        var hex = FormatHexColor(BackgroundColorPicker.Color);
        app.OutputService.UpdateBackgroundSettings(mode, hex);
    }

    private void UpdateBackgroundPanelsVisibility(string mode)
    {
        BackgroundColorPanel.Visibility = string.Equals(mode, "Color", StringComparison.OrdinalIgnoreCase)
            ? Visibility.Visible
            : Visibility.Collapsed;

        var isMedia = string.Equals(mode, "Image", StringComparison.OrdinalIgnoreCase) ||
                      string.Equals(mode, "Video", StringComparison.OrdinalIgnoreCase);
        BackgroundMediaPanel.Visibility = isMedia ? Visibility.Visible : Visibility.Collapsed;
        BrowseMediaButton.Content = string.Equals(mode, "Video", StringComparison.OrdinalIgnoreCase)
            ? "Choose Video..."
            : "Choose Image...";
    }

    private static string FormatHexColor(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    private static Color ParseHexColor(string hex)
    {
        if (string.IsNullOrWhiteSpace(hex))
        {
            return Color.FromArgb(255, 0, 0, 0);
        }

        var clean = hex.Trim().TrimStart('#');
        if (clean.Length == 6 &&
            byte.TryParse(clean[0..2], System.Globalization.NumberStyles.HexNumber, null, out var r) &&
            byte.TryParse(clean[2..4], System.Globalization.NumberStyles.HexNumber, null, out var g) &&
            byte.TryParse(clean[4..6], System.Globalization.NumberStyles.HexNumber, null, out var b))
        {
            return Color.FromArgb(255, r, g, b);
        }

        return Color.FromArgb(255, 0, 0, 0);
    }
}
