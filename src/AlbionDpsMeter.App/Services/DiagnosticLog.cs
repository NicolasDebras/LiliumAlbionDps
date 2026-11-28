using System.IO;
using AlbionDpsMeter.Core.Albion;

namespace AlbionDpsMeter.App.Services;

/// <summary>
/// Écrit chaque événement Albion reçu (code + paramètres) dans diagnostic.log.
/// Sert à retrouver les codes après un patch du jeu : taper un mannequin et chercher les valeurs de dégâts.
/// </summary>
public sealed class DiagnosticLog : IDisposable
{
    private readonly object _lock = new();
    private StreamWriter? _writer;

    public bool Enabled
    {
        get { lock (_lock) return _writer is not null; }
        set
        {
            lock (_lock)
            {
                if (value && _writer is null)
                    _writer = new StreamWriter(AppPaths.Diagnostic, append: false) { AutoFlush = true };
                else if (!value && _writer is not null)
                {
                    _writer.Dispose();
                    _writer = null;
                }
            }
        }
    }

    public void Write(int code, IReadOnlyDictionary<byte, object?> parameters)
    {
        lock (_lock)
        {
            _writer?.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {EventDump.Format(code, parameters)}");
        }
    }

    public void Dispose() => Enabled = false;
}
