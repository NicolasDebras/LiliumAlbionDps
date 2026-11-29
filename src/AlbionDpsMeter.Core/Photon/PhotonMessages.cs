namespace AlbionDpsMeter.Core.Photon;

/// <summary>Événement Photon (serveur → client). Albion range son vrai code d'événement dans le paramètre 252.</summary>
public sealed record PhotonEvent(byte Code, IReadOnlyDictionary<byte, object?> Parameters);

/// <summary>Requête d'opération (client → serveur). Albion range son vrai code d'opération dans le paramètre 253.</summary>
public sealed record PhotonRequest(byte Code, IReadOnlyDictionary<byte, object?> Parameters);

/// <summary>Réponse d'opération (serveur → client).</summary>
public sealed record PhotonResponse(byte Code, short ReturnCode, string? DebugMessage, IReadOnlyDictionary<byte, object?> Parameters);

/// <summary>Format de sérialisation des messages Photon.</summary>
public enum PhotonProtocol
{
    /// <summary>Ancien format, gros-boutiste.</summary>
    Protocol16,

    /// <summary>Format actuel d'Albion : petit-boutiste, entiers et longueurs compressés.</summary>
    Protocol18,
}

/// <summary>Reçoit les messages décodés par <see cref="PhotonPacketParser"/>.</summary>
public interface IPhotonListener
{
    void OnEvent(PhotonEvent message);
    void OnRequest(PhotonRequest message);
    void OnResponse(PhotonResponse message);
}
