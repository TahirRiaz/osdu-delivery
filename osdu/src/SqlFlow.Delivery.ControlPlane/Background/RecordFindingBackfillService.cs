using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SqlFlow.Core.Secrets;
using SqlFlow.Delivery.Ledger;

namespace SqlFlow.Delivery.ControlPlane.Background;

/// <summary>
/// Reads the findings of the records checked before the ledger kept findings (osdu/docs/reference/concepts/record-lifecycle.md,
/// Findings), so a flow's Issues lists what was wrong with the records it delivered before then too. A check applied from now
/// on writes its own findings; these are read from an index that holds the backlog alone, a bounded page at a time with a
/// pause between pages: the records whose check found nothing are marked so without reading anything else, and the others
/// have their findings read from the attempt that made the check. A ledger with millions of checked records is so read
/// without competing with the deliveries running beside it.
///
/// The pass is resumable and repeatable: a record read leaves the index it is read from, so a control plane that restarts
/// mid-pass starts again where it stopped, and a pass over nothing costs one seek.
/// </summary>
public sealed partial class RecordFindingBackfillService : BackgroundService
{
    /// <summary>Records read per page: one read of the index with each record's newest attempts, one statement of writes.</summary>
    private const int PageSize = 500;

    /// <summary>The wait between pages, which is what keeps the pass in the background rather than in the way.</summary>
    private static readonly TimeSpan BetweenPages = TimeSpan.FromMilliseconds(250);

    /// <summary>The wait before a pass that failed is tried again (the module database not migrated yet, a lost connection).</summary>
    private static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(30);

    /// <summary>How often the pass looks again once it found nothing: a completion an older node appended can leave a record's findings unread.</summary>
    private static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(10);

    private readonly IServiceProvider _services;
    private readonly TimeProvider _clock;
    private readonly ILogger<RecordFindingBackfillService> _logger;

    public RecordFindingBackfillService(IServiceProvider services, TimeProvider clock, ILogger<RecordFindingBackfillService> logger)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(logger);
        _services = services;
        _clock = clock;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var wait = SweepInterval;
            try
            {
                var (read, pages) = await BackfillAsync(stoppingToken).ConfigureAwait(false);
                if (read > 0)
                {
                    LogRead(read, pages);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (ObjectDisposedException)
            {
                // Host teardown disposed the container out from under the pass; leave quietly.
                return;
            }
            catch (Exception ex)
            {
                LogPassError(SecretHygiene.RedactedMessage(ex), (int)RetryInterval.TotalSeconds);
                wait = RetryInterval;
            }

            try
            {
                await Task.Delay(wait, _clock, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
        }
    }

    /// <summary>
    /// One pass: pages until none is left to read, or until a page settles nothing (its records changed under it, which the
    /// completions that changed them settle). The records settled, and the pages it took.
    /// </summary>
    public async Task<(int Read, int Pages)> BackfillAsync(CancellationToken ct)
    {
        await using var scope = _services.CreateAsyncScope();
        var ledger = scope.ServiceProvider.GetRequiredService<OsduLedger>();
        var settled = 0;
        var pages = 0;
        while (!ct.IsCancellationRequested)
        {
            var (read, written) = await ledger.SortFindingsAsync(PageSize, ct).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            settled += written;
            pages++;
            if (written == 0)
            {
                LogStalled(read);
                break;
            }

            await Task.Delay(BetweenPages, _clock, ct).ConfigureAwait(false);
        }

        return (settled, pages);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Read the findings of {Records} record(s) checked before the ledger kept findings, in {Pages} page(s).")]
    private partial void LogRead(int records, int pages);

    [LoggerMessage(Level = LogLevel.Information, Message = "A page of {Records} record(s) changed while their findings were being read; the next pass reads what is still unread.")]
    private partial void LogStalled(int records);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Reading the findings of records checked before the ledger kept findings failed: {Error}. Trying again in about {Seconds}s.")]
    private partial void LogPassError(string error, int seconds);
}
