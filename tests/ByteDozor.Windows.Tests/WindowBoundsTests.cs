using System.Reflection;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using ByteDozor.Windows;

internal static class WindowBoundsTests
{
    internal static void Run()
    {
        var w=new MainWindow{Opacity=0,ShowActivated=false,ShowInTaskbar=false};
        // Exercise the actual native window without starting the collector or changing the proxy.
        const BindingFlags instance=BindingFlags.NonPublic|BindingFlags.Instance;
        w.Loaded-=typeof(MainWindow).GetMethod("OnLoad",instance)!.CreateDelegate<RoutedEventHandler>(w);
        typeof(MainWindow).GetMethod("DisplaySetup",instance)!.Invoke(w,null);
        w.Show();
        void Flush()
        {
            w.Dispatcher.Invoke(()=>{},DispatcherPriority.ApplicationIdle);
            w.UpdateLayout();
        }
        void KeyDown(Key key)
        {
            var args=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(w),0,key)
                {RoutedEvent=Keyboard.PreviewKeyDownEvent};
            w.RaiseEvent(args);
            if(!args.Handled)throw new Exception("Unrecognized key "+key);
            Flush();
        }
        Flush();
        var original=w.RestoreBounds;
        void Check(WindowState expected,bool fullscreen=false)
        {
            Flush();
            if(w.WindowState!=expected || (w.WindowStyle==WindowStyle.None)!=fullscreen)
                throw new Exception("Unexpected window mode");
            if(expected==WindowState.Normal)
            {
                var restored=w.RestoreBounds;
                if(Math.Abs(restored.Width-original.Width)>1 || Math.Abs(restored.Height-original.Height)>1)
                    throw new Exception("Restored window changed size");
                return;
            }
            var area=fullscreen?new Rect(0,0,SystemParameters.PrimaryScreenWidth,SystemParameters.PrimaryScreenHeight)
                               :SystemParameters.WorkArea;
            var transform=PresentationSource.FromVisual(w)!.CompositionTarget!.TransformToDevice;
            var topLeft=transform.Transform(area.TopLeft);
            var bottomRight=transform.Transform(area.BottomRight);
            var r=(FrameworkElement)w.Content;
            var start=r.PointToScreen(new Point(-r.Margin.Left,-r.Margin.Top));
            var end=r.PointToScreen(new Point(r.ActualWidth+r.Margin.Right,r.ActualHeight+r.Margin.Bottom));
            // A standard title bar occupies the top edge. Allow fractional DPI rounding.
            if(Math.Abs(start.X-topLeft.X)>2 || Math.Abs(end.X-bottomRight.X)>2 ||
               Math.Abs(end.Y-bottomRight.Y)>2 || (fullscreen && Math.Abs(start.Y-topLeft.Y)>2))
                throw new Exception($"Window edges {start} - {end}, expected {topLeft} - {bottomRight}");
        }
        try
        {
            Check(WindowState.Normal);
            w.WindowState=WindowState.Maximized;
            Check(WindowState.Maximized);
            KeyDown(Key.F11);
            Check(WindowState.Maximized,true);
            KeyDown(Key.Escape);
            Check(WindowState.Maximized);
            w.WindowState=WindowState.Normal;
            Check(WindowState.Normal);
            KeyDown(Key.F11);
            Check(WindowState.Maximized,true);
            KeyDown(Key.F11);
            Check(WindowState.Normal);
            Console.WriteLine("PASS: native maximize, F11, Escape and restore without gaps");
        }
        finally{w.Close();}
    }
}
