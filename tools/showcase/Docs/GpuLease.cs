using System.Runtime.InteropServices;

namespace ContextIndex.Showcase.Docs;

/// <summary>
/// The chat models of a generator run, one run at a time. Several generator processes (one language each) share this machine; the chat
/// models of one of them take its GPUs and, for the integrated GPU, its system memory. The pinned second model only goes onto the
/// integrated GPU when enough system memory is free (the product keeps a fifth of it for the system): with three apps loading models
/// at once it fell back to the CPU, and the screenshots showed that fallback (a different Local AI models card, warnings in the logs).
/// <para>
/// The lease is a lock file next to the shared model cache, held from before the first model load of a step until its host is disposed
/// (declare it before the host). After taking the lock it waits until <see cref="MinimumFreeBytes"/> of system memory are free: the other
/// processes go on indexing, capturing the administration pages or composing, and wait without a running app once they need the lease.
/// </para>
/// </summary>
public sealed class GpuLease(string cacheDirectory, Action<string> log, string what) : IAsyncDisposable
{
    private FileStream? held;

    /// <summary>The product's reserve for the system (a fifth of the memory) plus its compute buffer and the small model with its cache.</summary>
    private static long MinimumFreeBytes => (long)(TotalPhysical() * 0.2) + 900L * 1024 * 1024;

    /// <summary>
    /// Gives this process's unused heap back to the system (a waiting process keeps nearly a gigabyte after its host stopped): the
    /// lease holder waits for exactly that memory.
    /// </summary>
    private static void ReleaseMemory() => GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);

    public async Task AcquireAsync()
    {
        if (held is not null) return;
        Directory.CreateDirectory(cacheDirectory);
        var path = Path.Combine(cacheDirectory, "docs-gpu.lock");
        var waited = DateTime.UtcNow;
        var logged = false;
        ReleaseMemory();
        while (true)
        {
            try
            {
                held = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                break;
            }
            catch (IOException)
            {
                if (!logged) log($"  {what}: waiting for another generator process to finish with the chat models");
                logged = true;
                await Task.Delay(2000);
            }
        }
        if (logged) log($"  {what}: chat models free after {DateTime.UtcNow - waited:mm\\:ss}");
        var deadline = DateTime.UtcNow.AddMinutes(30);
        logged = false;
        while (AvailablePhysical() < MinimumFreeBytes && DateTime.UtcNow < deadline)
        {
            ReleaseMemory();
            if (!logged) log($"  {what}: waiting for {MinimumFreeBytes / 1_073_741_824.0:0.0} GB of free memory ({AvailablePhysical() / 1_073_741_824.0:0.0} GB free)");
            logged = true;
            await Task.Delay(5000);
        }
        if (logged) log($"  {what}: {AvailablePhysical() / 1_073_741_824.0:0.0} GB of memory free");
    }

    public ValueTask DisposeAsync()
    {
        held?.Dispose();
        held = null;
        return ValueTask.CompletedTask;
    }

    private static long AvailablePhysical() => Status() is { } s ? (long)s.AvailPhys : long.MaxValue;

    private static long TotalPhysical() => Status() is { } s ? (long)s.TotalPhys : 0;

    private static MemoryStatusEx? Status()
    {
        if (!OperatingSystem.IsWindows()) return null;
        var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        return GlobalMemoryStatusEx(ref status) ? status : null;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);
}
