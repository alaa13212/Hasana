using Docker.DotNet.Models;

namespace Hasana.Server.Apis.Tests;

/// <summary>How the tests' containers are created.</summary>
internal static class TestContainers
{
    /// <summary>
    ///     Starts the container with Docker's init process, which passes signals on and reaps ended processes. Without it Docker can
    ///     fail to kill the container at the end of the run.
    /// </summary>
    public static void RunInit(CreateContainerParameters container) => (container.HostConfig ??= new HostConfig()).Init = true;
}
