using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using DevCraft.Core.ServiceControl;

namespace DevCraft.Core.Secrets;

/// <summary>Secrets kept in the operator's OS keychain (WI-16). Values never appear on a command line.</summary>
public interface ISecretStore
{
    string? Get(string name);

    void Set(string name, string value);

    void Delete(string name);
}

public sealed class SecretStoreException(string message) : Exception(message);

/// <summary>Runs a keychain tool, writing <c>standardInput</c> to it when given.</summary>
public interface ISecretProcess
{
    CommandResult Run(string fileName, IReadOnlyList<string> arguments, string? standardInput = null);
}

public sealed class SecretProcess : ISecretProcess
{
    public CommandResult Run(string fileName, IReadOnlyList<string> arguments, string? standardInput = null)
    {
        var info = new ProcessStartInfo(fileName)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        try
        {
            using var process = Process.Start(info)!;
            if (standardInput is not null)
            {
                process.StandardInput.Write(standardInput);
            }

            process.StandardInput.Close();
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(TimeSpan.FromSeconds(30)))
            {
                process.Kill(entireProcessTree: true);
                return new CommandResult(124, $"{fileName} timed out.");
            }

            return new CommandResult(process.ExitCode, output.Result + error.Result);
        }
        catch (Win32Exception exception)
        {
            return new CommandResult(127, $"{fileName}: {exception.Message}");
        }
    }
}

internal static partial class SecretRules
{
    public const string Service = "DevCraft";

    public static void CheckName(string name)
    {
        if (!Name().IsMatch(name))
        {
            throw new SecretStoreException($"'{name}' is not a valid secret name.");
        }
    }

    /// <summary>
    /// The longest value a store accepts. Windows Credential Manager holds 2,560 bytes and values are written as UTF-16,
    /// so 1,280 characters is the limit common to every store (Research T4, D2).
    /// </summary>
    public const int MaxValueLength = 1280;

    /// <summary>
    /// Trello keys and tokens and Manager refresh tokens use the URL-safe set <c>A-Za-z0-9._~-</c>, none of which needs
    /// quoting on a <c>security -i</c> line; anything else is refused before reaching a tool.
    /// </summary>
    public static void CheckValue(string value)
    {
        if (value.Length > MaxValueLength || !Value().IsMatch(value))
        {
            throw new SecretStoreException(
                $"A secret must be 1 to {MaxValueLength} characters of letters, digits, '.', '_', '~' or '-'.");
        }
    }

    [GeneratedRegex(@"^[a-z0-9][a-z0-9.-]{0,63}\z")]
    private static partial Regex Name();

    [GeneratedRegex(@"^[A-Za-z0-9._~-]+\z")]
    private static partial Regex Value();
}

/// <summary>macOS Keychain through <c>/usr/bin/security</c>; writes go through <c>security -i</c> on standard input.</summary>
public sealed class MacKeychainSecretStore : ISecretStore
{
    private const string Tool = "/usr/bin/security";
    private const int NotFound = 44;

    /// <summary><c>security -i</c> reads lines into a 4,096-character buffer and runs anything past it as a new command.</summary>
    internal const int MaxCommandLine = 4096;

    private readonly ISecretProcess _process;
    private readonly Action<string> _checkValue;

    public MacKeychainSecretStore(ISecretProcess process)
        : this(process, SecretRules.CheckValue)
    {
    }

    /// <summary>Tests relax the value rule to reach the command-line limit, which the rule alone never lets a value reach.</summary>
    internal MacKeychainSecretStore(ISecretProcess process, Action<string> checkValue)
    {
        _process = process;
        _checkValue = checkValue;
    }

    public string? Get(string name)
    {
        SecretRules.CheckName(name);
        var result = _process.Run(Tool, ["find-generic-password", "-s", SecretRules.Service, "-a", name, "-w"]);
        return result.ExitCode switch
        {
            0 => result.Output.Trim(),
            NotFound => null,
            _ => throw new SecretStoreException($"The macOS Keychain could not be read: {result.Output.Trim()}"),
        };
    }

    public void Set(string name, string value)
    {
        SecretRules.CheckName(name);
        _checkValue(value);
        var line = $"add-generic-password -U -s {SecretRules.Service} -a {name} -w {value}\n";
        if (line.Length >= MaxCommandLine)
        {
            throw new SecretStoreException(
                $"The secret '{name}' is too long for the macOS Keychain tool: its command line would reach {MaxCommandLine} characters.");
        }

        var result = _process.Run(Tool, ["-i"], line);
        if (result.ExitCode != 0)
        {
            throw new SecretStoreException($"The macOS Keychain could not be written: {result.Output.Trim()}");
        }
    }

    public void Delete(string name)
    {
        SecretRules.CheckName(name);
        var result = _process.Run(Tool, ["delete-generic-password", "-s", SecretRules.Service, "-a", name]);
        if (result.ExitCode is not 0 and not NotFound)
        {
            throw new SecretStoreException($"The macOS Keychain item could not be removed: {result.Output.Trim()}");
        }
    }
}

