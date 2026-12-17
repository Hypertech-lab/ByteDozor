using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32;

namespace ByteDozor.Windows;

internal sealed record ProxyProfile(int Flags,string Url)
{
    internal const int Direct=1,Manual=2,Script=4,Detect=8;
    internal bool Free=>Url=="" && (Flags==Direct || Flags==(Direct|Detect));
}
internal interface IBrowserSettings
{
    ProxyProfile Read();
    void Set(ProxyProfile expected,ProxyProfile next);
}

internal sealed class WindowsProxy : IBrowserSettings
{
    internal static string UserRoot
    {
        get
        {
            using var identity=WindowsIdentity.GetCurrent();
            return Path.Combine(Shield.DataRoot,identity.User?.Value??throw new InvalidOperationException("Не удалось определить пользователя."));
        }
    }
    // INTERNET_PER_CONN_OPTIONW holds a DWORD followed by the FILETIME/LPWSTR/DWORD union.
    [StructLayout(LayoutKind.Sequential)]
    private struct Option { internal int Id; internal IntPtr Value; }
    [StructLayout(LayoutKind.Sequential)]
    private struct OptionList
    {
        internal int Size;
        internal IntPtr Connection;
        internal int Count,Error;
        internal IntPtr Options;
    }
    [DllImport("wininet.dll",SetLastError=true)]
    private static extern bool InternetQueryOptionW(IntPtr session,int option,ref OptionList data,ref int length);
    [DllImport("wininet.dll",SetLastError=true)]
    private static extern bool InternetSetOptionW(IntPtr session,int option,ref OptionList data,int length);
    [DllImport("wininet.dll",SetLastError=true)]
    private static extern bool InternetSetOptionW(IntPtr session,int option,IntPtr data,int length);
    [DllImport("kernel32.dll")] private static extern IntPtr GlobalFree(IntPtr ptr);
    private const int PerConnection=75,Flags=1,FlagsUi=10,AutoUrl=4;
    private static OptionList Create(int flags,IntPtr url,bool query)
    {
        if(IntPtr.Size!=8)throw new PlatformNotSupportedException("Нужна 64-разрядная версия Windows.");
        var size=Marshal.SizeOf<Option>();
        var list=new OptionList{Size=Marshal.SizeOf<OptionList>(),Count=2,Options=Marshal.AllocHGlobal(2*size)};
        Marshal.StructureToPtr(new Option{Id=query?FlagsUi:Flags,Value=flags},list.Options,false);
        Marshal.StructureToPtr(new Option{Id=AutoUrl,Value=url},list.Options+size,false);
        return list;
    }
    public ProxyProfile Read()
    {
        var list=Create(0,0,true);
        int length=list.Size;
        try
        {
            if(!InternetQueryOptionW(0,PerConnection,ref list,ref length))
                throw new IOException("Windows не разрешила прочитать параметры прокси. Сетевые настройки не изменены.");
            var flags=Marshal.PtrToStructure<Option>(list.Options).Value;
            var url=Marshal.PtrToStructure<Option>(list.Options+Marshal.SizeOf<Option>()).Value;
            try{return new(unchecked((int)flags.ToInt64()),Marshal.PtrToStringUni(url)??"");}
            finally{if(url!=0)GlobalFree(url);}
        }
        finally{Marshal.FreeHGlobal(list.Options);}
    }
    private static void CheckPolicy()
    {
        const string policies=@"\Software\Policies\Microsoft\Windows\CurrentVersion\Internet Settings";
        const string panel=@"\Software\Policies\Microsoft\Internet Explorer\Control Panel";
        if(Registry.GetValue("HKEY_LOCAL_MACHINE"+policies,"ProxySettingsPerUser",1) is 0 ||
           Registry.GetValue("HKEY_LOCAL_MACHINE"+panel,"Proxy",0) is 1 ||
           Registry.GetValue("HKEY_CURRENT_USER"+panel,"Proxy",0) is 1)
            throw new IOException("Параметры прокси управляются администратором. Щит не изменил их.");
    }
    public void Set(ProxyProfile expected,ProxyProfile next)
    {
        CheckPolicy();
        if(Read()!=expected)throw new IOException("Параметры Windows изменились. Повторно проверьте Щит.");
        var url=Marshal.StringToHGlobalUni(next.Url);
        var list=Create(next.Flags,url,false);
        try
        {
            if(!InternetSetOptionW(0,PerConnection,ref list,list.Size))
                throw new IOException("Windows не разрешила настроить автоматический прокси.");
            InternetSetOptionW(0,39,IntPtr.Zero,0);
            InternetSetOptionW(0,95,IntPtr.Zero,0);
            InternetSetOptionW(0,37,IntPtr.Zero,0);
            if(Read()!=next)throw new IOException("Windows не подтвердила смену настроек прокси.");
        }
        finally{Marshal.FreeHGlobal(list.Options);Marshal.FreeHGlobal(url);}
    }
}
