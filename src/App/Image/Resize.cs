using System.Globalization;
using ImageMagick;

namespace Flect.Image;

internal sealed class Resize(Request request) : ImageBatch(request)
{
    private const uint NoteWidth = 1280;
    private const uint NoteHeight = 670;

    private PixelTarget? _pixels;
    private string? _note;
    private double _percent = 50;

    public override string Title => Loc.T("menu.image.resize");
    protected override string Suffix => "_resized";

    public override bool Configure()
    {
        if (PixelTarget.From(Request) is { } fixedSize)
        {
            _pixels = fixedSize;
            return true;
        }

        var scale = Request["scale"];
        if (scale?.ToLowerInvariant() is "note" or "note-pad" or "note-blur")
        {
            _note = scale.ToLowerInvariant();
            return true;
        }
        if (!string.Equals(scale, "custom", StringComparison.OrdinalIgnoreCase))
        {
            if (double.TryParse(scale, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) &&
                value > 0)
            {
                _percent = value;
            }
            return true;
        }
        _pixels = Pixels.Ask();
        return _pixels is not null;
    }

    protected override void Transform(IMagickImage<byte> frame)
    {
        if (_note is not null)
        {
            frame.AutoOrient();
            if (_note == "note") Fill(frame);
            else Fit(frame, blur: _note == "note-blur");
            return;
        }
        if (_pixels is null)
        {
            frame.Resize(new Percentage(_percent));
            return;
        }
        frame.Resize(new MagickGeometry(Geometry(_pixels)));
    }

    private static void Fill(IMagickImage<byte> frame)
    {
        frame.Resize(new MagickGeometry(NoteWidth, NoteHeight) { FillArea = true });
        frame.Crop(NoteWidth, NoteHeight, Gravity.Center);
        frame.ResetPage();
    }

    private static void Fit(IMagickImage<byte> frame, bool blur)
    {
        if (frame.ColorSpace == ColorSpace.CMYK && !frame.TransformColorSpace(ColorProfiles.SRGB))
        {
            frame.ColorSpace = ColorSpace.sRGB;
        }
        using var backdrop = blur ? frame.Clone() : null;

        frame.Resize(NoteWidth, NoteHeight);
        frame.Alpha(AlphaOption.Set);
        frame.BackgroundColor = MagickColors.Transparent;
        frame.Extent(NoteWidth, NoteHeight, Gravity.Center);

        if (backdrop is not null)
        {
            Fill(backdrop);
            backdrop.BackgroundColor = MagickColors.White;
            backdrop.Alpha(AlphaOption.Remove);
            backdrop.Blur(0, 20);
            backdrop.Modulate(new Percentage(80));
            frame.Composite(backdrop, CompositeOperator.DstOver);
        }

        frame.BackgroundColor = MagickColors.White;
        frame.Alpha(AlphaOption.Remove);
        frame.Alpha(AlphaOption.Off);
    }

    private static string Geometry(PixelTarget target)
    {
        if (target.Width > 0 && target.Height > 0)
        {
            return $"{target.Width}x{target.Height}" + (target.KeepAspect ? string.Empty : "!");
        }
        return target.Width > 0 ? target.Width.ToString() : $"x{target.Height}";
    }
}
