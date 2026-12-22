using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using DevCraft.Core.Automation;
using DevCraft.Core.Configuration;
using DevCraft.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Service.Tests.Processes;

/// <summary>
/// The real service as its own process (WI-160 TASK-004): a copy of the built service, named <c>devcraft-service</c>, in a
/// temporary install folder with its own settings, data, profile and free port. It never touches the operator's service,
/// port 5517 or <c>~/.DevCraft</c>, and disposing it ends everything it started.
/// </summary>
internal sealed class ServiceProcess : IDisposable
{
    public static readonly string ExecutableName = OperatingSystem.IsWindows() ? "devcraft-service.exe" : "devcraft-service";

    private static readonly IProcessTable Table = SessionPlatform.ProcessTable();

    private readonly List<Process> _started = [];
    private readonly StringBuilder _error = new();
    private Process? _service;

    public ServiceProcess()
    {
        Root = Path.Combine(Path.GetTempPath(), "devcraft-process-" + Guid.NewGuid().ToString("N"));
        InstallFolder = Path.Combine(Root, "install");
        DataFolder = Path.Combine(Root, "data");
        Port = FreePort();
        CopyService(InstallFolder);
        Directory.CreateDirectory(Path.Combine(Root, "profile", ".DevCraft"));
        var config = new AppConfig { DataFolder = DataFolder };
        config.Api.Port = Port;
        AppConfigStore.Save(AppConfigPath, config);
    }

    public string Root { get; }

    public string InstallFolder { get; }

    public string DataFolder { get; }

    public int Port { get; }

    public string AppConfigPath => Path.Combine(InstallFolder, AppConfigStore.FileName);

    public string Executable => Path.Combine(InstallFolder, ExecutableName);

    public string DatabaseFile => Path.Combine(DataFolder, "devcraft.db");

    public int Pid => _service!.Id;

    public bool HasExited => _service!.HasExited;

    public int ExitCode => _service!.ExitCode;

    /// <summary>Everything the service wrote to stderr; complete once it has exited.</summary>
    public string Error
    {
        get
        {
            lock (_error)
            {
                return _error.ToString();
            }
        }
    }

    /// <summary>A port nothing listens on at this moment, on IPv4 or IPv6 loopback.</summary>
    public static int FreePort()
    {
        while (true)
        {
            using var listener = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            listener.Bind(new IPEndPoint(IPAddress.Loopback, 0));
            var port = ((IPEndPoint)listener.LocalEndPoint!).Port;
            if (!Socket.OSSupportsIPv6)
            {
                return port;
            }

            try
            {
                using var second = new Socket(AddressFamily.InterNetworkV6, SocketType.Stream, ProtocolType.Tcp);
                second.Bind(new IPEndPoint(IPAddress.IPv6Loopback, port));
                return port;
            }
            catch (SocketException exception) when (exception.SocketErrorCode != SocketError.AddressAlreadyInUse)
            {
                return port;
            }
            catch (SocketException)
            {
            }
        }
    }

    public void Start()
    {
        lock (_error)
        {
            _error.Clear();
        }

        _service = Launch();
        _service.ErrorDataReceived += (_, line) =>
        {
            if (line.Data is not null)
            {
                lock (_error)
                {
                    _error.AppendLine(line.Data);
                }
            }
        };
        _service.BeginErrorReadLine();
        _service.BeginOutputReadLine();
    }

    /// <summary>Another process from the same executable, for example an <c>mcp</c> server; its input stays open.</summary>
    public Process Launch(params string[] arguments) => LaunchWith(AppConfigPath, arguments);

    /// <summary>A service from this executable that has its own settings, data and port, so it can run beside another one.</summary>
    public Process LaunchSecond()
    {
        var config = new AppConfig { DataFolder = Path.Combine(Root, "second") };
        config.Api.Port = FreePort();
        Directory.CreateDirectory(config.DataFolder);
        var path = Path.Combine(config.DataFolder, AppConfigStore.FileName);
        AppConfigStore.Save(path, config);
        return LaunchWith(path);
    }

