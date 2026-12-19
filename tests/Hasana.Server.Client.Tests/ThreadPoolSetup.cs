using System.Runtime.CompilerServices;

namespace Hasana.Server.Client.Tests;

/// <summary>Keeps the thread pool wide enough that a test's renderer never waits behind the tests blocked on it.</summary>
internal static class ThreadPoolSetup
{
    private const int THREADS_PER_CORE = 4;

    [ModuleInitializer]
    internal static void RaiseMinThreads()
    {
        ThreadPool.GetMinThreads(out int workers, out int io);
        ThreadPool.SetMinThreads(Math.Max(workers, Environment.ProcessorCount * THREADS_PER_CORE), io);
    }
}
