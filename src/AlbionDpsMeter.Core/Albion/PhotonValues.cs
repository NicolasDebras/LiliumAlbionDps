namespace AlbionDpsMeter.Core.Albion;

/// <summary>Conversions tolérantes : Photon choisit le plus petit type entier qui tient (byte, short, int, long).</summary>
public static class PhotonValues
{
    public static long? AsLong(object? value) => value switch
    {
        byte b => b,
        short s => s,
        int i => i,
        long l => l,
        float f => (long)f,
        double d => (long)d,
        _ => null,
    };

    public static double? AsDouble(object? value) => value switch
    {
        float f => f,
        double d => d,
        byte b => b,
        short s => s,
        int i => i,
        long l => l,
        _ => null,
    };

    /// <summary>Élément <paramref name="index"/> si la valeur est un tableau, sinon null.</summary>
    public static object? ElementAt(object? value, int index) =>
        value is Array array && index >= 0 && index < array.Length ? array.GetValue(index) : null;

    public static int ArrayLength(object? value) => value is Array array ? array.Length : 0;

    public static object? Get(IReadOnlyDictionary<byte, object?> parameters, byte key) =>
        parameters.TryGetValue(key, out var value) ? value : null;
}
