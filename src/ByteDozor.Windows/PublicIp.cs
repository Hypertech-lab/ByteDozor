using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using ByteDozor.Core;

namespace ByteDozor.Windows;

internal sealed record PublicIp(IPAddress Address, string Country)
{
    private static readonly HttpClient Client = new(RussiaNetwork.Handler())
    {
        Timeout = TimeSpan.FromSeconds(6),
        MaxResponseContentBufferSize = 4096
    };

    public static async Task<PublicIp> GetAsync(CancellationToken token)
    {
        // A request to the fixed endpoint only reveals its own source address.
        var response = await Client.GetStringAsync(RussiaNetwork.PublicAddress, token).ConfigureAwait(false);
        return await Task.Run(()=>Parse(response),token).ConfigureAwait(false);
    }

    internal static PublicIp Parse(string response)
    {
        if(!IPAddress.TryParse(response.Trim(),out var address) || !DomainPolicy.Public(address))
            throw new InvalidDataException("Внешний адрес недоступен.");
        if(address.IsIPv4MappedToIPv6)address=address.MapToIPv4();
        var country=GeoIpService.Database.Lookup(address).Country;
        return new PublicIp(address,ValidCountry(country)?country:"");
    }

    private static bool ValidCountry(string? code) =>
        code is { Length: 2 } && code is not ("ZZ" or "XX" or "EU" or "AP") && code.All(char.IsAsciiLetterUpper);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetGeoInfo(int id, int type, StringBuilder data, int length, int language);

    public string CountryName => PlaceName(Country);
    internal static string PlaceName(string code)
    {
        if (code == "GB") return "Великобритания";
        if (code == "LAN") return "Локальная сеть";
        if (code == "??") return "Не определена";
        if (code.Length == 0) return "Страна неизвестна";
        try
        {
            var region = new RegionInfo(code);
            var text = new StringBuilder(128);
            const int FriendlyName = 8, Russian = 0x0419;
            return GetGeoInfo(region.GeoId, FriendlyName, text, text.Capacity, Russian) > 1
                ? text.ToString() : code;
        }
        catch (ArgumentException) { return code; }
    }
}
