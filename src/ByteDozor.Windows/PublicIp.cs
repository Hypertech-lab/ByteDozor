using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using ByteDozor.Core;

namespace ByteDozor.Windows;

internal sealed record PublicIp(IPAddress Address, string Country)
{
    private static readonly HttpClient Client = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        PooledConnectionLifetime = TimeSpan.Zero
    })
    {
        Timeout = TimeSpan.FromSeconds(6),
        MaxResponseContentBufferSize = 4096
    };

    public static async Task<PublicIp> GetAsync(CancellationToken token)
    {
        // A request to the fixed endpoint only reveals its own source address.
        var response = await Client.GetStringAsync("https://api.ipgeo.ru/", token).ConfigureAwait(false);
        return Parse(response);
    }

    internal static PublicIp Parse(string response)
    {
        using var json = JsonDocument.Parse(response);
        var root = json.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("ok", out var ok) || ok.ValueKind != JsonValueKind.True ||
            !root.TryGetProperty("ip", out var value) || value.ValueKind != JsonValueKind.String ||
            !IPAddress.TryParse(value.GetString(), out var ip) || GeoDatabase.IsLocal(ip))
            throw new InvalidDataException("Внешний адрес недоступен.");

        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        var code = root.TryGetProperty("country", out var country) && country.ValueKind == JsonValueKind.String
            ? country.GetString()?.ToUpperInvariant() : null;
        if (!ValidCountry(code)) code = GeoIpService.Database.Lookup(ip).Country;
        return new PublicIp(ip, ValidCountry(code) ? code! : "");
    }

    private static bool ValidCountry(string? code) =>
        code is { Length: 2 } && code is not ("ZZ" or "XX" or "EU" or "AP") && code.All(char.IsAsciiLetterUpper);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetGeoInfo(int id, int type, StringBuilder data, int length, int language);

    public string CountryName
    {
        get
        {
            if (Country.Length == 0) return "Страна неизвестна";
            try
            {
                var region = new RegionInfo(Country);
                var text = new StringBuilder(128);
                const int FriendlyName = 8, Russian = 0x0419;
                return GetGeoInfo(region.GeoId, FriendlyName, text, text.Capacity, Russian) > 1
                    ? text.ToString() : Country;
            }
            catch (ArgumentException) { return Country; }
        }
    }
}
