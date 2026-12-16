using System.IO.Compression;
using ByteDozor.Core;

namespace ByteDozor.Windows;

internal static class GeoIpService
{
    private static readonly Lazy<GeoDatabase> Countries = new(Load);
    internal static GeoDatabase Database => Countries.Value;

    private static GeoDatabase Load()
    {
        using var stream = typeof(GeoIpService).Assembly.GetManifestResourceStream("ByteDozor.Countries")
            ?? throw new InvalidDataException("Встроенная база стран отсутствует.");
        using var gzip = new GZipStream(stream, CompressionMode.Decompress);
        using var reader = new StreamReader(gzip);
        return GeoDatabase.Read(reader);
    }
}
