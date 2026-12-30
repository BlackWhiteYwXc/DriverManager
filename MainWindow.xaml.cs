using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace HardwareHub;

/// <summary>
/// The application window. This hosts a Frame that displays pages. Add your
/// UI and logic to MainPage.xaml / MainPage.xaml.cs instead of here so you
/// can use Page features such as navigation events and the Loaded lifecycle.
/// </summary>
public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        AppTitleBar.IconSource = new ImageIconSource { ImageSource = AppLogo.Load() };

        AppWindow.Resize(new Windows.Graphics.SizeInt32(900, 650));

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);

        // Keep the native caption buttons legible against the graphite title bar.
        var titleBar = AppWindow.TitleBar;
        titleBar.ButtonBackgroundColor = Windows.UI.Color.FromArgb(255, 25, 27, 28);
        titleBar.ButtonForegroundColor = Windows.UI.Color.FromArgb(255, 243, 243, 240);
        titleBar.ButtonHoverBackgroundColor = Windows.UI.Color.FromArgb(255, 48, 51, 52);
        titleBar.ButtonHoverForegroundColor = Windows.UI.Color.FromArgb(255, 242, 226, 0);
        titleBar.ButtonPressedBackgroundColor = Windows.UI.Color.FromArgb(255, 69, 73, 74);
        titleBar.ButtonPressedForegroundColor = Windows.UI.Color.FromArgb(255, 255, 255, 255);
        titleBar.ButtonInactiveBackgroundColor = Windows.UI.Color.FromArgb(255, 25, 27, 28);
        titleBar.ButtonInactiveForegroundColor = Windows.UI.Color.FromArgb(255, 161, 166, 165);

        // Navigate the root frame to the main page on startup.
        RootFrame.Navigate(typeof(MainPage));
    }
}
