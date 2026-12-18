#nullable enable
using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UniCli.Protocol;
using UniCli.Server.Editor.Dialogs;

namespace UniCli.Server.Editor
{
    /// <summary>
    /// UniCli Server (pure C# implementation)
    /// Unity-independent server logic
    /// </summary>
    public sealed class UniCliServer : IDisposable
    {
        private readonly string _pipeName;
        private CommandDispatcher _dispatcher;
        private readonly ConcurrentQueue<(CommandRequest request, CancellationToken cancellationToken, Action<CommandResponse> callback)> _commandQueue;
        private readonly CancellationTokenSource _cts;
        private readonly Action<string> _logger;
        private readonly Action<string> _errorLogger;
        private readonly Task _serverLoop;
        private Task? _currentCommand;
        private CancellationTokenSource? _currentCommandCts;
        private readonly ModalDialogTracker _dialogs;
        private OnceReply? _currentReply;

        private readonly object _pipeServerLock = new();
        private PipeServer? _currentPipeServer;

        public string? CurrentCommandName { get; private set; }
        public DateTime? CurrentCommandStartTime { get; private set; }
        public string[] QueuedCommandNames => _commandQueue.ToArray().Select(item => item.request.command).ToArray();

        public UniCliServer(
            string pipeName,
            CommandDispatcher dispatcher,
            Action<string> logger,
            Action<string> errorLogger,
            ModalDialogTracker? dialogs = null)
        {
            _pipeName = pipeName ?? throw new ArgumentNullException(nameof(pipeName));
            _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _errorLogger = errorLogger ?? throw new ArgumentNullException(nameof(errorLogger));

            _dialogs = dialogs ?? ModalDialogTracker.Shared;
            _dialogs.DialogOpened += OnDialogOpened;

            _commandQueue = new ConcurrentQueue<(CommandRequest, CancellationToken, Action<CommandResponse>)>();
            _cts = new CancellationTokenSource();

            _serverLoop = Task.Run(
                async () => await RunServerLoopAsync(_cts.Token),
                _cts.Token);
        }

        private void Stop()
        {
            _cts.Cancel();
            _currentCommandCts?.Cancel();

            // Directly dispose the PipeServer to ensure all ThreadPool tasks are stopped
            // before domain reload proceeds. This is critical because the indirect disposal
            // via the using block in RunServerLoopAsync may not complete in time.
            PipeServer? pipeServer;
            lock (_pipeServerLock)
            {
                pipeServer = _currentPipeServer;
                _currentPipeServer = null;
            }
            pipeServer?.Dispose();

            try
            {
                var tasks = _currentCommand is { IsCompleted: false }
                    ? new[] { _serverLoop, _currentCommand }
                    : new[] { _serverLoop };
                Task.WaitAll(tasks, TimeSpan.FromMilliseconds(500));
            }
            catch (AggregateException)
            {
                // Expected during shutdown (OperationCanceledException etc.)
            }
        }

        public void ReplaceDispatcher(CommandDispatcher dispatcher)
        {
            _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        }

        public void ProcessCommands()
        {
            if (_currentCommand is { IsCompleted: false })
                return;

            _currentCommandCts?.Dispose();
            _currentCommandCts = null;
            _currentCommand = null;

            if (_commandQueue.TryDequeue(out var item))
            {
                var (request, cancellationToken, callback) = item;
                var commandCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _cts.Token);
                _currentCommandCts = commandCts;
                CurrentCommandName = request.command;
                CurrentCommandStartTime = DateTime.UtcNow;
                // Set before dispatching: a handler that opens a dialog synchronously raises
                // DialogOpened before ProcessCommandAsync returns.
                var reply = new OnceReply(callback);
                _currentReply = reply;
                _currentCommand = ProcessCommandAsync(request, commandCts.Token, reply);
            }
        }

        private async Task RunServerLoopAsync(CancellationToken cancellationToken)
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    var pipeServer = new PipeServer(
                        _pipeName,
                        OnCommandReceived);

                    lock (_pipeServerLock)
                        _currentPipeServer = pipeServer;

                    try
                    {
                        await pipeServer.WaitForShutdownAsync(cancellationToken);
                    }
                    finally
                    {
                        lock (_pipeServerLock)
                        {
                            if (_currentPipeServer == pipeServer)
                                _currentPipeServer = null;
                        }
                        pipeServer.Dispose();
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _errorLogger($"[UniCli] Server error: {ex.Message}");
                }

