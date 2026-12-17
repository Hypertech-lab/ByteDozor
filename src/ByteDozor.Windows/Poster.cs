using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ByteDozor.Core;
using static ByteDozor.Windows.BytesConverter;

namespace ByteDozor.Windows;

internal static class MonthlyPoster
{
    internal static BitmapSource Render(TrafficRow[] source,DateOnly month,long ads,string? countryName=null)
    {
        var rows=source.Where(r=>r.Day.Month==month.Month && r.Day.Year==month.Year && r.Zone!=TrafficZone.Local).ToArray();
        var map=rows.GroupBy(x=>x.Country).ToDictionary(x=>x.Key,x=>x.Sum(r=>r.Total));
        var visual=new DrawingVisual();
        using(var dc=visual.RenderOpen())
        {
            var culture=CultureInfo.GetCultureInfo("ru-RU");
            var mint=Brushes.Turquoise;
            var muted=Brushes.LightSteelBlue;
            var blue=Brushes.DeepSkyBlue;
            var white=Brushes.White;
            var track=new SolidColorBrush(Color.FromRgb(30,58,87));
            void Label(string text,int x,int y,int size,Brush brush,double width=1180,bool bold=false)
            {
                var ft=new FormattedText(text,culture,FlowDirection.LeftToRight,new Typeface(bold?"Segoe UI Semibold":"Segoe UI"),
                    size,brush,1){MaxTextWidth=width,MaxLineCount=1,Trimming=TextTrimming.CharacterEllipsis};
                dc.DrawText(ft,new(x,y));
            }
            dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(8,30,58),Color.FromRgb(5,16,39),45),null,new Rect(0,0,1280,580));
            Label("БайтДозор    /    "+(countryName??"Интернет в цифрах"),40,20,28,mint,890,true);
            Label(month.ToString("MMMM yyyy",culture).ToUpper(culture),960,25,23,white,300,true);
            void Stat(int x,string title,string text){Label(title,x,88,21,muted);Label(text,x,115,36,white,290,true);}
            Stat(40,"Всего за месяц",Format(rows.Sum(x=>x.Total)));
            Stat(344,"Зарубежный",Format(rows.Where(x=>x.Zone==TrafficZone.Foreign).Sum(x=>x.Total)));
            Stat(658,"Получено",Format(rows.Sum(x=>x.Received)));
            if(countryName==null)Stat(974,"Реклама и прочее",$"≈ {ads:N0}");
            else Stat(974,"Отправлено",Format(rows.Sum(x=>x.Sent)));
            dc.PushTransform(new TranslateTransform(40,185));dc.PushTransform(new ScaleTransform(.61,.61));
            var top=map.Values.DefaultIfEmpty().Max();
            foreach(var land in WatchWindow.atlas.Value)
            {
                if(land.Shape.IsEmpty())continue;
                var bytes=map.GetValueOrDefault(land.Code);
                dc.DrawGeometry(bytes<=0?track:bytes==top?mint:blue,new Pen(new SolidColorBrush(Color.FromRgb(7,23,45)),1.4),land.Shape);
            }
            dc.Pop();dc.Pop();
            Label("Топ приложений",756,191,25,mint,475,true);
            var apps=TrafficStore.GroupApps(rows).OrderByDescending(a=>a.Total).Take(5).ToArray();
            if(apps.Length==0)Label("За этот месяц данных пока нет",756,250,22,muted);
            int y=241;
            foreach(var app in apps)
            {
                Label(app.App,756,y,22,white,304);
                Label(Format(app.Total),1070,y,21,muted,175);
                dc.DrawRoundedRectangle(track,null,new(756,y+35,468,7),3,3);
                dc.DrawRoundedRectangle(mint,null,new(756,y+35,468d*app.Total/Math.Max(1,apps[0].Total),7),3,3);
                y+=53;
            }
            Label("Без локальной сети   ·   "+(countryName==null?"Счётчик блокировок Щита   ·   ":"")+"Карта Natural Earth",40,527,20,muted);
        }
        var image=new RenderTargetBitmap(1920,870,144,144,PixelFormats.Pbgra32);
        image.Render(visual);image.Freeze();
        return image;
    }
    internal static void Save(string file,BitmapSource image)
    {
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream=File.Create(file);
        encoder.Save(stream);
    }
}
