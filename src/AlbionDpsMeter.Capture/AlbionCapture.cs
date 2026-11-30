using AlbionDpsMeter.Core.Photon;
using PacketDotNet;
using SharpPcap;

namespace AlbionDpsMeter.Capture;

/// <summary>
/// Écoute passivement le trafic UDP d'Albion (ports Photon) sur toutes les interfaces
/// et transmet les charges utiles au <see cref="PhotonPacketParser"/>.
/// Lecture seule : rien n'est injecté, modifié ou envoyé. Nécessite Npcap sous Windows.
/// </summary>
public sealed class AlbionCapture : IDisposable
{
    /// <summary>5056 : serveur de jeu ; 5055 : serveur de connexion.</summary>
    public const string Filter = "udp and (port 5056 or port 5055)";

    private readonly PhotonPacketParser _parser;
    private readonly object _parserLock = new();
    private readonly List<ILiveDevice> _devices = new();
    private readonly object _devicesLock = new();
    private long _lastPacketTicks;

    public AlbionCapture(IPhotonListener listener) => _parser = new PhotonPacketParser(listener);

    public event Action<Exception>? Error;

    public int OpenedDeviceCount { get { lock (_devicesLock) return _devices.Count; } }

    public int MalformedCount { get { lock (_parserLock) return _parser.MalformedCount; } }

    /// <summary>Messages renvoyés par le serveur (accusé de réception perdu ou en retard), ignorés.</summary>
    public int DuplicateCount { get { lock (_parserLock) return _parser.DuplicateCount; } }

    /// <summary>Heure (UTC) du dernier paquet du jeu reçu, null si aucun depuis l'ouverture.</summary>
    public DateTime? LastPacketUtc
    {
        get
        {
            var ticks = Interlocked.Read(ref _lastPacketTicks);
            return ticks == 0 ? null : new DateTime(ticks, DateTimeKind.Utc);
        }
    }

    /// <summary>Ouvre toutes les interfaces disponibles. Lève une exception si aucune ne l'est (Npcap absent…).</summary>
    public void Start()
    {
        lock (_devicesLock) Open(() => CaptureDeviceList.Instance);
    }

    /// <summary>
    /// Ferme puis rouvre toutes les interfaces, avec une liste relue (celle en cache est périmée) : après une veille
    /// ou une reconnexion, la carte réseau a été recréée et les anciennes interfaces ne reçoivent plus rien.
    /// </summary>
    public void Restart()
    {
        lock (_devicesLock)
        {
            CloseAll();
            Open(CaptureDeviceList.New);
        }
    }

    private void Open(Func<CaptureDeviceList> list)
    {
        CaptureDeviceList devices;
        try
        {
            devices = list();
        }
        catch (Exception ex) when (ex is DllNotFoundException or PcapException or TypeInitializationException)
        {
            throw new InvalidOperationException("Npcap introuvable : installez-le depuis https://npcap.com (mode compatible WinPcap).", ex);
        }

        foreach (var device in devices)
        {
            try
            {
                device.OnPacketArrival += OnPacketArrival;
                device.Open(new DeviceConfiguration { Mode = DeviceModes.None, ReadTimeout = 500 });
                device.Filter = Filter;
                device.StartCapture();
                _devices.Add(device);
            }
            catch (Exception ex)
            {
                device.OnPacketArrival -= OnPacketArrival;
                Error?.Invoke(ex); // interface inutilisable (Bluetooth, VPN…) : on passe à la suivante
            }
        }

        if (_devices.Count == 0)
            throw new InvalidOperationException("Aucune interface réseau n'a pu être ouverte pour la capture.");
    }

    private void OnPacketArrival(object sender, PacketCapture capture)
    {
        try
        {
            var raw = capture.GetPacket();
            var packet = Packet.ParsePacket(raw.LinkLayerType, raw.Data);
            var udp = packet.Extract<UdpPacket>();
            if (udp?.PayloadData is not { Length: > 0 } payload) return;
            Interlocked.Exchange(ref _lastPacketTicks, DateTime.UtcNow.Ticks);

            // Sens du paquet : les numéros de séquence fiables (renvois ignorés) sont propres à chaque sens.
            var stream = (udp.SourcePort << 16) | udp.DestinationPort;
            // Plusieurs interfaces peuvent appeler en parallèle : le parseur (fragments) n'est pas thread-safe.
            lock (_parserLock) _parser.ReceivePacket(payload, stream);
        }
        catch (Exception ex)
        {
            Error?.Invoke(ex);
        }
    }

    private void CloseAll()
    {
        foreach (var device in _devices)
        {
            try
            {
                device.StopCapture();
                device.Close();
            }
            catch
            {
                // fermeture au mieux (interface disparue pendant la veille…)
            }
            device.OnPacketArrival -= OnPacketArrival;
        }
        _devices.Clear();
    }

    public void Dispose()
    {
        lock (_devicesLock) CloseAll();
    }
}
