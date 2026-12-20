using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Plugins.AutoLODGenerator.Editor
{
    /// <summary>
    /// Execution state for <see cref="LODJobRunner"/>.
    /// </summary>
    public enum LODJobState
    {
        Idle,
        Running,
        Cancelling,
        Completed,
        Cancelled
    }

    /// <summary>
    /// Unified, cancellable job runner for batch and synchronous LOD generation workflows.
    /// Manages explicit state transitions, <see cref="EditorApplication.update"/> subscription lifecycle,
    /// null/destroyed GameObject guards, and cancelable progress reporting.
    /// </summary>
    public class LODJobRunner : IDisposable
    {
        private const string DestroyedObjectDisplayName = "(Deleted Object)";

        private readonly EditorApplication.CallbackFunction _updateCallback;
        private bool _isUpdateSubscribed;
        private bool _isAssemblyReloadSubscribed;
        private bool _isStepping;

        private GameObject[] _objects;
        private Func<GameObject, Func<bool>, LODGenerationResult> _itemProcessor;
        private Action<float, string> _onProgress;
        private Action<BatchProcessingResult> _onCompleted;

        private List<LODGenerationResult> _results;
        private Stopwatch _stopwatch;
        private int _currentIndex;
        private int _successCount;
        private int _failureCount;

        /// <summary>
        /// Current state of the job runner.
        /// </summary>
        public LODJobState State { get; private set; } = LODJobState.Idle;

        /// <summary>
        /// True while the runner is actively processing or awaiting step cancellation.
        /// </summary>
        public bool IsRunning => State == LODJobState.Running || State == LODJobState.Cancelling;

        /// <summary>
        /// True when cancellation has been requested or completed.
        /// </summary>
        public bool IsCancellationRequested => State == LODJobState.Cancelling || State == LODJobState.Cancelled;

        /// <summary>
        /// Current normalized progress (0.0 to 1.0).
        /// </summary>
        public float Progress { get; private set; }

        /// <summary>
        /// Current human-readable status message.
        /// </summary>
        public string StatusMessage { get; private set; } = string.Empty;

        public LODJobRunner()
        {
            _updateCallback = ProcessNextStep;
        }

        /// <summary>
        /// Starts an asynchronous batch job stepped via <see cref="EditorApplication.update"/>.
        /// </summary>
        /// <param name="objects">Objects to process.</param>
        /// <param name="itemProcessor">Delegate invoked per valid object with a cancellation check callback.</param>
        /// <param name="onProgress">Optional progress callback receiving normalized progress and status text.</param>
        /// <param name="onCompleted">Optional completion callback receiving the final <see cref="BatchProcessingResult"/>.</param>
        /// <returns>True if the batch started; false if another job is already active.</returns>
        public bool StartBatch(
            GameObject[] objects,
            Func<GameObject, Func<bool>, LODGenerationResult> itemProcessor,
            Action<float, string> onProgress = null,
            Action<BatchProcessingResult> onCompleted = null)
        {
            if (IsRunning)
            {
                Debug.LogWarning("[Auto LOD] A batch job is already running.");
                return false;
            }

            if (itemProcessor == null)
                throw new ArgumentNullException(nameof(itemProcessor));

            _objects = objects ?? Array.Empty<GameObject>();
            _itemProcessor = itemProcessor;
            _onProgress = onProgress;
            _onCompleted = onCompleted;
            _results = new List<LODGenerationResult>(_objects.Length);
            _currentIndex = 0;
            _successCount = 0;
            _failureCount = 0;
            _stopwatch = Stopwatch.StartNew();

            Progress = 0f;
            StatusMessage = "Starting...";
            State = LODJobState.Running;

            if (_objects.Length == 0)
            {
                FinalizeActiveBatch(cancelled: false);
                return true;
            }

            _onProgress?.Invoke(Progress, StatusMessage);
            SubscribeLifecycleCallbacks();
            return true;
        }

        /// <summary>
        /// Requests cancellation of the active batch job.
        /// If called outside an active step (e.g. from UI or OnDisable), unsubscribes immediately and finalizes.
        /// If called during a step, marks the job as <see cref="LODJobState.Cancelling"/> so the step aborts and finalizes cleanly.
        /// </summary>
        public void Cancel()
        {
            if (!IsRunning)
                return;

            State = LODJobState.Cancelling;
            StatusMessage = "Cancelling...";

            if (!_isStepping)
            {
                FinalizeActiveBatch(cancelled: true);
            }
        }

        /// <summary>
        /// Advances the active asynchronous batch by one object step.
        /// Invoked automatically by <see cref="EditorApplication.update"/> and exposed for deterministic EditMode testing.
        /// </summary>
        public void Step()
        {
            ProcessNextStep();
        }

        /// <summary>
        /// Cancels any active batch and unsubscribes all editor callbacks.
        /// </summary>
        public void Dispose()
        {
            Cancel();
            UnsubscribeLifecycleCallbacks();
        }

        /// <summary>
        /// Executes a batch synchronously on the Unity main thread with shared null guards,
        /// exception safety, and optional <see cref="EditorUtility.DisplayCancelableProgressBar"/> reporting.
        /// </summary>
        /// <param name="objects">Objects to process.</param>
        /// <param name="progressTitle">Title for the Unity progress bar when shown.</param>
        /// <param name="itemProcessor">Delegate invoked per valid object with a cancellation check callback.</param>
        /// <param name="progressCallback">Optional callback invoked before each item and on completion.</param>
        /// <param name="externalCancellationCheck">Optional external cancellation predicate.</param>
        /// <param name="showProgressBar">When true, displays and clears <see cref="EditorUtility.DisplayCancelableProgressBar"/>.</param>
        /// <returns>Aggregated <see cref="BatchProcessingResult"/>.</returns>
        public static BatchProcessingResult RunBatchSynchronously(
            GameObject[] objects,
            string progressTitle,
            Func<GameObject, Func<bool>, LODGenerationResult> itemProcessor,
            Action<float, string> progressCallback = null,
            Func<bool> externalCancellationCheck = null,
            bool showProgressBar = true)
        {
            if (itemProcessor == null)
                throw new ArgumentNullException(nameof(itemProcessor));

            var items = objects ?? Array.Empty<GameObject>();
            var stopwatch = Stopwatch.StartNew();
            var results = new List<LODGenerationResult>(items.Length);
            var successCount = 0;
            var failureCount = 0;
            var wasCancelled = false;
            var processedCount = 0;
            var title = string.IsNullOrEmpty(progressTitle) ? "Auto LOD Generator" : progressTitle;

            try
            {
                for (var i = 0; i < items.Length; i++)
                {
                    if (externalCancellationCheck != null && externalCancellationCheck())
                    {
                        wasCancelled = true;
                        break;
                    }

                    var obj = items[i];
                    var objectName = GetSafeObjectName(obj);
                    var progress = (float)i / items.Length;
                    var status = $"Processing {objectName}... ({i + 1}/{items.Length})";

                    progressCallback?.Invoke(progress, status);

                    if (showProgressBar && EditorUtility.DisplayCancelableProgressBar(title, status, progress))
                    {
                        wasCancelled = true;
                        break;
                    }

                    if (obj == null)
                    {
                        results.Add(CreateMissingObjectResult());
                        failureCount++;
                        processedCount++;
                        continue;
                    }

                    Func<bool> stepCancellationCheck = () =>
                    {
                        if (externalCancellationCheck != null && externalCancellationCheck())
                            return true;

                        if (showProgressBar && EditorUtility.DisplayCancelableProgressBar(title, status, progress))
                            return true;

                        return false;
                    };

                    LODGenerationResult itemResult;
                    try
                    {
                        itemResult = itemProcessor(obj, stepCancellationCheck) ?? new LODGenerationResult
                        {
                            SourceObject = obj,
                            Success = false,
                            ErrorMessage = "LOD processor returned a null result."
                        };
                    }
                    catch (OperationCanceledException)
                    {
                        itemResult = CreateCancelledResult(obj);
                    }
                    catch (Exception ex)
                    {
                        Debug.LogException(ex);
                        itemResult = new LODGenerationResult
                        {
                            SourceObject = obj,
                            Success = false,
                            ErrorMessage = $"Unexpected error processing '{objectName}': {ex.Message}"
                        };
                    }

                    if (itemResult.WasCancelled)
                    {
                        wasCancelled = true;
                        break;
                    }

                    results.Add(itemResult);
                    processedCount++;

                    if (itemResult.Success)
                        successCount++;
                    else
                        failureCount++;
                }
            }
            finally
            {
                stopwatch.Stop();
                if (showProgressBar)
                {
                    EditorUtility.ClearProgressBar();
                }
            }

            if (!wasCancelled)
            {
                progressCallback?.Invoke(1f, "Complete!");
            }
            else
            {
                progressCallback?.Invoke(
                    items.Length > 0 ? (float)processedCount / items.Length : 1f,
                    "Cancelled");
            }

            return new BatchProcessingResult
            {
                TotalObjects = items.Length,
                SuccessCount = successCount,
                FailureCount = failureCount,
                SkippedCount = Math.Max(0, items.Length - processedCount),
                WasCancelled = wasCancelled,
                Results = results.ToArray(),
                ProcessingTimeSeconds = (float)stopwatch.Elapsed.TotalSeconds
            };
        }

        /// <summary>
        /// Safely retrieves the name of a Unity <see cref="GameObject"/> without throwing if null or destroyed.
        /// </summary>
        public static string GetSafeObjectName(GameObject obj)
        {
            return obj != null ? obj.name : DestroyedObjectDisplayName;
        }

        private void ProcessNextStep()
        {
            if (!IsRunning)
            {
                UnsubscribeLifecycleCallbacks();
                return;
            }

            if (State == LODJobState.Cancelling)
            {
                FinalizeActiveBatch(cancelled: true);
                return;
            }

            if (_objects == null || _currentIndex >= _objects.Length)
            {
                FinalizeActiveBatch(cancelled: false);
                return;
            }

            _isStepping = true;
            var cancelledDuringStep = false;
            var completedAllItems = false;

            try
            {
                var obj = _objects[_currentIndex];
                var objectName = GetSafeObjectName(obj);
                Progress = (float)_currentIndex / _objects.Length;
                StatusMessage = $"Processing {objectName}... ({_currentIndex + 1}/{_objects.Length})";

                _onProgress?.Invoke(Progress, StatusMessage);

                if (State == LODJobState.Cancelling)
                {
                    cancelledDuringStep = true;
                    return;
                }

                LODGenerationResult result;
                if (obj == null)
                {
                    result = CreateMissingObjectResult();
                }
                else
                {
                    result = _itemProcessor(obj, () => State == LODJobState.Cancelling) ?? new LODGenerationResult
                    {
                        SourceObject = obj,
                        Success = false,
                        ErrorMessage = "LOD processor returned a null result."
                    };
                }

                if (result.WasCancelled || State == LODJobState.Cancelling)
                {
                    cancelledDuringStep = true;
                    return;
                }

                _results.Add(result);
                if (result.Success)
                    _successCount++;
                else
                    _failureCount++;

                _currentIndex++;
                completedAllItems = _currentIndex >= _objects.Length;
            }
            catch (OperationCanceledException)
            {
                cancelledDuringStep = true;
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);

                var currentObj = (_objects != null && _currentIndex < _objects.Length) ? _objects[_currentIndex] : null;
                var objectName = GetSafeObjectName(currentObj);
                _results.Add(new LODGenerationResult
                {
                    SourceObject = currentObj,
                    Success = false,
                    ErrorMessage = $"Unexpected error processing '{objectName}': {ex.Message}"
                });
                _failureCount++;
                _currentIndex++;
                completedAllItems = _objects == null || _currentIndex >= _objects.Length;
            }
            finally
            {
                _isStepping = false;

                if (cancelledDuringStep || State == LODJobState.Cancelling)
                {
                    FinalizeActiveBatch(cancelled: true);
                }
                else if (completedAllItems)
                {
                    FinalizeActiveBatch(cancelled: false);
                }
            }
        }

        private void FinalizeActiveBatch(bool cancelled)
        {
            BatchProcessingResult batchResult;
            Action<BatchProcessingResult> completedCallback;
            Action<float, string> progressCallback;

            try
            {
                UnsubscribeLifecycleCallbacks();

                _stopwatch?.Stop();
                var totalObjects = _objects?.Length ?? 0;
                var processedCount = _results?.Count ?? 0;

                batchResult = new BatchProcessingResult
                {
                    TotalObjects = totalObjects,
                    SuccessCount = _successCount,
                    FailureCount = _failureCount,
                    SkippedCount = Math.Max(0, totalObjects - processedCount),
                    WasCancelled = cancelled,
                    Results = _results != null ? _results.ToArray() : Array.Empty<LODGenerationResult>(),
                    ProcessingTimeSeconds = _stopwatch != null ? (float)_stopwatch.Elapsed.TotalSeconds : 0f
                };

                State = cancelled ? LODJobState.Cancelled : LODJobState.Completed;
                Progress = cancelled
                    ? (totalObjects > 0 ? (float)processedCount / totalObjects : 0f)
                    : 1f;
                StatusMessage = cancelled ? "Cancelled" : "Complete!";

                completedCallback = _onCompleted;
                progressCallback = _onProgress;

                _objects = null;
                _itemProcessor = null;
                _onProgress = null;
                _onCompleted = null;
                _results = null;
                _stopwatch = null;
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            progressCallback?.Invoke(Progress, StatusMessage);
            completedCallback?.Invoke(batchResult);
        }

        private void SubscribeLifecycleCallbacks()
        {
            if (!_isUpdateSubscribed)
            {
                EditorApplication.update += _updateCallback;
                _isUpdateSubscribed = true;
            }

            if (!_isAssemblyReloadSubscribed)
            {
                AssemblyReloadEvents.beforeAssemblyReload += OnBeforeAssemblyReload;
                _isAssemblyReloadSubscribed = true;
            }
        }

        private void UnsubscribeLifecycleCallbacks()
        {
            if (_isUpdateSubscribed)
            {
                EditorApplication.update -= _updateCallback;
                _isUpdateSubscribed = false;
            }

            if (_isAssemblyReloadSubscribed)
            {
                AssemblyReloadEvents.beforeAssemblyReload -= OnBeforeAssemblyReload;
                _isAssemblyReloadSubscribed = false;
            }
        }

        private void OnBeforeAssemblyReload()
        {
            Cancel();
        }

        private static LODGenerationResult CreateMissingObjectResult()
        {
            return new LODGenerationResult
            {
                SourceObject = null,
                Success = false,
                ErrorMessage = "Source object is null or has been destroyed."
            };
        }

        private static LODGenerationResult CreateCancelledResult(GameObject sourceObject)
        {
            return new LODGenerationResult
            {
                SourceObject = sourceObject,
                Success = false,
                WasCancelled = true,
                ErrorMessage = "Operation cancelled by user."
            };
        }
    }
}
