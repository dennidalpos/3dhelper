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

    public static void ShowInFolder(string file) => Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{file}\""))?.Dispose();

    /// <summary>I file dei progetti arrivano da Internet: si aprono solo documenti e disegni, mai programmi, script, pagine o collegamenti.</summary>
    public static bool OpenProjectFile(string path)
    {
        var isSafe = Path.GetExtension(path).ToLowerInvariant() is ".pdf" or ".txt" or ".md" or ".rtf" or ".docx" or ".jpg" or ".jpeg" or ".png" or ".gif" or ".bmp" or ".tif" or ".tiff" or ".webp"
            or ".stl" or ".3mf" or ".obj" or ".step" or ".stp" or ".f3d" or ".dwg" or ".dxf" or ".3dm" or ".123dx" or ".igs" or ".iges" or ".scad" or ".gcode" or ".bgcode";
        if (isSafe) OpenWith(null, path);
        else ShowInFolder(path);
        return isSafe;
    }

    /// <summary>Legge una foto raddrizzata e non più grande del necessario.</summary>
    public static ImageSource? LoadPhoto(string path, int maxWidth)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            var frame = BitmapFrame.Create(stream, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
            var width = frame.PixelWidth;
            var rotation = Rotation.Rotate0;
            try
            {
                if (frame.Metadata is BitmapMetadata data && data.Format == "jpg" && data.GetQuery("/app1/ifd/{ushort=274}") is ushort orientation)
                    rotation = orientation switch { 3 => Rotation.Rotate180, 6 => Rotation.Rotate90, 8 => Rotation.Rotate270, _ => Rotation.Rotate0 };
            }
            catch (Exception e) when (e is NotSupportedException or ArgumentException or InvalidOperationException or IOException) { /* dati della foto mancanti o rovinati */ }
            stream.Position = 0;
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            if (width > maxWidth) image.DecodePixelWidth = maxWidth;
            image.Rotation = rotation;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception e) when (e is IOException or NotSupportedException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or OverflowException
            or System.Runtime.InteropServices.COMException or OutOfMemoryException)
        {
            return null;
        }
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
