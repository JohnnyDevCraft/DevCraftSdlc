using DevCraft.Core.Automation;
using Microsoft.Extensions.DependencyInjection;

namespace DevCraft.Service.Tests;

/// <summary>A service whose agent launches are recorded, never started, so summarize runs can be driven by their callbacks (AN-23).</summary>
public sealed class RecordingLauncherServiceFactory : ServiceFactory
{
    // The base factory already records launches; this type stays for the tests that name it.
}
