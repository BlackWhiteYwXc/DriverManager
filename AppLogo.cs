using System.IO;
using Microsoft.UI.Xaml.Media.Imaging;

namespace HardwareHub;

internal static class AppLogo
{
    public static BitmapImage Load()
    {
        using var resource = typeof(AppLogo).Assembly.GetManifestResourceStream("HardwareHub.AppLogo.png")
            ?? throw new InvalidOperationException("The embedded application icon is missing.");
        using var imageStream = resource.AsRandomAccessStream();
        var image = new BitmapImage();
        image.SetSource(imageStream);
        return image;
    }
}
