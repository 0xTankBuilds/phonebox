using System.Text;
using System.Text.Json;
using PhoneBox.Agent;
using Xunit;

/// <summary>
/// The opt-in switches (only a JSON true turns one on) read from a stream that comes in several buffers, as the default
/// settings files are once they pass the serializer's first 16 KB block: a false or malformed value read in a block that
/// isn't the last one used to throw instead of reading as off.
/// </summary>
public class OptInBoolStreamTests
{
    [Theory]
    [InlineData("false", false)]
    [InlineData("true", true)]
    [InlineData("\"yes\"", false)]
    [InlineData("{\"nested\":[1,2,{\"x\":true}]}", false)]
    [InlineData("null", false)]
    public void ASwitchReadsTheSameInAnyBuffer(string value, bool on)
    {
        // a value early in a document larger than one buffer, read with a tiny buffer so it is never in the final block
        var json = $$"""{"charge":{"reminders":{{value}}},"deviceSerial":"{{new string('x', 4096)}}"}""";
        var opts = new JsonSerializerOptions(ConfigStore.ReadOpts) { DefaultBufferSize = 16 };
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        var cfg = JsonSerializer.Deserialize<AgentConfig>(stream, opts)!;
        Assert.Equal(on, cfg.Charge.Reminders);
    }
}
