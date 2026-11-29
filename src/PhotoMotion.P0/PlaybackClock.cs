namespace PhotoMotion.P0;

internal sealed class PlaybackClock
{
    private long pausedAt;
    private long excluded;
    public bool IsPaused { get; private set; }

    public void SetPaused(bool value, long timestamp)
    {
        if (value == IsPaused)
            return;
        if (value)
            pausedAt = timestamp;
        else
            excluded += timestamp - pausedAt;
        IsPaused = value;
    }

    public long Read(long timestamp) => (IsPaused ? pausedAt : timestamp) - excluded;
}
