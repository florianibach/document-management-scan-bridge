namespace PaperlessScanBridge.Application.Scanning;

// The generated SANE configuration and discovery snapshot are shared by all circuits.
// Never queue or replay setup actions: a new circuit must wait for the user to retry.
public sealed class ScannerSetupOperationGate(TimeSpan timeout)
{
    private int occupied;

    public Lease? TryBegin(CancellationToken cancellationToken = default) =>
        Interlocked.CompareExchange(ref occupied, 1, 0) == 0 ? new Lease(this, cancellationToken) : null;

    public sealed class Lease : IDisposable
    {
        private readonly ScannerSetupOperationGate owner;
        private readonly CancellationTokenSource cancellation;
        private int disposed;

        internal Lease(ScannerSetupOperationGate owner, CancellationToken cancellationToken)
        {
            this.owner = owner;
            cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cancellation.CancelAfter(owner.Timeout);
        }

        public CancellationToken Token => cancellation.Token;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            cancellation.Dispose();
            Volatile.Write(ref owner.occupied, 0);
        }
    }

    private TimeSpan Timeout { get; } = timeout;
}
