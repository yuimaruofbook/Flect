using System.Globalization;
using ImageMagick;

namespace Evals.Image;

[Collection(Serial.Name)]
public sealed class ImageTests
{
    [Fact]
    public async Task ResizeHalvesTheImage()
    {
        TestSettings.Use();
        var folder = Paths.NewFolder("image-resize");
        var input = await Fixtures.CopyAsync("alpha.png", folder);

        await Rig.RunCleanAsync("image.resize?scale=50", input);

        using var output = new MagickImage(Path.Combine(folder, "alpha_resized.png"));
        Assert.Equal((150u, 100u), (output.Width, output.Height));
    }

    [Fact]
    public async Task ResizeReadsDecimalPresetsWhateverTheCulture()
    {
        TestSettings.Use();
        var folder = Paths.NewFolder("image-resize-decimal");
        var input = await Fixtures.CopyAsync("alpha.png", folder);
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("de-DE");
        try
        {
            await Rig.RunCleanAsync("image.resize?scale=12.5", input);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }

        using var output = new MagickImage(Path.Combine(folder, "alpha_resized.png"));
        Assert.InRange(output.Width, 30u, 50u);
    }

    [Fact]
    public async Task ResizeForNoteFillsTheThumbnailAndCropsTheCenter()
    {
        TestSettings.Use();
        var folder = Paths.NewFolder("image-resize-note");
        var input = Path.Combine(folder, "wide.png");
        using (var wide = new MagickImage(MagickColors.Blue, 900, 200))
        using (var center = new MagickImage(MagickColors.Red, 500, 200))
        {
            wide.Composite(center, Gravity.Center, CompositeOperator.Over);
            wide.Write(input);
        }

        await Rig.RunCleanAsync("image.resize?scale=note", input);

        using var output = new MagickImage(Path.Combine(folder, "wide_resized.png"));
        Assert.Equal((1280u, 670u), (output.Width, output.Height));
        Assert.Equal((1280u, 670u), (output.Page.Width, output.Page.Height));
        using var pixels = output.GetPixels();
        Assert.Equal(MagickColors.Red, pixels.GetPixel(5, 335).ToColor());
        Assert.Equal(MagickColors.Red, pixels.GetPixel(1274, 335).ToColor());
    }

    [Theory]
    [InlineData("note-pad", "jpg")]
    [InlineData("note-pad", "png")]
    [InlineData("note-blur", "jpg")]
    [InlineData("note-blur", "png")]
    public async Task ResizeForNoteWithoutCroppingKeepsTheWholeImage(string scale, string extension)
    {
        TestSettings.Use();
        var folder = Paths.NewFolder("image-resize-" + scale + "-" + extension);
        var input = Path.Combine(folder, "tall." + extension);
        using (var tall = new MagickImage(MagickColors.Red, 200, 400))
        using (var top = new MagickImage(MagickColors.Blue, 200, 40))
        {
            tall.Composite(top, Gravity.North, CompositeOperator.Over);
            tall.Write(input);
        }

        await Rig.RunCleanAsync("image.resize?scale=" + scale, input);

        using var output = new MagickImage(Path.Combine(folder, "tall_resized." + extension));
        Assert.Equal((1280u, 670u), (output.Width, output.Height));
        Assert.True(output.IsOpaque);
        using var pixels = output.GetPixels();
        AssertNear(MagickColors.Blue, pixels.GetPixel(640, 10).ToColor()!);
        AssertNear(MagickColors.Red, pixels.GetPixel(640, 660).ToColor()!);
        var side = pixels.GetPixel(10, 335).ToColor()!;
        if (scale == "note-pad")
        {
            AssertNear(MagickColors.White, side);
        }
        else
        {
            Assert.InRange(side.R, 150, 230);
            Assert.InRange(side.G, 0, 20);
        }
    }

