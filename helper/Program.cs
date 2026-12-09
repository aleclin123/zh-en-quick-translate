using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        using var single = new Mutex(true, @"Local\InputTranslator", out var first);
        var bridge = new Bridge();
        if (!first) { bridge.Send(new { type = "already_running" }); return; }
        var skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int i = Array.IndexOf(args, "--exclude");
        if (i >= 0 && i + 1 < args.Length)
            foreach (var name in args[i + 1].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                skip.Add(name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Startup += (_, _) => new Translator(bridge, skip, app).Start();
        app.Run();
    }
}

/// Ties the focused text box, the two floating windows and the translating app together. Runs on the UI thread.
sealed class Translator(Bridge bridge, HashSet<string> excluded, Application app)
{
    readonly Badge badge = new();
    readonly Card card = new();
    readonly DispatcherTimer slow = new() { Interval = TimeSpan.FromSeconds(20) };
    Field? field;          // focused now
    Field? target;         // the one the card belongs to
    IntPtr targetWindow;
    string source = "", result = "", to = "";
    bool whole;            // the source was the whole box, not a selection
    bool busy;
    int request;

    public void Start()
    {
        badge.Pressed += () => _ = Begin(false);
        app.DispatcherUnhandledException += (_, e) => { Log("ui", e.Exception); e.Handled = true; };
        card.Closed2 += CloseCard;
        card.Copy += () => { card.Note(PutText(result) ? "已複製" : "無法複製，請再試一次"); };
        card.Flip += () => Ask(to == "en" ? "zh" : "en");
        card.Replace += () => _ = Replace();
        slow.Tick += (_, _) => { slow.Stop(); card.Note("還在等待。請看「中英快譯」視窗是否在詢問權限。"); };

        HwndSource.FromHwnd(badge.Handle)!.AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) =>
        {
            if (msg == 0x312) { handled = true; _ = Begin(true); }
            return IntPtr.Zero;
        });
        bool hotkey = Native.RegisterHotKey(badge.Handle, 1, 0x4000 | 0x1 | 0x4, 'T');   // no repeat, Alt+Shift+T
        bridge.Listen(r => app.Dispatcher.BeginInvoke(() => OnReply(r)), () => app.Dispatcher.BeginInvoke(app.Shutdown));
        bridge.Send(new { type = "ready", hotkey });
        _ = Watch();
    }

    async Task Watch()
    {
        while (true)
        {
            var now = await Task.Run(() => Field.Focused(excluded));
            field = now;
            if (now == null) { if (badge.IsVisible) badge.Hide(); }
            else
            {
                if (!badge.IsVisible) badge.Show();
                var area = Native.WorkArea(now.Rect);
                int size = (int)(26 * Scale(badge)), gap = 4;
                int y = now.Rect.B - now.Rect.T < size + 2 * gap ? (now.Rect.T + now.Rect.B - size) / 2 : Math.Min(now.Rect.B, area.B) - size - gap;
                badge.MoveTo(Math.Min(now.Rect.R, area.R) - size - gap, y);
            }
            if (card.IsVisible && !busy && (Native.GetForegroundWindow() != targetWindow || target != null && !target.SameAs(now))) CloseCard();
            await Task.Delay(250);
        }
    }

    static double Scale(Window w) => System.Windows.Media.VisualTreeHelper.GetDpi(w).DpiScaleX;

    /// Errors only, never the text being translated.
    static void Log(string what, Exception e)
    {
        try { System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "InputTranslator.log"), $"{DateTime.Now:s} {what}: {e}{Environment.NewLine}"); } catch (System.IO.IOException) { }
    }

    async Task Begin(bool fromHotkey)
    {
        if (busy) return;
        busy = true;
        try
        {
            targetWindow = Native.GetForegroundWindow();
            target = await Task.Run(() => Field.Focused(excluded));
            var t = target;
            if (t == null && !fromHotkey) return;
            string text = t == null ? "" : await Task.Run(t.Selected);
            whole = false;
            if (text.Trim() == "" && t is { MailBody: false }) { text = await Task.Run(t.All); whole = true; }
            if (text.Trim() == "" && t == null) text = await CopySelection();
            source = text;
            Place();
            if (text.Trim() == "") { request++; card.Set(null, "", t is { MailBody: true } ? "請先選取要翻譯的文字。" : "沒有可翻譯的文字。", true); return; }
            if (text.Length > 20000) { request++; card.Set(null, "", "文字太長，請分段選取。", true); return; }
            Ask(null);
        }
        catch (Exception e) { Log("begin", e); card.Note("發生錯誤，請再試一次。", true); }
        finally { busy = false; }
    }

    void Ask(string? force)
    {
        if (request > 0) bridge.Send(new { type = "cancel", id = request });
        result = ""; to = force ?? "";
        card.Set(force, "", "翻譯中…");
        slow.Stop(); slow.Start();
        bridge.Send(new { type = "translate", id = ++request, text = source, force });
    }

    void OnReply(Reply r)
    {
        if (r.Id != request || !card.IsVisible) return;
        slow.Stop();
        to = r.To ?? to;
        if (r.Error != null) { card.Set(to == "" ? null : to, "", r.Error, true); return; }
        if (r.Done) result = r.Text ?? "";
        card.Set(to, r.Text ?? "", r.Done ? "" : "翻譯中…", false, r.Done, target != null);
        Place();
    }

    void Place()
    {
        if (!card.IsVisible) card.Show();
        card.UpdateLayout();
        Native.RECT at;
        if (target != null) at = target.Rect; else { Native.GetWindowRect(targetWindow, out at); at.T = at.B = (at.T + at.B) / 2; }
        var area = Native.WorkArea(at);
        double s = Scale(card);
        int w = (int)(card.ActualWidth * s), h = (int)(card.ActualHeight * s);
        int x = Math.Clamp(at.R - w, area.L + 4, Math.Max(area.L + 4, area.R - w - 4));
        int y = at.T - h - 6 >= area.T ? at.T - h - 6 : at.B + 6 + h <= area.B ? at.B + 6 : at.B - h - 40;
        card.MoveTo(x, Math.Clamp(y, area.T + 4, Math.Max(area.T + 4, area.B - h - 4)));
    }

    void CloseCard()
    {
        slow.Stop();
        if (request > 0) bridge.Send(new { type = "cancel", id = request });
        request++;
        target = null; source = result = "";
        card.Hide();
    }

    async Task Replace()
    {
        if (busy || target is not { } t || result == "") return;
        busy = true;
        try
        {
            // Only write into the same box, and only over the text that was translated.
            var now = await Task.Run(() => Field.Focused(excluded));
            if (!t.SameAs(now)) { card.Note("輸入框已改變，請改用複製。", true); return; }
            if (await Task.Run(() => whole ? t.All() : t.Selected()) != source) { card.Note("原文已變更，請重新翻譯或改用複製。", true); return; }
            if (!await Native.ModifiersReleased()) return;
            var saved = SaveClipboard();
            if (!PutText(result)) { card.Note("剪貼簿使用中，請再試一次。", true); return; }
            if (Native.GetForegroundWindow() != t.Window) { card.Note("視窗已切換，譯文已複製。", true); return; }
            if (whole)
            {
                Native.Ctrl('A');
                await Task.Delay(80);
                // A web editor may select more than the box; never paste over that.
                var chosen = await Task.Run(t.Selected);
                if (Flat(chosen) != Flat(source)) { card.Note("無法安全取代，譯文已複製，請自行貼上。", true); return; }
                if (Native.GetForegroundWindow() != t.Window) { card.Note("視窗已切換，譯文已複製。", true); return; }
            }
            Native.Ctrl('V');
            await Task.Delay(600);
            if (saved != null) try { Clipboard.SetDataObject(saved, true); } catch (System.Runtime.InteropServices.COMException) { }
            CloseCard();
        }
        catch (Exception e) { Log("replace", e); card.Note("無法取代，請改用複製。", true); }
        finally { busy = false; }
    }

    static string Flat(string s) => string.Concat(s.Where(c => !char.IsWhiteSpace(c)));

    /// For programs that do not describe their text boxes: copy the selection, then put the clipboard back.
    static async Task<string> CopySelection()
    {
        if (!await Native.ModifiersReleased()) return "";
        var saved = SaveClipboard();
        uint before = Native.GetClipboardSequenceNumber();
        Native.Ctrl('C');
        for (int i = 0; i < 16 && Native.GetClipboardSequenceNumber() == before; i++) await Task.Delay(25);
        if (Native.GetClipboardSequenceNumber() == before) return "";
        await Task.Delay(50);
        string text = "";
        try { text = Clipboard.GetText(); if (saved != null) Clipboard.SetDataObject(saved, true); }
        catch (System.Runtime.InteropServices.COMException) { }
        return text.Replace("\r\n", "\n");
    }

    static bool PutText(string text)
    {
        try { Clipboard.SetDataObject(new DataObject(DataFormats.UnicodeText, text.Replace("\n", "\r\n")), true); return true; }
        catch (System.Runtime.InteropServices.COMException) { return false; }
    }

    static DataObject? SaveClipboard()
    {
        try
        {
            var old = Clipboard.GetDataObject();
            if (old == null) return null;
            var copy = new DataObject();
            bool any = false;
            foreach (var f in new[] { DataFormats.UnicodeText, DataFormats.Html, DataFormats.Rtf, DataFormats.FileDrop, DataFormats.Bitmap })
                if (old.GetDataPresent(f) && old.GetData(f) is { } value) { copy.SetData(f, value); any = true; }
            return any ? copy : null;
        }
        catch (System.Runtime.InteropServices.COMException) { return null; }
    }
}
