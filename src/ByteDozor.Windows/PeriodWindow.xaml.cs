using System.Windows;
using ByteDozor.Core;

namespace ByteDozor.Windows;

internal partial class PeriodWindow : Window
{
    internal TimeSlice Period { get; private set; }
    internal PeriodWindow(DateOnly today,TimeSlice initial)
    {
        InitializeComponent();
        TitleBar.Attach(this);
        foreach(var picker in new[]{From,Until})
        {
            picker.DisplayDateEnd=today.ToDateTime(TimeOnly.MinValue);
            picker.SelectedDateChanged+=(_,_)=>ValidateDates();
        }
        From.SelectedDate=initial.From.ToDateTime(TimeOnly.MinValue);
        Until.SelectedDate=initial.To.ToDateTime(TimeOnly.MinValue);
        ValidateDates();
    }
    private void ValidateDates()
    {
        Apply.IsEnabled=false;
        Preview.SetResourceReference(ForegroundProperty,"Amber");
        if(From.SelectedDate is not DateTime a || Until.SelectedDate is not DateTime b)
        {Preview.Text="Укажите обе даты.";return;}
        if(a>b){Preview.Text="Начало периода должно быть не позже его окончания.";return;}
        Period=new(DateOnly.FromDateTime(a),DateOnly.FromDateTime(b));
        if(Period.From.DayNumber<Period.Days){Preview.Text="Выберите более позднее начало для сравнения периодов.";return;}
        Preview.SetResourceReference(ForegroundProperty,"Mint");
        Preview.Text=$"Дней в отчёте {Period.Days}    ·    Сравнение с {Period.Previous.Label}";
        Apply.IsEnabled=true;
    }
    private void Apply_Click(object sender,RoutedEventArgs e)
    {
        ValidateDates();
        if(Apply.IsEnabled)DialogResult=true;
    }
}
