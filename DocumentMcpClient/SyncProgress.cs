namespace DocumentMcpClient;

/// <summary>
/// Szinkron <see cref="IProgress{T}"/>: a jelentést azonnal, a hívó szálán adja tovább (MCP: Advanced topics, 3. lecke).
/// </summary>
/// <remarks>
/// A beépített <see cref="Progress{T}"/> a jelentést a szinkronizációs környezetre, konzolalkalmazásban a szálkészletre
/// teszi. Így a haladássorok a naplósorokkal és az eszköz eredményével összekeveredhetnének, sőt utánuk is megjelenhetnének.
/// </remarks>
public sealed class SyncProgress<T>(Action<T> report) : IProgress<T>
{
    public void Report(T value) => report(value);
}