    [Theory]
    [InlineData("note-pad")]
    [InlineData("note-blur")]
    public async Task ResizeForNoteWithoutCroppingFillsTransparency(string scale)
    {
        TestSettings.Use();
        var folder = Paths.NewFolder("image-resize-alpha-" + scale);
        var input = await Fixtures.CopyAsync("alpha.png", folder);

        await Rig.RunCleanAsync("image.resize?scale=" + scale, input);

        using var output = new MagickImage(Path.Combine(folder, "alpha_resized.png"));
        Assert.Equal((1280u, 670u), (output.Width, output.Height));
        Assert.True(output.IsOpaque);
    }

    [Theory]
    [InlineData("note-pad", ColorSpace.CMYK)]
    [InlineData("note-blur", ColorSpace.CMYK)]
    [InlineData("note-pad", ColorSpace.Gray)]
    [InlineData("note-blur", ColorSpace.Gray)]
    public async Task ResizeForNoteWithoutCroppingHandlesOtherColorSpaces(string scale, ColorSpace colorSpace)
    {
        TestSettings.Use();
        var folder = Paths.NewFolder("image-resize-" + scale + "-" + colorSpace);
        var input = Path.Combine(folder, "tall.jpg");
        using (var tall = new MagickImage(new MagickColor("#808080"), 200, 400))
        {
            tall.ColorSpace = colorSpace;
            tall.Write(input);
        }

        await Rig.RunCleanAsync("image.resize?scale=" + scale, input);

        using var output = new MagickImage(Path.Combine(folder, "tall_resized.jpg"));
        output.ColorSpace = ColorSpace.sRGB;
        using var pixels = output.GetPixels();
        var side = pixels.GetPixel(10, 335).ToColor()!;
        if (scale == "note-pad") AssertNear(MagickColors.White, side);
        else Assert.InRange(side.R, 80, 120);
        AssertNear(new MagickColor("#808080"), pixels.GetPixel(640, 335).ToColor()!);
    }

    private static void AssertNear(IMagickColor<byte> expected, IMagickColor<byte> actual)
    {
        Assert.InRange(actual.R, expected.R - 12, expected.R + 12);
        Assert.InRange(actual.G, expected.G - 12, expected.G + 12);
        Assert.InRange(actual.B, expected.B - 12, expected.B + 12);
    }

    [Fact]
    public async Task ResizeForNoteCropsPhotosTheWayTheyAreDisplayed()
    {
        TestSettings.Use();
        var folder = Paths.NewFolder("image-resize-note-exif");
        var input = Path.Combine(folder, "photo.jpg");
        using (var photo = new MagickImage(MagickColors.Red, 670, 1280))
        {
            var exif = new ExifProfile();
            exif.SetValue(ExifTag.Orientation, (ushort)6);
            photo.SetProfile(exif);
            photo.Write(input);
        }

        await Rig.RunCleanAsync("image.resize?scale=note", input);

        using var output = new MagickImage(Path.Combine(folder, "photo_resized.jpg"));
        Assert.Equal((1280u, 670u), (output.Width, output.Height));
        Assert.Equal(OrientationType.TopLeft, output.Orientation);
    }

    [Fact]
    public async Task RotateNinetySwapsTheSides()
    {
        TestSettings.Use();
        var folder = Paths.NewFolder("image-rotate");
        var input = await Fixtures.CopyAsync("alpha.png", folder);

        await Rig.RunCleanAsync("image.rotate?deg=90", input);

        using var output = new MagickImage(Path.Combine(folder, "alpha_rotated.png"));
        Assert.Equal((200u, 300u), (output.Width, output.Height));
    }

    [Fact]
    public async Task RotateAtAnAngleLeavesTransparentCorners()
    {
        TestSettings.Use();
        var folder = Paths.NewFolder("image-rotate-angle");
        var input = await Fixtures.CopyAsync("alpha.png", folder);

        await Rig.RunCleanAsync("image.rotate?deg=45", input);

        using var output = new MagickImage(Path.Combine(folder, "alpha_rotated.png"));
        Assert.True(output.Width > 300 && output.Height > 200);
        using var pixels = output.GetPixels();
        Assert.Equal(0, pixels.GetPixel(0, 0).ToColor()!.A);
    }

