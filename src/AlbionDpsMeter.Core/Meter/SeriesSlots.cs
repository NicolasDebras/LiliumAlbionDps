namespace AlbionDpsMeter.Core.Meter;

/// <summary>
/// Couleur des courbes du graphique superposé : chaque joueur reçoit un emplacement de la palette
/// à sa première apparition et le garde pour la session (la couleur suit le joueur, pas son rang).
/// Au-delà de <see cref="Capacity"/> joueurs, les suivants n'ont pas de courbe (ils restent dans le tableau).
/// </summary>
public sealed class SeriesSlots
{
    private readonly Dictionary<string, int> _slots = new(StringComparer.Ordinal);

    public SeriesSlots(int capacity = 8) => Capacity = capacity;

    public int Capacity { get; }

    /// <summary>
    /// Emplacements des joueurs donnés, dans l'ordre fourni (joueur local d'abord, puis par dégâts) :
    /// les déjà connus gardent le leur, les nouveaux prennent le premier libre. null = palette pleine.
    /// </summary>
    public IReadOnlyDictionary<string, int?> Assign(IEnumerable<string> names)
    {
        var result = new Dictionary<string, int?>(StringComparer.Ordinal);
        foreach (var name in names)
        {
            if (!_slots.TryGetValue(name, out var slot))
            {
                var used = _slots.Values.ToHashSet();
                slot = Enumerable.Range(0, Capacity).FirstOrDefault(i => !used.Contains(i), -1);
                if (slot >= 0) _slots[name] = slot;
            }
            result[name] = slot >= 0 ? slot : null;
        }
        return result;
    }

    /// <summary>Nouvelle session de couleurs (ex. palette pleine et joueurs partis).</summary>
    public void Clear() => _slots.Clear();
}
