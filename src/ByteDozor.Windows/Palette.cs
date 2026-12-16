using System.Windows;
using System.Windows.Media;

namespace ByteDozor.Windows;

internal static class Palette
{
    internal static int Active {get;private set;}
    private static readonly Dictionary<string,string[]> colors=new()
    {
        ["Night"]=["06122B","000000","F0F5FB"],
        ["Panel"]=["0D2040","080C11","FFFFFF"],
        ["Line"]=["203959","26313A","D5E1EB"],
        ["Primary"]=["EFF8FF","F4FAFF","102741"],
        ["Secondary"]=["A6BFD7","A5B8C7","486179"],
        ["Mint"]=["0CE9C1","14E4C0","00685D"],
        ["Cyan"]=["5AD7F3","55DDF9","00658A"],
        ["Amber"]=["FFBB35","FFC05C","995000"],
        ["ButtonFill"]=["142E50","10161B","E4EEF8"],
        ["HeaderFill"]=["153053","11191E","D8E7F2"],
        ["Stripe"]=["112746","0C1116","F3F7FD"],
        ["Chosen"]=["0B474F","053936","BBF5E6"],
        ["Hover"]=["1B3D5C","1C3037","D6E8F5"],
        ["Outline"]=["335575","374857","ABC2D5"],
        ["CardStart"]=["083F50","012A29","D6F7F2"],
        ["CardEnd"]=["0B2342","061317","E7F3FF"],
        ["Danger"]=["FF988A","FF8878","A22416"]
    };
    private static Color Parse(string hex)=>(Color)ColorConverter.ConvertFromString("#"+hex);
    public static void Use(int index)
    {
        Active=Math.Clamp(index,0,2);
        if(Application.Current==null)return;
        foreach(Window window in Application.Current.Windows)
        {
            Apply(window);
            if(window.IsLoaded)TitleBar.Apply(window);
        }
    }
    public static void Apply(FrameworkElement root)
    {
        foreach(var (name,set) in colors)
        {
            var color=Parse(set[Active]);
            var brush=new SolidColorBrush(color);
            brush.Freeze();
            root.Resources[name]=brush;
            root.Resources[name+"Color"]=color;
        }
    }
}
