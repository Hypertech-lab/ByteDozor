using Microsoft.Data.Sqlite;

namespace ByteDozor.Core;

public sealed partial class TrafficStore
{
    private readonly record struct MinuteKey(int Day,int Minute,string App,string Exe);
    private Dictionary<MinuteKey,Counter> minutes=[];
    private void MergeMinute(MinuteKey key,Counter value)
    {
        var last=minutes.GetValueOrDefault(key);
        minutes[key]=new(last.Sent+value.Sent,last.Received+value.Received);
    }
    private void Accumulate(DateOnly day,int minute,string app,string exe,bool up,long bytes)=>
        MergeMinute(new(day.DayNumber,minute,app,exe),up?new(bytes,0):new(0,bytes));

    private static void WriteMinutes(SqliteConnection db,SqliteTransaction tx,Dictionary<MinuteKey,Counter> batch)
    {
        if(batch.Count==0)return;
        using var cmd=db.CreateCommand();
        cmd.Transaction=tx;
        cmd.CommandText="""
            INSERT INTO activity_minutes VALUES($day,$minute,$app,$exe,$sent,$received)
            ON CONFLICT(day,minute,app,exe) DO UPDATE SET sent=sent+excluded.sent,received=received+excluded.received
            """;
        foreach(var name in new[]{"$day","$minute","$app","$exe","$sent","$received"})
            cmd.Parameters.Add(name,name is "$app" or "$exe"?SqliteType.Text:SqliteType.Integer);
        cmd.Prepare();
        foreach(var (k,v) in batch)
        {
            var p=cmd.Parameters;
            p[0].Value=k.Day;p[1].Value=k.Minute;p[2].Value=k.App;p[3].Value=k.Exe;
            p[4].Value=v.Sent;p[5].Value=v.Received;
            cmd.ExecuteNonQuery();
        }
    }
    public sealed record MinuteEntry(int Minute,string App,string Exe,long Sent,long Received);
    public MinuteEntry[] Minutes(DateOnly day)
    {
        Save();
        using var db=Open();using var cmd=db.CreateCommand();
        cmd.CommandText="SELECT minute,app,exe,sent,received FROM activity_minutes WHERE day=$day ORDER BY minute DESC";
        cmd.Parameters.AddWithValue("$day",day.DayNumber);
        using var reader=cmd.ExecuteReader();
        var rows=new List<MinuteEntry>();
        while(reader.Read())rows.Add(new(reader.GetInt32(0),reader.GetString(1),reader.GetString(2),reader.GetInt64(3),reader.GetInt64(4)));
        return rows.ToArray();
    }
    public void Retain(DateOnly today,int days)
    {
        if(days!=0 && days is <30 or >3650)throw new ArgumentOutOfRangeException(nameof(days));
        lock(saveGate)
        {
            using var db=Open();using var cmd=db.CreateCommand();
            cmd.CommandText="DELETE FROM activity_minutes WHERE day<$min";
            cmd.Parameters.AddWithValue("$min",today.DayNumber-6);
            if(days>0)
            {
                cmd.CommandText+=";DELETE FROM traffic WHERE day<$cut";
                cmd.Parameters.AddWithValue("$cut",today.DayNumber-days+1);
            }
            cmd.ExecuteNonQuery();
        }
    }
}
