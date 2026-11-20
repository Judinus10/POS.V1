using System.IO;
using System.Net;
using System.Net.Http;

namespace Xpos.UI.Views;

internal sealed record DownloadedProductImage(byte[] Bytes, string Extension);

internal static class ProductImageDownload
{
    internal const int MaximumBytes = 5 * 1024 * 1024;
    internal static Uri ValidateUrl(string text)
    {
        if (text.Length > 2048 || !Uri.TryCreate(text.Trim(), UriKind.Absolute, out var uri) ||
            uri.Scheme is not ("http" or "https") || uri.UserInfo.Length > 0 || uri.Host.Length == 0)
            throw new ArgumentException("Enter a direct HTTP or HTTPS image URL without embedded credentials.");
        return uri;
    }

    internal static async Task<DownloadedProductImage> LoadAsync(string text, CancellationToken cancellation,
        HttpMessageHandler? testHandler = null)
    {
        var uri = ValidateUrl(text);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        using var client = new HttpClient(testHandler ?? new HttpClientHandler
        { AllowAutoRedirect = false, UseCookies = false, AutomaticDecompression = DecompressionMethods.None });
        for (var redirect = 0; redirect <= 3; redirect++)
        {
            using var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            if ((int)response.StatusCode is >= 300 and < 400)
            {
                if (redirect == 3 || response.Headers.Location == null) throw new IOException("Too many image URL redirects.");
                var target = ValidateUrl(new Uri(uri, response.Headers.Location).AbsoluteUri);
                if (uri.Scheme == "https" && target.Scheme != "https") throw new IOException("The image URL redirects to an insecure connection.");
                uri = target; continue;
            }
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength is > MaximumBytes or 0)
                throw new IOException("Choose an image smaller than 5 MB.");
            await using var source = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
            using var output = new MemoryStream();
            var buffer = new byte[16 * 1024];
            int count;
            while ((count = await source.ReadAsync(buffer, timeout.Token).ConfigureAwait(false)) > 0)
            {
                if (output.Length + count > MaximumBytes) throw new IOException("Choose an image smaller than 5 MB.");
                output.Write(buffer, 0, count);
            }
            var bytes = output.ToArray();
            var extension = bytes.Length >= 8 && bytes.AsSpan(0, 8).SequenceEqual(new byte[] {137,80,78,71,13,10,26,10}) ? ".png" :
                bytes.Length >= 3 && bytes[0] == 255 && bytes[1] == 216 && bytes[2] == 255 ? ".jpg" :
                bytes.Length >= 12 && bytes.AsSpan(0,4).SequenceEqual("RIFF"u8) && bytes.AsSpan(8,4).SequenceEqual("WEBP"u8) ? ".webp" : null;
            if (extension == null) throw new IOException("The URL must return a JPG, PNG or WebP image, not a web page.");
            return new DownloadedProductImage(bytes, extension);
        }
        throw new IOException("The image could not be downloaded.");
    }
}
