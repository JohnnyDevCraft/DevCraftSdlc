namespace DevCraft.Cli.Settings;

/// <summary>How a setting is shown as text on the form and read back into JSON.</summary>
public enum SettingsFieldKind
{
    Text,
    Integer,

    /// <summary>A JSON string array shown comma separated.</summary>
    List,

    /// <summary>A JSON string map shown as <c>key=value; key=value</c>.</summary>
    Map,

    /// <summary>One of a fixed set of strings.</summary>
    Choice,

    /// <summary>A JSON boolean shown as yes or no.</summary>
    YesNo,

    /// <summary>A connection string whose password is masked on display.</summary>
    ConnectionString,
}
