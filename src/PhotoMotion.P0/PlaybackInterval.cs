namespace PhotoMotion.P0;

internal readonly record struct PlaybackInterval(int Seconds, bool UseMinutes = false)
{
    public const int DefaultSeconds = 4;
    public const int MinimumSeconds = 1;
    public const int MaximumSeconds = 24 * 60 * 60;

    public static bool IsValid(int seconds) => seconds is >= MinimumSeconds and <= MaximumSeconds;

    public decimal Amount => UseMinutes ? Math.Round(Seconds / 60m, 3) : Seconds;

    public static PlaybackInterval FromAmount(decimal amount, bool minutes) =>
        new((int)Math.Clamp(Math.Round(minutes ? amount * 60 : amount, MidpointRounding.AwayFromZero),
            MinimumSeconds, MaximumSeconds), minutes);
}