    [Theory]
    [InlineData("JPG", MagickFormat.Jpeg)]
    [InlineData("WEBP", MagickFormat.WebP)]
    [InlineData("AVIF", MagickFormat.Avif)]
    [InlineData("ICO", MagickFormat.Ico)]
    [InlineData("GIF", MagickFormat.Gif)]
    [InlineData("BMP", MagickFormat.Bmp)]
    public async Task ConvertWritesTheTargetFormat(string target, MagickFormat expected)
    {
        TestSettings.Use();
        var folder = Paths.NewFolder("image-convert");
        var input = await Fixtures.CopyAsync("alpha.png", folder);

        await Rig.RunCleanAsync($"image.convert?to={target}", input);

        var output = Path.Combine(folder, "alpha." + target.ToLowerInvariant());
        var info = new MagickImageInfo(output);
        Assert.Equal(expected, info.Format);
    }

    [Fact]
    public async Task ConvertToAvifFollowsTheQualitySetting()
    {
        var sizes = new List<long>();
        foreach (var quality in new[] { 20, 90 })
        {
            TestSettings.Use(settings => settings.Image.AvifQuality = quality);
            var folder = Paths.NewFolder($"image-avif-q{quality}");
            var input = await Fixtures.CopyAsync("photo.jpg", folder);

            await Rig.RunCleanAsync("image.convert?to=AVIF", input);

            sizes.Add(new FileInfo(Path.Combine(folder, "photo.avif")).Length);
        }
        Assert.True(sizes[0] < sizes[1], $"quality 20 gave {sizes[0]} bytes, quality 90 gave {sizes[1]} bytes");
    }

    [Fact]
    public async Task ConvertToBmpFillsTransparencyWithWhite()
    {
        TestSettings.Use();
        var folder = Paths.NewFolder("image-bmp");
        var input = await Fixtures.CopyAsync("alpha.png", folder);

        await Rig.RunCleanAsync("image.convert?to=BMP", input);

        using var output = new MagickImage(Path.Combine(folder, "alpha.bmp"));
        Assert.False(output.HasAlpha);
        using var pixels = output.GetPixels();
        var corner = pixels.GetPixel(0, 0).ToColor()!;
        Assert.Equal((255, 255, 255), ((int)corner.R, (int)corner.G, (int)corner.B));
        var centre = pixels.GetPixel(150, 100).ToColor()!;
        Assert.Equal((255, 0, 0), ((int)centre.R, (int)centre.G, (int)centre.B));
    }

    [Theory]
    [InlineData("avif", MagickFormat.Avif)]
    [InlineData("bmp", MagickFormat.Bmp)]
    public async Task ConvertReadsAvifAndBmp(string extension, MagickFormat format)
    {
        TestSettings.Use();
        var folder = Paths.NewFolder("image-from-" + extension);
        var master = await Fixtures.CopyAsync("photo.jpg", folder);
        var input = Path.Combine(folder, "photo." + extension);
        using (var source = new MagickImage(master))
        {
            source.Write(input, format);
        }
        File.Delete(master);

        await Rig.RunCleanAsync("image.convert?to=PNG", input);

        using var output = new MagickImage(Path.Combine(folder, "photo.png"));
        Assert.Equal((400u, 300u), (output.Width, output.Height));
    }

