namespace AlbionDpsMeter.Core.Meter;

/// <summary>
/// Couleur des courbes du graphique superposé : chaque joueur reçoit un emplacement de la palette
/// à sa première apparition et le garde tant qu'on ne manque pas de place (la couleur suit le joueur, pas son rang).
/// Palette pleine : un nouveau venu reprend l'emplacement d'un joueur absent du combat affiché ; s'il n'y en a pas,
/// il n'a pas de courbe (il reste dans le tableau).
/// </summary>
public sealed class SeriesSlots
{
    private readonly Dictionary<string, int> _slots = new(StringComparer.Ordinal);

    public SeriesSlots(int capacity = 8) => Capacity = capacity;

    public int Capacity { get; }

    /// <summary>
    /// Emplacements des joueurs donnés, dans l'ordre fourni (joueur local d'abord, puis par dégâts) :
    /// les déjà connus gardent le leur, les nouveaux prennent le premier libre, sinon celui d'un joueur
    /// absent de <paramref name="names"/>. null = palette pleine de joueurs présents.
    /// </summary>
    public IReadOnlyDictionary<string, int?> Assign(IEnumerable<string> names)
    {
        var list = names.ToList();
        var present = list.ToHashSet(StringComparer.Ordinal);
        var result = new Dictionary<string, int?>(StringComparer.Ordinal);
        foreach (var name in list)
        {
            if (!_slots.TryGetValue(name, out var slot))
            {
                var used = _slots.Values.ToHashSet();
                slot = Enumerable.Range(0, Capacity).FirstOrDefault(i => !used.Contains(i), -1);
                if (slot < 0 && _slots.FirstOrDefault(kv => !present.Contains(kv.Key)) is { Key: { } absent } freed)
                {
                    _slots.Remove(absent);
                    slot = freed.Value;
                }
                if (slot >= 0) _slots[name] = slot;
            }
            result[name] = slot >= 0 ? slot : null;
        }
        return result;
    }

    /// <summary>Nouvelle session de couleurs.</summary>
    public void Clear() => _slots.Clear();
}
