using Azure.Core.Serialization;
using System.Text.Json;

namespace rakuraku_functions.Tests.Helpers;

/// <summary>
/// Minimal working serializer for Azure Function unit tests.
/// </summary>
public class TestJsonObjectSerializer : ObjectSerializer
{
    private readonly JsonSerializerOptions _options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    public override void Serialize(Stream stream, object? value, Type type, CancellationToken cancellationToken)
    {
        JsonSerializer.Serialize(stream, value, type, _options);
    }

    public override object? Deserialize(Stream stream, Type returnType, CancellationToken cancellationToken)
    {
        return JsonSerializer.Deserialize(stream, returnType, _options);
    }

    public override ValueTask SerializeAsync(Stream stream, object? value, Type type, CancellationToken cancellationToken)
    {
        // Convert Task → ValueTask
        return new ValueTask(JsonSerializer.SerializeAsync(stream, value, type, _options, cancellationToken));
    }

    public override async ValueTask<object?> DeserializeAsync(Stream stream, Type returnType, CancellationToken cancellationToken)
    {
        // Convert Task<T> → ValueTask<object?>
        var result = await JsonSerializer.DeserializeAsync(stream, returnType, _options, cancellationToken);
        return result;
    }
}
