using System.IO;
using System.Text;
using System.Text.Json;

record Reply(int Id, string? Text, string? To, bool Done, string? Error);

/// One JSON object per line. The desktop app that started us translates with the person's Claude account.
sealed class Bridge
{
    readonly StreamWriter output = new(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
    static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    public void Send(object message)
    {
        try { lock (output) output.Write(JsonSerializer.Serialize(message, Web) + "\n"); }
        catch (IOException) { }
    }

    public void Listen(Action<Reply> onReply, Action onClosed) => new Thread(() =>
    {
        using var input = new StreamReader(Console.OpenStandardInput(), Encoding.UTF8);
        while (input.ReadLine() is { } line)
        {
            try { if (JsonSerializer.Deserialize<Reply>(line, Web) is { } r) onReply(r); }
            catch (JsonException) { }
        }
        onClosed();
    }) { IsBackground = true }.Start();
}
