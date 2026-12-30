using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using QRCoder;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage.Streams;
using WinUiStarter.Views;

namespace WinUiStarter;

/// <summary>
/// Main application window with a tab-switching navbar and a File/Edit/View/Help menu bar.
/// </summary>
public sealed partial class MainWindow : Window
{
    private readonly Dictionary<TabViewItem, (Type PageType, Frame Frame)> _tabPages = new();
    private int _newTabCounter = 1;

    public MainWindow()
    {
        InitializeComponent();

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);

        var icoPath = Path.Combine(AppContext.BaseDirectory, "Assets", "Presenter.ico");
        if (File.Exists(icoPath))
        {
            AppWindow.SetIcon(icoPath);
        }

        RootGrid.Loaded += (_, _) =>
        {
            var scale = RootGrid.XamlRoot?.RasterizationScale ?? 1.0;
            var minW = (int)Math.Round(960 * scale);
            var minH = (int)Math.Round(660 * scale);

            if (AppWindow.Presenter is OverlappedPresenter presenter)
            {
                presenter.PreferredMinimumWidth = minW;
                presenter.PreferredMinimumHeight = minH;
            }

            AppWindow.Resize(new Windows.Graphics.SizeInt32(minW, minH));
        };

        OpenOrFocusTab("Scripture", typeof(ScripturePage), Symbol.Library, select: true);
        OpenOrFocusTab("Songs", typeof(SongsPage), Symbol.MusicInfo, select: false);
        OpenOrFocusTab("Preview", typeof(PreviewPage), Symbol.Preview, select: false);

