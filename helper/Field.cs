using System.Diagnostics;
using System.Windows.Automation;
using System.Windows.Automation.Text;

/// The text box that has the keyboard focus. All members talk to other programs, so call them off the UI thread.
sealed class Field
{
    public required AutomationElement Element;
    public required int[] Id;
    public required Native.RECT Rect;      // visible part, in physical pixels
    public required IntPtr Window;
    public required bool MailBody;         // Outlook or Word body: also holds the signature and quoted mail

    public bool SameAs(Field? other) => other != null && Window == other.Window && Id.SequenceEqual(other.Id);

    public static Field? Focused(HashSet<string> excluded)
    {
        try
        {
            var window = Native.GetForegroundWindow();
            if (window == IntPtr.Zero) return null;
            Native.GetWindowThreadProcessId(window, out var pid);
            if (pid == Environment.ProcessId) return null;
            using (var process = Process.GetProcessById((int)pid))
                if (excluded.Contains(process.ProcessName)) return null;

            var e = AutomationElement.FocusedElement;
            if (e == null) return null;
            var c = e.Current;
            if (c.IsPassword || !c.IsEnabled) return null;
            bool document = c.ControlType == ControlType.Document;
            if (!document && c.ControlType != ControlType.Edit) return null;
            if (c.ClassName == "OmniboxViewViews") return null;      // browser address bar
            if (!Editable(e, document)) return null;

            var b = c.BoundingRectangle;
            if (b.IsEmpty || double.IsInfinity(b.Width)) return null;
            Native.GetWindowRect(window, out var w);
            var r = new Native.RECT { L = Math.Max((int)b.Left, w.L), T = Math.Max((int)b.Top, w.T), R = Math.Min((int)b.Right, w.R), B = Math.Min((int)b.Bottom, w.B) };
            if (r.R - r.L < 160 || r.B - r.T < 14) return null;
            return new Field { Element = e, Id = e.GetRuntimeId(), Rect = r, Window = window, MailBody = document || c.ClassName == "_WwG" };
        }
        catch (Exception x) when (x is ElementNotAvailableException or ArgumentException or InvalidOperationException or System.Runtime.InteropServices.COMException or TimeoutException) { return null; }
    }

    static bool Editable(AutomationElement e, bool document)
    {
        if (e.TryGetCurrentPattern(ValuePattern.Pattern, out var v) && ((ValuePattern)v).Current.IsReadOnly) return false;
        if (!document) return true;
        if (!e.TryGetCurrentPattern(TextPattern.Pattern, out var t)) return false;
        return ((TextPattern)t).DocumentRange.GetAttributeValue(TextPattern.IsReadOnlyAttribute) is not true;
    }

    public string Selected()
    {
        try
        {
            if (!Element.TryGetCurrentPattern(TextPattern.Pattern, out var t)) return "";
            return string.Join("\n", ((TextPattern)t).GetSelection().Select(Read));
        }
        catch (Exception x) when (x is ElementNotAvailableException or InvalidOperationException or System.Runtime.InteropServices.COMException) { return ""; }
    }

    public string All()
    {
        try
        {
            if (Element.TryGetCurrentPattern(TextPattern.Pattern, out var t)) return Read(((TextPattern)t).DocumentRange);
            if (Element.TryGetCurrentPattern(ValuePattern.Pattern, out var v)) return ((ValuePattern)v).Current.Value;
        }
        catch (Exception x) when (x is ElementNotAvailableException or InvalidOperationException or System.Runtime.InteropServices.COMException) { }
        return "";
    }

    // Object placeholders (images, mentions) and zero-width marks are not text.
    static string Read(TextPatternRange r) => r.GetText(-1).Replace("￼", "").Replace("​", "").Replace("﻿", "").Replace("\r\n", "\n").Replace('\r', '\n').Replace('\v', '\n');
}
