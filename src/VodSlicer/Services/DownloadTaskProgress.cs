using System.Diagnostics;
using System.Runtime.CompilerServices;
using TwitchDownloaderCore.Interfaces;

namespace VodSlicer.Services;

public enum DownloadPhase
{
    Preparing,
    Downloading,
    Verifying,
    Redownloading,
    Finalizing,
}

public sealed record JobProgress(
    DownloadPhase Phase,
    int PhasePercent,
    double OverallPercent,
    double? SpeedBytesPerSec,
    double? EtaSeconds,
    long EstimatedTotalBytes,
    long EstimatedDoneBytes);

/// <summary>
/// Bridges TwitchDownloaderCore's <see cref="ITaskProgress"/> to a single job progress snapshot.
/// Core reports percentages per stage (download / verify / finalize); we map them onto one overall bar.
/// </summary>
public sealed class DownloadTaskProgress : ITaskProgress
{
    private readonly Action<JobProgress> _onUpdate;
    private readonly long _estimatedTotalBytes;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly object _gate = new();
    private readonly Queue<string> _recentLogs = new();

    private DownloadPhase _phase = DownloadPhase.Preparing;
    private int _phasePercent;
    private bool _downloadStatsStarted;
    private double _downloadStartTime;
    private int _downloadStartPercent;
    private double _speed;
    private bool _hasSpeed;

    public DownloadTaskProgress(long estimatedTotalBytes, Action<JobProgress> onUpdate)
    {
        _estimatedTotalBytes = Math.Max(0, estimatedTotalBytes);
        _onUpdate = onUpdate;
    }

    public string? LastError { get; private set; }

    public IReadOnlyList<string> RecentLogs
    {
        get { lock (_gate) return [.. _recentLogs]; }
    }

    /* ---------- ITaskProgress ---------- */

    public void SetStatus(string status) => ApplyTemplate(status, 0);

    public void SetTemplateStatus(string statusTemplate, int initialPercent) => ApplyTemplate(statusTemplate, initialPercent);

    public void SetTemplateStatus(string statusTemplate, int initialPercent, TimeSpan initialTime1, TimeSpan initialTime2) => ApplyTemplate(statusTemplate, initialPercent);

    public void ReportProgress(int percent)
    {
        lock (_gate)
        {
            _phasePercent = Math.Clamp(percent, 0, 100);
            SampleSpeed();
        }
        Emit();
    }

    public void ReportProgress(int percent, TimeSpan time1, TimeSpan time2) => ReportProgress(percent);

    /* ---------- ITaskLogger ---------- */

    public void LogVerbose(string logMessage) => AppendLog("V", logMessage);

    public void LogVerbose(DefaultInterpolatedStringHandler logMessage) => LogVerbose(logMessage.ToStringAndClear());

    public void LogInfo(string logMessage) => AppendLog("I", logMessage);

    public void LogInfo(DefaultInterpolatedStringHandler logMessage) => LogInfo(logMessage.ToStringAndClear());

    public void LogWarning(string logMessage) => AppendLog("W", logMessage);

    public void LogWarning(DefaultInterpolatedStringHandler logMessage) => LogWarning(logMessage.ToStringAndClear());

    public void LogError(string logMessage)
    {
        lock (_gate) LastError = logMessage;
        AppendLog("E", logMessage);
    }

    public void LogError(DefaultInterpolatedStringHandler logMessage) => LogError(logMessage.ToStringAndClear());

    public void LogFfmpeg(string logMessage) { /* ffmpeg stderr is too chatty for the UI */ }

    /* ---------- internals ---------- */

    private void AppendLog(string level, string message)
    {
        if (string.IsNullOrWhiteSpace(message)) return;
        lock (_gate)
        {
            _recentLogs.Enqueue($"[{level}] {message}");
            while (_recentLogs.Count > 40) _recentLogs.Dequeue();
        }
    }

    private void ApplyTemplate(string template, int initialPercent)
    {
        if (string.IsNullOrEmpty(template)) return;

        DownloadPhase? phase = null;
        if (template.Contains("Fetching", StringComparison.OrdinalIgnoreCase)) phase = DownloadPhase.Preparing;
        else if (template.Contains("Redownloading", StringComparison.OrdinalIgnoreCase)) phase = DownloadPhase.Redownloading;
        else if (template.Contains("Verifying", StringComparison.OrdinalIgnoreCase)) phase = DownloadPhase.Verifying;
        else if (template.Contains("Finalizing", StringComparison.OrdinalIgnoreCase)) phase = DownloadPhase.Finalizing;
        else if (template.Contains("Downloading", StringComparison.OrdinalIgnoreCase)) phase = DownloadPhase.Downloading;
        if (phase is null) return;

        lock (_gate)
        {
            _phase = phase.Value;
            _phasePercent = Math.Clamp(initialPercent, 0, 100);
            if (phase == DownloadPhase.Downloading && !_downloadStatsStarted)
            {
                _downloadStatsStarted = true;
                _downloadStartTime = _clock.Elapsed.TotalSeconds;
                _downloadStartPercent = _phasePercent;
            }
        }
        Emit();
    }

    private void SampleSpeed()
    {
        if (_phase != DownloadPhase.Downloading || _estimatedTotalBytes <= 0 || !_downloadStatsStarted) return;

        var now = _clock.Elapsed.TotalSeconds;
        var elapsed = now - _downloadStartTime;
        var deltaFraction = (_phasePercent - _downloadStartPercent) / 100.0;
        if (elapsed < 0.4 || deltaFraction <= 0) return;

        // Average speed since the download phase started: stable even when percents arrive in bursts.
        _speed = _estimatedTotalBytes * deltaFraction / elapsed;
        _hasSpeed = _speed > 1;
    }

    private void Emit()
    {
        JobProgress snapshot;
        lock (_gate)
        {
            var overall = _phase switch
            {
                DownloadPhase.Preparing => 1.0,
                DownloadPhase.Downloading => 2.0 + 86.0 * _phasePercent / 100.0,
                DownloadPhase.Verifying => 88.0 + 4.0 * _phasePercent / 100.0,
                DownloadPhase.Redownloading => 88.0 + 4.0 * _phasePercent / 100.0,
                DownloadPhase.Finalizing => 92.0 + 8.0 * _phasePercent / 100.0,
                _ => 0.0,
            };

            double? speed = null;
            double? eta = null;
            long done = 0;
            if (_phase == DownloadPhase.Downloading && _estimatedTotalBytes > 0)
            {
                done = (long)(_estimatedTotalBytes * (_phasePercent / 100.0));
                if (_hasSpeed && _speed > 1)
                {
                    speed = _speed;
                    eta = Math.Max(0, (_estimatedTotalBytes - done) / _speed);
                }
            }

            snapshot = new JobProgress(_phase, _phasePercent, overall, speed, eta, _estimatedTotalBytes, done);
        }

        _onUpdate(snapshot);
    }
}