/// <summary>The Linux Secret Service through <c>secret-tool</c> (package <c>libsecret-tools</c>).</summary>
public sealed class LinuxSecretToolStore(ISecretProcess process) : ISecretStore
{
    private const string Tool = "secret-tool";

    public string? Get(string name)
    {
        SecretRules.CheckName(name);
        var result = process.Run(Tool, ["lookup", "service", SecretRules.Service, "account", name]);
        Check(result, "read", allowFailure: true);
        var value = result.Output.Trim();
        return result.ExitCode == 0 && value.Length > 0 ? value : null;
    }

    public void Set(string name, string value)
    {
        SecretRules.CheckName(name);
        SecretRules.CheckValue(value);
        var result = process.Run(Tool, ["store", $"--label={SecretRules.Service} {name}", "service", SecretRules.Service, "account", name], value);
        Check(result, "written", allowFailure: false);
    }

    public void Delete(string name)
    {
        SecretRules.CheckName(name);
        Check(process.Run(Tool, ["clear", "service", SecretRules.Service, "account", name]), "cleared", allowFailure: true);
    }

    private static void Check(CommandResult result, string verb, bool allowFailure)
    {
        if (result.ExitCode == 127)
        {
            throw new SecretStoreException("secret-tool was not found. Install it with: sudo apt install libsecret-tools");
        }

        if (result.ExitCode != 0 && !allowFailure)
        {
            throw new SecretStoreException($"The Secret Service could not be {verb}: {result.Output.Trim()}");
        }
    }
}

/// <summary>Windows Credential Manager (generic credentials named <c>DevCraft:&lt;name&gt;</c>).</summary>
public sealed class WindowsCredentialStore : ISecretStore
{
    private const int GenericType = 1;
    private const int PersistLocalMachine = 2;
    private const int ErrorNotFound = 1168;

    public string? Get(string name)
    {
        SecretRules.CheckName(name);
        if (!NativeMethods.CredRead(Target(name), GenericType, 0, out var pointer))
        {
            var error = Marshal.GetLastWin32Error();
            return error == ErrorNotFound ? null : throw new SecretStoreException($"Credential Manager could not be read (error {error}).");
        }

        try
        {
            var credential = Marshal.PtrToStructure<NativeMethods.Credential>(pointer);
            return credential.CredentialBlobSize == 0
                ? null
                : Marshal.PtrToStringUni(credential.CredentialBlob, credential.CredentialBlobSize / 2);
        }
        finally
        {
            NativeMethods.CredFree(pointer);
        }
    }

    public void Set(string name, string value)
    {
        SecretRules.CheckName(name);
        SecretRules.CheckValue(value);
        var bytes = Encoding.Unicode.GetBytes(value);
        var blob = Marshal.AllocHGlobal(bytes.Length);
        try
        {
            Marshal.Copy(bytes, 0, blob, bytes.Length);
            var credential = new NativeMethods.Credential
            {
                Type = GenericType,
                TargetName = Target(name),
                CredentialBlobSize = bytes.Length,
                CredentialBlob = blob,
                Persist = PersistLocalMachine,
                UserName = Environment.UserName,
            };
            if (!NativeMethods.CredWrite(ref credential, 0))
            {
                throw new SecretStoreException($"Credential Manager could not be written (error {Marshal.GetLastWin32Error()}).");
            }
        }
        finally
        {
            Marshal.FreeHGlobal(blob);
        }
    }

    public void Delete(string name)
    {
        SecretRules.CheckName(name);
        if (!NativeMethods.CredDelete(Target(name), GenericType, 0) && Marshal.GetLastWin32Error() != ErrorNotFound)
        {
            throw new SecretStoreException($"Credential Manager item could not be removed (error {Marshal.GetLastWin32Error()}).");
        }
    }

    private static string Target(string name) => $"{SecretRules.Service}:{name}";

    private static class NativeMethods
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct Credential
        {
            public int Flags;
            public int Type;
            public string TargetName;
            public string? Comment;
            public long LastWritten;
            public int CredentialBlobSize;
            public IntPtr CredentialBlob;
            public int Persist;
            public int AttributeCount;
            public IntPtr Attributes;
            public string? TargetAlias;
            public string? UserName;
        }

        [DllImport("advapi32.dll", EntryPoint = "CredReadW", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool CredRead(string target, int type, int flags, out IntPtr credential);

        [DllImport("advapi32.dll", EntryPoint = "CredWriteW", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool CredWrite(ref Credential credential, int flags);

        [DllImport("advapi32.dll", EntryPoint = "CredDeleteW", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool CredDelete(string target, int type, int flags);

        [DllImport("advapi32.dll")]
        public static extern void CredFree(IntPtr buffer);
    }
}

public static class SecretStores
{
    /// <summary>The OS keychain for this platform.</summary>
    public static ISecretStore ForCurrentPlatform() =>
        OperatingSystem.IsWindows() ? new WindowsCredentialStore()
        : OperatingSystem.IsMacOS() ? new MacKeychainSecretStore(new SecretProcess())
        : new LinuxSecretToolStore(new SecretProcess());
}
