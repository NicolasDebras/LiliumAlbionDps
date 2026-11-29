using AlbionDpsMeter.Core.Photon;

namespace AlbionDpsMeter.Core.Tests;

public class Protocol18ReaderTests
{
    private static object? Read(object? value) => ReadBytes(Photon18Builder.Value(value));

    private static object? ReadBytes(params byte[] bytes)
    {
        var reader = new Protocol18Reader(bytes);
        var result = reader.ReadValue(reader.ReadByte());
        Assert.Equal(0, reader.Remaining);
        return result;
    }

    [Theory]
    [InlineData((byte)7)]
    [InlineData((short)-1234)]
    [InlineData(123456789)]
    [InlineData(-5)]
    [InlineData(int.MinValue)]
    [InlineData(9_000_000_000L)]
    [InlineData(-1L)]
    [InlineData(long.MaxValue)]
    [InlineData(1.5f)]
    [InlineData(-2.25d)]
    [InlineData(true)]
    [InlineData(false)]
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
        Assert.Equal(new[] { 5L, -6L }, Read(new[] { 5L, -6L }));
        Assert.Equal(new short[] { 5, -6 }, Read(new short[] { 5, -6 }));
        Assert.Equal(new object?[] { 1, "x", null }, Read(new object?[] { 1, "x", null }));
    }

    [Fact]
    public void Hashtable_round_trips()
    {
        var map = Assert.IsType<Dictionary<object, object?>>(Read(new Dictionary<object, object?> { ["a"] = 1, [(byte)2] = "b" }));
        Assert.Equal(1, map["a"]);
        Assert.Equal("b", map[(byte)2]);
    }

    [Theory]
    [InlineData(new byte[] { 11, 200 }, 200)]          // Int1
    [InlineData(new byte[] { 12, 200 }, -200)]         // Int1 négatif
    [InlineData(new byte[] { 13, 0x34, 0x12 }, 0x1234)] // Int2, petit-boutiste
    [InlineData(new byte[] { 14, 0x34, 0x12 }, -0x1234)]
    [InlineData(new byte[] { 30 }, 0)]                  // IntZero
    public void Compact_ints_are_ints(byte[] bytes, int expected) => Assert.Equal(expected, ReadBytes(bytes));

    [Theory]
    [InlineData(new byte[] { 15, 7 }, 7L)]              // Long1
    [InlineData(new byte[] { 16, 7 }, -7L)]
    [InlineData(new byte[] { 17, 0x53, 0x07 }, 1875L)]  // Long2 : id d'objet réel capturé
    [InlineData(new byte[] { 18, 0x53, 0x07 }, -1875L)]
    [InlineData(new byte[] { 31 }, 0L)]                 // LongZero
    public void Compact_longs_are_longs(byte[] bytes, long expected) => Assert.Equal(expected, ReadBytes(bytes));

    [Fact]
    public void Zero_constants_keep_their_type()
    {
        Assert.Equal((short)0, ReadBytes(29));
        Assert.Equal(0f, ReadBytes(32));
        Assert.Equal(0d, ReadBytes(33));
        Assert.Equal((byte)0, ReadBytes(34));
    }

    [Fact]
    public void Boolean_array_is_bit_packed()
    {
        // 10 booléens : 0b0000_0101 puis 0b0000_0010 → vrai aux index 0, 2 et 9.
        var arr = Assert.IsType<bool[]>(ReadBytes(66, 10, 0b0000_0101, 0b0000_0010));
        Assert.Equal(new[] { 0, 2, 9 }, arr.Select((v, i) => (v, i)).Where(x => x.v).Select(x => x.i));
    }

    [Fact]
    public void Typed_dictionary_is_read()
    {
        // clés byte (3), valeurs string (7), 2 entrées
        var map = Assert.IsType<Dictionary<object, object?>>(ReadBytes(20, 3, 7, 2, 1, 1, (byte)'a', 2, 2, (byte)'b', (byte)'c'));
        Assert.Equal("a", map[(byte)1]);
        Assert.Equal("bc", map[(byte)2]);
    }

    [Fact]
    public void Untyped_dictionary_reads_each_type()
    {
        var map = Assert.IsType<Dictionary<object, object?>>(ReadBytes(20, 0, 0, 1, 3, 9, 11, 42));
        Assert.Equal(42, map[(byte)9]);
    }

    [Fact]
    public void Custom_types_are_raw_bytes()
    {
        Assert.Equal(new byte[] { 9, 8 }, ReadBytes(19, 77, 2, 9, 8));   // Custom : code puis taille
        Assert.Equal(new byte[] { 9, 8 }, ReadBytes(128 + 5, 2, 9, 8));   // CustomTypeSlim : code dans le type
    }

    [Fact]
    public void Parameter_table_counts_on_one_byte()
    {
        var reader = new Protocol18Reader(new byte[] { 2, 0, 17, 0x53, 0x07, 252, 4, 6, 0 });
        var table = reader.ReadParameterTable();
        Assert.Equal(1875L, table[0]);
        Assert.Equal((short)6, table[252]);
    }

    [Fact]
    public void Response_body_reads_little_endian_return_code()
    {
        var bytes = Photon18Builder.ResponseMessage(9, new Dictionary<byte, object?> { [0] = "ok" }, returnCode: -2)[2..];
        var response = new Protocol18Reader(bytes).ReadResponseBody();
        Assert.Equal(9, response.Code);
        Assert.Equal(-2, response.ReturnCode);
        Assert.Null(response.DebugMessage);
        Assert.Equal("ok", response.Parameters[0]);
    }

    [Fact]
    public void Truncated_or_absurd_data_throws_format_exception()
    {
        Assert.Throws<FormatException>(() => ReadBytes(Photon18Builder.Value("abcdef")[..^2]));
        Assert.Throws<FormatException>(() => ReadBytes(67, 0xFF, 0xFF, 0xFF, 0x7F)); // longueur énorme
        Assert.Throws<FormatException>(() => ReadBytes(9, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF)); // varint trop long
        Assert.Throws<FormatException>(() => ReadBytes(99)); // type inconnu
    }

    [Fact]
    public void Deep_nesting_is_rejected()
    {
        var bytes = Enumerable.Repeat(new byte[] { 23, 1 }, 100).SelectMany(x => x).Append((byte)8).ToArray();
        Assert.Throws<FormatException>(() => ReadBytes(bytes));
    }
}
