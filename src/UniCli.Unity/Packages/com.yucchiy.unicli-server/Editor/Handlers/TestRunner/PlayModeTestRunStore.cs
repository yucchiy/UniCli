using System;
using System.Collections.Generic;
using UniCli.Protocol;
using UniCli.Server.Editor.Background;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace UniCli.Server.Editor.Handlers
{
    internal enum PlayModeTestRunStatus
    {
        None = 0,
        Running = 1,
        Finished = 2,
        Aborted = 3,
    }

    /// <summary>
    /// The state of the PlayMode test run started by a CLI request. Serializable so that
    /// <see cref="PlayModeTestRunStore"/> keeps it across the domain reloads of entering and
    /// exiting Play Mode, which destroy the handler that started the run.
    /// </summary>
    [Serializable]
    internal sealed class PlayModeTestRunState
    {
        [SerializeField] private string _requestId = "";
        [SerializeField] private PlayModeTestRunStatus _status;
        [SerializeField] private string _resultFilter = "failures";
        [SerializeField] private int _stackTraceLines;
        [SerializeField] private int _passed;
        [SerializeField] private int _failed;
        [SerializeField] private int _skipped;
        [SerializeField] private List<TestResult> _results = new();
        [SerializeField] private string _abortMessage = "";

        public PlayModeTestRunStatus Status => _status;
        public string AbortMessage => _abortMessage;

        public void Begin(string requestId, string resultFilter, int stackTraceLines)
        {
            _requestId = requestId ?? "";
            _status = PlayModeTestRunStatus.Running;
            _resultFilter = string.IsNullOrEmpty(resultFilter) ? "failures" : resultFilter;
            _stackTraceLines = stackTraceLines;
            _passed = 0;
            _failed = 0;
            _skipped = 0;
            _results.Clear();
            _abortMessage = "";
        }

        /// <summary>
        /// Whether a resent request belongs to this run. An empty ID (a client without requestId)
        /// never matches, so such a request always starts a run of its own.
        /// </summary>
        public bool BelongsTo(string requestId)
            => _status != PlayModeTestRunStatus.None
               && !string.IsNullOrEmpty(requestId)
               && string.Equals(_requestId, requestId, StringComparison.Ordinal);

        public void RecordResult(string fullName, TestStatus status, double duration, string message, string stackTrace)
        {
            if (_status != PlayModeTestRunStatus.Running)
                return;

            switch (status)
            {
                case TestStatus.Passed: _passed++; break;
                case TestStatus.Failed: _failed++; break;
                case TestStatus.Skipped: _skipped++; break;
            }

            var include = _resultFilter switch
            {
                "all" => true,
                "none" => false,
                _ => status != TestStatus.Passed
            };
            if (!include)
                return;

            _results.Add(new TestResult
            {
                name = fullName,
                status = status switch
                {
                    TestStatus.Passed => "Passed",
                    TestStatus.Failed => "Failed",
                    TestStatus.Skipped => "Skipped",
                    _ => "Unknown"
                },
                duration = duration,
                message = message ?? "",
                stackTrace = StackTraceHelper.Truncate(stackTrace, _stackTraceLines)
            });
        }

        public void Finish()
        {
            if (_status == PlayModeTestRunStatus.Running)
                _status = PlayModeTestRunStatus.Finished;
        }

        public void Abort(string message)
        {
            if (_status != PlayModeTestRunStatus.Running)
                return;
            _status = PlayModeTestRunStatus.Aborted;
            _abortMessage = message ?? "";
        }

        public TestRunnerResponse ToResponse() => new()
        {
            passed = _passed,
            failed = _failed,
            skipped = _skipped,
            total = _passed + _failed + _skipped,
            results = _results.ToArray()
        };
    }

    /// <summary>
    /// Keeps <see cref="PlayModeTestRunState"/> for the Editor session. A ScriptableSingleton
    /// survives domain reloads, unlike static fields and the awaiting handler.
    /// </summary>
    internal sealed class PlayModeTestRunStore : ScriptableSingleton<PlayModeTestRunStore>
    {
        [SerializeField] private PlayModeTestRunState _current = new();

        public PlayModeTestRunState Current => _current;
    }

    /// <summary>
    /// Registers the callbacks that feed <see cref="PlayModeTestRunStore"/> after every domain
    /// reload: callbacks registered by the handler that started the run do not survive one.
    /// </summary>
    [InitializeOnLoad]
    internal static class PlayModeTestRunRecorder
    {
        static PlayModeTestRunRecorder()
        {
            AutoTick.PlayModeTestRunInProgress = () => PlayModeTestRunStore.instance.Current.Status == PlayModeTestRunStatus.Running;
            ScriptableObject.CreateInstance<TestRunnerApi>().RegisterCallbacks(new Callbacks());
        }

        private sealed class Callbacks : IErrorCallbacks
        {
            private static PlayModeTestRunState State => PlayModeTestRunStore.instance.Current;

            // The state is reset by Begin; RunStarted may also be reported again after a reload.
            public void RunStarted(ITestAdaptor testsToRun)
            {
            }

            public void RunFinished(ITestResultAdaptor result) => State.Finish();

            public void TestStarted(ITestAdaptor test)
            {
            }

            public void TestFinished(ITestResultAdaptor result)
            {
                if (result.Test.IsSuite)
                    return;
                State.RecordResult(result.Test.FullName, result.TestStatus, result.Duration, result.Message, result.StackTrace);
            }

            public void OnError(string message) => State.Abort(message);
        }
    }
}
