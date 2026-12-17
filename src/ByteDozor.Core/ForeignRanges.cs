using System.Net;
using System.Buffers.Binary;

namespace ByteDozor.Core;

public sealed partial class GeoDatabase
{
    private static bool ForeignCode(string c) =>
        c.Length==2 && c[0] is >= 'A' and <= 'Z' && c[1] is >= 'A' and <= 'Z'
        && c is not ("RU" or "ZZ" or "XX" or "EU" or "AP");

    // Restrict blocking to public unicast space. Treat every missing interval as allowed.
    public IEnumerable<string> ForeignRanges(string? country=null)
    {
        foreach(var s in Generate(v4, false, new[]{
            ("1.0.0.0","9.255.255.255"), ("11.0.0.0","100.63.255.255"),
            ("100.128.0.0","126.255.255.255"),("128.0.0.0","169.253.255.255"),
            ("169.255.0.0","172.15.255.255"),("172.32.0.0","191.255.255.255"),
            ("192.0.3.0","192.167.255.255"),("192.169.0.0","198.17.255.255"),
            ("198.20.0.0","198.51.99.255"),("198.51.101.0","203.0.112.255"),
            ("203.0.114.0","223.255.255.255")},country)) yield return s;
        foreach(var s in Generate(v6,true,new[]{("2000::","2001:db7:ffff:ffff:ffff:ffff:ffff:ffff"),
            ("2001:db9::","3ffe:ffff:ffff:ffff:ffff:ffff:ffff:ffff"),("3fff:1000::","3fff:ffff:ffff:ffff:ffff:ffff:ffff:ffff")},country))
            yield return s;
    }

    private static IEnumerable<string> Generate(Range[] ranges,bool ipv6,(string,string)[] allowed,string? country)
    {
        string Format(UInt128 value)
        {
            Span<byte> b=stackalloc byte[16];
            BinaryPrimitives.WriteUInt128BigEndian(b,value);
            return new IPAddress(ipv6?b:b[12..]).ToString();
        }
        string Interval(UInt128 a,UInt128 b)=>a==b?Format(a):Format(a)+"-"+Format(b);
        int i=0;
        foreach(var (start,end) in allowed)
        {
            var lo=Number(IPAddress.Parse(start)); var hi=Number(IPAddress.Parse(end));
            UInt128 a=0,b=0;
            for(;i<ranges.Length;i++)
            {
                var r=ranges[i];
                if(r.First>hi) break;
                if(r.Last>=lo && (country==null?ForeignCode(r.Country):r.Country==country && (country=="RU" || ForeignCode(country))))
                {
                    var left=UInt128.Max(r.First,lo); var right=UInt128.Min(r.Last,hi);
                    if(a!=0 && left>b+1) {yield return Interval(a,b);a=0;}
                    if(a==0) a=left;
                    b=right;
                }
                if(r.Last>hi) break;
            }
            if(a!=0) yield return Interval(a,b);
        }
    }
}
