using System.IO;
using System.Text.Json;

namespace PayStream.Infrastructure;

public interface IEventBus
{
    Task PublishAsync(string topic, object message, CancellationToken ct = default);
}

public class FileEventBus(string path = "outbox.jsonl") : IEventBus
{
    private readonly string _path = path;
    public Task PublishAsync(string topic, object message, CancellationToken ct = default)
    {
        var line = JsonSerializer.Serialize(new { topic, message, ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() });
        File.AppendAllText(_path, line + Environment.NewLine);
        return Task.CompletedTask;
    }
}