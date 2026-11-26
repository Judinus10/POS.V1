using Xpos.UI.Models;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SkiaSharp;

namespace Xpos.UI.Views;

public partial class ProductsView
{
    private static readonly Dictionary<string, ImageSource> imageCache = [];
    private static readonly Lazy<BitmapImage> ProductImageReference = new(() => new BitmapImage(new Uri("pack://application:,,,/Assets/ProductsReference.png")));
    private static readonly Lazy<ImageSource> DefaultProductLogo = new(() =>
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.UriSource = new Uri("pack://application:,,,/Assets/XposLogo.png", UriKind.Absolute);
        image.EndInit();
        image.Freeze();
        return image;
    });
    private static ImageSource DefaultProductImage => DefaultProductLogo.Value;
    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".jpg", ".jpeg", ".png", ".webp" };

    private static byte[] ReadProductImage(string path)
    {
        if (!ImageExtensions.Contains(Path.GetExtension(path)))
            throw new InvalidDataException("Choose a JPG, PNG, or WebP image.");
        if (new FileInfo(path).Length is <= 0 or > 5 * 1024 * 1024)
            throw new InvalidDataException("Choose an image smaller than 5 MB.");
        try
        {
            using var codec = SKCodec.Create(path);
            if (codec == null || codec.EncodedFormat is not (SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Png or SKEncodedImageFormat.Webp))
                throw new InvalidDataException("The file must contain a valid JPG, PNG, or WebP image.");
            var info = codec.Info;
            if (info.Width > 8192 || info.Height > 8192 || (long)info.Width * info.Height > 32_000_000)
                throw new InvalidDataException("Choose an image no larger than 8192 pixels per side and 32 megapixels.");
            using var bitmap = SKBitmap.Decode(path);
            if (bitmap == null) throw new InvalidDataException("The image file is invalid or incomplete.");
            var scale = Math.Min(1d, 800d / Math.Max(bitmap.Width, bitmap.Height));
            var width = Math.Max(1, (int)Math.Round(bitmap.Width * scale));
            var height = Math.Max(1, (int)Math.Round(bitmap.Height * scale));
            using var resized = new SKBitmap(width, height);
            using var canvas = new SKCanvas(resized);
            canvas.Clear(SKColors.Transparent);
            using var paint = new SKPaint { IsAntialias = true };
            using var sourceImage = SKImage.FromBitmap(bitmap);
            canvas.DrawImage(sourceImage, new SKRect(0, 0, width, height),
                new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None), paint);
            canvas.Flush();
            using var image = SKImage.FromBitmap(resized);
            using var output = image.Encode(SKEncodedImageFormat.Png, 100);
            if (output == null) throw new InvalidDataException("The image could not be prepared for saving.");
            return output.ToArray();
        }
        catch (Exception error) when (error is DllNotFoundException or TypeInitializationException)
        {
            throw new InvalidDataException("The image decoder could not load. Run dotnet restore and rebuild the application.", error);
        }
    }

    private static BitmapImage ImageFromBytes(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }

    internal static ImageSource ProductImage(ProductRecord entry)
    {
        var key = $"{entry.Id}:{entry.ImagePath}:{entry.Photo}";
        if (imageCache.TryGetValue(key, out var cached)) return cached;
        try
        {
            ImageSource? image = null;
            if (!string.IsNullOrWhiteSpace(entry.ImagePath))
            {
                var path = Path.Combine(CatalogDirectory, "ProductImages", Path.GetFileName(entry.ImagePath));
                if (File.Exists(path)) image = ImageFromBytes(File.ReadAllBytes(path));
            }
            else if (entry.Photo > 0)
            {
                image = new CroppedBitmap(ProductImageReference.Value, new System.Windows.Int32Rect(347, 407 + (entry.Photo - 1) * 59, 76, 55));
                image.Freeze();
            }
            if (image != null) imageCache[key] = image;
            return image ?? DefaultProductImage;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException or System.IO.FileFormatException) { }
        return DefaultProductImage;
    }

    private static string SaveImage(byte[] bytes)
    {
        var directory = Path.Combine(CatalogDirectory, "ProductImages");
        Directory.CreateDirectory(directory);
        var name = Guid.NewGuid().ToString("N") + ".png";
        File.WriteAllBytes(Path.Combine(directory, name), bytes);
        return name;
    }
}
