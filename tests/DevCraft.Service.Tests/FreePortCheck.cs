namespace DevCraft.Service.Tests;

/// <summary>Always reports the API port as free: the in-memory test server never binds it.</summary>
internal sealed class FreePortCheck : IApiPortCheck
{
    public bool IsHeld(int port) => false;
}
