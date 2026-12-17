using System.Buffers.Binary;
using System.Net.Http;
using System.Text;

namespace ByteDozor.Windows;

internal static class YandexDns
{
    // RFC 8484 GET. Only the fixed diagnostic names are sent to this resolver.
    internal static byte[] Query(string host)
    {
        var data=new List<byte>{0,0,1,0,0,1,0,0,0,0,0,0};
        foreach(var part in host.Split('.'))
        {
            if(part.Length is 0 or >63 || !part.All(c=>char.IsAsciiLetterOrDigit(c) || c=='-'))
                throw new ArgumentException("Invalid DNS name");
            data.Add((byte)part.Length);
            data.AddRange(Encoding.ASCII.GetBytes(part));
        }
        data.AddRange(new byte[]{0,0,1,0,1});
        return data.ToArray();
    }
    internal static bool Answer(ReadOnlySpan<byte> query,ReadOnlySpan<byte> message)
    {
        if(query.Length<17 || message.Length<query.Length ||
           !message[..2].SequenceEqual(query[..2]) || (message[2]&0xfa)!=0x80 || (message[3]&15)!=0 ||
           message[4]!=0 || message[5]!=1 || !message[12..query.Length].SequenceEqual(query[12..]))return false;
        int count=BinaryPrimitives.ReadUInt16BigEndian(message[6..]);
        int pos=query.Length;
        for(int i=0;i<count;i++)
        {
            while(true)
            {
                if(pos>=message.Length)return false;
                int size=message[pos++];
                if(size==0)break;
                if(size>=192)
                {
                    if(pos>=message.Length || ((size&63)*256+message[pos])>=pos-1)return false;
                    pos++;
                    break;
                }
                if(size>63)return false;
                pos+=size;
            }
            if(pos+10>message.Length)return false;
            var record=message[pos..];
            int length=BinaryPrimitives.ReadUInt16BigEndian(record[8..]);
            pos+=10+length;
            if(pos>message.Length)return false;
            if(BinaryPrimitives.ReadUInt32BigEndian(record)==0x00010001 && length==4)return true;
        }
        return false;
    }
    internal static async Task<bool> Check(HttpClient http,string host,CancellationToken token)
    {
        var query=Query(host);
        string encoded=Convert.ToBase64String(query).TrimEnd('=').Replace('+','-').Replace('/','_');
        using var req=new HttpRequestMessage(HttpMethod.Get,RussiaNetwork.Dns+"?dns="+encoded)
            {Version=System.Net.HttpVersion.Version20};
        req.Headers.Accept.ParseAdd("application/dns-message");
        using var res=await http.SendAsync(req,token);
        if(!res.IsSuccessStatusCode || res.Content.Headers.ContentType?.MediaType!="application/dns-message")return false;
        var bytes=await res.Content.ReadAsByteArrayAsync(token);
        return Answer(query,bytes);
    }
}
