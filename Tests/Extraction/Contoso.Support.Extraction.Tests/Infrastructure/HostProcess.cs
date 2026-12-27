using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace Contoso.Support.Extraction.Tests.Infrastructure;

/// <summary>
/// One host of the application as a real process, started from its build output and configured with
/// environment variables, the way a container would be.
/// </summary>
internal sealed class HostProcess : IAsyncDisposable
{
    private const int KeptLogLines = 200;

    private readonly string _name;

    private readonly Version _httpVersion;

    private readonly Process _process;

    private readonly ConcurrentQueue<string> _log = new();

    private HostProcess(string name, Uri address, Version httpVersion, ProcessStartInfo start)
    {
        _name = name;
        Address = address;
        _httpVersion = httpVersion;
        _process = new Process { StartInfo = start };
        _process.OutputDataReceived += (_, line) => Keep(line.Data);
        _process.ErrorDataReceived += (_, line) => Keep(line.Data);
    }

    /// <summary>Gets the address the host listens on.</summary>
    public Uri Address { get; }

    /// <summary>Gets a value indicating whether the process is running.</summary>
    public bool IsRunning => !_process.HasExited;

    /// <summary>Gets the process id.</summary>
    public int Id => _process.Id;

    /// <summary>An address on this machine with a port nothing is using.</summary>
    /// <returns>The address.</returns>
    public static Uri FreeAddress()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return new Uri($"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port.ToString(CultureInfo.InvariantCulture)}");
    }

    /// <summary>Starts a host.</summary>
    /// <param name="projectDirectory">The host's project folder, relative to the repository root.</param>
    /// <param name="address">The address to listen on.</param>
    /// <param name="httpVersion">The one HTTP version the host speaks without TLS.</param>
    /// <param name="settings">The host's configuration, in the environment form (<c>Section__Key</c>).</param>
    /// <returns>The started host.</returns>
    public static HostProcess Start(string projectDirectory, Uri address, Version httpVersion, IReadOnlyDictionary<string, string> settings)
    {
        var name = Path.GetFileName(projectDirectory);

        // Tests and hosts are built together, so both sit in bin/<configuration>/<target framework>.
        var testOutput = new DirectoryInfo(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory));
        var output = Path.Combine(RepositoryRoot(), projectDirectory, "bin", testOutput.Parent!.Name, testOutput.Name);
        var assembly = Path.Combine(output, name + ".dll");
        File.Exists(assembly).Should().BeTrue("{0} is built before the tests, to {1}", name, assembly);

        var start = new ProcessStartInfo("dotnet", [assembly])
        {
            WorkingDirectory = output,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        start.Environment["ASPNETCORE_ENVIRONMENT"] = "Testing";
        start.Environment["ASPNETCORE_URLS"] = address.GetLeftPart(UriPartial.Authority);
        foreach (var (key, value) in settings)
        {
            start.Environment[key] = value;
        }

        var host = new HostProcess(name, address, httpVersion, start);
        host._process.Start();
        host._process.BeginOutputReadLine();
        host._process.BeginErrorReadLine();
        return host;
    }

    /// <summary>Waits until a path of the host answers with success.</summary>
    /// <param name="path">The path to ask.</param>
    /// <param name="timeout">How long to wait.</param>
    /// <returns>A task that completes when the host answered.</returns>
    public async Task WaitUntilHealthyAsync(string path, TimeSpan timeout)
    {
        using var client = new HttpClient();
        client.BaseAddress = Address;
        client.Timeout = TimeSpan.FromSeconds(5);
        client.DefaultRequestVersion = _httpVersion;
        client.DefaultVersionPolicy = HttpVersionPolicy.RequestVersionExact;

        var waited = Stopwatch.StartNew();
        string last;
        do
        {
            if (_process.HasExited)
            {
                throw new InvalidOperationException($"{_name} stopped with exit code {_process.ExitCode.ToString(CultureInfo.InvariantCulture)}.{Environment.NewLine}{Log()}");
            }

            try
            {
                using var response = await client.GetAsync(new Uri(path, UriKind.Relative));
                if (response.IsSuccessStatusCode)
                {
                    return;
                }

                last = $"{response.StatusCode}: {await response.Content.ReadAsStringAsync()}";
            }
            catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
            {
                last = exception.Message;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250));
        }
        while (waited.Elapsed < timeout);

        throw new TimeoutException($"{_name} did not answer {path} within {timeout}. Last answer: {last}{Environment.NewLine}{Log()}");
    }

    /// <summary>The last lines the host wrote.</summary>
    /// <returns>The lines.</returns>
    public string Log() => string.Join(Environment.NewLine, _log);

    public async ValueTask DisposeAsync()
    {
        if (!_process.HasExited)
        {
            _process.Kill(entireProcessTree: true);
            await _process.WaitForExitAsync();
        }

        _process.Dispose();
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory.FullName, "Contoso.Support.slnx")))
        {
            directory = directory.Parent ?? throw new InvalidOperationException("The repository root was not found above the test output.");
        }

        return directory.FullName;
    }

    private void Keep(string? line)
    {
        if (line is null)
        {
            return;
        }

        _log.Enqueue(line);
        while (_log.Count > KeptLogLines)
        {
            _log.TryDequeue(out _);
        }
    }
}
