using DevCraft.Core.Speech;

namespace DevCraft.Core.Tests.Speech;

/// <summary>Availability follows probes and results and never claims audible output (WI-140 R7.4, R7.5).</summary>
public class SpeechAvailabilityTests
{
    // TEST-188
    [Fact]
    public void ExitZero_Verified_FailureBackToDetectedWithLastError()
    {
        var availability = new SpeechAvailability("Fake");
        availability.Probed(SpeechProbe.Detected);
        Assert.Equal(SpeechAvailabilityState.Detected, availability.Current.State);

        availability.Played(SpeechResult.Played);
        Assert.Equal(SpeechAvailabilityState.Verified, availability.Current.State);

        availability.Played(new SpeechResult(SpeechResultKind.Failed, "exit 1"));
        Assert.Equal((SpeechAvailabilityState.Detected, "exit 1"), (availability.Current.State, availability.Current.LastError));
    }

    [Fact]
    public void ConnectFailure_UnavailableWithGuidance_ProbeRecovers()
    {
        var availability = new SpeechAvailability("Fake");
        availability.Played(new SpeechResult(SpeechResultKind.Unavailable, "no daemon", "install it"));
        Assert.Equal((SpeechAvailabilityState.Unavailable, "install it"), (availability.Current.State, availability.Current.Guidance));

        availability.Probed(SpeechProbe.Detected);

        Assert.Equal(SpeechAvailabilityState.Detected, availability.Current.State);
    }

    [Fact]
    public void Canceled_LeavesStateUnchanged()
    {
        var availability = new SpeechAvailability("Fake");
        availability.Played(SpeechResult.Played);
        var changes = 0;
        availability.Changed += _ => changes++;

        availability.Played(SpeechResult.Canceled);

        Assert.Equal((SpeechAvailabilityState.Verified, 0), (availability.Current.State, changes));
    }

    // TEST-189
    [Fact]
    public void WordingNeverClaimsAudible()
    {
        Assert.Equal("The last playback finished without error.", SpeechAvailability.VerifiedText);
        foreach (var text in new[] { SpeechAvailability.VerifiedText, SpeechAvailability.DetectedText })
        {
            Assert.DoesNotContain("heard", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("audible", text, StringComparison.OrdinalIgnoreCase);
        }
    }
}
