using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;

namespace FocusDock.Services;

public sealed record NotificationActivationPayload(
    string? Argument,
    Dictionary<string, string> Arguments);

public sealed class SingleInstanceService : IDisposable
{
    private const string ActivateCommand = "ACTIVATE";
    private const string NotifyCommandPrefix = "NOTIFY:";
    private const int MaxActivationRetries = 12;
    private const int MaxPipeLineLength = 4096;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _mutexName;
    private readonly string _pipeName;
    private readonly SecurityIdentifier? _currentUserSid;

    private Mutex? _mutex;
    private bool _hasMutexOwnership;
    private CancellationTokenSource? _listenCts;
    private Task? _listenTask;
    private bool _disposed;

    public SingleInstanceService()
    {
        using var identity = WindowsIdentity.GetCurrent();
        _currentUserSid = identity.User;

        var rawScope = _currentUserSid?.Value ?? $"{Environment.UserDomainName}\\{Environment.UserName}";
        var scopeHash = ComputeScopeHash(rawScope);

        _mutexName = $"Local\\FocusDock.SingleInstance.{scopeHash}";
        _pipeName = $"FocusDock.Activation.{scopeHash}";
    }

    public bool TryAcquireOwnership()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_hasMutexOwnership)
        {
            return true;
        }

        _mutex ??= new Mutex(initiallyOwned: false, _mutexName);

        try
        {
            _hasMutexOwnership = _mutex.WaitOne(0, exitContext: false);
        }
        catch (AbandonedMutexException)
        {
            _hasMutexOwnership = true;
        }

        if (!_hasMutexOwnership)
        {
            _mutex.Dispose();
            _mutex = null;
        }

        return _hasMutexOwnership;
    }

    public void StartListening(
        Action onActivateRequested,
        Action<NotificationActivationPayload>? onNotificationActivated = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(onActivateRequested);

        if (!_hasMutexOwnership)
        {
            throw new InvalidOperationException("Cannot start activation listener without instance ownership.");
        }

        if (_listenTask is not null)
        {
            return;
        }

        _listenCts = new CancellationTokenSource();
        _listenTask = Task.Run(() => ListenLoopAsync(onActivateRequested, onNotificationActivated, _listenCts.Token));
    }

    public async Task<bool> SignalExistingInstanceAsync(
        NotificationActivationPayload? notificationActivation = null,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        var message = notificationActivation is null
            ? ActivateCommand
            : NotifyCommandPrefix + JsonSerializer.Serialize(notificationActivation, JsonOptions);

        for (var attempt = 0; attempt < MaxActivationRetries; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                await using var client = new NamedPipeClientStream(
                    ".",
                    _pipeName,
                    PipeDirection.Out,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

                await client.ConnectAsync(300, cancellationToken);

                await using var writer = new StreamWriter(client, Encoding.UTF8, bufferSize: 512, leaveOpen: true)
                {
                    AutoFlush = true
                };
                await writer.WriteLineAsync(message.AsMemory(), cancellationToken);
                return true;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (TimeoutException)
            {
                // Primary instance may still be initializing its pipe server.
            }
            catch (IOException)
            {
                // Retry while pipe server is starting or recycling.
            }

            if (attempt < MaxActivationRetries - 1)
            {
                await Task.Delay(250, cancellationToken);
            }
        }

        return false;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;

        try
        {
            _listenCts?.Cancel();
        }
        catch
        {
            // Ignore cancellation errors during shutdown.
        }

        try
        {
            _listenTask?.Wait(TimeSpan.FromMilliseconds(250));
        }
        catch
        {
            // Ignore background listener shutdown exceptions.
        }

        _listenCts?.Dispose();
        _listenCts = null;
        _listenTask = null;

        if (_mutex is not null)
        {
            if (_hasMutexOwnership)
            {
                try
                {
                    _mutex.ReleaseMutex();
                }
                catch
                {
                    // Ignore release errors if called off-thread during abnormal teardown.
                }
                _hasMutexOwnership = false;
            }

            _mutex.Dispose();
            _mutex = null;
        }
    }

    private async Task ListenLoopAsync(
        Action onActivateRequested,
        Action<NotificationActivationPayload>? onNotificationActivated,
        CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await using var server = CreateServerPipe();
                await server.WaitForConnectionAsync(cancellationToken);

                using var readCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                readCts.CancelAfter(TimeSpan.FromSeconds(2));

                using var reader = new StreamReader(server, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, bufferSize: 512, leaveOpen: true);
                var command = await reader.ReadLineAsync(readCts.Token);
                if (string.IsNullOrWhiteSpace(command) || command.Length > MaxPipeLineLength)
                {
                    continue;
                }

                var trimmed = command.Trim();
                if (string.Equals(trimmed, ActivateCommand, StringComparison.Ordinal))
                {
                    onActivateRequested();
                }
                else if (trimmed.StartsWith(NotifyCommandPrefix, StringComparison.Ordinal))
                {
                    var json = trimmed[NotifyCommandPrefix.Length..];
                    var payload = JsonSerializer.Deserialize<NotificationActivationPayload>(json, JsonOptions);
                    if (payload is not null)
                    {
                        if (onNotificationActivated is not null)
                        {
                            onNotificationActivated(payload);
                        }
                        else
                        {
                            onActivateRequested();
                        }
                    }
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch
            {
                // Ignore malformed or aborted client connections and continue listening.
            }
        }
    }

    private NamedPipeServerStream CreateServerPipe()
    {
        if (_currentUserSid is not null)
        {
            var pipeSecurity = new PipeSecurity();
            pipeSecurity.AddAccessRule(new PipeAccessRule(
                _currentUserSid,
                PipeAccessRights.FullControl,
                AccessControlType.Allow));

            return NamedPipeServerStreamAcl.Create(
                _pipeName,
                PipeDirection.In,
                maxNumberOfServerInstances: 4,
                PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly,
                inBufferSize: 4096,
                outBufferSize: 0,
                pipeSecurity);
        }

        return new NamedPipeServerStream(
            _pipeName,
            PipeDirection.In,
            maxNumberOfServerInstances: 4,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
    }

    private static string ComputeScopeHash(string value)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(value));
        return Convert.ToHexString(bytes.AsSpan(0, 8));
    }
}
