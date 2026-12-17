using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using ByteDozor.Windows;
using ByteDozor.Core;

internal static class PlusTests
{
    internal static async Task Run(string root)
    {
        void Check(bool pass,string name)
        {
            if(!pass)throw new Exception(name);
            Console.WriteLine("PASS: "+name);
        }
        var dir=Directory.CreateDirectory(Path.Combine(root,"plus")).FullName;
        var hosts=Path.Combine(dir,"hosts");
        File.WriteAllText(hosts,"# untouched");
        var file=new ShieldHosts(hosts);
        using(var s=new Shield(dir,file,false))
        {
            s.Load();
            var rules=ShieldRules.Empty with{Family=1,Extended=true};
            Check(rules.Restricted(23) && rules.Restricted(1) && !rules.Restricted(7) && !(rules with{From=7,To=9}).Restricted(10),"family overnight + daytime schedule");
            await s.Change(rules with{From=1,To=1,Allow=["vk.com"]},true);
            var list=file.Inspect().Names;
            Check(list.Contains("www.vk.com") && !list.Contains("vk.com") && list.Contains("analytics.google.com"),"categories, extras and exceptions");
            await s.Change(rules with{Family=0},true);
            await s.Pause(5);
            Check(s.Paused && !file.Inspect().Active && File.ReadAllText(hosts)=="# untouched","pause only managed section");
            await s.Resume();
            Check(s.Active && !s.Paused && file.Inspect().Active,"resume shield");
            var day=DateOnly.FromDateTime(DateTime.Today);
            s.Stats.Hit("hidden.example",day);
            Check(s.Stats.Events.Length==0,"journal privacy by default");
            s.Stats.Journal=true;
            for(int i=0;i<70;i++)s.Stats.Hit("ads.example",day);
            Check(s.Stats.Events.Length==60,"journal size bound");
            s.Stats.Journal=false;
            Check(s.Stats.Events.Length==0,"journal reset");
            await s.Pause(15);
        }
        Check(file.Inspect().Active,"exit restores paused shield");
        Check(Provider.Lookup(IPAddress.Parse("1.0.0.1")).Contains("13335"),"local ASN database");
        Check(NetworkLedger.Mobile("iPhone") && NetworkLedger.Mobile("Remote NDIS") && !NetworkLedger.Mobile("Home"),"mobile hints");
        var live=NetworkLedger.Read();
        Console.WriteLine($"INFO: network profiles resolved {live.Item1.Count}, online detection available {live.Item3!=null}");
        var history=new NetworkLedger(new Paths(dir));
        int warnings=0;
        Action<string,string> alert=(_,_)=>warnings++;
        history.Sample("1","test","Ethernet",100,alert);
        history.Limit(history.Networks.Single(),1);
        history.Sample("1","test","Ethernet",800000000,alert);
        history.Sample("1","test","Ethernet",1,alert);
        history.Sample("1","test","Ethernet",200000000,alert);
        history.Save();
        Check(warnings==2 && new NetworkLedger(new Paths(dir)).Networks.Single().Bytes==1000000101,"network counter and deduplicated thresholds");
        var now=DateTimeOffset.Now;
        var fail=new LinkSample(now,false,0,null,null,null);
        var ok=new LinkSample(now.AddMinutes(10),true,1,20,200,42);
        Check(Insights.Outages([fail,fail with{At=now.AddMinutes(5)},ok],5)==(1,10),"outage timing");
        Check(Insights.Outages([fail,ok with{At=now.AddHours(10)}],5)==(1,0),"no downtime inferred during gaps");
        using(var sampler=new ResourceSampler(false))
        {
            sampler.Read();
            await Task.Delay(250);
            var current=sampler.Read().Single(r=>r.Pid==Environment.ProcessId);
            Console.WriteLine($"INFO: resource sample CPU {current.Cpu} RAM {current.Ram} TCP {current.Tcp} GPU {current.Gpu}");
            Check(current.Cpu!="—" && current.Ram!="—","CPU and working set for test process");
            if(current.Tcp=="—")Console.WriteLine("SKIP: OS denied live TCP table");
            var counts=new Dictionary<int,int>();
            foreach(var family in new[]{2,23})
            {
                int stride=family==2?24:56;
                var ptr=Marshal.AllocHGlobal(4+stride*2);
                try
                {
                    Marshal.WriteInt32(ptr,2);
                    for(int i=0;i<2;i++)
                    {
                        var row=ptr+4+i*stride;
                        Marshal.WriteInt32(row,family==2?0:48,i==0?5:2);
                        Marshal.WriteInt32(row,stride-4,123);
                    }
                    ResourceSampler.CountTable(counts,family,ptr,4+stride*2);
                }
                finally{Marshal.FreeHGlobal(ptr);}
            }
            Check(counts.Count==1 && counts[123]==2,"IPv4/IPv6 table fixtures, established only");
        }
        var path=Environment.ProcessPath!;
        Check(new RunningApp(0,Path.Combine(dir,"PathOfExile2.exe")).Game("") && !new RunningApp(0,path).Game(""),"game detection");
        var app=Path.Combine(dir,"пример.exe");
        File.WriteAllText(app,"");
        var cmd=GameSession.Policy(app,true,false);
        Check(cmd.Environment["BYTEDOZOR_RULE"]!.StartsWith("ByteDozor-Play-") && !cmd.ArgumentList.Last().Contains(app),"temporary game rules isolated, preview only");
        Check(GameSession.Policy(app,true,true,true).Environment["BYTEDOZOR_RULE"]!=cmd.Environment["BYTEDOZOR_RULE"],"family rules separate from gaming rules");
        Check(!SecureUpdate.Available && !await SecureUpdate.Prepare(new Version(5,0,0),default),"unsigned update cannot start");
    }
}
