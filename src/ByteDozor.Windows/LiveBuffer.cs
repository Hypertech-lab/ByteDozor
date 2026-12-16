using System.Net;
using ByteDozor.Core;

namespace ByteDozor.Windows;

internal readonly record struct EndpointKey(string App,string Exe,IPAddress? Address,int Port,string Protocol,GeoResult Geo);
internal readonly record struct Flow(long Sent,long Received)
{
    public long Total=>Sent+Received;
    public Flow Plus(Flow other)=>new(Sent+other.Sent,Received+other.Received);
}

// This buffer is attached only while the live window is open. Never serialized.
internal sealed class LiveBuffer
{
    internal const int Capacity=4096;
    private readonly object gate=new();
    private Dictionary<EndpointKey,Flow> rows=new();
    private static readonly EndpointKey overflow=new("Прочие","",null,0,"—",GeoResult.Unknown);
    internal void Add(EndpointKey key,bool outgoing,int bytes)
    {
        lock(gate)
        {
            if(!rows.TryGetValue(key,out var flow) && rows.Count>=Capacity)
            {
                key=overflow;
                flow=rows.GetValueOrDefault(key);
            }
            rows[key]=flow.Plus(outgoing?new(bytes,0):new(0,bytes));
        }
    }
    internal Dictionary<EndpointKey,Flow> Drain()
    {
        lock(gate)
        {
            var frame=rows;
            rows=new();
            return frame;
        }
    }
}
