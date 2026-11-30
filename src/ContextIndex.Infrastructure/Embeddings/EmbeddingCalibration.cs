namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>Warm passage throughput for the automatic placement candidate. A missing rate means the probe did not finish.</summary>
public sealed record EmbeddingCalibration(string Device, double? CpuTextsPerSecond, double? GpuTextsPerSecond, bool Complete)
{
    public bool SelectGpu => this.Complete && this.GpuTextsPerSecond > this.CpuTextsPerSecond;
    public bool Cached { get; init; }
}