    [Fact]
    public async Task CompressKeepsAvifAsAvif()
    {
        TestSettings.Use();
        const long target = 100 * 1024;
        var folder = Paths.NewFolder("image-compress-avif");
        var master = await Fixtures.CopyAsync("noise.png", folder);
        var input = Path.Combine(folder, "noise.avif");
        using (var source = new MagickImage(master))
        {
            source.Quality = 95;
            source.Write(input, MagickFormat.Avif);
        }
        File.Delete(master);
        Assert.True(new FileInfo(input).Length > target, "The AVIF fixture is already under the target.");

        var progress = await Rig.RunCleanAsync($"image.compress?bytes={target}", input);

        var output = Path.Combine(folder, "noise_compressed.avif");
        Assert.True(File.Exists(output), "No AVIF output: " + string.Join(", ", Directory.GetFiles(folder).Select(Path.GetFileName)));
        Assert.True(new FileInfo(output).Length <= target || progress.Warnings.Count > 0,
                    $"{new FileInfo(output).Length} bytes and no warning");
        Assert.Equal(MagickFormat.Avif, new MagickImageInfo(output).Format);
    }

    [Fact]
    public async Task ConvertToSvgTracesShapes()
    {
        RequireRustorizer();
        TestSettings.Use();
        var folder = Paths.NewFolder("image-svg");
        var input = Path.Combine(folder, "ロゴ 1.png");
        using (var source = new MagickImage(MagickColors.Transparent, 120, 80))
        {
            source.Draw(new ImageMagick.Drawing.Drawables().FillColor(MagickColors.Red).Rectangle(20, 20, 99, 59));
            source.Write(input);
        }

        await Rig.RunCleanAsync("image.convert?to=SVG", input);

        var output = Path.Combine(folder, "ロゴ 1.svg");
        var svg = await File.ReadAllTextAsync(output, TestContext.Current.CancellationToken);
        Assert.Contains("<path", svg);
        Assert.DoesNotContain("<image", svg);
        using var drawn = new MagickImage(output, new MagickReadSettings { BackgroundColor = MagickColors.Transparent });
        Assert.Equal((120u, 80u), (drawn.Width, drawn.Height));
        using var pixels = drawn.GetPixels();
        Assert.Equal(MagickColors.Red, pixels.GetPixel(60, 40).ToColor());
        Assert.Equal(0, pixels.GetPixel(5, 5).ToColor()!.A);
    }

    [Fact]
    public async Task ConvertToSvgKeepsTheSizeOfLargeRotatedPhotos()
    {
        RequireRustorizer();
        TestSettings.Use();
        var folder = Paths.NewFolder("image-svg-large");
        var input = Path.Combine(folder, "large.jpg");
        using (var source = new MagickImage(MagickColors.Blue, 3000, 1500))
        {
            source.Orientation = OrientationType.RightTop;
            var exif = new ExifProfile();
            exif.SetValue(ExifTag.Orientation, (ushort)6);
            source.SetProfile(exif);
            source.Write(input);
        }

        await Rig.RunCleanAsync("image.convert?to=SVG", input);

        var svg = await File.ReadAllTextAsync(Path.Combine(folder, "large.svg"), TestContext.Current.CancellationToken);
        Assert.Contains("width=\"1500\" height=\"3000\" viewBox=\"0 0 10240 20480\"", svg);
    }

    [Fact]
    public async Task ConvertToSvgLeavesNoFileWhenNothingCanBeTraced()
    {
        RequireRustorizer();
        TestSettings.Use();
        var folder = Paths.NewFolder("image-svg-empty");
        var input = Path.Combine(folder, "empty.png");
        using (var source = new MagickImage(MagickColors.Transparent, 40, 40)) source.Write(input);

        var error = await Assert.ThrowsAnyAsync<Exception>(() => Rig.RunCleanAsync("image.convert?to=SVG", input));

        Assert.Contains("Nothing to trace", error.Message);
        Assert.False(File.Exists(Path.Combine(folder, "empty.svg")));
    }

