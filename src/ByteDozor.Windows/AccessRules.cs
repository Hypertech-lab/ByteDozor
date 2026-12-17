using System.Collections;
using ByteDozor.Core;

namespace ByteDozor.Windows;

internal static class AccessRules
{
    private const string Group="ByteDozor.Outbound.v1";
    private static dynamic Create(string progId)=>Activator.CreateInstance(Type.GetTypeFromProgID(progId,true)!)!;
    internal static string[] Plan(string path,string? country=null)
    {
        if(!Path.IsPathFullyQualified(path)) throw new InvalidOperationException("Неизвестен полный путь к программе.");
        var full=Path.GetFullPath(path);
        if(!File.Exists(full) || !full.EndsWith(".exe",StringComparison.OrdinalIgnoreCase) ||
           full.StartsWith(@"\\") || full.Contains('%') || full.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows)+"\\",StringComparison.OrdinalIgnoreCase)
           || full.Equals(Environment.ProcessPath,StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Выберите локальное приложение вне папки Windows. Ограничение самого БайтДозор отключено.");
        var ranges=GeoIpService.Database.ForeignRanges(country).Chunk(160).Select(x=>string.Join(",",x)).ToArray();
        if(ranges.Length is 0 or > 500) throw new InvalidDataException("Проверьте базу стран. Число диапазонов вне допустимых границ.");
        return ranges;
    }
    private static List<(string Name,string App)> ListRules(dynamic rules)
    {
        var list=new List<(string,string)>();
        foreach(dynamic r in (IEnumerable)rules)
        {
            string name=r.Name;
            if(name.StartsWith(Group+".",StringComparison.Ordinal) && r.Grouping==Group)
                list.Add((name,(string)r.ApplicationName));
        }
        return list;
    }
    public static string[] Applications() => ListRules((object)Create("HNetCfg.FwPolicy2").Rules)
        .Select(r=>r.App).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    public static void Remove(string? app)
    {
        dynamic rules=Create("HNetCfg.FwPolicy2").Rules;
        var all=ListRules((object)rules);
        foreach(var item in all)
            if(app==null || string.Equals(item.App,app,StringComparison.OrdinalIgnoreCase)) rules.Remove(item.Name);
    }
    internal sealed record ScreenRule(string App,string Code,int Profile)
    {
        public string Scope=>Profile switch{2=>"Частная",4=>"Общедоступная",_=>"Все сети"};
        public string Region=>Code=="ALL"?"Все адреса":Code;
        internal string Prefix=>Group+".Screen."+Code+"."+Profile+".";
    }
    internal static ScreenRule[] Screen()
    {
        var list=new List<ScreenRule>();
        foreach(var rule in ListRules((object)Create("HNetCfg.FwPolicy2").Rules))
        {
            if(!rule.Name.StartsWith(Group+".Screen.",StringComparison.Ordinal))continue;
            var parts=rule.Name[(Group.Length+8)..].Split('.');
            if(parts.Length==4 && int.TryParse(parts[1],out var p) && p is 2 or 4 or 7)list.Add(new(rule.App,parts[0],p));
        }
        return list.Distinct().ToArray();
    }
    internal static void RemoveScreen(ScreenRule entry)
    {
        dynamic rules=Create("HNetCfg.FwPolicy2").Rules;
        foreach(var rule in ListRules((object)rules))
            if(string.Equals(rule.App,entry.App,StringComparison.OrdinalIgnoreCase) && rule.Name.StartsWith(entry.Prefix,StringComparison.Ordinal))rules.Remove(rule.Name);
    }
    private static string ProfilePrefix(int profile)=>profile is >=0 and <=3
        ? Group+".Profile"+profile+"." : throw new ArgumentOutOfRangeException(nameof(profile));
    internal static string[] ProfilePaths(int id)
    {
        var prefix=ProfilePrefix(id);
        return ListRules((object)Create("HNetCfg.FwPolicy2").Rules).Where(x=>x.Name.StartsWith(prefix,StringComparison.Ordinal))
            .Select(x=>x.App).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }
    internal static void ClearProfile(int id)
    {
        var prefix=ProfilePrefix(id);
        dynamic rules=Create("HNetCfg.FwPolicy2").Rules;
        foreach(var item in ListRules((object)rules).Where(x=>x.Name.StartsWith(prefix,StringComparison.Ordinal))) rules.Remove(item.Name);
    }
    public static void Apply(string path,string[] batches,int? profile=null,int scope=7,string? screen=null)
    {
        dynamic rules=Create("HNetCfg.FwPolicy2").Rules;
        var old=ListRules((object)rules).Where(x=>string.Equals(x.App,path,StringComparison.OrdinalIgnoreCase)
            && (screen!=null?x.Name.StartsWith(Group+".Screen."+screen+"."+scope+".",StringComparison.Ordinal):profile is int id?x.Name.StartsWith(ProfilePrefix(id),StringComparison.Ordinal):
                !x.Name.StartsWith(Group+".Profile",StringComparison.Ordinal) && !x.Name.StartsWith(Group+".Screen.",StringComparison.Ordinal))).ToList();
        var created=new List<string>();
        var prefix=(screen!=null?Group+".Screen."+screen+"."+scope+".":profile is int id2?ProfilePrefix(id2):Group+".")+Guid.NewGuid().ToString("N")+".";
        try
        {
            foreach(string addresses in batches)
            {
                dynamic rule=Create("HNetCfg.FWRule");
                string name=prefix+created.Count;
                rule.Name=name;
                rule.Grouping=Group;
                rule.Description=screen!=null?"БайтДозор · Сетевой экран · "+screen:"БайтДозор · исходящие зарубежные соединения · "+DateTime.Today.ToString("dd.MM.yyyy");
                rule.ApplicationName=Path.GetFullPath(path);
                rule.Direction=2;
                rule.Protocol=256;
                rule.RemoteAddresses=addresses;
                rule.Profiles=scope;
                rule.Action=0;
                rule.Enabled=true;
                rules.Add(rule);
                created.Add(name);
            }
        }
        catch
        {
            var failed=false;
            foreach(var name in created) try {rules.Remove(name);} catch {failed=true;}
            if(failed) throw new InvalidOperationException("Откат неполный. Снимите правила БайтДозор в настройках.");
            throw;
        }
        foreach(var item in old) rules.Remove(item.Name);
    }
}
