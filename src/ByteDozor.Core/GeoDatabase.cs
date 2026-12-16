using System.IO.Compression;
using System.Net;
using System.Net.Sockets;

namespace ByteDozor.Core;

public enum TrafficZone { Russia, Foreign, Local, Unknown }
public readonly record struct GeoResult(TrafficZone Zone, string Country)
{
    public static GeoResult Unknown => new(TrafficZone.Unknown, "??");
    public static GeoResult Local => new(TrafficZone.Local, "LAN");
}

/// <summary>Immutable offline IPv4/IPv6 interval lookup, atomically replaceable.</summary>
public sealed partial class GeoDatabase
{
    private readonly record struct Range(UInt128 First, UInt128 Last, string Country);
    private readonly Range[] v4, v6;
    public static GeoDatabase Empty { get; } = new([], []);
    public int Count => v4.Length + v6.Length;
    private GeoDatabase(Range[] v4, Range[] v6) => (this.v4, this.v6) = (v4, v6);

    public static GeoDatabase Load(string path)
    {
        using var file = File.OpenRead(path);
        if (path.EndsWith(".gz", StringComparison.OrdinalIgnoreCase))
        {
            using var gzip = new GZipStream(file, CompressionMode.Decompress);
            using var reader = new StreamReader(gzip);
            return Read(reader);
        }
        using var plain = new StreamReader(file);
        return Read(plain);
    }

    public static GeoDatabase Read(TextReader reader)
    {
        var ipv4 = new List<Range>();
        var ipv6 = new List<Range>();
        string? line;
        int number = 0;
        while ((line = reader.ReadLine()) != null)
        {
            if (++number > 2000000 || line.Length > 512) throw new InvalidDataException("Слишком большая база GeoIP.");
            if (string.IsNullOrWhiteSpace(line)) continue;
            var fields = line.Split(',').Select(x => x.Trim().Trim('"')).ToArray();
            if (number == 1 && fields[0].Equals("ip_start", StringComparison.OrdinalIgnoreCase)) continue;
            if (fields.Length != 3 ||
                !IPAddress.TryParse(fields[0], out var first) ||
                !IPAddress.TryParse(fields[1], out var last) ||
                first.AddressFamily != last.AddressFamily)
                throw new InvalidDataException($"Неверный формат GeoIP, строка {number}.");
            var start = Number(first);
            var end = Number(last);
            if (start > end) throw new InvalidDataException($"Обратный диапазон, строка {number}.");
            var list = first.AddressFamily == AddressFamily.InterNetwork ? ipv4 : ipv6;
            var code = fields[2].ToUpperInvariant();
            if (code.Length!=2 || code.Any(c=>c<'A' || c>'Z')) throw new InvalidDataException($"Неверный код страны, строка {number}.");
            list.Add(new(start,end,code));
        }
        if (ipv4.Count + ipv6.Count == 0) throw new InvalidDataException("База GeoIP пуста.");
        return new(Sort(ipv4), Sort(ipv6));
    }

    private static Range[] Sort(List<Range> ranges)
    {
        ranges.Sort((a, b) => a.First.CompareTo(b.First));
        for (var i = 1; i < ranges.Count; i++)
            if (ranges[i].First <= ranges[i - 1].Last)
                throw new InvalidDataException("Пересекающиеся диапазоны GeoIP.");
        return ranges.ToArray();
    }

    private static UInt128 Number(IPAddress address)
    {
        Span<byte> bytes = stackalloc byte[16];
        if (!address.TryWriteBytes(bytes, out int length)) throw new ArgumentException("IP");
        UInt128 result = 0;
        for (var i = 0; i < length; i++) result = (result << 8) | bytes[i];
        return result;
    }

    public GeoResult Lookup(IPAddress? ip)
    {
        if (ip is null) return GeoResult.Unknown;
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (IsLocal(ip)) return GeoResult.Local;
        var ranges = ip.AddressFamily == AddressFamily.InterNetwork ? v4 : v6;
        var value = Number(ip);
        int low = 0, high = ranges.Length - 1;
        while (low <= high)
        {
            int middle = low + (high - low) / 2;
            var entry = ranges[middle];
            if (value < entry.First) high = middle - 1;
            else if (value > entry.Last) low = middle + 1;
            else
            {
                var code = entry.Country;
                if (code == "RU") return new(TrafficZone.Russia, code);
                if (!ForeignCode(code)) return GeoResult.Unknown;
                return new(TrafficZone.Foreign, code);
            }
        }
        return GeoResult.Unknown;
    }

    public static bool IsLocal(IPAddress input)
    {
        var ip = input.IsIPv4MappedToIPv6 ? input.MapToIPv4() : input;
        if (IPAddress.IsLoopback(ip)) return true;
        var b = ip.GetAddressBytes();
        if (b.Length == 4)
            return b[0] is 0 or 10 or 127 || b[0] >= 224 ||
                (b[0] == 100 && b[1] >= 64 && b[1] <= 127) ||
                (b[0] == 169 && b[1] == 254) ||
                (b[0] == 172 && b[1] >= 16 && b[1] <= 31) ||
                (b[0] == 192 && b[1] == 168);
        return ip.Equals(IPAddress.IPv6Any) || ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal ||
            ip.IsIPv6Multicast || (b[0] & 0xfe) == 0xfc;
    }
}
