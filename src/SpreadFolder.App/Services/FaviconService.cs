using System.Collections.Concurrent;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SpreadFolder.Core.Infrastructure;
using SpreadFolder.Core.Paths;

namespace SpreadFolder.Services;

/// <summary>
/// The icons of web sites (favicons) for the sidebar's ブックマーク, one per site (<see cref="FaviconLocator.KeyOf"/>).
/// Looked for in memory, then in the data folder (<c>favicons\&lt;sha1 of the key&gt;.png</c>, 32 px), then asked of the
/// site itself in the background (<see cref="Request"/>: the page's &lt;link rel="icon"&gt;, else /favicon.ico; at most
/// <see cref="MaxFetches"/> at a time, each site once a session). A browser tab that shows a page hands its icon in too
/// (<see cref="Store"/>: WebView2's, newer than the saved one). <see cref="Ready"/> tells which site's icon came, on any
/// thread. Nothing here waits on the network on the UI thread; a site that does not answer just keeps the globe.
/// </summary>
public sealed class FaviconService : IDisposable
{
    public const string FolderName = "favicons";

    /// <summary>The side of a saved icon, in pixels (the row shows 16 DIP: sharp up to 200 %).</summary>
    public const int IconSize = 32;

    private const int MaxFetches = 4;
    private const int MaxPageBytes = 512 * 1024;
    private const int MaxIconBytes = 256 * 1024;

    private readonly string _directory;
    private readonly HttpClient _http;
    private readonly ConcurrentDictionary<string, ImageSource> _images = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, byte> _requested = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _gate = new(MaxFetches, MaxFetches);
    private readonly CancellationTokenSource _stop = new();

