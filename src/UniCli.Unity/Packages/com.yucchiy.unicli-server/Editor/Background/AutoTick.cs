using System;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using UnityEditor;
using UnityEditorInternal;

namespace UniCli.Server.Editor.Background
{
    /// <summary>
    /// Runs the delayCalls Unity holds while the Editor is unfocused, at the cadence Unity uses.
    /// Called on every EditorApplication.update while the Editor is kept ticking.
    /// </summary>
    internal sealed class DelayCallFlusher
    {
        internal const int IntervalMs = 150;

        private readonly Action _callDelayFunctions;
        private readonly Func<long> _nowMs;

        // Far enough in the past that the first inactive update flushes, without overflowing a subtraction.
        private long _lastFlushMs = long.MinValue / 2;

        public DelayCallFlusher(Action callDelayFunctions, Func<long> nowMs)
        {
            _callDelayFunctions = callDelayFunctions;
            _nowMs = nowMs;
        }

        public void OnUpdate(bool applicationActive)
        {
            if (applicationActive)
                return;

            var now = _nowMs();
            if (now - _lastFlushMs < IntervalMs)
                return;

            _lastFlushMs = now;
            _callDelayFunctions();
        }
    }

    /// <summary>
    /// Opt-in mode that keeps the Editor ticking while it is unfocused, as the Unity CLI's
    /// editor set_auto_tick does. A test run keeps the Editor ticking until it ends, whatever the
    /// user's choice. The choice lives in SessionState, so it survives a domain reload and ends with
    /// the Editor session. Relies on internal Editor APIs; when they are missing, nothing changes.
    /// </summary>
    /// <remarks>
    /// Unity throttles an unfocused Editor to a 10 Hz background timer. EditorApplication.SignalTick
    /// called from inside an update does not bring the next tick forward (checked on 2022.3), so a
    /// thread-pool timer signals at the interval instead, which does.
    /// </remarks>
    [InitializeOnLoad]
    internal static class AutoTick
    {
        internal const int DefaultIntervalMs = 16;

        private const string EnabledKey = "UniCli.AutoTick.Enabled";
        private const string IntervalKey = "UniCli.AutoTick.IntervalMs";

        private static readonly Action SignalTick = BindEditorApplicationMethod("SignalTick");
        private static readonly Action CallDelayFunctions = BindEditorApplicationMethod("Internal_CallDelayFunctions");
        private static readonly Stopwatch Clock = Stopwatch.StartNew();

        private static DelayCallFlusher _flusher;
        private static Timer _signalTimer;
        private static int _signalIntervalMs = -1;
        private static bool _subscribed;
        private static int _testRunsInFlight;

        public static bool IsSupported => SignalTick != null;
        public static bool IsEnabled => SessionState.GetBool(EnabledKey, false);
        public static int IntervalMs => SessionState.GetInt(IntervalKey, DefaultIntervalMs);
        public static int EffectiveIntervalMs => IsEnabled ? IntervalMs : DefaultIntervalMs;
        public static bool IsTicking => _subscribed && ShouldTick();

        /// <summary>Set by the PlayMode test run store, which survives a domain reload.</summary>
        internal static Func<bool> PlayModeTestRunInProgress { get; set; } = () => false;

        static AutoTick()
        {
            if (!IsSupported)
                return;

            _flusher = new DelayCallFlusher(CallDelayFunctions ?? (() => { }), () => Clock.ElapsedMilliseconds);
            AssemblyReloadEvents.beforeAssemblyReload += StopSignalTimer;
            EditorApplication.quitting += StopSignalTimer;
            EditorApplication.update += SyncOnFirstUpdate;
        }

        public static void Set(bool enabled, int intervalMs)
        {
            SessionState.SetBool(EnabledKey, enabled);
            SessionState.SetInt(IntervalKey, Math.Max(0, intervalMs));
            Sync();
        }

        /// <summary>Keeps the Editor ticking until the returned scope is disposed.</summary>
        public static IDisposable KeepTickingForTestRun()
        {
            Interlocked.Increment(ref _testRunsInFlight);
            Sync();
            return new TestRunScope();
        }

        /// <summary>Call after a PlayMode test run starts, so its ticking survives into the next update.</summary>
        public static void Sync()
        {
            if (!IsSupported)
                return;

            var want = ShouldTick();
            if (want)
            {
                if (!_subscribed)
                {
                    EditorApplication.update += OnUpdate;
                    _subscribed = true;
                }

                StartSignalTimer(EffectiveIntervalMs);
            }
            else if (_subscribed)
            {
                EditorApplication.update -= OnUpdate;
                _subscribed = false;
                StopSignalTimer();
            }
        }

        private static bool ShouldTick() =>
            IsEnabled || Volatile.Read(ref _testRunsInFlight) > 0 || PlayModeTestRunInProgress();

        private static void SyncOnFirstUpdate()
        {
            EditorApplication.update -= SyncOnFirstUpdate;
            Sync();
        }

        private static void OnUpdate()
        {
            if (!ShouldTick())
            {
                Sync();
                return;
            }

            _flusher.OnUpdate(InternalEditorUtility.isApplicationActive);
        }

        private static void StartSignalTimer(int intervalMs)
        {
            // A timer period of 0 would fire once; 1 ms is the closest to "every update".
            var period = Math.Max(1, intervalMs);
            if (_signalTimer != null && _signalIntervalMs == period)
                return;

            StopSignalTimer();
            _signalIntervalMs = period;
            _signalTimer = new Timer(_ => SignalTick(), null, 0, period);
        }

        private static void StopSignalTimer()
        {
            _signalTimer?.Dispose();
            _signalTimer = null;
            _signalIntervalMs = -1;
        }

        private static Action BindEditorApplicationMethod(string name)
        {
            var method = typeof(EditorApplication).GetMethod(
                name,
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic,
                null,
                Type.EmptyTypes,
                null);
            if (method == null || method.ReturnType != typeof(void))
                return null;

            try
            {
                return (Action)Delegate.CreateDelegate(typeof(Action), method);
            }
            catch (ArgumentException)
            {
                return null;
            }
        }

        private sealed class TestRunScope : IDisposable
        {
            private int _disposed;

            public void Dispose()
            {
                if (Interlocked.Exchange(ref _disposed, 1) == 1)
                    return;

                Interlocked.Decrement(ref _testRunsInFlight);
            }
        }
    }
}
