using DevCraft.Core.Api.Contracts;

namespace DevCraft.Core.Speech;

/// <summary>The status and Test Announcement rules behind the thin Announce routes (WI-140 R8.4, R9.2, Analysis A14).</summary>
public static class AnnounceStatus
{
    public const string TestSentence = "This is DevCraft Announce. Speech is working.";

    /// <summary>The current status; while Unavailable the backend is checked again first, so a fix shows without a restart.</summary>
    public static AnnounceStatusResponse Read(SpeechQueue queue, bool enabled)
    {
        var status = queue.Availability.Current.State == SpeechAvailabilityState.Unavailable ? queue.Probe() : queue.Availability.Current;
        return new AnnounceStatusResponse(enabled, status.Backend, status.State.ToString(), status.Reason, status.Guidance, status.LastResult, status.LastError);
    }

    /// <summary>The 409 message: why speech is unavailable and what to do, in one line for every client.</summary>
    public static string UnavailableMessage(AnnounceStatusResponse status) =>
        string.Join(" ", new[] { status.Reason ?? "Speech is not available on this computer.", status.Guidance }.Where(s => !string.IsNullOrWhiteSpace(s)));

    /// <summary>Queues the Test Announcement; false when speech is Unavailable. It works while Announce is off and changes no setting.</summary>
    public static bool Test(SpeechQueue queue, bool enabled, out AnnounceStatusResponse status)
    {
        status = Read(queue, enabled);
        return status.Availability != nameof(SpeechAvailabilityState.Unavailable)
               && queue.Enqueue(new Utterance(TestSentence, IsTest: true));
    }
}
