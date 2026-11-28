using AlbionDpsMeter.Core.Albion;

namespace AlbionDpsMeter.Core.Tests;

public class EventDumpTests
{
    [Fact]
    public void Formats_parameters_sorted_with_types()
    {
        var dump = EventDump.Format(6, new Dictionary<byte, object?>
        {
            [6] = (short)7,
            [0] = 500L,
            [2] = -12.5f,
            [1] = "Alice",
            [3] = null,
            [4] = new byte[] { 1, 2, 3 },
            [5] = Enumerable.Range(0, 10).ToArray(),
            [7] = true,
        });
        Assert.Equal(
            "event 6 { 0=500:l, 1=\"Alice\", 2=-12.5:f, 3=null, 4=bytes[3], 5=[0:i, 1:i, 2:i, 3:i, 4:i, 5:i, 6:i, 7:i, …+2], 6=7:k, 7=Boolean }",
            dump);
    }

    [Fact]
    public void Empty_event() => Assert.Equal("event 1 {}", EventDump.Format(1, new Dictionary<byte, object?>()));
}
