using System.Diagnostics;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ThreeDHelper.Ui.ViewModels;

internal static class Shell
{
    public static void OpenFolder(string folder) => Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { folder } })?.Dispose();

    /// <summary>Apre solo pagine web: i dati dei progetti possono arrivare da file scaricati.</summary>
    public static bool OpenWeb(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)) return false;
        Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true })?.Dispose();
        return true;
    }

    public static void OpenWith(string? program, string file)
    {
        var start = program is null ? new ProcessStartInfo(file) { UseShellExecute = true } : new ProcessStartInfo(program) { ArgumentList = { file } };
        Process.Start(start)?.Dispose();
    }

    public static ImageSource? LoadImage(string path, int width)
    {
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = width;
            image.UriSource = new Uri(path);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception e) when (e is IOException or NotSupportedException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
