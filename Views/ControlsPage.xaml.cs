using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace WinUiStarter.Views;

/// <summary>
/// Demonstrates common interactive WinUI 3 controls.
/// </summary>
public sealed partial class ControlsPage : Page
{
    private int _count;

    public ControlsPage()
    {
        InitializeComponent();
    }

    private void IncrementButton_Click(object sender, RoutedEventArgs e)
    {
        _count++;
        CounterText.Text = $"Count: {_count}";
    }

    private void ResetButton_Click(object sender, RoutedEventArgs e)
    {
        _count = 0;
        CounterText.Text = "Count: 0";
    }

    private void GreetingInput_TextChanged(object sender, TextChangedEventArgs e)
    {
        var name = GreetingInput.Text.Trim();
        GreetingOutput.Text = string.IsNullOrEmpty(name) ? "Hello, WinUI 3!" : $"Hello, {name}!";
    }

    private void ProgressSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (DemoProgressBar is not null)
        {
            DemoProgressBar.Value = e.NewValue;
        }
    }

    private void StatusToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (StatusInfoBar is null)
        {
            return;
        }

        StatusInfoBar.Severity = StatusToggle.IsOn ? InfoBarSeverity.Informational : InfoBarSeverity.Warning;
        StatusInfoBar.Message = StatusToggle.IsOn ? "Notifications are enabled." : "Notifications are paused.";
    }
}