    [Fact]
    public async Task ConvertToSvgWarnsWhenTranslucencyIsLost()
    {
        RequireRustorizer();
        TestSettings.Use();
        var folder = Paths.NewFolder("image-svg-translucent");
        var input = Path.Combine(folder, "glass.png");
        using (var source = new MagickImage(MagickColors.Red, 60, 60))
        {
            using var glass = new MagickImage(new MagickColor(0, 0, 255, 100), 60, 30);
            source.Alpha(AlphaOption.Set);
            source.Composite(glass, 0, 0, CompositeOperator.Copy);
            source.Write(input, MagickFormat.Png32);
        }

        var progress = await Rig.RunCleanAsync("image.convert?to=SVG", input);

        Assert.Single(progress.Warnings);
    }

    [Fact]
    public async Task ConvertToSvgKeepsWideGamutColors()
    {
        RequireRustorizer();
        TestSettings.Use();
        var folder = Paths.NewFolder("image-svg-gamut");
        var input = Path.Combine(folder, "adobe.png");
        using (var source = new MagickImage(new MagickColor(100, 150, 100), 60, 60))
        {
            source.SetProfile(ColorProfiles.AdobeRGB1998);
            source.Write(input);
        }
        using var expected = new MagickImage(input);
        Assert.True(expected.TransformColorSpace(ColorProfiles.SRGB));
        using var pixels = expected.GetPixels();
        var color = pixels.GetPixel(30, 30).ToColor()!;

        await Rig.RunCleanAsync("image.convert?to=SVG", input);

        var svg = await File.ReadAllTextAsync(Path.Combine(folder, "adobe.svg"), TestContext.Current.CancellationToken);
        Assert.NotEqual((100, 150, 100), (color.R, color.G, color.B));
        Assert.Contains($"#{color.R:x2}{color.G:x2}{color.B:x2}", svg);
    }

    private static void RequireRustorizer() =>
        Assert.SkipUnless(Tool.Available(() => Tools.Rustorizer), "rustorizer.exe is missing. Run scripts\\fetch.ps1.");

    [Fact]
    public async Task ConvertReadsSvg()
    {
        TestSettings.Use();
        var folder = Paths.NewFolder("image-from-svg");
        var input = await Fixtures.CopyAsync("vector.svg", folder);

        await Rig.RunCleanAsync("image.convert?to=PNG", input);

        using var output = new MagickImage(Path.Combine(folder, "vector.png"));
        Assert.Equal((120u, 80u), (output.Width, output.Height));
    }

    [Fact]
    public async Task ConvertToHeicEitherWritesOrExplainsTheMissingEncoder()
    {
        TestSettings.Use();
        var folder = Paths.NewFolder("image-heic");
        var input = await Fixtures.CopyAsync("alpha.png", folder);

        var progress = await Rig.RunAsync("image.convert?to=HEIC", input);

        var written = File.Exists(Path.Combine(folder, "alpha.heic"));
        Assert.True(written || progress.Errors.Any(error => error.Contains("HEVC")),
                    "Neither a HEIC file nor the HEVC explanation: " + string.Join(" | ", progress.Errors));
    }

    [Fact]
    public async Task ConvertReadsHeicWhenASampleIsProvided()
    {
        var sample = Fixtures.Bundled("sample.heic");
        Assert.SkipWhen(sample is null, "Place evals/fixtures/sample.heic to cover HEIC input.");
        TestSettings.Use();
        var folder = Paths.NewFolder("image-heic-in");
        var input = Path.Combine(folder, "sample.heic");
        File.Copy(sample!, input);

        await Rig.RunCleanAsync("image.convert?to=JPG", input);

        Assert.True(File.Exists(Path.Combine(folder, "sample.jpg")));
    }

    [Fact]
    public async Task AnimatedGifKeepsItsFramesWhenResized()
    {
        TestSettings.Use();
        var folder = Paths.NewFolder("image-gif");
        var input = await Fixtures.CopyAsync("animated.gif", folder);

        await Rig.RunCleanAsync("image.resize?scale=50", input);

        using var frames = new MagickImageCollection(Path.Combine(folder, "animated_resized.gif"));
        Assert.Equal(3, frames.Count);
        Assert.Equal(60u, frames[0].Width);
    }

