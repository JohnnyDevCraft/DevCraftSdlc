namespace DevCraft.Core.Speech;

/// <summary>The backend for a platform DevCraft cannot speak on.</summary>
public sealed class UnavailableSpeechBackend(string reason) : ISpeechBackend
{
    public string Name => "None";

    public SpeechProbe Probe() => new(SpeechAvailabilityState.Unavailable, reason, "DevCraft Announce supports macOS, Windows and Linux with Speech Dispatcher.");

    public Task<SpeechResult> SpeakAsync(string text, CancellationToken cancellationToken) =>
        Task.FromResult(new SpeechResult(SpeechResultKind.Unavailable, reason));
}
