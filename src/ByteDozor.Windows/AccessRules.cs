using System.Collections;
using ByteDozor.Core;

namespace ByteDozor.Windows;

internal static class AccessRules
{
    private const string Group="ByteDozor.Outbound.v1";
    private static dynamic Create(string progId)=>Activator.CreateInstance(Type.GetTypeFromProgID(progId,true)!)!;
    internal static string[] Plan(string geoFile,string path)
    {
        if(!Path.IsPathFullyQualified(path)) throw new InvalidOperationException("Неизвестен полный путь к программе.");
        var full=Path.GetFullPath(path);
        if(!File.Exists(full) || !full.EndsWith(".exe",StringComparison.OrdinalIgnoreCase) ||
           full.StartsWith(@"\\") || full.Contains('%') || full.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows)+"\\",StringComparison.OrdinalIgnoreCase)
           || full.Equals(Environment.ProcessPath,StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Выберите локальное приложение вне папки Windows. Ограничение самого БайтДозор отключено.");
        var ranges=GeoDatabase.Load(geoFile).ForeignRanges().Chunk(160).Select(x=>string.Join(",",x)).ToArray();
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
    public static void Apply(string path,string[] batches)
    {
        dynamic rules=Create("HNetCfg.FwPolicy2").Rules;
        var old=ListRules((object)rules).Where(x=>string.Equals(x.App,path,StringComparison.OrdinalIgnoreCase)).ToList();
        var created=new List<string>();
        var prefix=Group+"."+Guid.NewGuid().ToString("N")+".";
        try
        {
            foreach(string addresses in batches)
            {
                dynamic rule=Create("HNetCfg.FWRule");
                string name=prefix+created.Count;
                rule.Name=name;
                rule.Grouping=Group;
                rule.Description="БайтДозор · исходящие зарубежные соединения · "+DateTime.Today.ToString("dd.MM.yyyy");
                rule.ApplicationName=Path.GetFullPath(path);
                rule.Direction=2;
                rule.Protocol=256;
                rule.RemoteAddresses=addresses;
                rule.Profiles=7;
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