    public FaviconService(string directory)
    {
        _directory = directory;
        _http = new HttpClient(new SocketsHttpHandler { AutomaticDecompression = System.Net.DecompressionMethods.All, MaxAutomaticRedirections = 5 })
        {
            Timeout = TimeSpan.FromSeconds(5),
        };

        // Some sites refuse a request without one; a generic browser-like name (nothing about the user).
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) SpreadFolder");
    }

    /// <summary>A site's icon came (the key of <see cref="FaviconLocator.KeyOf"/>). Raised on any thread.</summary>
    public event Action<string>? Ready;

    /// <summary>The icon of the page's site from memory or the data folder, or null (not known yet, or not an http(s) page).</summary>
    public ImageSource? Get(string? url)
    {
        if (FaviconLocator.KeyOf(url) is not { } key)
        {
            return null;
        }

        if (_images.TryGetValue(key, out var image))
        {
            return image;
        }

        try
        {
            string file = FileOf(key);
            if (File.Exists(file) && Decode(File.ReadAllBytes(file)) is { } saved)
            {
                return _images.GetOrAdd(key, saved);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn($"favicon: cannot read the saved icon of {key}", ex);
        }

        return null;
    }

    /// <summary>
    /// Asks the page's site for its icon in the background unless it is known or was asked this session already
    /// (a failure is not asked again until the next start). <see cref="Ready"/> when it came.
    /// </summary>
    public void Request(string? url)
    {
        if (FaviconLocator.KeyOf(url) is not { } key || _images.ContainsKey(key) || !_requested.TryAdd(key, 0)
            || !Uri.TryCreate(url, UriKind.Absolute, out Uri? page))
        {
            return;
        }

        _ = Task.Run(() => FetchAsync(key, page, _stop.Token));
    }

    /// <summary>The icon a browser tab got for the page (WebView2's, as PNG or any image WPF reads): saved for its site.</summary>
    public void Store(string? url, byte[] image)
    {
        if (FaviconLocator.KeyOf(url) is { } key && Normalize(image) is { } png)
        {
            Keep(key, png);
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _http.Dispose();
        _stop.Dispose();
    }

    private async Task FetchAsync(string key, Uri page, CancellationToken token)
    {
        try
        {
            await _gate.WaitAsync(token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        try
        {
            string? html = await ReadPageAsync(page, token).ConfigureAwait(false);
            foreach (var candidate in FaviconLocator.CandidatesOf(page, html))
            {
                if (await ReadBytesAsync(candidate, MaxIconBytes, token).ConfigureAwait(false) is { } bytes
                    && Normalize(bytes) is { } png)
                {
                    Keep(key, png);
                    return;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // closing, or the site took too long: the globe stays
        }
        catch (Exception ex)
        {
            AppLog.Warn($"favicon: {key}", ex);
        }
        finally
        {
            try
            {
                _gate.Release();
            }
            catch (ObjectDisposedException)
            {
            }
        }
    }

    private async Task<string?> ReadPageAsync(Uri page, CancellationToken token)
    {
        try
        {
            using var response = await _http.GetAsync(page, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode
                || response.Content.Headers.ContentType?.MediaType is not { } type
                || !type.Contains("html", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            byte[]? bytes = await ReadLimitedAsync(response, MaxPageBytes, truncate: true, token).ConfigureAwait(false);
            if (bytes is null)
            {
                return null;
            }

            Encoding encoding = Encoding.UTF8;
            if (response.Content.Headers.ContentType.CharSet is { Length: > 0 } charset)
            {
                try
                {
                    encoding = Encoding.GetEncoding(charset.Trim('"'));
                }
                catch (ArgumentException)
                {
                }
            }

            return encoding.GetString(bytes);
        }
        catch (HttpRequestException)
        {
            return null; // no page: /favicon.ico is still tried
        }
        catch (TaskCanceledException) when (!token.IsCancellationRequested)
        {
            return null; // the timeout
        }
    }

    private async Task<byte[]?> ReadBytesAsync(Uri uri, int limit, CancellationToken token)
    {
        try
        {
            using var response = await _http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            return response.IsSuccessStatusCode ? await ReadLimitedAsync(response, limit, truncate: false, token).ConfigureAwait(false) : null;
        }
        catch (HttpRequestException)
        {
            return null;
        }
        catch (TaskCanceledException) when (!token.IsCancellationRequested)
        {
            return null;
        }
    }

    /// <summary>The body up to <paramref name="limit"/> bytes; larger: the first part (<paramref name="truncate"/>) or null.</summary>
    private static async Task<byte[]?> ReadLimitedAsync(HttpResponseMessage response, int limit, bool truncate, CancellationToken token)
    {
        if (!truncate && response.Content.Headers.ContentLength > limit)
        {
            return null;
        }

        await using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        int read;
        while ((read = await stream.ReadAsync(chunk, token).ConfigureAwait(false)) > 0)
        {
            int room = limit - (int)buffer.Length;
            if (read > room)
            {
                if (!truncate)
                {
                    return null;
                }

                buffer.Write(chunk, 0, room);
                break;
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }

    private void Keep(string key, byte[] png)
    {
        if (Decode(png) is not { } image)
        {
            return;
        }

        _images[key] = image;
        try
        {
            Directory.CreateDirectory(_directory);
            string file = FileOf(key);
            string temp = file + ".tmp";
            File.WriteAllBytes(temp, png);
            File.Move(temp, file, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn($"favicon: cannot save the icon of {key}", ex); // shown this session all the same
        }

        Ready?.Invoke(key);
    }

    private string FileOf(string key) =>
        Path.Combine(_directory, Convert.ToHexStringLower(SHA1.HashData(Encoding.UTF8.GetBytes(key))) + ".png");

    /// <summary>
    /// Any image WPF reads (ICO, PNG, JPEG, GIF, BMP) as a PNG of <see cref="IconSize"/> px: of an ICO the frame nearest
    /// that size (the smallest at least as large, else the largest). Null when it is not an image (an HTML error page…).
    /// </summary>
    private static byte[]? Normalize(byte[] bytes)
    {
        try
        {
            using var input = new MemoryStream(bytes);
            var decoder = BitmapDecoder.Create(input, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            BitmapSource? frame = decoder.Frames
                .Where(f => f.PixelWidth > 0 && f.PixelHeight > 0)
                .OrderBy(f => f.PixelWidth >= IconSize ? f.PixelWidth : int.MaxValue - f.PixelWidth)
                .FirstOrDefault();
            if (frame is null)
            {
                return null;
            }

            BitmapSource sized = frame;
            if (frame.PixelWidth != IconSize || frame.PixelHeight != IconSize)
            {
                double scale = (double)IconSize / Math.Max(frame.PixelWidth, frame.PixelHeight);
                sized = new TransformedBitmap(frame, new ScaleTransform(scale, scale));
            }

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(sized));
            using var output = new MemoryStream();
            encoder.Save(output);
            return output.ToArray();
        }
        catch (Exception ex) when (ex is NotSupportedException or FileFormatException or ArgumentException or InvalidOperationException
                                       or OverflowException or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }

    private static BitmapSource? Decode(byte[] png)
    {
        try
        {
            using var input = new MemoryStream(png);
            var image = BitmapFrame.Create(input, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            image.Freeze(); // shown on the UI thread, made on any
            return image;
        }
        catch (Exception ex) when (ex is NotSupportedException or FileFormatException or ArgumentException or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }
}
