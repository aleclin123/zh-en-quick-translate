using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

/// A window that floats above the text box and never takes the keyboard focus from it.
class FloatingWindow : Window
{
    protected static readonly Brush Green = Frozen("#007A48"), Ink = Frozen("#0B1410"), Soft = Frozen("#4D5B54"), Line = Frozen("#C3D6CB"), Bad = Frozen("#B3201A");
    static Brush Frozen(string c) { var b = (Brush)new BrushConverter().ConvertFromString(c)!; b.Freeze(); return b; }

    public IntPtr Handle { get; }

    protected FloatingWindow()
    {
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true; Background = Brushes.Transparent;
        ShowInTaskbar = false; ShowActivated = false; Topmost = true; Focusable = false;
        FontFamily = new FontFamily("Segoe UI, Microsoft JhengHei UI"); FontSize = 14; Foreground = Ink;
        Handle = new WindowInteropHelper(this).EnsureHandle();
        const int exStyle = -20; const long noActivate = 0x08000000, toolWindow = 0x80;
        Native.SetWindowLongPtr(Handle, exStyle, (IntPtr)(Native.GetWindowLongPtr(Handle, exStyle).ToInt64() | noActivate | toolWindow));
        HwndSource.FromHwnd(Handle)!.AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) =>
        {
            if (msg != 0x21) return IntPtr.Zero;   // WM_MOUSEACTIVATE
            handled = true;
            return 3;                              // MA_NOACTIVATE
        });
    }

    public void MoveTo(int x, int y) => Native.SetWindowPos(Handle, -1, x, y, 0, 0, 0x11);

    protected static Button Make(string text, string name, bool main = false)
    {
        var face = new FrameworkElementFactory(typeof(Border));
        face.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
        face.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        face.SetValue(Border.BorderBrushProperty, main ? Green : Line);
        face.SetValue(Border.BackgroundProperty, main ? Green : Brushes.White);
        face.SetValue(Border.PaddingProperty, new Thickness(12, 5, 12, 6));
        face.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
        var template = new ControlTemplate(typeof(Button)) { VisualTree = face };
        var off = new Trigger { Property = IsEnabledProperty, Value = false }; off.Setters.Add(new Setter(OpacityProperty, .4));
        var over = new Trigger { Property = IsMouseOverProperty, Value = true }; over.Setters.Add(new Setter(OpacityProperty, .8));
        template.Triggers.Add(over); template.Triggers.Add(off);
        var b = new Button { Content = text, Template = template, Focusable = false, Margin = new Thickness(8, 0, 0, 0), Foreground = main ? Brushes.White : Ink, Cursor = System.Windows.Input.Cursors.Hand };
        AutomationProperties.SetAutomationId(b, name);
        return b;
    }
}

sealed class Badge : FloatingWindow
{
    public event Action? Pressed;
    public Badge()
    {
        Title = "輸入框翻譯"; Width = Height = 26;
        var b = Make("譯", "badge", true);
        b.Margin = default; b.Padding = default; b.FontSize = 13; b.FontWeight = FontWeights.Bold; b.ToolTip = "翻譯（Alt+Shift+T）";
        var face = new FrameworkElementFactory(typeof(Border));
        face.SetValue(Border.CornerRadiusProperty, new CornerRadius(6)); face.SetValue(Border.BackgroundProperty, Green);
        var text = new FrameworkElementFactory(typeof(ContentPresenter));
        text.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center); text.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        face.AppendChild(text);
        b.Template = new ControlTemplate(typeof(Button)) { VisualTree = face };
        b.Click += (_, _) => Pressed?.Invoke();
        Content = b;
    }
}

sealed class Card : FloatingWindow
{
    readonly TextBlock direction = new() { FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock body = new() { TextWrapping = TextWrapping.Wrap, FontSize = 15, LineHeight = 23 };
    readonly TextBlock status = new() { FontSize = 12.5, Foreground = Soft, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    readonly Button flip = Make("換方向", "flip"), close = Make("關閉", "close"), copy = Make("複製", "copy"), replace = Make("取代原文", "replace", true);
    public event Action? Flip, Closed2, Copy, Replace;

    public Card()
    {
        Title = "輸入框譯文"; Width = 420; SizeToContent = SizeToContent.Height;
        var top = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(close, Dock.Right); DockPanel.SetDock(flip, Dock.Right);
        top.Children.Add(close); top.Children.Add(flip); top.Children.Add(direction);
        var bottom = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(replace, Dock.Right); DockPanel.SetDock(copy, Dock.Right);
        bottom.Children.Add(replace); bottom.Children.Add(copy); bottom.Children.Add(status);
        var stack = new StackPanel { Margin = new Thickness(14, 10, 14, 12) };
        stack.Children.Add(top);
        stack.Children.Add(new ScrollViewer { Content = body, MaxHeight = 260, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 10, 0, 12), Focusable = false });
        stack.Children.Add(bottom);
        Content = new Border { Background = Brushes.White, BorderBrush = Green, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Child = stack };
        AutomationProperties.SetAutomationId(body, "translation"); AutomationProperties.SetAutomationId(status, "status");
        flip.Click += (_, _) => Flip?.Invoke(); close.Click += (_, _) => Closed2?.Invoke(); copy.Click += (_, _) => Copy?.Invoke(); replace.Click += (_, _) => Replace?.Invoke();
    }

    public void Set(string? to, string text, string note, bool bad = false, bool ready = false, bool canReplace = false)
    {
        direction.Text = to == "en" ? "中 → 英" : to == "zh" ? "英 → 中" : "翻譯";
        body.Text = text;
        Note(note, bad);
        flip.IsEnabled = to != null; copy.IsEnabled = ready; replace.IsEnabled = ready && canReplace;
    }
    public void Note(string note, bool bad = false) { status.Text = note; status.Foreground = bad ? Bad : Soft; }
}