    [Theory]
    [InlineData("noise.jpg")]
    [InlineData("noise.png")]
    public async Task CompressReachesTheTargetOrSaysWhy(string fixture)
    {
        TestSettings.Use();
        const long target = 300 * 1024;
        var folder = Paths.NewFolder("image-compress");
        var input = await Fixtures.CopyAsync(fixture, folder);

        var progress = await Rig.RunCleanAsync($"image.compress?bytes={target}", input);

        var output = Directory.GetFiles(folder, Path.GetFileNameWithoutExtension(fixture) + "_compressed.*").Single();
        Assert.True(new FileInfo(output).Length <= target || progress.Warnings.Count > 0,
                    $"{new FileInfo(output).Length} bytes and no warning");
    }

    [Fact]
    public async Task CompressSkipsFilesAlreadyUnderTheTarget()
    {
        TestSettings.Use();
        var folder = Paths.NewFolder("image-compress-small");
        var input = await Fixtures.CopyAsync("alpha.png", folder);

        var progress = await Rig.RunCleanAsync("image.compress?bytes=10485760", input);

        Assert.Empty(Directory.GetFiles(folder, "alpha_compressed.*"));
        Assert.NotEmpty(progress.Infos);
    }

    [Fact]
    public async Task StripMetadataRemovesGpsAndCameraDetails()
    {
        TestSettings.Use();
        var folder = Paths.NewFolder("image-strip");
        var input = await Fixtures.CopyAsync("photo.jpg", folder);
        using (var original = new MagickImage(input))
        {
            Assert.NotNull(original.GetExifProfile());
        }

        await Rig.RunCleanAsync("image.strip", input);

        using var output = new MagickImage(Path.Combine(folder, "photo_clean.jpg"));
        var exif = output.GetExifProfile();
        Assert.True(exif is null || exif.Values.All(value => !value.Tag.ToString().StartsWith("GPS", StringComparison.Ordinal)));
        Assert.True(exif?.GetValue(ExifTag.Make) is null);
    }

    [Fact]
    public async Task ChromaKeyMakesTheKeyColourTransparent()
    {
        TestSettings.Use(settings => settings.Image.BackgroundMode = BackgroundRemovalMode.ChromaKeyOnly);
        var folder = Paths.NewFolder("image-chromakey");
        var input = await Fixtures.CopyAsync("green.png", folder);

        await Rig.RunCleanAsync("image.chromakey", input);

        using var output = new MagickImage(Path.Combine(folder, "green_keyed.png"));
        using var pixels = output.GetPixels();
        Assert.Equal(0, pixels.GetPixel(5, 5).ToColor()!.A);
        Assert.Equal(255, pixels.GetPixel(100, 100).ToColor()!.A);
    }

    [Fact]
    public async Task OcrReadsRenderedText()
    {
        Assert.SkipWhen(OcrLanguages.Installed().Count == 0, "Windows has no OCR recognizer installed.");
        TestSettings.Use(settings => settings.Ocr.Output = OcrOutput.TextFile);
        var folder = Paths.NewFolder("image-ocr");
        var input = await Fixtures.CopyAsync("ocr.png", folder);

        await Rig.RunCleanAsync("image.ocr", input);

        var text = await File.ReadAllTextAsync(Path.Combine(folder, "ocr_ocr.txt"), TestContext.Current.CancellationToken);
        Assert.Contains("FLECT", text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("2026", text);
    }

    [Fact]
    [Trait("Category", "AI")]
    public async Task BackgroundRemovalProducesTransparency()
    {
        TestSettings.Use(settings => settings.Image.BackgroundMode = BackgroundRemovalMode.AiOnly);
        var folder = Paths.NewFolder("ai-background");
        var input = await Fixtures.CopyAsync("photo.jpg", folder);

        await Rig.RunCleanAsync("image.chromakey", input);

        using var output = new MagickImage(Path.Combine(folder, "photo_keyed.png"));
        Assert.True(output.HasAlpha);
    }
}
