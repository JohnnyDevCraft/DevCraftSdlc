namespace DevCraft.Service;

/// <summary>Asks whether another program already listens on the API port, before the service touches its database (WI-160 R15).</summary>
public interface IApiPortCheck
{
    bool IsHeld(int port);
}