                try
                {
                    if (!cancellationToken.IsCancellationRequested)
                        await Task.Delay(2000, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        private void OnCommandReceived(CommandRequest request, CancellationToken cancellationToken, Action<CommandResponse> callback)
        {
            if (_dialogs.TryGetBlocking(out var dialogs, out var statusSnapshot))
            {
                callback(RespondWhileBlocked(request, dialogs, statusSnapshot));
                return;
            }

            if (_currentCommand is { IsCompleted: false } || !_commandQueue.IsEmpty)
            {
                var busyCommand = CurrentCommandName ?? "unknown";
                callback(new CommandResponse
                {
                    success = false,
                    message = $"Server is busy executing '{busyCommand}'. Please retry after the current command completes.",
                    data = ""
                });
                return;
            }

            _commandQueue.Enqueue((request, cancellationToken, callback));
        }

        private static CommandResponse RespondWhileBlocked(CommandRequest request, OpenDialogInfo[] dialogs, StatusSnapshot? statusSnapshot)
        {
            var described = ModalDialogTracker.DescribeAll(dialogs);
            if (request.command == "Editor.Status" && statusSnapshot != null)
            {
                var message = $"Editor is blocked by a modal dialog: {described}. Status was captured when it opened.";
                return request.format == "text"
                    ? CommandDispatcher.MakeResponse(true, message, statusSnapshot.Text, "text")
                    : CommandDispatcher.MakeResponse(true, message, statusSnapshot.Json);
            }

            return CommandDispatcher.MakeResponse(false,
                $"Editor is blocked by a modal dialog: {described}. " +
                "It can't be answered over the CLI; close it in the Editor and retry.");
        }

        private void OnDialogOpened(OpenDialogInfo dialog)
        {
            var reply = _currentReply;
            if (reply == null || reply.IsSent)
                return;

            var command = CurrentCommandName ?? "unknown";
            if (!reply.TrySend(CommandDispatcher.MakeResponse(false,
                    $"Command '{command}' opened a modal dialog and is waiting for user input: " +
                    $"{ModalDialogTracker.Describe(dialog)}. It can't be answered over the CLI; close it in the Editor. " +
                    "The command finishes after the dialog closes, but its result won't be sent.")))
                return;

            _logger($"[UniCli] Command '{command}' opened a modal dialog; replied with an error and will drop its result");
        }

        private async Task ProcessCommandAsync(CommandRequest request, CancellationToken cancellationToken, OnceReply reply)
        {
            Action<CommandResponse> callback = response =>
            {
                if (!reply.TrySend(response))
                    _logger($"[UniCli] Dropped the result of '{request.command}' (already answered because of a modal dialog): {response.message}");
            };

            try
            {
                var response = await _dispatcher.DispatchAsync(request, cancellationToken);
                callback(response);
            }
            catch (OperationCanceledException) when (_cts.IsCancellationRequested)
            {
                // The server is stopping for a domain reload. Writing a response here would race
                // the pipe closing; when it wins, the client takes "cancelled" as the final result
                // instead of reconnecting and resending, so handlers that resume after the reload
                // (e.g. TestRunner.RunPlayMode) never get the chance to answer.
                _logger($"[UniCli] Command '{request.command}' interrupted by server shutdown; the client will retry");
            }
            catch (OperationCanceledException)
            {
                _logger($"[UniCli] Command '{request.command}' cancelled (client disconnected)");
                callback(new CommandResponse
                {
                    success = false,
                    message = "Command cancelled: client disconnected",
                    data = ""
                });
            }
            catch (Exception ex)
            {
                _errorLogger($"[UniCli] Command processing error: {ex.Message}");
                callback(new CommandResponse
                {
                    success = false,
                    message = $"Internal error: {ex.Message}",
                    data = ""
                });
            }
            finally
            {
                CurrentCommandName = null;
                CurrentCommandStartTime = null;
                if (_currentReply == reply)
                    _currentReply = null;
            }
        }

        public void Dispose()
        {
            _dialogs.DialogOpened -= OnDialogOpened;
            Stop();
            _cts.Dispose();
        }
    }

    /// <summary>
    /// Delivers at most one response, so the client can be told about a modal dialog
    /// while the command it opened is still blocked inside it.
    /// </summary>
    internal sealed class OnceReply
    {
        private readonly Action<CommandResponse> _callback;
        private int _sent;

        public OnceReply(Action<CommandResponse> callback)
        {
            _callback = callback ?? throw new ArgumentNullException(nameof(callback));
        }

        public bool IsSent => Volatile.Read(ref _sent) != 0;

        public bool TrySend(CommandResponse response)
        {
            if (Interlocked.Exchange(ref _sent, 1) != 0)
                return false;
            _callback(response);
            return true;
        }
    }
}
