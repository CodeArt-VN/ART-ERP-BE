using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Serilog.Events;

namespace CA.Monitor;

/// <summary>One log event ready to be pushed to Loki or stored on disk.</summary>
/// <param name="Timestamp">Unix time in nanoseconds.</param>
/// <param name="Level">Value of the <c>level</c> label.</param>
/// <param name="Body">JSON body of the event.</param>
/// <param name="Metadata">Structured metadata of the event.</param>
internal sealed record LokiEntry(long Timestamp, string Level, string Body, Dictionary<string, string>? Metadata);

/// <summary>Converts Serilog events into Loki entries and push payloads.</summary>
internal static class LokiFormatter
{
    /// <summary>High-cardinality fields sent as structured metadata instead of labels.</summary>
    private static readonly string[] MetadataProperties = ["TenantId", "TraceId", "SpanId"];

    /// <summary>Keys reserved for the top level of the body.</summary>
    private static readonly HashSet<string> Reserved = ["Message", "MessageTemplate", "Exception"];

    /// <summary>Writer options that keep non-ASCII text readable.</summary>
    private static readonly JsonWriterOptions WriterOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Converts a Serilog event into a Loki entry.</summary>
    /// <param name="logEvent">Event to convert.</param>
    /// <returns>The Loki entry.</returns>
    internal static LokiEntry ToEntry(LogEvent logEvent)
    {
        Dictionary<string, string>? metadata = null;
        foreach (var name in MetadataProperties)
        {
            if (logEvent.Properties.TryGetValue(name, out var value)
                && value is ScalarValue { Value: { } scalar })
            {
                var text = Convert.ToString(scalar, CultureInfo.InvariantCulture);
                if (!string.IsNullOrEmpty(text))
                {
                    (metadata ??= [])[name] = text;
                }
            }
        }

        var buffer = new ArrayBufferWriter<byte>(512);
        using (var writer = new Utf8JsonWriter(buffer, WriterOptions))
        {
            writer.WriteStartObject();
            writer.WriteString("Message", logEvent.RenderMessage(CultureInfo.InvariantCulture));
            writer.WriteString("MessageTemplate", logEvent.MessageTemplate.Text);
            if (logEvent.Exception is not null)
            {
                writer.WritePropertyName("Exception");
                WriteException(writer, logEvent.Exception, 0);
            }

            foreach (var (name, value) in logEvent.Properties)
            {
                writer.WritePropertyName(Reserved.Contains(name) ? "_" + name : name);
                WriteValue(writer, value);
            }

            writer.WriteEndObject();
        }

        var timestamp = (logEvent.Timestamp - DateTimeOffset.UnixEpoch).Ticks * 100;
        return new LokiEntry(timestamp, LevelName(logEvent.Level), Encoding.UTF8.GetString(buffer.WrittenSpan), metadata);
    }

