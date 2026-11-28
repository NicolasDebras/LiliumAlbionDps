using AlbionDpsMeter.Core.Photon;

namespace AlbionDpsMeter.Core.Tests;

public class Protocol16ReaderTests
{
    private static object? Read(object? value)
    {
        var bytes = PhotonBuilder.Value(value);
        var reader = new Protocol16Reader(bytes);
        var result = reader.ReadValue(reader.ReadByte());
        Assert.Equal(0, reader.Remaining);
        return result;
    }

    [Theory]
    [InlineData((byte)7)]
    [InlineData((short)-1234)]
    [InlineData(123456789)]
    [InlineData(9_000_000_000L)]
    [InlineData(1.5f)]
    [InlineData(-2.25d)]
    [InlineData(true)]
    [InlineData("Lilium éé")]
    public void Scalars_round_trip(object value) => Assert.Equal(value, Read(value));

    [Fact]
    public void Null_is_read() => Assert.Null(Read(null));

    [Fact]
    public void Arrays_round_trip()
    {
        Assert.Equal(new byte[] { 1, 2, 3 }, Read(new byte[] { 1, 2, 3 }));
        Assert.Equal(new[] { 1, -2 }, Read(new[] { 1, -2 }));
        Assert.Equal(new[] { "a", "bc" }, Read(new[] { "a", "bc" }));
        Assert.Equal(new[] { -10.5f, 3f }, Read(new[] { -10.5f, 3f }));
        Assert.Equal(new[] { 5L, 6L }, Read(new[] { 5L, 6L }));
        Assert.Equal(new short[] { 5, 6 }, Read(new short[] { 5, 6 }));
        Assert.Equal(new object?[] { 1, "x", null }, Read(new object?[] { 1, "x", null }));
    }

    [Fact]
    public void Hashtable_round_trips()
    {
        var map = (Dictionary<object, object?>)Read(new Dictionary<object, object?> { [(byte)1] = "un", ["deux"] = 2 })!;
        Assert.Equal("un", map[(byte)1]);
        Assert.Equal(2, map["deux"]);
    }

    [Fact]
    public void Typed_dictionary_is_read()
    {
        // 'D', clé 's', valeur 'i', 1 entrée : "a" → 5
        byte[] bytes = [(byte)'D', (byte)'s', (byte)'i', 0, 1, 0, 1, (byte)'a', 0, 0, 0, 5];
        var reader = new Protocol16Reader(bytes);
        var map = (Dictionary<object, object?>)reader.ReadValue(reader.ReadByte())!;
        Assert.Equal(5, map["a"]);
    }

    [Fact]
    public void Truncated_data_throws_format_exception()
    {
        var bytes = PhotonBuilder.Value(123456789)[..3];
        Assert.Throws<FormatException>(() =>
        {
            var reader = new Protocol16Reader(bytes);
            reader.ReadValue(reader.ReadByte());
        });
    }

    [Fact]
    public void Unknown_type_throws_format_exception()
    {
        Assert.Throws<FormatException>(() =>
        {
            var reader = new Protocol16Reader(new byte[] { 0x01 });
            reader.ReadValue(reader.ReadByte());
        });
    }
}