    /// <summary>What keeps a service of this folder away from the operator's profile, sessions and settings.</summary>
    public IReadOnlyDictionary<string, string> Isolation(string appConfig) => new Dictionary<string, string>
    {
        ["DEVCRAFT_APPCONFIG"] = appConfig,
        ["DEVCRAFT_PROFILE_HOME"] = Path.Combine(Root, "profile"),
        ["DEVCRAFT_DISABLE_LOOP"] = "1",
        ["DEVCRAFT_DISABLE_CLIENT_LAUNCH"] = "1",
        // The copied build finds the runtime the tests run on, wherever it is installed.
        ["DOTNET_ROOT"] = Path.GetFullPath(Path.Combine(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..")),
    };

    private Process LaunchWith(string appConfig, params string[] arguments)
    {
        var info = new ProcessStartInfo(Executable)
        {
            WorkingDirectory = InstallFolder,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        foreach (var (name, value) in Isolation(appConfig))
        {
            info.Environment[name] = value;
        }

        var process = Process.Start(info)!;
        _started.Add(process);
        return process;
    }

    /// <summary>An <c>mcp</c> server that has answered a request, so its start is over; its input stays open.</summary>
    public async Task<Process> LaunchMcpAsync(params string[] arguments)
    {
        var process = Launch(["mcp", .. arguments]);
        await process.StandardInput.WriteLineAsync("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\"}");
        await process.StandardInput.FlushAsync();
        var answer = await process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(30));
        Assert.False(string.IsNullOrEmpty(answer), "The mcp server did not answer.");
        return process;
    }

    public async Task WaitForHealthAsync()
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < deadline)
        {
            Assert.False(HasExited, $"The service exited before it was healthy: {Error}");
            try
            {
                using var response = await client.GetAsync($"http://127.0.0.1:{Port}/api/health");
                if (response.IsSuccessStatusCode)
                {
                    return;
                }
            }
            catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
            {
            }

            await Task.Delay(100);
        }

        Assert.Fail($"The service was not healthy within 30 seconds: {Error}");
    }

    public async Task StartHealthyAsync()
    {
        Start();
        await WaitForHealthAsync();
    }

    public HttpClient Client()
    {
        var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{Port}"), Timeout = TimeSpan.FromMinutes(2) };
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", File.ReadAllText(Path.Combine(DataFolder, "api-token")).Trim());
        return client;
    }

    /// <summary>Asks for a normal stop, as the service manager does: SIGTERM, or the API on Windows.</summary>
    public async Task RequestStopAsync()
    {
        if (OperatingSystem.IsWindows())
        {
            using var client = Client();
            using var response = await client.PostAsync("/api/service/stop", null);
            response.EnsureSuccessStatusCode();
            return;
        }

        Assert.True(Table.Signal(Pid, UnixSignals.Terminate));
    }

    /// <summary>
    /// The time until the service exited, or null when it was still running after <paramref name="limit"/>. Only the process
    /// counts: on Windows a program it started inherits its output, and would keep a wait for the end of that output going.
    /// </summary>
    public async Task<TimeSpan?> WaitForExitAsync(TimeSpan limit)
    {
        var watch = Stopwatch.StartNew();
        while (!_service!.HasExited)
        {
            if (watch.Elapsed > limit)
            {
                return null;
            }

            await Task.Delay(50);
        }

        var took = watch.Elapsed;
        try
        {
            // The last lines of stderr arrive a moment after the exit.
            await _service.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(2));
        }
        catch (TimeoutException)
        {
        }

        return took;
    }

    /// <summary>Fails when anything still listens on the service's port.</summary>
    public void AssertPortFree()
    {
        using var listener = new TcpListener(IPAddress.Loopback, Port);
        listener.Start();
    }

    /// <summary>The service's database, for seeding before a start and reading after a stop.</summary>
    public void WithDb(Action<DevCraftDbContext> action)
    {
        Directory.CreateDirectory(DataFolder);
        var options = new DbContextOptionsBuilder<DevCraftDbContext>();
        DatabaseInitializer.Configure(options, new AppConfig(), DataFolder);
        using (var db = new DevCraftDbContext(options.Options))
        {
            DatabaseInitializer.Initialize(db);
            action(db);
        }

        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
    }

    public void Dispose()
    {
        foreach (var process in _started)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill();
                    process.WaitForExit(5000);
                }
            }
            catch (InvalidOperationException)
            {
            }

            process.Dispose();
        }

        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>The service build beside the tests, without the tests' own files; the apphost gets the installed name.</summary>
    private static void CopyService(string target)
    {
        var source = AppContext.BaseDirectory;
        Directory.CreateDirectory(target);
        var apphost = OperatingSystem.IsWindows() ? "DevCraft.Service.exe" : "DevCraft.Service";
        foreach (var file in Directory.EnumerateFiles(source))
        {
            var name = Path.GetFileName(file);
            if (!name.Contains(".Tests", StringComparison.Ordinal) && !name.StartsWith("xunit", StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(file, Path.Combine(target, name == apphost ? ExecutableName : name));
            }
        }

        CopyFolder(Path.Combine(source, "runtimes"), Path.Combine(target, "runtimes"));
    }

    private static void CopyFolder(string source, string target)
    {
        if (!Directory.Exists(source))
        {
            return;
        }

        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var copy = Path.Combine(target, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy);
        }
    }
}