        MainTabView.SelectedIndex = 0;
        UpdateThemeIcon();
    }

    private void OpenOrFocusTab(
        string header,
        Type pageType,
        Symbol icon,
        bool allowDuplicate = false,
        bool select = true)
    {
        if (!allowDuplicate)
        {
            foreach (var entry in _tabPages)
            {
                if (entry.Value.PageType == pageType)
                {
                    if (select)
                    {
                        MainTabView.SelectedItem = entry.Key;
                    }

                    return;
                }
            }
        }

        var frame = new Frame();
        frame.Navigate(pageType);

        var tab = new TabViewItem
        {
            Header = header,
            IconSource = new SymbolIconSource { Symbol = icon },
        };

        _tabPages[tab] = (pageType, frame);
        MainTabView.TabItems.Add(tab);
        if (select)
        {
            MainTabView.SelectedItem = tab;
        }
    }

    private void MainTabView_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (MainTabView.SelectedItem is TabViewItem tab &&
            _tabPages.TryGetValue(tab, out var entry))
        {
            TabContentHost.Content = entry.Frame;
        }
        else
        {
            TabContentHost.Content = null;
        }
    }

    private void MainTabView_AddTabButtonClick(TabView sender, object args)
    {
        OpenOrFocusTab($"Scripture {_newTabCounter++}", typeof(ScripturePage), Symbol.Library, allowDuplicate: true);
    }

    private void MainTabView_TabCloseRequested(TabView sender, TabViewTabCloseRequestedEventArgs args)
    {
        CloseTab(args.Tab);
    }

    private void CloseTab(TabViewItem tab)
    {
        _tabPages.Remove(tab);
        MainTabView.TabItems.Remove(tab);
    }

    private void NewTabMenuItem_Click(object sender, RoutedEventArgs e)
    {
        OpenOrFocusTab($"Scripture {_newTabCounter++}", typeof(ScripturePage), Symbol.Library, allowDuplicate: true);
    }

    private void CloseTabMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (MainTabView.SelectedItem is TabViewItem tab)
        {
            CloseTab(tab);
        }
    }

    private void ExitMenuItem_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void ReloadTabMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (MainTabView.SelectedItem is TabViewItem tab &&
            _tabPages.TryGetValue(tab, out var entry))
        {
            entry.Frame.Navigate(entry.PageType);
        }
    }

    private void OpenScriptureTab_Click(object sender, RoutedEventArgs e)
    {
        OpenOrFocusTab("Scripture", typeof(ScripturePage), Symbol.Library);
    }

    private void OpenSongsTab_Click(object sender, RoutedEventArgs e)
    {
        OpenOrFocusTab("Songs", typeof(SongsPage), Symbol.MusicInfo);
    }

    private void OpenPreviewTab_Click(object sender, RoutedEventArgs e)
    {
        OpenOrFocusTab("Preview", typeof(PreviewPage), Symbol.Preview);
    }

    private void OpenSettingsTab_Click(object sender, RoutedEventArgs e)
    {
        OpenOrFocusTab("Settings", typeof(SettingsPage), Symbol.Setting);
    }

    private void ThemeToggleButton_Click(object sender, RoutedEventArgs e)
    {
        RootGrid.RequestedTheme = RootGrid.RequestedTheme switch
        {
            ElementTheme.Default => ElementTheme.Light,
            ElementTheme.Light => ElementTheme.Dark,
            _ => ElementTheme.Default,
        };
        UpdateThemeIcon();
    }

    private void RootGrid_ActualThemeChanged(FrameworkElement sender, object args)
    {
        UpdateThemeIcon();
    }

    private void UpdateThemeIcon()
    {
        var (glyph, tooltip) = RootGrid.RequestedTheme switch
        {
            ElementTheme.Light => ("\uE706", "Theme: Light (click for Dark)"),
            ElementTheme.Dark => ("\uE708", "Theme: Dark (click for Auto)"),
            _ => ("\uE790", "Theme: Auto / System (click for Light)"),
        };

        ThemeIcon.Glyph = glyph;
        ToolTipService.SetToolTip(ThemeToggleButton, tooltip);
    }

    private void ThemeMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuFlyoutItem item || item.Tag is not string tag)
        {
            return;
        }

        RootGrid.RequestedTheme = tag switch
        {
            "Light" => ElementTheme.Light,
            "Dark" => ElementTheme.Dark,
            _ => ElementTheme.Default,
        };
        UpdateThemeIcon();
    }

    private async void ConnectScriptureMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (Application.Current is App app)
        {
            await ShowConnectModalAsync("Connect — Scripture Output", app.HttpService.GetNetworkScriptureUrl());
        }
    }

    private async void ConnectSongsMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (Application.Current is App app)
        {
            await ShowConnectModalAsync("Connect — Songs Output", app.HttpService.GetNetworkSongsUrl());
        }
    }

    private async Task ShowConnectModalAsync(string title, string url)
    {
        var qrImage = await CreateQrBitmapAsync(url);

        var urlBox = new TextBox
        {
            Text = url,
            IsReadOnly = true,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };

        var copyBtn = new Button
        {
            Content = new FontIcon { Glyph = "\uE8C8", FontSize = 14 },
            Padding = new Thickness(10, 8, 10, 8),
        };
        ToolTipService.SetToolTip(copyBtn, "Copy URL");
        copyBtn.Click += (_, _) =>
        {
            var package = new DataPackage();
            package.SetText(url);
            Clipboard.SetContent(package);
        };

        var urlRow = new Grid { ColumnSpacing = 8 };
        urlRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        urlRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(urlBox, 0);
        Grid.SetColumn(copyBtn, 1);
        urlRow.Children.Add(urlBox);
        urlRow.Children.Add(copyBtn);

        var qrBorder = new Border
        {
            Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.White),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12),
            HorizontalAlignment = HorizontalAlignment.Center,
            Child = new Image
            {
                Source = qrImage,
                Width = 220,
                Height = 220,
            },
        };

        var firewallBtn = new Button
        {
            Content = "Allow Firewall Access (LAN)",
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        firewallBtn.Click += (_, _) =>
        {
            var exePath = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exePath))
            {
                return;
            }

            try
            {
                var psi = new System.Diagnostics.ProcessStartInfo
                {
                    FileName = "netsh",
                    Arguments = $"advfirewall firewall delete rule name=\"Presenter HTTP Output\" & netsh advfirewall firewall add rule name=\"Presenter HTTP Output\" dir=in action=allow program=\"{exePath}\" enable=yes profile=any",
                    UseShellExecute = true,
                    Verb = "runas",
                    WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden,
                };
                // Run via cmd so both delete+add execute cleanly with one UAC prompt
                psi.FileName = "cmd.exe";
                psi.Arguments = $"/c netsh advfirewall firewall delete rule name=\"Presenter HTTP Output\" >nul 2>&1 & netsh advfirewall firewall add rule name=\"Presenter HTTP Output\" dir=in action=allow program=\"{exePath}\" enable=yes profile=any";
                System.Diagnostics.Process.Start(psi);
                firewallBtn.Content = "Firewall Rule Requested";
            }
            catch
            {
                // User cancelled UAC prompt
            }
        };

        var panel = new StackPanel { Spacing = 14, MinWidth = 360 };
        panel.Children.Add(new TextBlock
        {
            Text = "Open this URL on any device on your network or scan the QR code:",
            TextWrapping = TextWrapping.Wrap,
        });
        panel.Children.Add(urlRow);
        panel.Children.Add(qrBorder);
        panel.Children.Add(firewallBtn);

        var dialog = new ContentDialog
        {
            Title = title,
            Content = panel,
            CloseButtonText = "Close",
            XamlRoot = RootGrid.XamlRoot,
        };

        await dialog.ShowAsync();
    }

    private static async Task<BitmapImage> CreateQrBitmapAsync(string url)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(url, QRCodeGenerator.ECCLevel.M);
        var pngQr = new PngByteQRCode(data);
        var bytes = pngQr.GetGraphic(10);

        using var stream = new InMemoryRandomAccessStream();
        await stream.WriteAsync(bytes.AsBuffer());
        stream.Seek(0);

        var bitmap = new BitmapImage();
        await bitmap.SetSourceAsync(stream);
        return bitmap;
    }

    private async void AboutMenuItem_Click(object sender, RoutedEventArgs e)
    {
        var icon = new Image
        {
            Source = new SvgImageSource(new Uri("ms-appx:///Assets/PresenterIcon.svg")),
            Width = 48,
            Height = 48,
        };

        var titleStack = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        titleStack.Children.Add(new TextBlock
        {
            Text = "Presenter",
            FontSize = 20,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
        });
        titleStack.Children.Add(new TextBlock
        {
            Text = "Version 1.0.2  •  MIT License",
            FontSize = 12,
            Opacity = 0.75,
        });
        titleStack.Children.Add(new TextBlock
        {
            Text = "© 2026 thruqelabs — Author: thruqe",
            FontSize = 12,
            Opacity = 0.75,
        });

        var headerRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14 };
        headerRow.Children.Add(icon);
        headerRow.Children.Add(titleStack);

        var linksRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        linksRow.Children.Add(new HyperlinkButton
        {
            Content = "codeberg.org/thruqe",
            NavigateUri = new Uri("https://codeberg.org/thruqe"),
            Padding = new Thickness(0, 4, 0, 4),
        });
        linksRow.Children.Add(new HyperlinkButton
        {
            Content = "codeberg.org/thruqelabs",
            NavigateUri = new Uri("https://codeberg.org/thruqelabs"),
            Padding = new Thickness(0, 4, 0, 4),
        });

        var diagText =
            $"App: Presenter 1.0.2\n" +
            $"Runtime: {RuntimeInformation.FrameworkDescription}\n" +
            $"OS: {RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})";

        var diagBox = new TextBlock
        {
            Text = diagText,
            FontSize = 12,
            Opacity = 0.8,
            TextWrapping = TextWrapping.Wrap,
        };

        var copyDiagBtn = new Button
        {
            Content = "Copy Diagnostics",
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        copyDiagBtn.Click += (_, _) =>
        {
            var pkg = new DataPackage();
            pkg.SetText(diagText);
            Clipboard.SetContent(pkg);
        };

        var creditsText = new TextBlock
        {
            Text =
                "Open-Source & Text Credits:\n" +
                "• Windows App SDK (WinUI 3) — Microsoft\n" +
                "• Microsoft.Data.Sqlite — .NET Foundation\n" +
                "• QRCoder — Raffael Herrmann (MIT)\n" +
                "• KJV, ASV & BBE Texts — Public Domain (scrollmapper/bible_databases)",
            FontSize = 12,
            Opacity = 0.75,
            TextWrapping = TextWrapping.Wrap,
        };

        var body = new StackPanel { Spacing = 12, MinWidth = 400 };
        body.Children.Add(headerRow);
        body.Children.Add(new TextBlock
        {
            Text = "Stage & stream presentation software for Scripture and Songs with real-time local-network browser outputs.",
            TextWrapping = TextWrapping.Wrap,
        });
        body.Children.Add(linksRow);
        body.Children.Add(diagBox);
        body.Children.Add(copyDiagBtn);
        body.Children.Add(creditsText);

        var dialog = new ContentDialog
        {
            Title = "About Presenter",
            Content = new ScrollViewer { Content = body, MaxHeight = 460 },
            CloseButtonText = "Close",
            XamlRoot = RootGrid.XamlRoot,
        };

        await dialog.ShowAsync();
    }

    private async void SupportButton_Click(object sender, RoutedEventArgs e)
    {
        var scriptureUrl = (Application.Current as App)?.HttpService.GetNetworkScriptureUrl() ?? string.Empty;
        var songsUrl = (Application.Current as App)?.HttpService.GetNetworkSongsUrl() ?? string.Empty;

        var body = new StackPanel { Spacing = 12, MinWidth = 410 };

        body.Children.Add(new TextBlock
        {
            Text = "Need help, found a bug, or want to request a feature?",
            TextWrapping = TextWrapping.Wrap,
        });

        var emailRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        emailRow.Children.Add(new HyperlinkButton
        {
            Content = "thruqelabs@gmail.com",
            NavigateUri = new Uri("mailto:thruqelabs@gmail.com"),
            Padding = new Thickness(0, 4, 0, 4),
        });
        var copyEmailBtn = new Button
        {
            Content = new FontIcon { Glyph = "\uE8C8", FontSize = 12 },
            Padding = new Thickness(8, 6, 8, 6),
        };
        ToolTipService.SetToolTip(copyEmailBtn, "Copy email");
        copyEmailBtn.Click += (_, _) =>
        {
            var pkg = new DataPackage();
            pkg.SetText("thruqelabs@gmail.com");
            Clipboard.SetContent(pkg);
        };
        emailRow.Children.Add(copyEmailBtn);
        body.Children.Add(emailRow);

        var repoRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        repoRow.Children.Add(new HyperlinkButton
        {
            Content = "codeberg.org/thruqe",
            NavigateUri = new Uri("https://codeberg.org/thruqe"),
            Padding = new Thickness(0, 4, 0, 4),
        });
        repoRow.Children.Add(new HyperlinkButton
        {
            Content = "codeberg.org/thruqelabs",
            NavigateUri = new Uri("https://codeberg.org/thruqelabs"),
            Padding = new Thickness(0, 4, 0, 4),
        });
        body.Children.Add(repoRow);

        body.Children.Add(new TextBlock
        {
            Text =
                "Active Network Outputs:\n" +
                $"• Scripture: {scriptureUrl}\n" +
                $"• Songs: {songsUrl}",
            FontSize = 12,
            Opacity = 0.85,
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = true,
        });

        body.Children.Add(new TextBlock
        {
            Text =
                "Quick Guide & Shortcuts:\n" +
                "• Ctrl+T / Ctrl+W — Open or close tabs\n" +
                "• F5 — Reload active tab\n" +
                "• Scripture Search — Supports \"John 3 16\", \"John 3:16\", \"1 John 3 16\", or keywords with Arrow/Enter navigation\n" +
                "• Right-click Verse — Copy formatted verse or text only\n" +
                "• Right-click Song — Edit lyrics & switch between Normal or Lower Third (Transparent) output\n" +
                "• Custom Bibles — Drop .db/.sqlite files into %LocalAppData%\\WinUiStarter\\Bibles",
            FontSize = 12,
            Opacity = 0.8,
            TextWrapping = TextWrapping.Wrap,
        });

        var dialog = new ContentDialog
        {
            Title = "Presenter Support",
            Content = new ScrollViewer { Content = body, MaxHeight = 460 },
            CloseButtonText = "Close",
            XamlRoot = RootGrid.XamlRoot,
        };

        await dialog.ShowAsync();
    }
}
