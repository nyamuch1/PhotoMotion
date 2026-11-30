using System.Drawing.Imaging;
using PhotoMotion.P0;

// A 3 × 2 lossless image with a semitransparent blue corner and EXIF orientation 6.
const string webp = "UklGRlIAAABXRUJQVlA4WAoAAAAYAAAAAgAAAQAAVlA4TBMAAAAvAkAAEA8Q+z//D/yPChMQ0f8IAEVYSUYYAAAASUkqAAgAAAABABIBAwABAAAABgAAAAAA";
DirectoryInfo temporary = Directory.CreateTempSubdirectory("PhotoMotion-decoder-");
try
{
    string bad = Path.Combine(temporary.FullName, "broken.webp");
    string good = Path.Combine(temporary.FullName, "照片.WEBP");
    string png = Path.Combine(temporary.FullName, "fallback.png");
    File.WriteAllBytes(good, Convert.FromBase64String(webp));
    File.WriteAllBytes(bad, "RIFF\0\0\0\0WEBP"u8.ToArray());
    using (var sample = new Bitmap(2, 3))
        sample.Save(png, ImageFormat.Png);

    var target = new DisplayTarget(new Size(2, 3), WallpaperLayout.Fill);
    DirectoryScan scan = SourceScanner.Scan(temporary.FullName, CancellationToken.None);
    Check(scan.Paths.ToHashSet().SetEquals([good, bad, png]), "Supported files enter the directory queue");
    using Photo? photo = await PhotoLoader.LoadNext([bad, good, png], null, [target], CancellationToken.None);
    Check(photo is not null && photo.Path == good && photo.SourceSize == new Size(2, 3),
        "WebP decodes after a corrupt candidate and applies EXIF before sizing");
    Color corner = photo!.ForDisplay(target).Bitmap.GetPixel(1, 0);
    Check(corner.B > corner.R && corner.A == 255, "WebP alpha is composited and its blue corner is rotated");
    using Photo? fallback = await PhotoLoader.LoadNext([bad, png], null, [target], CancellationToken.None);
    Check(fallback?.Path == png, "Corrupt WebP does not prevent an existing format from playing");
    Console.WriteLine("Passed WebP scan, alpha, EXIF, corrupt input and PNG fallback checks.");
}
finally
{
    temporary.Delete(recursive: true);
}

static void Check(bool condition, string description)
{
    if (!condition)
        throw new InvalidOperationException(description);
}