    /// <summary>Builds the Loki push payload of a batch.</summary>
    /// <param name="entries">Entries to push.</param>
    /// <param name="serviceName">Value of the <c>service_name</c> label.</param>
    /// <param name="environment">Value of the <c>environment</c> label.</param>
    /// <returns>UTF-8 JSON payload.</returns>
    internal static byte[] ToPayload(IReadOnlyList<LokiEntry> entries, string serviceName, string environment)
    {
        var buffer = new ArrayBufferWriter<byte>(4096);
        using (var writer = new Utf8JsonWriter(buffer, WriterOptions))
        {
            writer.WriteStartObject();
            writer.WriteStartArray("streams");
            foreach (var stream in entries.GroupBy(entry => entry.Level))
            {
                writer.WriteStartObject();
                writer.WriteStartObject("stream");
                writer.WriteString("service_name", serviceName);
                writer.WriteString("environment", environment);
                writer.WriteString("level", stream.Key);
                writer.WriteEndObject();

                writer.WriteStartArray("values");
                foreach (var entry in stream.OrderBy(entry => entry.Timestamp))
                {
                    writer.WriteStartArray();
                    writer.WriteStringValue(entry.Timestamp.ToString(CultureInfo.InvariantCulture));
                    writer.WriteStringValue(entry.Body);
                    if (entry.Metadata is { Count: > 0 })
                    {
                        writer.WriteStartObject();
                        foreach (var (key, value) in entry.Metadata)
                        {
                            writer.WriteString(key, value);
                        }

                        writer.WriteEndObject();
                    }

                    writer.WriteEndArray();
                }

                writer.WriteEndArray();
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return buffer.WrittenSpan.ToArray();
    }

    /// <summary>Maps a Serilog level to the Grafana level vocabulary.</summary>
    /// <param name="level">Serilog level.</param>
    /// <returns>Grafana level name.</returns>
    private static string LevelName(LogEventLevel level) => level switch
    {
        LogEventLevel.Verbose => "trace",
        LogEventLevel.Debug => "debug",
        LogEventLevel.Information => "info",
        LogEventLevel.Warning => "warning",
        LogEventLevel.Error => "error",
        LogEventLevel.Fatal => "fatal",
        _ => "unknown"
    };

    /// <summary>Writes an exception and its inner exceptions.</summary>
    /// <param name="writer">Target writer.</param>
    /// <param name="exception">Exception to write.</param>
    /// <param name="depth">Current nesting depth.</param>
    private static void WriteException(Utf8JsonWriter writer, Exception exception, int depth)
    {
        writer.WriteStartObject();
        writer.WriteString("Type", exception.GetType().FullName);
        writer.WriteString("Message", exception.Message);
        if (exception.Source is { Length: > 0 } source)
        {
            writer.WriteString("Source", source);
        }

        if (exception.StackTrace is { Length: > 0 } stackTrace)
        {
            writer.WriteString("StackTrace", stackTrace);
        }

        if (depth < 20)
        {
            if (exception is AggregateException { InnerExceptions.Count: > 0 } aggregate)
            {
                writer.WriteStartArray("InnerExceptions");
                foreach (var inner in aggregate.InnerExceptions)
                {
                    WriteException(writer, inner, depth + 1);
                }

                writer.WriteEndArray();
            }
            else if (exception.InnerException is not null)
            {
                writer.WritePropertyName("InnerException");
                WriteException(writer, exception.InnerException, depth + 1);
            }
        }

        writer.WriteEndObject();
    }

    /// <summary>Writes a Serilog property value as JSON.</summary>
    /// <param name="writer">Target writer.</param>
    /// <param name="value">Value to write.</param>
    private static void WriteValue(Utf8JsonWriter writer, LogEventPropertyValue value)
    {
        switch (value)
        {
            case ScalarValue scalar:
                WriteScalar(writer, scalar.Value);
                break;
            case SequenceValue sequence:
                writer.WriteStartArray();
                foreach (var element in sequence.Elements)
                {
                    WriteValue(writer, element);
                }

                writer.WriteEndArray();
                break;
            case StructureValue structure:
                writer.WriteStartObject();
                if (structure.TypeTag is not null)
                {
                    writer.WriteString("$type", structure.TypeTag);
                }

                foreach (var property in structure.Properties)
                {
                    writer.WritePropertyName(property.Name);
                    WriteValue(writer, property.Value);
                }

                writer.WriteEndObject();
                break;
            case DictionaryValue dictionary:
                writer.WriteStartObject();
                foreach (var (key, element) in dictionary.Elements)
                {
                    writer.WritePropertyName(Convert.ToString(key.Value, CultureInfo.InvariantCulture) ?? "null");
                    WriteValue(writer, element);
                }

                writer.WriteEndObject();
                break;
            default:
                writer.WriteStringValue(value.ToString());
                break;
        }
    }

    /// <summary>Writes a scalar value as JSON.</summary>
    /// <param name="writer">Target writer.</param>
    /// <param name="value">Value to write.</param>
    private static void WriteScalar(Utf8JsonWriter writer, object? value)
    {
        switch (value)
        {
            case null: writer.WriteNullValue(); break;
            case string text: writer.WriteStringValue(text); break;
            case bool flag: writer.WriteBooleanValue(flag); break;
            case byte n: writer.WriteNumberValue(n); break;
            case sbyte n: writer.WriteNumberValue(n); break;
            case short n: writer.WriteNumberValue(n); break;
            case ushort n: writer.WriteNumberValue(n); break;
            case int n: writer.WriteNumberValue(n); break;
            case uint n: writer.WriteNumberValue(n); break;
            case long n: writer.WriteNumberValue(n); break;
            case ulong n: writer.WriteNumberValue(n); break;
            case decimal n: writer.WriteNumberValue(n); break;
            case float n when float.IsFinite(n): writer.WriteNumberValue(n); break;
            case double n when double.IsFinite(n): writer.WriteNumberValue(n); break;
            case Guid guid: writer.WriteStringValue(guid); break;
            case DateTime date: writer.WriteStringValue(date); break;
            case DateTimeOffset date: writer.WriteStringValue(date); break;
            default: writer.WriteStringValue(Convert.ToString(value, CultureInfo.InvariantCulture)); break;
        }
    }
}
