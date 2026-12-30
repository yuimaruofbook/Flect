using System.Windows.Media.Imaging;
using Flect.External;
using ImageMagick;

namespace Flect.Image;

internal static class ImageFile
{
    private static readonly Guid HeifContainerFormat = new("E1E62521-6787-405B-A339-500715B5763F");

    // shortcut: larger pictures lose detail finer than this, raise it when tracing 12 MP photos no longer takes minutes
    private const uint TraceEdge = 2048;

    private const string EncoderMissing =
        "Windows has no HEIC encoder available on this machine. Install \"HEVC Video " +
        "Extensions\" from the Microsoft Store to write .heic files.";

    public static bool IsHeif(string path) =>
        Path.GetExtension(path).ToLowerInvariant() is ".heic" or ".heif";

    public static bool IsHeif(MagickFormat format) =>
        format is MagickFormat.Heic or MagickFormat.Heif;

    public static void Write(IMagickImage<byte> image, string path)
    {
        if (!IsHeif(path))
        {
            image.Write(path);
            return;
        }
        File.WriteAllBytes(path, EncodeHeif(image));
    }

    public static async Task WriteSvgAsync(IMagickImage<byte> image, string path, ITaskProgress progress)
    {
        var token = progress.Token;
        image.AutoOrient();
        // SVG colours are always sRGB and rustorizer ignores the embedded profile.
        image.TransformColorSpace(ColorProfiles.SRGB);
        var (width, height) = (image.Width, image.Height);
        image.Resize(new MagickGeometry(TraceEdge, TraceEdge) { Greater = true });

        using var raster = new Flect.Files.TempFile(
            Path.Combine(Flect.Files.OutputName.TempDirectory(), $"trace-{Guid.NewGuid():N}.png"));
        image.Write(raster.Path, MagickFormat.Png32);
        await ChildProcess.RunOrThrowAsync(Tools.Rustorizer, [raster.Path, path], token);

        var svg = await File.ReadAllTextAsync(path, token);
        if (!svg.Contains("<g "))
        {
            throw new InvalidDataException("Nothing to trace. The picture is empty or mostly transparent.");
        }
        if (IsTranslucent(image)) progress.Warn($"{Path.GetFileName(path)} - {Loc.T("msg.svgTranslucent")}");
        if ((image.Width, image.Height) == (width, height)) return;
        await File.WriteAllTextAsync(path, svg.Replace(
            $"width=\"{image.Width}\" height=\"{image.Height}\" viewBox",
            $"width=\"{width}\" height=\"{height}\" viewBox"), token);
    }

    // Smooth edges are always a little translucent, so only a notable share counts.
    private static bool IsTranslucent(IMagickImage<byte> image)
    {
        if (!image.HasAlpha) return false;
        using var pixels = image.GetPixels();
        var alpha = pixels.ToByteArray(PixelMapping.RGBA)!.Where((value, index) => index % 4 == 3 && value > 0);
        var (visible, translucent) = (0, 0);
        foreach (var opacity in alpha)
        {
            visible++;
            if (opacity < 250) translucent++;
        }
        return translucent > visible * 0.15;
    }

    public static byte[] EncodeHeif(IMagickImage<byte> image)
    {
        var png = image.ToByteArray(MagickFormat.Png32);

        BitmapSource source;
        using (var input = new MemoryStream(png))
        {
            source = BitmapFrame.Create(input, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        }
        source.Freeze();

        using var output = new MemoryStream();
        try
        {
            var encoder = BitmapEncoder.Create(HeifContainerFormat);
            encoder.Frames.Add(BitmapFrame.Create(source));
            encoder.Save(output);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new NotSupportedException(EncoderMissing, ex);
        }

        if (output.Length == 0) throw new NotSupportedException(EncoderMissing);
        return output.ToArray();
    }
}
