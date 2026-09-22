using System;

namespace TopSpeed.Server.Service
{
    internal enum ServiceInstallState
    {
        /// <summary>No service is registered for this folder.</summary>
        NotInstalled,

        Stopped,

        Running,

        /// <summary>Registered, but the manager will not say more than that right now.</summary>
        Unknown,

        /// <summary>This platform has no service manager we drive directly.</summary>
        Unsupported
    }

    internal sealed class ServiceStatus
    {
        public ServiceStatus(ServiceInstallState state, string name, bool startsAutomatically)
        {
            State = state;
            Name = name ?? string.Empty;
            StartsAutomatically = startsAutomatically;
        }

        public ServiceInstallState State { get; }

        public string Name { get; }

        public bool StartsAutomatically { get; }

        public bool IsInstalled => State == ServiceInstallState.Stopped
            || State == ServiceInstallState.Running
            || State == ServiceInstallState.Unknown;
    }

    /// <summary>
    /// The outcome of asking for a change. Carries the text to show either way, because what
    /// went wrong is usually more useful than a boolean, and on the platforms we do not drive
    /// directly the "failure" is a set of instructions worth reading.
    /// </summary>
    internal sealed class ServiceActionResult
    {
        private ServiceActionResult(int exitCode, string message, bool needsElevation)
        {
            ExitCode = exitCode;
            Message = message ?? string.Empty;
            NeedsElevation = needsElevation;
        }

        public bool Succeeded => ExitCode == 0;

        /// <summary>
        /// What a process that did nothing but this should end with: zero for done, and one for
        /// a failure with nothing more to say about it. Anything else says which failure it was,
        /// for the copy of the program that started this one and cannot see what it printed.
        /// </summary>
        public int ExitCode { get; }

        public string Message { get; }

        /// <summary>The action is possible but this process is not allowed to do it.</summary>
        public bool NeedsElevation { get; }

        public static ServiceActionResult Ok(string message) => new ServiceActionResult(0, message, false);

        public static ServiceActionResult Failed(string message, int exitCode = 1) => new ServiceActionResult(exitCode, message, false);

        public static ServiceActionResult RequiresElevation() => new ServiceActionResult(1, string.Empty, true);
    }

    /// <summary>
    /// Installing and controlling this folder's server as a service of the host system.
    ///
    /// One implementation drives the Windows service manager directly, asking for consent when
    /// it needs rights it does not have. The other writes the unit or job file the system
    /// expects, and can only do so when it is already running as root: those systems have no
    /// equivalent of a consent prompt, and a program that tries to elevate itself is worse than
    /// one that names the command to run.
    /// </summary>
    internal interface IServiceManager
    {
        ServiceStatus Query(string directory);

        ServiceActionResult Install(string directory, bool startAutomatically);

        ServiceActionResult Uninstall(string directory);

        ServiceActionResult Start(string directory);

        ServiceActionResult Stop(string directory);

        /// <summary>
        /// Stops it and starts it again. Its own step rather than the two others in a row,
        /// because the systems disagree about whether that is what it is: systemd and launchd
        /// each have a single word for it, and Windows has none, so composing it there is the
        /// implementation rather than the idea.
        /// </summary>
        ServiceActionResult Restart(string directory);
    }

    internal static class ServiceManagers
    {
        public static IServiceManager ForCurrentPlatform()
        {
            if (OperatingSystem.IsWindows())
                return new WindowsServiceManager();

            return new UnixServiceManager();
        }
    }
}
