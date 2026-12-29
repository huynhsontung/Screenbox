using System;
using System.Threading.Tasks;
using Screenbox.Helpers;
using Sentry;

namespace Screenbox.Services;

public sealed class SentryTelemetryService : ITelemetryService
{
    // Sentry's disk cache (CacheDirectoryPath) persists unsent envelopes for background upload
    // on next launch, so suspension only needs a brief drain window rather than waiting on network I/O.
    private static readonly TimeSpan DefaultFlushTimeout = TimeSpan.FromMilliseconds(250);

    private readonly string _dsn = Secrets.SentryDsn;

    public bool IsEnabled => !string.IsNullOrEmpty(_dsn);

    public SentryTelemetryService()
    {
        if (!IsEnabled)
        {
            return;
        }

        SentrySdk.ConfigureScope(scope =>
        {
            scope.SetTag("device_family", DeviceInfoHelper.DeviceFamily);
        });
    }

    public Task FlushAsync(TimeSpan? timeout = null)
    {
        if (!IsEnabled)
        {
            return Task.CompletedTask;
        }

        var flushTimeout = timeout ?? DefaultFlushTimeout;
        return SentrySdk.FlushAsync(flushTimeout);
    }
}
