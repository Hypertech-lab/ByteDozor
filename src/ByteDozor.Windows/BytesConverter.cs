using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Threading;
using ByteDozor.Core;
using Microsoft.Win32;

namespace ByteDozor.Windows;

public sealed class BytesConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is long bytes ? Format(bytes) : "—";
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
    public static string Format(long bytes)
    {
        double number = bytes;
        string[] units = ["Б", "КБ", "МБ", "ГБ", "ТБ"];
        int index = 0;
        while (number >= 1000 && index < units.Length - 1) { number /= 1000; index++; }
        return number.ToString(index == 0 ? "N0" : "N2", CultureInfo.GetCultureInfo("ru-RU")) + " " + units[index];
    }
}
