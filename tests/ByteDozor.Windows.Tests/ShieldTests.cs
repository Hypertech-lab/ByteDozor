using System.IO;
using System.Text;
using ByteDozor.Windows;

internal static class ShieldTests
{
    private static void Check(bool ok,string label)
    {
        if(!ok)throw new Exception(label);
        Console.WriteLine("PASS: "+label);
    }
    internal static async Task Run(string root,bool live)
    {
        string dir=Path.Combine(root,"shield-test");
        Directory.CreateDirectory(dir);
        string path=Path.Combine(dir,"test-hosts");
        var system=new ShieldHosts(path);
        var original=Encoding.UTF8.GetBytes("# комментарий\n192.0.2.5 test.example AD.MAIL.RU\n127.0.0.1 localhost");
        File.WriteAllBytes(path,original);
        var feed=ShieldRules.Embedded();
        var names=ShieldRules.ReadFeed(feed);
        Check(names.Count>6000 && names.Contains("pagead2.googlesyndication.com") && !names.Contains("localhost"),$"embedded AdAway feed, {names.Count} unique domains");
        Check(ShieldRules.Parse("ТЕСТ.РФ.\nтест.рф").Single()=="xn--e1aybc.xn--p1ai","IDN conversion, duplicates and case");
        foreach(var invalid in new[]{"localhost","http://ads.test","abc*.example","192.168.0.2","test.example 1.2.3.4","bad#comment.example","intranet.local",".bad.example","bad..example"})
        {
            try{ShieldRules.Normalize(invalid);throw new Exception("unsafe entry "+invalid);}
            catch(InvalidDataException){}
        }
        Check(true,"reject IP addresses, local names, URLs, wildcards and injected hosts lines");
        using var model=new Shield(dir,system,false);
        model.Load();
        Check(!model.Active && !model.Rules.Auto && File.ReadAllBytes(path).SequenceEqual(original),"first start leaves hosts intact and auto updates off");
        var prefs=new ShieldRules(["doubleclick.net"],["ads.extra.example"],true);
        await model.Change(prefs,false);
        Check(!model.Active && File.ReadAllBytes(path).SequenceEqual(original),"save without activation");
        await model.Change(prefs,true);
        var installed=File.ReadAllText(path);
        Check(model.Active && installed.Contains("0.0.0.0 ads.extra.example\r\n:: ads.extra.example\r\n"),"enable both IPv4 and IPv6 rules");
        var section=system.Inspect();
        Check(ShieldSection.Read(installed+"127.0.0.1 extra.test\n").Original.EndsWith("localhost\r\n127.0.0.1 extra.test\n"),
            "preserve line breaks around later additions");
        Check(!section.Names.Contains("ad.mail.ru") && !section.Names.Contains("doubleclick.net")
              && section.Names.Contains("ad.doubleclick.net"),"preserve original aliases, exact allow rule and distinct subdomains");
        await model.Change(prefs,true);
        Check(File.ReadAllText(path)==installed,"repeat application does not duplicate section");
        try{await model.Change(new(["ads.extra.example"],["ads.extra.example"],false),true);throw new Exception("conflicting lists");}
        catch(InvalidDataException){}
        Check(File.ReadAllText(path)==installed,"conflicting lists do not touch hosts");
        foreach(var bad in new[]{"# AdAway\n",feed+"\n1.2.3.4 redirected.example\n",feed+"\n127.0.0.1 github.com\n"})
        {
            try{await model.Refresh(default,_=>Task.FromResult(bad));throw new Exception("unsafe download accepted");}
            catch(InvalidDataException){}
        }
        Check(model.Updated==null && File.ReadAllText(path)==installed,"bad update keeps active rules and cached state");
        await model.Refresh(default,_=>Task.FromResult(feed+"\n127.0.0.1 ads.new.example\n"));
        Check(model.Updated!=null && system.Inspect().Names.Contains("ads.new.example") &&
            !system.Inspect().Names.Contains("doubleclick.net"),"valid update preserves exceptions");
        using(var second=new Shield(dir,system,false))
        {
            second.Load();
            Check(second.Active && second.Rules.Auto && second.Updated==model.Updated &&
                  second.Explain("ADS.NEW.EXAMPLE").Contains("Заблокирован"),"restores persisted state, updated feed and active rules");
        }
        var before=File.ReadAllText(path);
        var damaged=before.Replace("0.0.0.0 ads.extra.example","127.0.0.1 changed.example");
        File.WriteAllText(path,damaged);
        try{await model.Change(null,false);throw new Exception("overwrote modified section");}catch(InvalidDataException){}
        Check(File.ReadAllText(path)==damaged,"tampered section protected");
        File.WriteAllText(path,before);
        const string after="\r\n# my addition\r\n192.0.2.6 other.example\r\n";
        File.AppendAllText(path,after);
        await model.Change(null,false);
        Check(!model.Active && File.ReadAllBytes(path).SequenceEqual(original.Concat(Encoding.UTF8.GetBytes(after))),"disable restores exact original bytes plus third party additions");
        Check(ShieldObserver.Blocked("::ffff:0.0.0.0;") && ShieldObserver.Blocked("::;") && ShieldObserver.Blocked("0.0.0.0;")
            && !ShieldObserver.Blocked("127.0.0.1;") && !ShieldObserver.Blocked("192.0.2.1;"),"only null-address DNS answers are counted");
        var day=new DateOnly(2026,12,2);
        model.Stats.Hit("advert.example",day.AddDays(-2));
        model.Stats.Hit("advert.example",day.AddDays(-1));
        model.Stats.Hit("analytics.example",day);
        var stats=model.Stats.Totals(day);
        Check(stats.Today.Trackers==1 && stats.Today.Total==1 && stats.Month==2,"daily and monthly counter rollover");
        string totals=Path.Combine(dir,"stats.json");
        model.Stats.Flush(totals);
        Check(!File.ReadAllText(totals).Contains("example"),"no DNS names in saved statistics");
        var setupDir=Path.Combine(dir,"setup");
        using(var fresh=new Shield(setupDir,system,false))
        {
            await fresh.InstallDefaults(true,true);
            Check(fresh.Active && fresh.Rules.Auto && fresh.Updated==null && system.Inspect().Names.Contains("an.yandex.ru"),
                "one-step offline installation enables built-in protection and daily updates");
            await fresh.Change(null,false);
        }
        using(var repair=new Shield(setupDir,system,false))
        {
            await repair.InstallDefaults(true,false);
            Check(!system.Inspect().Active,"repair leaves manually disabled shield disabled");
        }
        using(var skip=new Shield(Path.Combine(dir,"skip"),system,false))
        {
            await skip.InstallDefaults(false,true);
            await skip.InstallDefaults(true,false);
            Check(!system.Inspect().Active,"installer opt-out survives upgrades");
        }
        using(var upgrade=new Shield(Path.Combine(dir,"upgrade"),system,false))
        {
            await upgrade.InstallDefaults(true,false);
            Check(system.Inspect().Active,"upgrade from pre-shield version applies bundled protection");
            system.Apply(null);
            Check(File.ReadAllBytes(path).SequenceEqual(original.Concat(Encoding.UTF8.GetBytes(after))),
                "installer cleanup removes only the managed block");
        }
        if(live)
        {
            await model.Refresh(default);
            Check(!model.Active && File.ReadAllBytes(path).SequenceEqual(original.Concat(Encoding.UTF8.GetBytes(after))),
                "live HTTPS AdAway update without enabling protection or changing hosts");
        }
    }
}
