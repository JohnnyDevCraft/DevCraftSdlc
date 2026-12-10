namespace DevCraft.Core.Speech;

/// <summary>
/// Tracks availability from probes and playback results (WI-140 R7.4, R7.5): exit 0 → Verified; a failure → Detected with
/// the last error; a connect failure → Unavailable with guidance. Its wording says only what DevCraft can know: that the
/// last playback finished without error, never that it was heard. Thread-safe.
/// </summary>
public sealed class SpeechAvailability(string backend)
{
    public const string VerifiedText = "The last playback finished without error.";

    public const string DetectedText = "Speech was found, but no playback has finished yet.";

    private readonly object _gate = new();
    private SpeechStatus _status = new(backend, SpeechAvailabilityState.Unavailable, "Not checked yet.", null, null, null);

    public event Action<SpeechStatus>? Changed;

    public SpeechStatus Current
    {
        get
        {
            lock (_gate)
            {
                return _status;
            }
        }
    }

    public void Probed(SpeechProbe probe) => Update(current => probe.State == SpeechAvailabilityState.Unavailable
        ? current with { State = SpeechAvailabilityState.Unavailable, Reason = probe.Reason, Guidance = probe.Guidance, LastResult = null }
        : current.State == SpeechAvailabilityState.Verified
            ? current
            : current with { State = SpeechAvailabilityState.Detected, Reason = null, Guidance = null, LastResult = DetectedText });

    public void Played(SpeechResult result) => Update(current => result.Kind switch
    {
        SpeechResultKind.Played => current with { State = SpeechAvailabilityState.Verified, Reason = null, Guidance = null, LastResult = VerifiedText, LastError = null },
        SpeechResultKind.Unavailable => current with { State = SpeechAvailabilityState.Unavailable, Reason = result.Error, Guidance = result.Guidance, LastResult = null, LastError = result.Error },
        SpeechResultKind.Failed or SpeechResultKind.TimedOut => current with
        {
            State = SpeechAvailabilityState.Detected,
            Reason = null,
            Guidance = null,
            LastResult = "The last playback failed.",
            LastError = result.Error,
        },
        _ => current,
    });

    private void Update(Func<SpeechStatus, SpeechStatus> change)
    {
        SpeechStatus next;
        lock (_gate)
        {
            next = change(_status);
            if (next == _status)
            {
                return;
            }

            _status = next;
        }

        Changed?.Invoke(next);
    }
}
